using System.Xml.Linq;
using Bullseye.Web.Data;
using Bullseye.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Controllers;

/// <summary>What search engines ask for.</summary>
[ResponseCache(Duration = 3600)]
public class SearchEngineController(ApplicationDbContext db, SiteLinks links) : Controller
{
    private static readonly XNamespace Sitemaps = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private static readonly string[] Pages = ["/", "/shop", "/bow-builder", "/packages", "/tools", "/tools/arrow-finder", "/workshop", "/about", "/help"];

    [HttpGet("/robots.txt")]
    public IActionResult Robots() => Content(
        $"""
        User-agent: *
        Disallow: /account/
        Disallow: /admin
        Disallow: /cart
        Disallow: /checkout
        Disallow: /orders
        Disallow: /wallet

        Sitemap: {links.Absolute("/sitemap.xml")}
        """, "text/plain");

    [HttpGet("/sitemap.xml")]
    public async Task<IActionResult> Sitemap(CancellationToken ct)
    {
        var categories = await db.Categories.OrderBy(c => c.SortOrder).Select(c => "/shop?category=" + c.Slug).ToListAsync(ct);
        var products = await db.Products.Where(p => p.IsActive).OrderBy(p => p.Id).Select(p => "/shop/" + p.Slug).ToListAsync(ct);
        var sitemap = new XElement(Sitemaps + "urlset", Pages.Concat(categories).Concat(products)
            .Select(path => new XElement(Sitemaps + "url", new XElement(Sitemaps + "loc", links.Absolute(path)))));
        return Content($"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n{sitemap}", "application/xml");
    }
}
