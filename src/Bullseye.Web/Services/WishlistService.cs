using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services.Email;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

public class WishlistService(ApplicationDbContext db)
{
    private readonly Dictionary<string, HashSet<int>> _ids = [];

    public async Task<IReadOnlyList<WishlistItem>> GetAsync(string userId, CancellationToken ct = default) =>
        await db.WishlistItems.AsNoTracking()
            .Include(i => i.Product).ThenInclude(p => p.Category)
            .Include(i => i.Product).ThenInclude(p => p.Variants.Where(v => v.IsActive))
            .Where(i => i.UserId == userId && i.Product.IsActive)
            .OrderByDescending(i => i.CreatedAt).ToListAsync(ct);

    public Task<bool> IsNotifiedAsync(string userId, int productId, CancellationToken ct = default) =>
        db.WishlistItems.AnyAsync(i => i.UserId == userId && i.ProductId == productId && i.NotifyWhenBack, ct);

    /// <summary>Every product card asks, so the list is read once per request.</summary>
    public async Task<bool> ContainsAsync(string userId, int productId)
    {
        if (!_ids.TryGetValue(userId, out var ids))
        {
            ids = (await db.WishlistItems.Where(i => i.UserId == userId).Select(i => i.ProductId).ToListAsync()).ToHashSet();
            _ids[userId] = ids;
        }

        return ids.Contains(productId);
    }

    /// <summary>False when the product does not exist.</summary>
    public async Task<bool> AddAsync(string userId, int productId, bool notify)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId && p.IsActive))
        {
            return false;
        }

        var mine = Mine(userId, productId);
        if (!await mine.AnyAsync())
        {
            var item = new WishlistItem { UserId = userId, ProductId = productId, NotifyWhenBack = notify };
            db.WishlistItems.Add(item);
            try
            {
                await db.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateException)
            {
                db.Entry(item).State = EntityState.Detached; // A double click added it first.
            }
        }

        if (notify)
        {
            await mine.ExecuteUpdateAsync(set => set.SetProperty(i => i.NotifyWhenBack, true));
        }

        return true;
    }

    public Task RemoveAsync(string userId, int productId) => Mine(userId, productId).ExecuteDeleteAsync();

    private IQueryable<WishlistItem> Mine(string userId, int productId) =>
        db.WishlistItems.Where(i => i.UserId == userId && i.ProductId == productId);
}

/// <summary>
/// Emails customers who asked to hear when a product is back. It looks for products in stock rather than
/// being told, so every way stock can rise is covered: an edit, a cancelled order or a return.
/// </summary>
public class BackInStockNotifier(ApplicationDbContext db, IEmailQueue email, SiteLinks links)
{
    public async Task<int> SendAsync(CancellationToken ct)
    {
        var waiting = await db.WishlistItems.AsNoTracking()
            .Where(i => i.NotifyWhenBack && i.Product.IsActive && i.Product.StockQuantity > 0)
            .Join(db.Users, i => i.UserId, u => u.Id, (i, u) => new { i.UserId, i.ProductId, i.Product.Name, i.Product.Slug, User = u })
            .Take(200).ToListAsync(ct);
        foreach (var item in waiting)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var claimed = await db.WishlistItems
                .Where(i => i.UserId == item.UserId && i.ProductId == item.ProductId && i.NotifyWhenBack)
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.NotifyWhenBack, false), ct);
            if (claimed == 1 && item.User.DeliveryEmail is { } address)
            {
                await email.EnqueueAsync(EmailTemplates.BackInStock(
                    address, item.Name, links.Action("Shop", "Details", new { slug = item.Slug })));
            }

            await transaction.CommitAsync(ct);
        }

        return waiting.Count;
    }
}
