using Bullseye.Web.Areas.Admin.Models;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Areas.Admin.Controllers;

public class ProductsController(ApplicationDbContext db, ProductImageCatalog images) : AdminController
{
    [AdminTour]
    public async Task<IActionResult> Index(string? q, int? category, ProductState? state, int p = 1, CancellationToken ct = default)
    {
        q = q?.Replace("\0", ""); // PostgreSQL rejects NUL characters.
        var query = db.Products.AsNoTracking().Include(x => x.Category).Where(x => category == null || x.CategoryId == category);
        query = state switch
        {
            ProductState.Visible => query.Where(x => x.IsActive),
            ProductState.Hidden => query.Where(x => !x.IsActive),
            ProductState.LowStock => query.Where(x => x.IsActive && x.StockQuantity <= DashboardController.LowStockThreshold),
            ProductState.OnSale => query.Where(x => x.CompareAtPrice != null),
            _ => query,
        };
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            query = query.Where(x => x.Name.ToLower().Contains(term) || x.Brand.ToLower().Contains(term));
        }

        return View(new ProductsPage(
            await PageAsync(query.OrderBy(x => x.Name).ThenBy(x => x.Id), p, ct), q, category, state,
            await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(ct)));
    }

    public async Task<IActionResult> Create(CancellationToken ct) => await FormAsync(new ProductForm(), ct);

    [HttpPost]
    public async Task<IActionResult> Create(ProductForm form, CancellationToken ct)
    {
        form.Id = 0;
        var slug = SlugGenerator.Create(form.Name ?? "");
        await ValidateAsync(form, slug, ct);
        if (!ModelState.IsValid)
        {
            return await FormAsync(form, ct);
        }

        var product = new Product
        {
            Slug = slug,
            Name = "",
            Brand = "",
            ShortDescription = "",
            Description = "",
            ImageUrl = "",
        };
        form.ApplyTo(product);
        db.Products.Add(product);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            await ValidateAsync(form, slug, ct);
            if (ModelState.IsValid)
            {
                throw;
            }

            return await FormAsync(form, ct); // Someone else took the name after the first check.
        }

        await AuditAsync($"Created product {product.Name}");
        TempData["Notice"] = $"{product.Name} created.";
        return RedirectToAction(nameof(Index));
    }

    [AdminTour]
    public async Task<IActionResult> Edit(int id, CancellationToken ct) =>
        await db.Products.AsNoTracking().Include(p => p.Bow).Include(p => p.Arrow).FirstOrDefaultAsync(p => p.Id == id, ct) is { } product
            ? await FormAsync(ProductForm.From(product), ct)
            : NotFound();

    [HttpPost]
    public async Task<IActionResult> Edit(int id, ProductForm form, CancellationToken ct)
    {
        if (await db.Products.Include(p => p.Bow).Include(p => p.Arrow).FirstOrDefaultAsync(p => p.Id == id, ct) is not { } product)
        {
            return NotFound();
        }

        form.Id = id;
        // The slug stays as it was, so links to the product keep working after a rename.
        await ValidateAsync(form, product.Slug, ct);
        if (!ModelState.IsValid)
        {
            return await FormAsync(form, ct);
        }

        var stock = product.StockQuantity;
        form.ApplyTo(product);
        if (await db.ProductVariants.AnyAsync(v => v.ProductId == id, ct))
        {
            product.StockQuantity = stock; // Set through the options instead. The version check covers a sale in between.
        }

        db.Entry(product).Property(p => p.Version).OriginalValue = form.Version;
        product.Version = form.Version + 1;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Problem"] = "Not saved: this product changed while you were editing, perhaps because one was sold. The current values are shown below.";
            return RedirectToAction(nameof(Edit), new { id });
        }

        await AuditAsync($"Edited product {product.Name}");
        TempData["Notice"] = $"{product.Name} saved.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateAsync(ProductForm form, string slug, CancellationToken ct)
    {
        if (form.CategoryId is { } categoryId && !await db.Categories.AnyAsync(c => c.Id == categoryId, ct))
        {
            ModelState.AddModelError(nameof(form.CategoryId), "Choose a category.");
        }

        if (!string.IsNullOrEmpty(form.ImageUrl) && !images.All.Contains(form.ImageUrl))
        {
            ModelState.AddModelError(nameof(form.ImageUrl), "Choose an image from the list.");
        }

        if (!string.IsNullOrWhiteSpace(form.Name) && slug.Length == 0)
        {
            ModelState.AddModelError(nameof(form.Name), "The name needs at least one letter or digit.");
        }
        else if (await db.Products.AnyAsync(p => p.Slug == slug && p.Id != form.Id, ct))
        {
            ModelState.AddModelError(nameof(form.Name), "Another product already uses this name.");
        }
    }

    private async Task<IActionResult> FormAsync(ProductForm form, CancellationToken ct)
    {
        form.Categories = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(ct);
        form.Images = images.All;
        form.HasOptions = form.Id != 0 && await db.ProductVariants.AnyAsync(v => v.ProductId == form.Id, ct);
        return View("Form", form);
    }
}
