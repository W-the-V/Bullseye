using System.Security.Claims;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.ViewComponents;

public class CartBadgeViewComponent(CartService carts, CartSession session) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync() => View(await carts.CountAsync(session.Owner));
}

public class CategoryLinksViewComponent(CatalogService catalog) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(string cssClass) =>
        View((await catalog.GetCategoriesAsync(), cssClass));
}

/// <summary>The signed-in customer's balance.</summary>
public class WalletBadgeViewComponent(WalletService wallets) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await wallets.GetBalanceAsync(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!));
}

/// <summary>The signed-in customer's picture. Read from the database, so a change shows on every device.</summary>
public class AccountAvatarViewComponent(ApplicationDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        return View<string>(await db.Users.Where(u => u.Id == userId).Select(u => u.Avatar).FirstOrDefaultAsync() ?? Avatars.Default);
    }
}

/// <summary>The bar at the bottom of the pages that list products, while the visitor is picking some to compare.</summary>
public class CompareBarViewComponent(CatalogService catalog, ProductLists lists) : ViewComponent
{
    private static readonly PathString[] Places = ["/shop", "/packages", "/wishlist", "/tools", "/compare/add", "/compare/remove", "/compare/clear"];

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var path = HttpContext.Request.Path;
        return View(path == "/" || Places.Any(place => path.StartsWithSegments(place)) ? await catalog.GetByIdsAsync(lists.Compared) : []);
    }
}
