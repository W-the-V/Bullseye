using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

/// <summary>A customer's right to a copy of their data, and to have it deleted.</summary>
public class AccountDataService(ApplicationDbContext db, ReviewService reviews)
{
    /// <summary>Photos are left out of the file. They are on the customer's own reviews.</summary>
    public async Task<object> ExportAsync(ApplicationUser user, CancellationToken ct) => new
    {
        Profile = new { user.FirstName, user.LastName, user.Email, Picture = user.Avatar, user.CreatedAt, TwoStepSignIn = user.TwoFactorEnabled },
        Balance = await db.Wallets.Where(w => w.UserId == user.Id).Select(w => w.Balance).FirstOrDefaultAsync(ct),
        BalanceHistory = await db.WalletTransactions.Where(t => t.UserId == user.Id).OrderBy(t => t.Id)
            .Select(t => new { t.CreatedAt, Type = t.Type.ToString(), t.Amount, t.BalanceAfter, t.OrderNumber }).ToListAsync(ct),
        Orders = (await db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.Items).Include(o => o.Returns)
                .Where(o => o.UserId == user.Id).OrderBy(o => o.PlacedAt).ToListAsync(ct))
            .Select(o => new
            {
                o.OrderNumber,
                o.PlacedAt,
                Status = o.Status.ToString(),
                o.Email,
                o.ShippingAddress,
                o.Subtotal,
                Discount = o.BundleDiscount + o.CodeDiscount,
                o.DiscountCode,
                o.Shipping,
                o.Tax,
                o.Total,
                o.AmountRefunded,
                o.TrackingNumber,
                Items = o.Items.Select(i => new { Name = i.FullName, i.Quantity, i.UnitPrice }),
                Returns = o.Returns.Select(r => new { r.CreatedAt, r.Reason, Status = r.Status.ToString(), r.RefundAmount }),
            }),
        Addresses = (await db.SavedAddresses.AsNoTracking().Where(a => a.UserId == user.Id).ToListAsync(ct)).Select(a => a.Address),
        Reviews = await db.Reviews.Where(r => r.UserId == user.Id)
            .Select(r => new { Product = r.Product.Name, r.Rating, r.Title, r.Body, r.CreatedAt, Photos = r.Photos.Count }).ToListAsync(ct),
        Votes = await db.ReviewVotes.Where(v => v.UserId == user.Id)
            .Join(db.Reviews, v => v.ReviewId, r => r.Id, (v, r) => new { Product = r.Product.Name, r.Title, ThumbsUp = v.IsUp }).ToListAsync(ct),
        Reports = await db.ReviewReports.Where(r => r.UserId == user.Id)
            .Select(r => new { Product = r.Review.Product.Name, r.Review.Title, r.Reason, r.CreatedAt }).ToListAsync(ct),
        WishList = await db.WishlistItems.Where(i => i.UserId == user.Id)
            .Select(i => new { Product = i.Product.Name, i.CreatedAt, i.NotifyWhenBack }).ToListAsync(ct),
        GiftCards = await db.GiftCards.Where(c => c.BuyerId == user.Id)
            .Select(c => new { c.Code, c.Amount, c.CreatedAt, c.RedeemedAt }).ToListAsync(ct),
        Scores = await db.ScoreRounds.Where(r => r.UserId == user.Id)
            .Select(r => new { r.Name, r.Day, r.Distance, r.FaceSize, Arrows = r.Arrows.Select(a => new { a.End, a.Score, a.IsX, a.X, a.Y }) })
            .ToListAsync(ct),
        Appointments = (await db.Bookings.AsNoTracking().Where(b => b.UserId == user.Id).ToListAsync(ct))
            .Select(b => new { Service = b.Service.ToString(), b.Day, b.Hour, b.Notes }),
    };

    public Task<bool> HasOpenOrdersAsync(string userId, CancellationToken ct = default) =>
        db.Orders.AnyAsync(o => o.UserId == userId
            && (o.Status == OrderStatus.Pending || o.Status == OrderStatus.Processing || o.Status == OrderStatus.Shipped
                || o.Returns.Any(r => r.Status == ReturnStatus.Requested)), ct);

    /// <summary>
    /// Deletes everything about a customer. Past orders stay, for the shop's books, but belong to a nameless
    /// account and lose their address. False when there is an open order.
    /// </summary>
    public async Task<bool> DeleteAsync(ApplicationUser user)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        // The lock that checkout takes: an order being placed is either seen below, or finds its cart gone.
        await db.Carts.Where(c => c.UserId == user.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.UpdatedAt, DateTime.UtcNow));
        if (await HasOpenOrdersAsync(user.Id))
        {
            return false;
        }

        // One by one, because each product's rating has to follow.
        foreach (var id in await db.Reviews.Where(r => r.UserId == user.Id).Select(r => r.Id).ToListAsync())
        {
            await reviews.DeleteAsync(id, user.Id);
        }

        if (await db.Orders.AnyAsync(o => o.UserId == user.Id))
        {
            var name = $"deleted-{Guid.NewGuid():N}@sample.invalid";
            var shell = new ApplicationUser
            {
                UserName = name,
                NormalizedUserName = name.ToUpperInvariant(),
                Email = name,
                NormalizedEmail = name.ToUpperInvariant(),
                FirstName = "Deleted",
                LastName = "",
                SecurityStamp = Guid.NewGuid().ToString("N"),
            };
            db.Users.Add(shell);
            await db.SaveChangesAsync();
            await db.Orders.Where(o => o.UserId == user.Id).ExecuteUpdateAsync(set => set
                .SetProperty(o => o.UserId, shell.Id)
                .SetProperty(o => o.Email, name)
                .SetProperty(o => o.ShippingAddress.FullName, "Deleted")
                .SetProperty(o => o.ShippingAddress.Line1, "")
                .SetProperty(o => o.ShippingAddress.Line2, (string?)null)
                .SetProperty(o => o.ShippingAddress.City, "")
                .SetProperty(o => o.ShippingAddress.State, "")
                .SetProperty(o => o.ShippingAddress.PostalCode, "")
                .SetProperty(o => o.ShippingAddress.Phone, (string?)null));
            await db.ReturnRequests.Where(r => r.Order.UserId == shell.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(r => r.Reason, ""));
        }

        await db.OutboxEmails.Where(e => e.To == user.Email).ExecuteDeleteAsync();
        await db.Users.Where(u => u.Id == user.Id).ExecuteDeleteAsync(); // Everything else goes with it.
        await transaction.CommitAsync();
        return true;
    }
}
