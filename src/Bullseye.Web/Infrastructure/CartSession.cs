using System.Security.Claims;
using Bullseye.Web.Options;
using Bullseye.Web.Services;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Infrastructure;

/// <summary>Connects the current request to a cart: by account when signed in, otherwise by cookie.</summary>
public class CartSession(IHttpContextAccessor accessor, CartService carts, IOptions<SiteOptions> site)
{
    private const string CookieName = "bullseye.cart";

    private HttpContext Http => accessor.HttpContext
        ?? throw new InvalidOperationException("CartSession needs an active request.");

    public CartOwner Owner =>
        Http.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId
            ? new CartOwner(userId, null)
            : new CartOwner(null, ReadCookie());

    public void Remember(Guid? cartId)
    {
        if (cartId is null || Owner.UserId is not null)
        {
            return;
        }

        Http.Response.Cookies.Append(CookieName, cartId.Value.ToString("N"), new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = site.Value.RequireHttps,
            MaxAge = CleanupWorker.AnonymousCartLifetime,
        });
    }

    /// <summary>False when some items could not be moved because they sold out.</summary>
    /// <param name="guestId">The guest account the visitor was using until now, if any.</param>
    public async Task<bool> MergeIntoAccountAsync(string userId, string? guestId = null)
    {
        if (guestId is not null && guestId != userId)
        {
            return await carts.MergeAsync(new CartOwner(guestId, null), userId);
        }

        if (ReadCookie() is not { } anonymousId)
        {
            return true;
        }

        var complete = await carts.MergeAsync(anonymousId, userId);
        Http.Response.Cookies.Delete(CookieName);
        return complete;
    }

    private Guid? ReadCookie() =>
        Guid.TryParseExact(Http.Request.Cookies[CookieName], "N", out var id) ? id : null;
}
