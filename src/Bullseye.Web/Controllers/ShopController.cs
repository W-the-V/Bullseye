using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bullseye.Web.Controllers;

[Route("shop")]
public class ShopController(
    CatalogService catalog, ReviewService reviews, PricingCalculator pricing, ProductImageCatalog images, ProductLists lists,
    WishlistService wishlist) : Controller
{
    [HttpGet(""), HttpHead("")]
    public async Task<IActionResult> Index(ShopFilter filter, CancellationToken ct)
    {
        // An unreadable filter (?min=abc) binds to its default, which is the right way to ignore it.
        ModelState.Clear();
        var categories = await catalog.GetCategoriesAsync(ct);
        var results = await catalog.SearchAsync(filter.ToQuery(), ct);
        return View(new ShopPage(filter, results, categories,
            categories.FirstOrDefault(c => c.Slug == filter.Category)));
    }

    [HttpGet("/search/suggest"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Suggest(string? q, CancellationToken ct)
    {
        var products = await catalog.SuggestAsync(q?.Replace("\0", ""), ct: ct);
        return Json(products.Select(p => new
        {
            p.Name,
            p.ImageUrl,
            Price = p.Price.ToString("C"),
            Url = Url.Action(nameof(Details), new { slug = p.Slug }),
        }));
    }

    [HttpGet("{slug}"), HttpHead("{slug}")]
    public async Task<IActionResult> Details(
        string slug, int? option, int? stars, [FromQuery(Name = "reviews")] ReviewSort sort,
        [FromQuery(Name = "rp")] int page = 1, CancellationToken ct = default)
    {
        if (await catalog.FindBySlugAsync(slug, ct) is not { } product)
        {
            return NotFound();
        }

        ModelState.Clear(); // As on the shop page, an unreadable sort or page falls back to the default.
        var viewed = await catalog.GetByIdsAsync(lists.Viewed.Where(id => id != product.Id).Take(4).ToList(), ct);
        lists.AddViewed(product.Id);
        var pictures = new[] { product.ImageUrl, images.FindDetail(product.ImageUrl) }.OfType<string>()
            .Concat(product.Photos.Select(p => p.Url)).ToList();
        return View(new ProductPage(
            product, pictures, option, pricing.FreeShippingThreshold,
            await LoadReviewsAsync(product, sort, stars, page, true, ct),
            await catalog.GetBundlesAsync(product.Id, ct),
            await catalog.GetBoughtTogetherAsync(product.Id, 4, ct),
            await catalog.GetRelatedAsync(product, 4, ct),
            viewed,
            product.StockQuantity == 0 && User.IsMember() && await wishlist.IsNotifiedAsync(User.FindUserId()!, product.Id, ct)));
    }

    [HttpGet("/packages")]
    public async Task<IActionResult> Packages(CancellationToken ct) => View(await catalog.GetBundlesAsync(ct: ct));

    /// <summary>Only the review list, for sorting and paging without reloading the page.</summary>
    [HttpGet("{slug}/reviews")]
    public async Task<IActionResult> Reviews(
        string slug, int? stars, [FromQuery(Name = "reviews")] ReviewSort sort, [FromQuery(Name = "rp")] int page = 1, CancellationToken ct = default)
    {
        if (await catalog.FindBySlugAsync(slug, ct) is not { } product)
        {
            return NotFound();
        }

        ModelState.Clear();
        return PartialView("_ReviewList", await LoadReviewsAsync(product, sort, stars, page, false, ct));
    }

    private async Task<ReviewSection> LoadReviewsAsync(
        Product product, ReviewSort sort, int? stars, int page, bool withSummary, CancellationToken ct)
    {
        // Guests read reviews like any visitor. Writing and voting need an account.
        var viewer = User.IsMember() ? User.FindUserId() : null;
        stars = stars is >= 1 and <= 5 ? stars : null;
        return new ReviewSection(
            product,
            await reviews.GetForProductAsync(product.Id, viewer, sort, page, stars, ct),
            withSummary ? await reviews.GetDistributionAsync(product.Id, ct) : [],
            sort,
            viewer,
            User.IsInRole(Roles.Admin),
            viewer is null || !withSummary ? null : await reviews.FindByAuthorAsync(product.Id, viewer, ct),
            stars);
    }
}
