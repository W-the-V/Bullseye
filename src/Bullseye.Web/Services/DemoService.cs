using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

/// <summary>
/// Temporary accounts behind "Try the demo". Each visitor gets their own, so nobody sees what another
/// visitor typed, and deleting it undoes everything that visitor did to the shop.
/// </summary>
public class DemoService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    ReviewService reviews,
    PricingCalculator pricing,
    StockService stock,
    ILogger<DemoService> logger)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public async Task<ApplicationUser> CreateAsync()
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = SeedDemo.CreateUser();
        var result = await users.CreateAsync(user);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create a demo account: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        var products = await db.Products.AsNoTracking().Include(p => p.Variants).Where(p => SeedDemo.ProductNames.Contains(p.Name)).ToListAsync();
        SeedDemo.AddHistory(db, user, products, pricing);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return user;
    }

    /// <summary>Deletes demo accounts created before <paramref name="cutoff"/>. Returns how many.</summary>
    public async Task<int> DeleteCreatedBeforeAsync(DateTime cutoff, CancellationToken ct = default)
    {
        var expired = await db.Users.AsNoTracking().Where(u => u.IsDemo && u.CreatedAt < cutoff).ToListAsync(ct);
        var deleted = 0;
        foreach (var user in expired)
        {
            try
            {
                await DeleteAsync(user, ct);
                deleted++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // For example an order placed this very moment. The next run tries again.
                logger.LogWarning(ex, "Could not delete demo account {UserId}", user.Id);
            }
        }

        return deleted;
    }

    private async Task DeleteAsync(ApplicationUser user, CancellationToken ct)
    {
        foreach (var id in await db.Reviews.Where(r => r.UserId == user.Id).Select(r => r.Id).ToListAsync(ct))
        {
            await reviews.DeleteAsync(id, user.Id);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Locks the orders, so an admin cannot cancel and restock one of them at the same time.
        var orders = db.Orders.Where(o => o.UserId == user.Id);
        await orders.ExecuteUpdateAsync(set => set.SetProperty(o => o.UpdatedAt, DateTime.UtcNow), ct);

        // The sample orders are older than the account and never took stock.
        var sold = await orders.Where(o => o.Status != OrderStatus.Cancelled && o.PlacedAt >= user.CreatedAt)
            .SelectMany(o => o.Items, (o, i) => new
            {
                i.ProductId,
                i.VariantId,
                // Approved returns are back in stock already.
                Quantity = i.Quantity - o.Returns.Where(r => r.Status == ReturnStatus.Approved)
                    .SelectMany(r => r.Items).Where(r => r.OrderItemId == i.Id).Sum(r => r.Quantity),
            })
            .ToListAsync(ct);
        foreach (var line in sold.Where(l => l.Quantity > 0).OrderBy(l => l.ProductId))
        {
            await stock.PutBackAsync(line.ProductId, line.VariantId, line.Quantity, ct);
        }

        await orders.ExecuteDeleteAsync(ct);
        await db.OutboxEmails.Where(e => e.To == user.Email).ExecuteDeleteAsync(ct);
        await db.Users.Where(u => u.Id == user.Id).ExecuteDeleteAsync(ct); // Cart, wallet and votes go with it.
        await transaction.CommitAsync(ct);
    }
}
