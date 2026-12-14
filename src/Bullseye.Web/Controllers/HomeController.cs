using System.Globalization;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Options;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Controllers;

public class HomeController(CatalogService catalog, PricingCalculator pricing, ProductLists lists,
    IOptions<AboutOptions> about, IOptions<ShopOptions> shop) : Controller
{
    [HttpGet("/"), HttpHead("/")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(new HomePage(
        await catalog.GetCategoriesAsync(ct), await catalog.GetFeaturedAsync(8, ct),
        await catalog.GetByIdsAsync(lists.Viewed.Take(4).ToList(), ct), pricing.FreeShippingThreshold));

    [HttpGet("/about"), HttpHead("/about")]
    public IActionResult About() => View(about.Value);

    [HttpGet("/help"), HttpHead("/help")]
    public IActionResult Help() => View(shop.Value);

    /// <summary>Re-executed for failed requests of any method, so it must accept them all without a token.</summary>
    [Route("/error/{code:int:range(0,999)}"), IgnoreAntiforgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Error()
    {
        // Not a parameter: binding would read the request's form again, which may be what failed.
        var code = int.Parse((string)RouteData.Values["code"]!, CultureInfo.InvariantCulture);
        if (code is < 400 or > 599)
        {
            return NotFound();
        }

        Response.StatusCode = code;
        return View(code);
    }
}
