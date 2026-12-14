using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bullseye.Web.Controllers;

[Authorize, Route("orders")]
public class OrdersController(
    OrderService orders, ReturnService returns, CartService carts, CartSession session, GuestOrderLinks guestLinks) : StoreController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int p = 1, CancellationToken ct = default) =>
        View(await orders.GetForUserAsync(UserId, p, ct));

    /// <summary>From the link in a guest's email. Whoever has the link can see the order, but not change it.</summary>
    [AllowAnonymous, HttpGet("guest"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Guest(string? key, CancellationToken ct) =>
        guestLinks.ReadOrderNumber(key) is { } number && await orders.FindAnyAsync(number, ct) is { User.IsGuest: true } order
            ? View(order)
            : View("GuestLinkExpired");

    [HttpGet("{orderNumber}")]
    public async Task<IActionResult> Details(string orderNumber, CancellationToken ct) =>
        await orders.FindForUserAsync(UserId, orderNumber, ct) is { } order ? View(order) : NotFound();

    [HttpPost("{orderNumber}/buy-again"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> BuyAgain(string orderNumber, CancellationToken ct)
    {
        if (await orders.FindForUserAsync(UserId, orderNumber, ct) is not { } order)
        {
            return NotFound();
        }

        var missing = await OrderService.BuyAgainAsync(order, session.Owner, carts, ct);
        Notify(missing.Count == 0, missing.Count == 0
            ? "The items from your order are in your cart."
            : $"Not available right now: {string.Join("; ", missing)}.");
        return RedirectToAction("Index", "Cart");
    }

    [HttpGet("{orderNumber}/return")]
    public async Task<IActionResult> Return(string orderNumber, CancellationToken ct) =>
        await orders.FindForUserAsync(UserId, orderNumber, ct) is { } order && ReturnService.IsOpenFor(order, DateTime.UtcNow)
            ? View(order)
            : NotFound();

    [HttpPost("{orderNumber}/return"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Return(string orderNumber, Dictionary<int, int> quantities, string? reason, CancellationToken ct)
    {
        reason = reason?.Trim() ?? "";
        var problem = !ModelState.IsValid ? "Choose how many of each item to return."
            : reason.Length is < 3 or > 500 ? "Tell us why, in 3 to 500 characters."
            : await returns.RequestAsync(UserId, orderNumber.ToUpperInvariant(), quantities, reason);
        if (problem is not null && await orders.FindForUserAsync(UserId, orderNumber, ct) is { } order && ReturnService.IsOpenFor(order, DateTime.UtcNow))
        {
            ModelState.AddModelError("", problem);
            (ViewData["Quantities"], ViewData["Reason"]) = (quantities, reason);
            return View(order);
        }

        Notify(problem is null, problem ?? "We have your request. You will see our decision on this page.");
        return RedirectToAction(nameof(Details), new { orderNumber });
    }

    [HttpGet("{orderNumber}/cancel"), HttpGet("{orderNumber}/buy-again")]
    public IActionResult BackToOrder(string orderNumber) => RedirectToAction(nameof(Details), new { orderNumber });

    [HttpPost("{orderNumber}/cancel"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Cancel(string orderNumber, CancellationToken ct)
    {
        if (await orders.CancelByCustomerAsync(UserId, orderNumber, ct))
        {
            TempData["Notice"] = "Your order has been cancelled. What you paid is back in your balance.";
        }
        else
        {
            TempData["Problem"] = "This order can no longer be cancelled.";
        }

        return RedirectToAction(nameof(Details), new { orderNumber });
    }
}
