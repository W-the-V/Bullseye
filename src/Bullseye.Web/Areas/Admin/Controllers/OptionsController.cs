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

/// <summary>The options of one product, such as sizes, and its photos.</summary>
public class OptionsController(ApplicationDbContext db, StockService stock) : AdminController
{
    private const long MaxFormBytes = PhotoService.MaxPerProduct * 2 * PhotoService.MaxUploadBytes; // Room to explain what is too large.

    [AdminTour]
    public Task<IActionResult> Index(int id, CancellationToken ct) => ShowAsync(id, null, null, ct);

    /// <param name="draft">What was typed for <paramref name="option"/> and could not be saved.</param>
    private async Task<IActionResult> ShowAsync(int id, int? option, OptionForm? draft, CancellationToken ct) =>
        await db.Products.AsNoTracking().Include(p => p.Photos).FirstOrDefaultAsync(p => p.Id == id, ct) is { } product
            ? View(nameof(Index), new OptionsPage(product, await db.ProductVariants.AsNoTracking().Where(v => v.ProductId == id)
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Id).ToListAsync(ct), option, draft))
            : NotFound();

    /// <param name="id">The product.</param>
    /// <param name="option">The option to change, or none to add one.</param>
    [HttpPost]
    public async Task<IActionResult> Save(int id, int? option, OptionForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return await ShowAsync(id, option, form, ct);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await stock.LockAsync(id, ct);
        var variant = option is null
            ? new ProductVariant { ProductId = id, Name = "", StockQuantity = form.ExpectedStock }
            : await db.ProductVariants.FirstOrDefaultAsync(v => v.Id == option && v.ProductId == id, ct);
        if (variant is null || !await db.Products.AnyAsync(p => p.Id == id, ct))
        {
            return NotFound();
        }

        if (variant.StockQuantity != form.ExpectedStock)
        {
            Notify(false, "Not saved: one was sold or returned while you were editing. Check the stock and try again.");
            return RedirectToAction(nameof(Index), new { id });
        }

        (variant.Name, variant.PriceDifference, variant.StockQuantity, variant.DrawWeight, variant.Spine, variant.SortOrder, variant.IsActive) =
            (form.Name.Trim(), form.PriceDifference, form.StockQuantity, form.DrawWeight, form.Spine, form.SortOrder, form.IsActive);
        if (await db.ProductVariants.AnyAsync(v => v.ProductId == id && v.Id != variant.Id && v.Name == variant.Name, ct))
        {
            ModelState.AddModelError(nameof(form.Name), "This product already has an option with that name.");
            return await ShowAsync(id, option, form, ct);
        }

        if (option is null)
        {
            db.ProductVariants.Add(variant);
        }

        await db.SaveChangesAsync(ct);
        await stock.SyncAsync(id, ct);
        await AuditAsync($"{(option is null ? "Added" : "Edited")} option {variant.Name} of product {id}");
        await transaction.CommitAsync(ct);
        Notify(true, $"{variant.Name} saved.");
        return RedirectToAction(nameof(Index), new { id });
    }

    [HttpPost, RequestSizeLimit(MaxFormBytes)]
    public async Task<IActionResult> AddPhotos(int id, List<IFormFile> photos, CancellationToken ct)
    {
        var count = await db.Photos.CountAsync(p => p.ProductId == id, ct);
        var (added, problem) = await PhotoService.ReadAsync(photos, PhotoService.MaxPerProduct - count, ct);
        if (added is null or { Count: 0 } || !await db.Products.AnyAsync(p => p.Id == id, ct))
        {
            Notify(false, problem ?? "Choose a photo first.");
            return RedirectToAction(nameof(Index), new { id });
        }

        foreach (var photo in added)
        {
            photo.ProductId = id;
            db.Photos.Add(photo);
        }

        await db.SaveChangesAsync(ct);
        await AuditAsync($"Added {added.Count} photos to product {id}");
        Notify(true, "Photos added.");
        return RedirectToAction(nameof(Index), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> DeletePhoto(int id, Guid photo, CancellationToken ct)
    {
        await db.Photos.Where(p => p.Id == photo && p.ProductId == id).ExecuteDeleteAsync(ct);
        await AuditAsync($"Deleted a photo of product {id}");
        Notify(true, "Photo deleted.");
        return RedirectToAction(nameof(Index), new { id });
    }
}
