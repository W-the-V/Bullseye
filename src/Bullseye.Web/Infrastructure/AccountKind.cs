using System.Security.Claims;
using Bullseye.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Infrastructure;

/// <summary>Puts the kind of account in the sign-in cookie, so pages can tell without a query.</summary>
public class AccountClaimsFactory(
    UserManager<ApplicationUser> users, RoleManager<IdentityRole> roles, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(users, roles, options)
{
    public const string Kind = "bullseye:kind";
    public const string Guest = "guest";
    public const string Demo = "demo";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.IsGuest || user.IsDemo)
        {
            identity.AddClaim(new Claim(Kind, user.IsGuest ? Guest : Demo));
        }

        return identity;
    }
}

public static class AccountKindExtensions
{
    public static string? FindUserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    public static bool IsGuest(this ClaimsPrincipal user) => user.HasClaim(AccountClaimsFactory.Kind, AccountClaimsFactory.Guest);

    public static bool IsDemo(this ClaimsPrincipal user) => user.HasClaim(AccountClaimsFactory.Kind, AccountClaimsFactory.Demo);

    /// <summary>Signed in to an account of their own, rather than shopping as a guest.</summary>
    public static bool IsMember(this ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true && !user.IsGuest();
}

/// <summary>For pages that only make sense with an account to come back to.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class MembersOnlyAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.User.IsGuest())
        {
            return;
        }

        context.Result = context.HttpContext.Request.IsAjax()
            ? new StatusCodeResult(StatusCodes.Status401Unauthorized)
            : new RedirectToActionResult("Register", "Account", new { area = "" });
    }
}
