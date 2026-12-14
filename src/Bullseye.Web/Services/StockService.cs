using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

/// <summary>
/// The only place that changes stock. The product row is always updated first: its lock makes the change
/// to the option and the change to the product's sum one step. Callers must hold a transaction, and take
/// several products in order of their id, so that parallel orders cannot deadlock.
/// </summary>
public class StockService(ApplicationDbContext db)
{
    /// <summary>
    /// Takes stock for a cart line if the product is still on offer at the price that was read. False
    /// when anything about it changed.
    /// </summary>
    public async Task<bool> TryTakeAsync(CartItem item, CancellationToken ct)
    {
        EnsureTransaction();
        var hasOption = item.VariantId != null;
        var taken = await db.Products
            .Where(p => p.Id == item.ProductId && p.IsActive
                        && p.StockQuantity >= item.Quantity && p.Price == item.Product.Price
                        && (hasOption || !p.Variants.Any(v => v.IsActive)))
            .ExecuteUpdateAsync(set => set
                .SetProperty(p => p.StockQuantity, p => p.StockQuantity - item.Quantity)
                .SetProperty(p => p.Version, p => p.Version + 1), ct);
        if (taken == 0 || item.Variant is not { } variant)
        {
            return taken == 1;
        }

        return await db.ProductVariants
            .Where(v => v.Id == variant.Id && v.IsActive
                        && v.StockQuantity >= item.Quantity && v.PriceDifference == variant.PriceDifference)
            .ExecuteUpdateAsync(set => set.SetProperty(v => v.StockQuantity, v => v.StockQuantity - item.Quantity), ct) == 1;
    }

    public async Task PutBackAsync(int productId, int? variantId, int quantity, CancellationToken ct)
    {
        EnsureTransaction();
        await db.Products.Where(p => p.Id == productId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(p => p.StockQuantity, p => p.StockQuantity + quantity)
                .SetProperty(p => p.Version, p => p.Version + 1), ct);

        // Something sold before the product had options goes to its first one.
        variantId ??= await db.ProductVariants.Where(v => v.ProductId == productId && v.IsActive)
            .OrderBy(v => v.SortOrder).ThenBy(v => v.Id).Select(v => (int?)v.Id).FirstOrDefaultAsync(ct);
        if (variantId is not null)
        {
            await db.ProductVariants.Where(v => v.Id == variantId)
                .ExecuteUpdateAsync(set => set.SetProperty(v => v.StockQuantity, v => v.StockQuantity + quantity), ct);
            await SyncAsync(productId, ct);
        }
    }

    /// <summary>Sets a product's stock to the sum of its options on offer, if it has any.</summary>
    public Task SyncAsync(int productId, CancellationToken ct)
    {
        EnsureTransaction();
        return db.Products.Where(p => p.Id == productId && p.Variants.Any())
            .ExecuteUpdateAsync(set => set
                .SetProperty(p => p.StockQuantity, p => p.Variants.Where(v => v.IsActive).Sum(v => v.StockQuantity)), ct);
    }

    /// <summary>Locks a product's stock for the rest of the transaction. Call before changing its options.</summary>
    public Task LockAsync(int productId, CancellationToken ct)
    {
        EnsureTransaction();
        return db.Products.Where(p => p.Id == productId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Version, p => p.Version + 1), ct);
    }

    private void EnsureTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Stock changes need a transaction.");
        }
    }
}
