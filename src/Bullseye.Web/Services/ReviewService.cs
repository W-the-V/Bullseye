using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

public enum ReviewSort
{
    Newest,
    Oldest,
    Highest,
    Lowest,
    Helpful,
}

public enum VoteChoice
{
    None,
    Up,
    Down,
}

/// <param name="IsVerified">The author has a delivered order with the product.</param>
public record ReviewItem(Review Review, int Up, int Down, VoteChoice MyVote, bool IsVerified = false);

public record ReviewText(int Rating, string Title, string Body);

/// <summary>
/// Reviews, votes and each product's rating totals. Totals move by the difference, in the same
/// transaction: recounting would miss reviews that parallel requests have not committed yet.
/// </summary>
public class ReviewService(ApplicationDbContext db)
{
    public const int PageSize = 10;

    public async Task<PagedResult<ReviewItem>> GetForProductAsync(
        int productId, string? viewerId, ReviewSort sort, int page, int? stars = null, CancellationToken ct = default)
    {
        var reviews = db.Reviews.AsNoTracking().Where(r => r.ProductId == productId && (stars == null || r.Rating == stars));
        var ordered = sort switch
        {
            ReviewSort.Oldest => reviews.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id),
            ReviewSort.Highest => reviews.OrderByDescending(r => r.Rating).ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id),
            ReviewSort.Lowest => reviews.OrderBy(r => r.Rating).ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id),
            ReviewSort.Helpful => ByHelpfulness(reviews),
            _ => reviews.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id),
        };
        return await PageAsync(ordered, viewerId, page, ct);
    }

    /// <summary>What was delivered to a customer who has not reviewed it yet, latest first.</summary>
    public async Task<IReadOnlyList<Product>> GetToReviewAsync(string userId, CancellationToken ct = default) =>
        await db.Products.AsNoTracking()
            .Where(p => p.IsActive && !db.Reviews.Any(r => r.ProductId == p.Id && r.UserId == userId)
                        && db.Orders.Any(o => o.UserId == userId && o.Status == OrderStatus.Delivered && o.Items.Any(i => i.ProductId == p.Id)))
            .OrderByDescending(p => db.Orders.Where(o => o.UserId == userId && o.Items.Any(i => i.ProductId == p.Id)).Max(o => o.Id))
            .Take(6).ToListAsync(ct);

    public Task<PagedResult<ReviewItem>> GetByUserAsync(string userId, int page, CancellationToken ct = default) =>
        PageAsync(db.Reviews.AsNoTracking().Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id), userId, page, ct);

    /// <summary>
    /// By the share of thumbs up that can be counted on given the number of votes (the lower bound of the
    /// 95% Wilson interval), so 1 out of 1 does not beat 40 out of 42.
    /// </summary>
    private static IOrderedQueryable<Review> ByHelpfulness(IQueryable<Review> reviews) =>
        reviews
            .OrderByDescending(r => r.Votes.Count == 0 ? 0 :
                ((r.Votes.Count(v => v.IsUp) + 1.9208) / r.Votes.Count
                 - 1.96 * Math.Sqrt(r.Votes.Count(v => v.IsUp) * r.Votes.Count(v => !v.IsUp) / (double)r.Votes.Count + 0.9604) / r.Votes.Count)
                / (1 + 3.8416 / r.Votes.Count))
            .ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);

    /// <summary>How many reviews gave each number of stars. Index 0 is one star.</summary>
    public async Task<int[]> GetDistributionAsync(int productId, CancellationToken ct = default)
    {
        var counts = new int[5];
        var groups = await db.Reviews.Where(r => r.ProductId == productId)
            .GroupBy(r => r.Rating).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        groups.ForEach(g => counts[g.Key - 1] = g.Count);
        return counts;
    }

    public Task<Review?> FindByAuthorAsync(int productId, string userId, CancellationToken ct = default) =>
        db.Reviews.AsNoTracking().FirstOrDefaultAsync(r => r.ProductId == productId && r.UserId == userId, ct);

    public Task<Review?> FindOwnAsync(int reviewId, string userId, CancellationToken ct = default) =>
        db.Reviews.AsNoTracking().Include(r => r.Product).Include(r => r.Photos)
            .FirstOrDefaultAsync(r => r.Id == reviewId && r.UserId == userId, ct);

    /// <summary>False when the customer has already reviewed the product.</summary>
    public async Task<bool> CreateAsync(int productId, string userId, ReviewText text, IReadOnlyList<Photo>? photos = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var review = new Review
        {
            ProductId = productId,
            UserId = userId,
            Rating = text.Rating,
            Title = text.Title,
            Body = text.Body,
        };
        review.Photos.AddRange(photos ?? []);
        db.Reviews.Add(review);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            await transaction.RollbackAsync();
            if (await FindByAuthorAsync(productId, userId) is not null)
            {
                return false; // The unique index decides, so a double click cannot post twice.
            }

            throw;
        }

        await ChangeTotalsAsync(productId, 1, text.Rating);
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>False when the review is gone, belongs to someone else, or changed at the same moment.</summary>
    public async Task<bool> UpdateAsync(
        int reviewId, string userId, ReviewText text, IReadOnlyList<Photo>? newPhotos = null, IReadOnlyCollection<Guid>? removePhotos = null)
    {
        if (await FindOwnAsync(reviewId, userId) is not { } review)
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        // The old rating is a condition, so the difference applied below is the true one.
        var updated = await db.Reviews
            .Where(r => r.Id == reviewId && r.UserId == userId && r.Rating == review.Rating)
            .ExecuteUpdateAsync(set => set
                .SetProperty(r => r.Rating, text.Rating)
                .SetProperty(r => r.Title, text.Title)
                .SetProperty(r => r.Body, text.Body)
                .SetProperty(r => r.EditedAt, DateTime.UtcNow));
        if (updated == 0)
        {
            return false;
        }

        if (removePhotos is { Count: > 0 })
        {
            await db.Photos.Where(p => p.ReviewId == reviewId && removePhotos.Contains(p.Id)).ExecuteDeleteAsync();
        }

        foreach (var photo in newPhotos ?? [])
        {
            photo.ReviewId = reviewId;
            db.Photos.Add(photo);
        }

        // Counted after the review's row is locked, so two edits at once cannot go over the limit together.
        await db.SaveChangesAsync();
        if (await db.Photos.CountAsync(p => p.ReviewId == reviewId) > PhotoService.MaxPerReview)
        {
            return false;
        }

        await ChangeTotalsAsync(review.ProductId, 0, text.Rating - review.Rating);
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>Deletes the author's own review, or any review when <paramref name="asAdmin"/>.</summary>
    public async Task<bool> DeleteAsync(int reviewId, string userId, bool asAdmin = false)
    {
        var review = await db.Reviews.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reviewId && (asAdmin || r.UserId == userId));
        if (review is null)
        {
            return false;
        }

        // Joins the caller's transaction when there is one.
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        if (await db.Reviews.Where(r => r.Id == reviewId && r.Rating == review.Rating).ExecuteDeleteAsync() == 0)
        {
            return false;
        }

        await ChangeTotalsAsync(review.ProductId, -1, -review.Rating);
        if (transaction is not null)
        {
            await transaction.CommitAsync();
        }

        return true;
    }

    /// <summary>
    /// Sets a customer's vote. Sending the same choice twice changes nothing. Null when the review is
    /// gone or is the customer's own.
    /// </summary>
    public async Task<(int Up, int Down)?> VoteAsync(int reviewId, string userId, VoteChoice choice)
    {
        if (!await db.Reviews.AnyAsync(r => r.Id == reviewId && r.UserId != userId))
        {
            return null;
        }

        var mine = db.ReviewVotes.Where(v => v.ReviewId == reviewId && v.UserId == userId);
        if (choice == VoteChoice.None)
        {
            await mine.ExecuteDeleteAsync();
        }
        else
        {
            var isUp = choice == VoteChoice.Up;
            if (await mine.ExecuteUpdateAsync(set => set.SetProperty(v => v.IsUp, isUp)) == 0)
            {
                var vote = new ReviewVote { ReviewId = reviewId, UserId = userId, IsUp = isUp };
                db.ReviewVotes.Add(vote);
                try
                {
                    await db.SaveChangesAsync();
                }
                catch (DbUpdateException)
                {
                    // A parallel click voted first (update its vote), or the review was just deleted (no-op).
                    db.Entry(vote).State = EntityState.Detached;
                    await mine.ExecuteUpdateAsync(set => set.SetProperty(v => v.IsUp, isUp));
                }
            }
        }

        var votes = db.ReviewVotes.Where(v => v.ReviewId == reviewId);
        return (await votes.CountAsync(v => v.IsUp), await votes.CountAsync(v => !v.IsUp));
    }

    /// <summary>Tells the admins about a review. A second report by the same customer changes nothing.</summary>
    public async Task<bool> ReportAsync(int reviewId, string userId, string reason)
    {
        if (!await db.Reviews.AnyAsync(r => r.Id == reviewId && r.UserId != userId))
        {
            return false;
        }

        if (!await db.ReviewReports.AnyAsync(r => r.ReviewId == reviewId && r.UserId == userId))
        {
            var report = new ReviewReport { ReviewId = reviewId, UserId = userId, Reason = reason };
            db.ReviewReports.Add(report);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                db.Entry(report).State = EntityState.Detached; // A double click, or the review was just deleted.
            }
        }

        return true;
    }

    private Task ChangeTotalsAsync(int productId, int count, int sum) =>
        db.Products.Where(p => p.Id == productId).ExecuteUpdateAsync(set => set
            .SetProperty(p => p.RatingCount, p => p.RatingCount + count)
            .SetProperty(p => p.RatingSum, p => p.RatingSum + sum));

    private async Task<PagedResult<ReviewItem>> PageAsync(
        IQueryable<Review> ordered, string? viewerId, int page, CancellationToken ct)
    {
        var total = await ordered.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)));
        var rows = await ordered.Skip((page - 1) * PageSize).Take(PageSize)
            .Select(r => new
            {
                Review = r,
                r.User,
                r.Product,
                r.Photos,
                Verified = db.Orders.Any(o => o.UserId == r.UserId && o.Status == OrderStatus.Delivered
                                              && o.Items.Any(i => i.ProductId == r.ProductId)),
                Up = r.Votes.Count(v => v.IsUp),
                Down = r.Votes.Count(v => !v.IsUp),
                Mine = r.Votes.Where(v => v.UserId == viewerId).Select(v => (bool?)v.IsUp).FirstOrDefault(),
            })
            .AsSplitQuery().ToListAsync(ct);

        var items = rows.Select(row =>
        {
            row.Review.User = row.User;
            row.Review.Product = row.Product;
            row.Review.Photos.Clear();
            row.Review.Photos.AddRange(row.Photos.OrderBy(p => p.CreatedAt));
            var vote = row.Mine switch { true => VoteChoice.Up, false => VoteChoice.Down, null => VoteChoice.None };
            return new ReviewItem(row.Review, row.Up, row.Down, vote, row.Verified);
        }).ToList();
        return new PagedResult<ReviewItem>(items, page, PageSize, total);
    }
}
