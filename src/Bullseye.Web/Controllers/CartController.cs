using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bullseye.Web.Controllers;

/// <summary>
/// Every action works as a plain form post. jQuery requests get JSON or the cart fragment instead of
/// the redirect.
/// </summary>
[Route("cart")]
public class CartController(CartService carts, CartSession session, PricingCalculator pricing) : StoreController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await LoadAsync(ct));

    [HttpPost("add"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Add(int productId, int? variantId, int quantity = 1, CancellationToken ct = default)
    {
        var result = await carts.AddAsync(session.Owner, productId, quantity, variantId, ct);
        session.Remember(result.CartId);

        if (Request.IsAjax())
        {
            var owner = result.CartId is { } id && session.Owner.UserId is null
                ? new CartOwner(null, id)
                : session.Owner;
            return Json(new { result.Succeeded, result.Message, Count = await carts.CountAsync(owner, ct) });
        }

        TempData[result.Succeeded ? "Notice" : "Problem"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("update"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Update(int productId, int? variantId, int quantity, CancellationToken ct)
    {
        var result = await carts.SetQuantityAsync(session.Owner, productId, quantity, variantId, ct);
        return await CartChangedAsync(result.Succeeded ? null : result.Message, ct);
    }

    [HttpPost("remove"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Remove(int productId, int? variantId, CancellationToken ct)
    {
        await carts.RemoveAsync(session.Owner, productId, variantId, ct);
        return await CartChangedAsync(null, ct);
    }

    /// <summary>Several products at once: a package, or everything in the bow builder.</summary>
    [HttpPost("add-set"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> AddSet(Dictionary<int, int?> items, CancellationToken ct)
    {
        if (items.Count is 0 or > 10)
        {
            return BadRequest();
        }

        // A new visitor's first item starts the cart that the others must go into.
        var owner = session.Owner;
        var problems = new List<string>();
        foreach (var (productId, variantId) in items)
        {
            var result = await carts.AddAsync(owner, productId, 1, variantId, ct);
            session.Remember(result.CartId);
            if (owner.UserId is null && result.CartId is { } id)
            {
                owner = new CartOwner(null, id);
            }

            if (!result.Succeeded)
            {
                problems.Add(result.Message);
            }
        }

        Notify(problems.Count == 0, problems.Count == 0 ? "Everything is in your cart." : string.Join(" ", problems));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("code"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> ApplyCode(string? code, CancellationToken ct)
    {
        var result = await carts.ApplyCodeAsync(session.Owner, code, ct);
        if (result.Succeeded)
        {
            return await CartChangedAsync(null, ct);
        }

        (TempData["CodeProblem"], TempData["CodeText"]) = (result.Message, code?[..Math.Min(code.Length, 30)]);
        return await CartChangedAsync(null, ct);
    }

    [HttpPost("code/remove"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> RemoveCode(CancellationToken ct)
    {
        await carts.RemoveCodeAsync(session.Owner, ct);
        return await CartChangedAsync(null, ct);
    }

    [HttpGet("add"), HttpGet("add-set"), HttpGet("update"), HttpGet("remove"), HttpGet("code"), HttpGet("code/remove")]
    public IActionResult BackToCart() => RedirectToAction(nameof(Index));

    private async Task<IActionResult> CartChangedAsync(string? problem, CancellationToken ct)
    {
        if (Request.IsAjax())
        {
            ViewData["Problem"] = problem;
            return PartialView("_CartContents", await LoadAsync(ct));
        }

        if (problem is not null)
        {
            TempData["Problem"] = problem;
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<CartPage> LoadAsync(CancellationToken ct) =>
        new(await carts.GetAsync(session.Owner, ct), pricing.FreeShippingThreshold);
}
