using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bullseye.Web.Controllers;

[Authorize, MembersOnly, Route("gift-cards")]
public class GiftCardsController(GiftCardService cards, WalletService wallets) : StoreController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new GiftCardPage(await wallets.GetBalanceAsync(UserId, ct), await cards.GetBoughtAsync(UserId, ct)));

    [HttpGet("buy"), HttpGet("redeem")]
    public IActionResult Back() => RedirectToAction(nameof(Index));

    [HttpPost("buy"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Buy(decimal amount)
    {
        var result = ModelState.IsValid ? await cards.BuyAsync(UserId, amount) : new WalletChange(false, "Enter an amount, such as 50.");
        Notify(result.Succeeded, result.Message);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("redeem"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Redeem(string? code)
    {
        var result = await cards.RedeemAsync(UserId, code);
        Notify(result.Succeeded, result.Message);
        return RedirectToAction(nameof(Index));
    }
}
