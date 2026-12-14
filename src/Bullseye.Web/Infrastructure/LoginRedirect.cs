using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Bullseye.Web.Infrastructure;

public static class LoginRedirect
{
    /// <summary>
    /// The default sends people back to the address they requested. After a form post that address
    /// cannot be opened with GET, so they go back to the page the form was on.
    /// </summary>
    public static Task HandleAsync(RedirectContext<CookieAuthenticationOptions> context)
    {
        var request = context.Request;
        if (request.IsAjax())
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        }

        var page = request.GetTypedHeaders().Referer is { IsAbsoluteUri: true } referer
                   && referer.Authority == request.Host.Value
            ? referer.PathAndQuery
            : "/";
        context.Response.Redirect(
            $"{context.Options.LoginPath}{QueryString.Create(context.Options.ReturnUrlParameter, page)}");
        return Task.CompletedTask;
    }
}
