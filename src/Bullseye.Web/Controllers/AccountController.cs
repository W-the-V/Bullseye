using System.Security.Claims;
using System.Text;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Options;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Controllers;

/// <summary>
/// Sign-up, sign-in and password recovery. Responses never reveal whether an email address has an
/// account: the page shown is the same either way, and only the mailbox owner learns the difference.
/// </summary>
[Route("account")]
public class AccountController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    AccountGuard guard,
    IEmailQueue email,
    SiteLinks links,
    CartSession cart,
    IOptions<DemoOptions> demo,
    DemoService demos,
    GuestService guests,
    ILogger<AccountController> logger) : StoreController
{
    /// <summary>
    /// How long "forgot password" always takes. Storing the email makes it a little slower for an address
    /// with an account, which would otherwise show who has one.
    /// </summary>
    private static readonly TimeSpan RecoveryTime = TimeSpan.FromMilliseconds(400);

    private const string BadCredentials =
        "Email or password is incorrect. After 5 failed tries an account is locked for 15 minutes.";

    [HttpGet("register")]
    public IActionResult Register() => IsSignedIn ? RedirectToAction("Index", "Home") : View(new RegisterModel());

    [HttpPost("register"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Register(RegisterModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = new ApplicationUser
        {
            UserName = model.Email.Trim(),
            Email = model.Email.Trim(),
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
        };

        // Checked before the account lookup, so a weak password gives the same answer for any address.
        if (!await PasswordIsAcceptableAsync(user, model.Password, nameof(model.Password)))
        {
            return View(model);
        }

        if (await users.FindByEmailAsync(user.Email) is { } existing)
        {
            users.PasswordHasher.HashPassword(user, model.Password); // Same cost as creating an account.
            await EmailExistingAccountAsync(existing);
            return RedirectToAction(nameof(CheckEmail));
        }

        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user, model.Password);
        }
        catch (DbUpdateException)
        {
            // A parallel sign-up with the same address won the race and has sent the email.
            return RedirectToAction(nameof(CheckEmail));
        }

        if (!result.Succeeded)
        {
            AddErrors(result);
            return View(model);
        }

        logger.LogInformation("User {UserId} registered", user.Id);
        await EmailConfirmationLinkAsync(user);
        return RedirectToAction(nameof(CheckEmail));
    }

    [HttpGet("check-email")]
    public IActionResult CheckEmail() => View();

    /// <summary>Shows a button rather than confirming at once: mail scanners open links automatically.</summary>
    [HttpGet("confirm-email")]
    public IActionResult ConfirmEmail(string? userId, string? code) =>
        string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code)
            ? View("LinkExpired")
            : View(new ConfirmEmailModel(userId, code));

    /// <summary>
    /// Asks for the password as well. Otherwise someone could sign up with another person's address, wait for
    /// that person to press the button, and be in an account that the owner takes for their own.
    /// </summary>
    [HttpPost("confirm-email"), ActionName(nameof(ConfirmEmail)), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ConfirmEmailPost(string? userId, string? code, string? password)
    {
        if (await FindUserAsync(userId) is not { } user
            || DecodeToken(code) is not { } token
            || !await users.VerifyUserTokenAsync(
                user, users.Options.Tokens.EmailConfirmationTokenProvider, UserManager<ApplicationUser>.ConfirmEmailTokenPurpose, token))
        {
            return View("LinkExpired");
        }

        if (!await guard.CheckPasswordAsync(users, user, password))
        {
            ModelState.AddModelError("password", "This is not the password you signed up with.");
            return View(new ConfirmEmailModel(userId!, code!));
        }

        if (!(await users.ConfirmEmailAsync(user, token)).Succeeded)
        {
            return View("LinkExpired");
        }

        TempData["Notice"] = "Your email is confirmed, and you are signed in. Welcome to Bullseye.";
        return await CompleteSignInAsync(user, false, null);
    }

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl) =>
        IsSignedIn ? RedirectToLocal(returnUrl) : View(Describe(new LoginModel { ReturnUrl = returnUrl }));

    /// <summary>Signs in to a new temporary account of the visitor's own. It has no password.</summary>
    [HttpPost("demo"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Demo(string? returnUrl)
    {
        if (!demo.Value.Enabled)
        {
            return NotFound();
        }

        if (IsSignedIn)
        {
            return RedirectToLocal(returnUrl);
        }

        TempData["Notice"] = "You are signed in to your own demo account. It is deleted after 24 hours.";
        return await CompleteSignInAsync(await demos.CreateAsync(), false, returnUrl);
    }

    /// <summary>Opens an account without a password that only lasts for this visit, to check out with.</summary>
    [HttpPost("guest"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Guest(GuestModel model)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(model.ReturnUrl);
        }

        if (!ModelState.IsValid)
        {
            Notify(false, "Enter a valid email address to check out as a guest.");
            return RedirectToAction(nameof(Login), new { model.ReturnUrl });
        }

        return await CompleteSignInAsync(await guests.CreateAsync(model.GuestEmail.Trim()), false, model.ReturnUrl);
    }

    [HttpGet("guest"), HttpGet("demo")]
    public IActionResult BackToLogin() => RedirectToAction(nameof(Login));

    [HttpPost("login"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Login(LoginModel model)
    {
        Describe(model);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await users.FindByEmailAsync(model.Email.Trim());
        if (user is null)
        {
            // Spend the same hashing time as a real check, so response time does not reveal accounts.
            users.PasswordHasher.HashPassword(
                new ApplicationUser { FirstName = "", LastName = "" }, model.Password);
            return LoginFailed(model, BadCredentials);
        }

        // No password is stored after DiscardUnconfirmedPasswordAsync, until the owner chooses one.
        if (user.PasswordHash is null || !await guard.TryBeginSignInAsync(user.Id))
        {
            users.PasswordHasher.HashPassword(user, model.Password);
            return LoginFailed(model, BadCredentials);
        }

        // CheckPasswordSignInAsync would stop at "unconfirmed" before looking at the password, which
        // would tell a stranger the account exists. Check the password first.
        if (!await users.CheckPasswordAsync(user, model.Password))
        {
            logger.LogInformation("Failed sign-in for user {UserId}", user.Id);
            return LoginFailed(model, BadCredentials);
        }

        if (user is { TwoFactorEnabled: true, EmailConfirmed: true })
        {
            // Earlier attempts stay on the counter until the code is right as well. Clearing them here would
            // give someone who has the password unlimited tries at the code.
            await guard.ReturnAttemptAsync(user.Id);
            var pending = new ClaimsIdentity(IdentityConstants.TwoFactorUserIdScheme);
            pending.AddClaim(new Claim(ClaimTypes.Name, user.Id));
            await HttpContext.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, new ClaimsPrincipal(pending));
            return RedirectToAction(nameof(LoginCode), new { model.RememberMe, model.ReturnUrl });
        }

        await guard.ClearAttemptsAsync(user.Id);
        if (!await users.IsEmailConfirmedAsync(user))
        {
            await EmailConfirmationLinkAsync(user);
            return LoginFailed(model, "Confirm your email before signing in. We just sent you a new link.");
        }

        return await CompleteSignInAsync(user, model.RememberMe, model.ReturnUrl);
    }

    /// <summary>The second step: a code from the authenticator app, or one of the recovery codes.</summary>
    [HttpGet("login/code")]
    public async Task<IActionResult> LoginCode(bool rememberMe, string? returnUrl) =>
        await signIn.GetTwoFactorAuthenticationUserAsync() is null
            ? RedirectToAction(nameof(Login), new { returnUrl })
            : View(new LoginCodeModel { RememberMe = rememberMe, ReturnUrl = returnUrl });

    [HttpPost("login/code"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> LoginCode(LoginCodeModel model)
    {
        if (await signIn.GetTwoFactorAuthenticationUserAsync() is not { } user)
        {
            Notify(false, "That took a while, so please start again.");
            return RedirectToAction(nameof(Login), new { model.ReturnUrl });
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var code = model.Code.Replace(" ", "").ToUpperInvariant(); // Recovery codes have letters.
        if (!await guard.TryBeginSignInAsync(user.Id)
            || !(await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code)
                 || (await users.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded))
        {
            logger.LogInformation("Wrong sign-in code for user {UserId}", user.Id);
            ModelState.AddModelError(nameof(model.Code), "That code is not right. After 5 failed tries an account is locked for 15 minutes.");
            return View(model);
        }

        await guard.ClearAttemptsAsync(user.Id);
        await HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        return await CompleteSignInAsync(user, model.RememberMe, model.ReturnUrl);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet("forgot-password")]
    public IActionResult ForgotPassword() => View(new ForgotPasswordModel());

    [HttpPost("forgot-password"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var enoughTime = Task.Delay(RecoveryTime);
        if (await users.FindByEmailAsync(model.Email.Trim()) is { IsDemo: false, IsGuest: false } user)
        {
            await email.EnqueueAsync(EmailTemplates.ResetPassword(user.Email!, await PasswordLinkAsync(user)));
        }

        await enoughTime;

        return RedirectToAction(nameof(ForgotPasswordSent));
    }

    [HttpGet("forgot-password/sent")]
    public IActionResult ForgotPasswordSent() => View();

    [HttpGet("reset-password")]
    public IActionResult ResetPassword(string? userId, string? code) =>
        string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code)
            ? View("LinkExpired")
            : View(new ResetPasswordModel { UserId = userId, Code = code });

    [HttpPost("reset-password"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ResetPassword(ResetPasswordModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (await FindUserAsync(model.UserId) is not { } user || DecodeToken(model.Code) is not { } token)
        {
            return View("LinkExpired");
        }

        var result = await users.ResetPasswordAsync(user, token, model.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)))
            {
                return View("LinkExpired");
            }

            AddErrors(result, nameof(model.Password));
            return View(model);
        }

        await guard.ActivateAsync(user.Id);
        logger.LogInformation("User {UserId} reset their password", user.Id);
        await NotifyPasswordChangedAsync(user);
        TempData["Notice"] = "Your password has been changed. Sign in with the new one.";
        return RedirectToAction(nameof(Login));
    }

    [Authorize, MembersOnly, HttpGet("profile")]
    public async Task<IActionResult> Profile() =>
        await users.GetUserAsync(User) is { } user
            ? View(new ProfileModel
            {
                FirstName = user.FirstName,
                LastName = user.LastName,
                Avatar = user.Avatar,
                IsDemo = user.IsDemo,
            })
            : Challenge();

    [Authorize, MembersOnly, HttpPost("profile")]
    public async Task<IActionResult> Profile(ProfileModel model)
    {
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        model.IsDemo = user.IsDemo;
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        user.FirstName = model.FirstName.Trim();
        user.LastName = model.LastName.Trim();
        user.Avatar = model.Avatar;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            AddErrors(result);
            return View(model);
        }

        TempData["Notice"] = "Profile saved.";
        return RedirectToAction(nameof(Profile));
    }

    [Authorize, MembersOnly, HttpGet("change-password")]
    public IActionResult ChangePassword() => View(new ChangePasswordModel());

    [Authorize, MembersOnly, HttpPost("change-password"), EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ChangePassword(ChangePasswordModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        if (user.IsDemo)
        {
            TempData["Problem"] = "Demo accounts have no password.";
            return RedirectToAction(nameof(Profile));
        }

        if (!await guard.CheckPasswordAsync(users, user, model.CurrentPassword))
        {
            ModelState.AddModelError(nameof(model.CurrentPassword), "Your current password is not right.");
            return View(model);
        }

        var result = await users.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            AddErrors(result);
            return View(model);
        }

        await signIn.RefreshSignInAsync(user);
        await NotifyPasswordChangedAsync(user);
        TempData["Notice"] = "Password changed. Other devices will be signed out within 5 minutes.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet("access-denied")]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    private async Task<IActionResult> CompleteSignInAsync(ApplicationUser user, bool remember, string? returnUrl)
    {
        var guestId = User.IsGuest() ? UserId : null;
        await signIn.SignInAsync(user, remember);
        if (user is { IsGuest: false, IsDemo: false, EmailConfirmed: true } && await guests.ClaimOrdersAsync(user) > 0)
        {
            TempData["Notice"] ??= "The orders you placed as a guest are in your account now.";
        }

        if (!await cart.MergeIntoAccountAsync(user.Id, guestId))
        {
            TempData["Problem"] = "Some items in your cart have sold out and were removed.";
        }

        return RedirectToLocal(returnUrl);
    }

    /// <summary>Guests may still sign in or sign up.</summary>
    private bool IsSignedIn => User.IsMember();

    private LoginModel Describe(LoginModel model)
    {
        model.ShowDemo = demo.Value.Enabled;
        model.ShowGuest = model.ReturnUrl?.StartsWith("/checkout", StringComparison.OrdinalIgnoreCase) == true && !User.IsGuest();
        return model;
    }

    private async Task EmailExistingAccountAsync(ApplicationUser existing)
    {
        if (existing.IsDemo || existing.IsGuest)
        {
            return;
        }

        if (existing.EmailConfirmed)
        {
            await email.EnqueueAsync(EmailTemplates.AccountExists(existing.Email!, links.Action("Account", nameof(Login))));
            return;
        }

        // An unconfirmed account may have been opened by someone else with a password they know.
        // Confirming it would hand them access, so the owner is asked to choose a new password instead.
        await guard.DiscardUnconfirmedPasswordAsync(existing.Id);
        await guard.ReloadAsync(existing); // The link must be signed with the new security stamp.
        await email.EnqueueAsync(EmailTemplates.FinishSignUp(existing.Email!, await PasswordLinkAsync(existing)));
    }

    private async Task EmailConfirmationLinkAsync(ApplicationUser user)
    {
        var code = EncodeToken(await users.GenerateEmailConfirmationTokenAsync(user));
        await email.EnqueueAsync(EmailTemplates.ConfirmEmail(user.Email!,
            links.Action("Account", nameof(ConfirmEmail), new { userId = user.Id, code })));
    }

    private async Task<string> PasswordLinkAsync(ApplicationUser user)
    {
        var code = EncodeToken(await users.GeneratePasswordResetTokenAsync(user));
        return links.Action("Account", nameof(ResetPassword), new { userId = user.Id, code });
    }

    private Task NotifyPasswordChangedAsync(ApplicationUser user) =>
        email.EnqueueAsync(EmailTemplates.PasswordChanged(user.Email!, links.Action("Account", nameof(ForgotPassword))));

    private async Task<ApplicationUser?> FindUserAsync(string? userId) =>
        string.IsNullOrEmpty(userId) ? null : await users.FindByIdAsync(userId);

    private async Task<bool> PasswordIsAcceptableAsync(ApplicationUser user, string password, string field)
    {
        foreach (var validator in users.PasswordValidators)
        {
            AddErrors(await validator.ValidateAsync(users, user, password), field);
        }

        return ModelState.IsValid;
    }

    private ViewResult LoginFailed(LoginModel model, string message)
    {
        ModelState.AddModelError("", message);
        return View(nameof(Login), model);
    }

    private IActionResult RedirectToLocal(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Home");

    private void AddErrors(IdentityResult result, string field = "")
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(field, error.Description);
        }
    }

    private static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string? DecodeToken(string? code)
    {
        try
        {
            return string.IsNullOrEmpty(code) ? null : Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
