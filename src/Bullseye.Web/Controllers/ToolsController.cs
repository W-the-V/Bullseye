using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Controllers;

[Route("tools")]
public class ToolsController(ApplicationDbContext db) : StoreController
{
    [HttpGet("")]
    public IActionResult Index() => View();

    [HttpGet("arrow-finder")]
    public async Task<IActionResult> ArrowFinder(ArrowFinderForm form, CancellationToken ct)
    {
        if (Request.Query.Count == 0)
        {
            ModelState.Clear();
            return View(new ArrowFinderPage(new ArrowFinderForm(), null, []));
        }

        if (!ModelState.IsValid)
        {
            return View(new ArrowFinderPage(form, null, []));
        }

        var spine = SpineFinder.Recommend(form.DrawWeight, form.ArrowLength, form.PointWeight);
        var arrows = await db.Products.AsNoTracking().Include(p => p.Arrow).Include(p => p.Variants.Where(v => v.IsActive))
            .Where(p => p.IsActive && p.Arrow != null).OrderBy(p => p.Price).ToListAsync(ct);
        var matches = arrows
            .Where(p => !(p.Arrow!.MaxDrawWeight < form.DrawWeight) && p.Arrow.Mass >= form.DrawWeight * 5)
            .SelectMany(p => p.Variants.Where(v => v.Spine != null).Select(v => (Product: p, Option: (ProductVariant?)v, v.Spine))
                .DefaultIfEmpty((Product: p, Option: null, p.Arrow!.Spine)))
            .Where(m => SpineFinder.Compare(m.Spine, spine) == SpineMatch.Good)
            .OrderBy(m => Math.Abs(m.Spine!.Value - spine)).DistinctBy(m => m.Product.Id)
            .Select(m => new ArrowMatch(m.Product, m.Option, m.Spine!.Value)).ToList();
        return View(new ArrowFinderPage(form, spine, matches));
    }
}
