using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bullseye.Web.Controllers;

[Authorize, Route("checkout")]
public class CheckoutController(
    CartService carts,
    CartSession session,
    OrderService orders,
    WalletService wallets,
    AddressService addresses,
    GuestService guests,
    UserManager<ApplicationUser> users,
    ILogger<CheckoutController> logger) : StoreController
{
    /// <param name="address">One of the customer's saved addresses to fill in.</param>
    [HttpGet("")]
    public async Task<IActionResult> Index(int? address, CancellationToken ct)
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        var saved = await addresses.GetAsync(user.Id, ct);
        var chosen = (saved.FirstOrDefault(a => a.Id == address) ?? saved.FirstOrDefault(a => a.IsDefault))?.Address
                     ?? await orders.GetLastAddressAsync(user.Id, ct);
        var form = chosen is not null
            ? AddressFields.From<CheckoutForm>(chosen)
            : new CheckoutForm { FullName = user.IsGuest ? "" : $"{user.FirstName} {user.LastName}" };
        return await ShowAsync(form, ct);
    }

    [HttpPost(""), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Index([Bind(Prefix = "Form")] CheckoutForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return await ShowAsync(form, ct);
        }

        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        if (user.IsGuest && await guests.HasReachedLimitAsync(user.ContactEmail!, DateTime.UtcNow))
        {
            ModelState.AddModelError("", "There have been many guest orders with this email address in the last hour. Try again later, or create an account.");
            return await ShowAsync(form, ct);
        }

        // Not tied to the request's cancellation: closing the tab must not abandon a half-placed order.
        var result = await orders.PlaceOrderAsync(
            user.Id, user.IsGuest ? user.ContactEmail! : user.Email!, form.ToAddress(), form.ExpectedTotal, CancellationToken.None);

        switch (result.Error)
        {
            case CheckoutError.None:
                var order = result.Order!;
                logger.LogInformation("Order {OrderNumber} placed by user {UserId}", order.OrderNumber, user.Id);
                if (form.SaveAddress && !user.IsGuest)
                {
                    await addresses.RememberAsync(user.Id, form.ToAddress());
                }

                TempData["OrderPlaced"] = true;
                return RedirectToAction(nameof(OrdersController.Details), "Orders", new { orderNumber = order.OrderNumber });

            case CheckoutError.TotalChanged or CheckoutError.InsufficientFunds:
                // Otherwise the hidden field would be redrawn with the stale total and never match.
                ModelState.Clear();
                ModelState.AddModelError("", result.Message!);
                return await ShowAsync(form, ct);

            default:
                TempData["Problem"] = result.Message;
                return RedirectToAction("Index", "Cart");
        }
    }

    private async Task<IActionResult> ShowAsync(CheckoutForm form, CancellationToken ct)
    {
        var cart = await carts.GetAsync(session.Owner, ct);
        if (!cart.CanCheckOut)
        {
            TempData["Problem"] = cart.IsEmpty
                ? "Your cart is empty."
                : "Some items are no longer available in the quantity you chose.";
            return RedirectToAction("Index", "Cart");
        }

        form.ExpectedTotal = cart.Totals.Total;
        ModelState.Remove("Form.ExpectedTotal");
        return View(new CheckoutPage(form, cart, await wallets.GetBalanceAsync(UserId, ct), await addresses.GetAsync(UserId, ct)));
    }
}
