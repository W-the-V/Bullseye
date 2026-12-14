using Bullseye.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Bullseye.Web.Controllers;

public abstract class StoreController : Controller
{
    /// <summary>Only for actions that require sign-in.</summary>
    protected string UserId => User.FindUserId()!;

    protected void Notify(bool succeeded, string message) => TempData[succeeded ? "Notice" : "Problem"] = message;

    /// <summary>Follows a return address only when it is on this site.</summary>
    protected IActionResult RedirectTo(string? returnUrl, string fallback) =>
        LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : fallback);
}
