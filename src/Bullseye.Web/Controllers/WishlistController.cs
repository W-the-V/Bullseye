using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bullseye.Web.Controllers;

[Authorize, MembersOnly, Route("wishlist")]
public class WishlistController(WishlistService wishlist) : StoreController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await wishlist.GetAsync(UserId, ct));

    /// <summary>After the session ends mid-click, or from the address bar.</summary>
    [HttpGet("add"), HttpGet("remove")]
    public IActionResult Back() => RedirectToAction(nameof(Index));

    [HttpPost("add"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Add(int productId, bool notify, string? returnUrl) =>
        await wishlist.AddAsync(UserId, productId, notify)
            ? Changed(true, notify ? "We will email you when it is back." : "Added to your wish list.", returnUrl)
            : NotFound();

    [HttpPost("remove"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Remove(int productId, string? returnUrl)
    {
        await wishlist.RemoveAsync(UserId, productId);
        return Changed(false, "Removed from your wish list.", returnUrl);
    }

    private IActionResult Changed(bool isListed, string message, string? returnUrl)
    {
        if (Request.IsAjax())
        {
            return Json(new { IsListed = isListed, Message = message });
        }

        Notify(true, message);
        return RedirectTo(returnUrl, "/wishlist");
    }
}
