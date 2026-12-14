using System.Text.Json;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Options;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using QRCoder;

namespace Bullseye.Web.Controllers;

/// <summary>Two-step sign-in with an authenticator app.</summary>
[Authorize, MembersOnly, Route("account/security")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)] // The pages show secrets.
public class SecurityController(
    UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, AccountGuard guard,
    IEmailQueue email, SiteLinks links, IOptions<AdminOptions> admin, ILogger<SecurityController> logger) : StoreController
{
    private const int RecoveryCodeCount = 8;

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        return View(new SecurityPage(
            user.TwoFactorEnabled,
            user.TwoFactorEnabled ? await users.CountRecoveryCodesAsync(user) : 0,
            user.TwoFactorEnabled || user.IsDemo ? null : await SetupAsync(user),
            User.IsInRole(Roles.Admin) && admin.Value.RequireTwoFactor));
    }

    /// <summary>Asks for a code first, so nobody locks themselves out with an app that was set up wrong.</summary>
    [HttpPost("enable"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Enable(string? code, string? password)
    {
        if (await users.GetUserAsync(User) is not { IsDemo: false, TwoFactorEnabled: false } user)
        {
            return RedirectToAction(nameof(Index));
        }

        if (!await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, (code ?? "").Replace(" ", "")))
        {
            Notify(false, "That code is not right. Check that your phone's clock is set automatically, then try the next code.");
            return RedirectToAction(nameof(Index));
        }

        // Someone at a computer left signed in must not be able to lock the owner out.
        if (!await guard.CheckPasswordAsync(users, user, password))
        {
            Notify(false, "Your password is not right.");
            return RedirectToAction(nameof(Index));
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        await signIn.RefreshSignInAsync(user);
        logger.LogInformation("User {UserId} turned on two-step sign-in", user.Id);
        await NotifyChangedAsync(user);
        return await ShowNewCodesAsync(user);
    }

    [HttpPost("recovery-codes"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> RecoveryCodes(string? password) =>
        await ConfirmAsync(password) is { } user ? await ShowNewCodesAsync(user) : RedirectToAction(nameof(Index));

    [HttpPost("disable"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Disable(string? password)
    {
        if (await ConfirmAsync(password) is { } user)
        {
            await users.SetTwoFactorEnabledAsync(user, false);
            await users.ResetAuthenticatorKeyAsync(user);
            await signIn.RefreshSignInAsync(user);
            logger.LogInformation("User {UserId} turned off two-step sign-in", user.Id);
            await NotifyChangedAsync(user);
            Notify(true, "Two-step sign-in is off.");
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet("enable"), HttpGet("recovery-codes"), HttpGet("disable")]
    public IActionResult Back() => RedirectToAction(nameof(Index));

    /// <summary>A computer left signed in must not be enough to remove the second step.</summary>
    private async Task<ApplicationUser?> ConfirmAsync(string? password)
    {
        if (await users.GetUserAsync(User) is not { TwoFactorEnabled: true } user)
        {
            return null;
        }

        if (!await guard.CheckPasswordAsync(users, user, password))
        {
            Notify(false, "Your password is not right.");
            return null;
        }

        return user;
    }

    private async Task<IActionResult> ShowNewCodesAsync(ApplicationUser user) =>
        View("RecoveryCodes", (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))!.ToList());

    private async Task<AuthenticatorSetup> SetupAsync(ApplicationUser user)
    {
        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            // Stored directly: ResetAuthenticatorKeyAsync would also sign the customer out on every device.
            key = users.GenerateNewAuthenticatorKey();
            await users.SetAuthenticationTokenAsync(user, "[AspNetUserStore]", "AuthenticatorKey", key);
        }

        var address = $"otpauth://totp/Bullseye:{Uri.EscapeDataString(user.Email!)}?secret={key}&issuer=Bullseye&digits=6";
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(address, QRCodeGenerator.ECCLevel.M);
        using var image = new PngByteQRCode(data);
        return new AuthenticatorSetup(
            string.Join(' ', key.ToLowerInvariant().Chunk(4).Select(c => new string(c))),
            "data:image/png;base64," + Convert.ToBase64String(image.GetGraphic(6)));
    }

    private Task NotifyChangedAsync(ApplicationUser user) => email.EnqueueAsync(
        EmailTemplates.TwoFactorChanged(user.Email!, user.TwoFactorEnabled, links.Action("Account", nameof(AccountController.ForgotPassword))));
}

/// <summary>A copy of everything about the customer, and deleting it.</summary>
[Authorize, MembersOnly, Route("account/data")]
public class AccountDataController(
    AccountDataService data, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, AccountGuard guard,
    IEmailQueue email, SiteLinks links, ILogger<AccountDataController> logger) : StoreController
{
    private static readonly JsonSerializerOptions Indented = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    [HttpGet("")]
    public IActionResult Index() => View(new DeleteAccountModel());

    [HttpPost("export"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Export(CancellationToken ct) =>
        await users.GetUserAsync(User) is { } user
            ? File(JsonSerializer.SerializeToUtf8Bytes(await data.ExportAsync(user, ct), Indented), "application/json", "bullseye-data.json")
            : Challenge();

    [HttpPost("delete"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Delete(DeleteAccountModel model)
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        if (user.IsDemo || User.IsInRole(Roles.Admin))
        {
            Notify(false, user.IsDemo
                ? "Demo accounts are deleted by themselves after 24 hours."
                : "An admin account cannot be deleted here.");
            return RedirectToAction(nameof(Index));
        }

        if (ModelState.IsValid && !await guard.CheckPasswordAsync(users, user, model.Password))
        {
            ModelState.AddModelError(nameof(model.Password), "Your password is not right.");
        }

        if (ModelState.IsValid && !await data.DeleteAsync(user))
        {
            ModelState.AddModelError("", "You still have an order on its way, or an open return. Cancel it or wait until it is done.");
        }

        if (!ModelState.IsValid)
        {
            return View(nameof(Index), model);
        }

        logger.LogInformation("User {UserId} deleted their account", user.Id);
        await signIn.SignOutAsync();
        await email.EnqueueAsync(EmailTemplates.AccountDeleted(user.Email!, links.Action("Home", nameof(HomeController.Index))));
        Notify(true, "Your account has been deleted.");
        return RedirectToAction("Index", "Home");
    }

    [HttpGet("export"), HttpGet("delete")]
    public IActionResult Back() => RedirectToAction(nameof(Index));
}
