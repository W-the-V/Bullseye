using System.Security.Claims;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bullseye.Web.Controllers;

[Authorize, Route("wallet")]
public class WalletController(WalletService wallets) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? returnUrl, int p = 1, CancellationToken ct = default)
    {
        var balance = await wallets.GetBalanceAsync(UserId, ct);
        return View(new WalletPage(balance, await wallets.GetHistoryAsync(UserId, p, ct),
            Url.IsLocalUrl(returnUrl) ? returnUrl : null));
    }

    /// <summary>After the session ends mid-form, or from the address bar.</summary>
    [HttpGet("add"), HttpGet("set")]
    public IActionResult BackToWallet() => RedirectToAction(nameof(Index));

    [HttpPost("add"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public Task<IActionResult> Add(decimal amount, string? returnUrl) =>
        ApplyAsync(() => wallets.AddFundsAsync(UserId, amount), returnUrl);

    [HttpPost("set"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public Task<IActionResult> Set(decimal balance, decimal expectedBalance, string? returnUrl) =>
        ApplyAsync(() => wallets.SetBalanceAsync(UserId, balance, expectedBalance), returnUrl);

    private async Task<IActionResult> ApplyAsync(Func<Task<WalletChange>> change, string? returnUrl)
    {
        // An unreadable number would otherwise arrive as 0, and "set balance" would accept that.
        var result = ModelState.IsValid ? await change() : new WalletChange(false, "Enter an amount, such as 250.");
        TempData[result.Succeeded ? "Notice" : "Problem"] = result.Message;
        return result.Succeeded && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Index), new { returnUrl });
    }
}
