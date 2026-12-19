using System.ComponentModel.DataAnnotations;
using Bullseye.Web.Areas.Admin.Models;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Areas.Admin.Controllers;

/// <summary>Discount codes and packages.</summary>
public class OffersController(ApplicationDbContext db) : AdminController
{
    [AdminTour]
    public Task<IActionResult> Index(CancellationToken ct) => ShowAsync(new CodeForm(), new BundleForm(), ct);

    [HttpPost]
    public async Task<IActionResult> AddCode([Bind(Prefix = "NewCode")] CodeForm form, CancellationToken ct)
    {
        var code = ModelState.IsValid ? form.ToCode() : null;
        if (code is not null && await db.DiscountCodes.AnyAsync(c => c.Code == code.Code, ct))
        {
            ModelState.AddModelError("NewCode.Code", "A code with this name already exists.");
        }

        if (code is null || !ModelState.IsValid)
        {
            return await ShowAsync(form, new BundleForm(), ct);
        }

        db.DiscountCodes.Add(code);
        await db.SaveChangesAsync(ct);
        await AuditAsync($"Created discount code {code.Code}");
        Notify(true, $"Code {code.Code} is ready to use.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleCode(int id, bool active, CancellationToken ct)
    {
        await db.DiscountCodes.Where(c => c.Id == id).ExecuteUpdateAsync(set => set.SetProperty(c => c.IsActive, active), ct);
        await AuditAsync($"Turned discount code {id} {(active ? "on" : "off")}");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> AddBundle([Bind(Prefix = "NewBundle")] BundleForm form, CancellationToken ct)
    {
        var ids = form.ProductIds.Distinct().ToList();
        if (ModelState.IsValid && (ids.Count < 2 || await db.Products.CountAsync(p => ids.Contains(p.Id), ct) != ids.Count))
        {
            ModelState.AddModelError("NewBundle.ProductIds", "Choose at least two products.");
        }

        if (!ModelState.IsValid)
        {
            return await ShowAsync(new CodeForm(), form, ct);
        }

        var bundle = new Bundle { Name = form.Name.Trim(), Description = form.Description.Trim(), PercentOff = form.PercentOff };
        bundle.Items.AddRange(ids.Select(id => new BundleItem { ProductId = id }));
        db.Bundles.Add(bundle);
        await db.SaveChangesAsync(ct);
        await AuditAsync($"Created package {bundle.Name}");
        Notify(true, $"{bundle.Name} is in the shop.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleBundle(int id, bool active, CancellationToken ct)
    {
        await db.Bundles.Where(b => b.Id == id).ExecuteUpdateAsync(set => set.SetProperty(b => b.IsActive, active), ct);
        await AuditAsync($"Turned package {id} {(active ? "on" : "off")}");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> ShowAsync(CodeForm code, BundleForm bundle, CancellationToken ct) => View(nameof(Index), new OffersPage(
        await db.DiscountCodes.AsNoTracking().OrderByDescending(c => c.IsActive).ThenBy(c => c.Code).ToListAsync(ct),
        await db.Orders.Where(o => o.DiscountCode != null && o.Status != OrderStatus.Cancelled)
            .GroupBy(o => o.DiscountCode!).ToDictionaryAsync(g => g.Key, g => g.Count(), ct),
        await db.Bundles.AsNoTracking().Include(b => b.Items).ThenInclude(i => i.Product).OrderBy(b => b.Id).ToListAsync(ct),
        await db.Products.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Name).ToListAsync(ct),
        code, bundle));
}
