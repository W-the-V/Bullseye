using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Bullseye.Web.Controllers;

[Route("compare")]
public class CompareController(CatalogService catalog, ProductLists lists) : StoreController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var products = await catalog.GetByIdsAsync(lists.Compared, ct);
        lists.KeepCompared(products.Select(p => p.Id));
        return View(products);
    }

    [HttpPost("add")]
    public async Task<IActionResult> Add(int productId, string? returnUrl, CancellationToken ct)
    {
        var existing = (await catalog.GetByIdsAsync([.. lists.Compared, productId], ct)).Select(p => p.Id).ToList();
        if (!existing.Contains(productId))
        {
            return NotFound();
        }

        lists.KeepCompared(existing);
        var added = lists.AddCompared(productId);
        var full = $"You can compare {ProductLists.MaxCompared} products. Remove one first.";
        if (Request.IsAjax())
        {
            return added ? Bar() : Conflict(full);
        }

        Notify(added, added ? "Added. Open Compare at the bottom of the page when you have picked your products." : full);
        return RedirectTo(returnUrl, "/compare");
    }

    [HttpPost("remove")]
    public IActionResult Remove(int productId, string? returnUrl)
    {
        lists.RemoveCompared(productId);
        return Request.IsAjax() ? Bar() : RedirectTo(returnUrl, "/compare");
    }

    [HttpPost("clear")]
    public IActionResult Clear(string? returnUrl)
    {
        lists.ClearCompared();
        return Request.IsAjax() ? Bar() : RedirectTo(returnUrl, "/shop");
    }

    private ViewComponentResult Bar() => ViewComponent("CompareBar");
}
