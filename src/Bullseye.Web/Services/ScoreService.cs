using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

public record RoundSummary(
    int Id, string Name, DateOnly Day, int Distance, int FaceSize, int ArrowsShot, int ArrowsPlanned, int Total, double? GroupRadius)
{
    public double Average => ArrowsShot == 0 ? 0 : Total / (double)ArrowsShot;
    public bool IsFinished => ArrowsShot >= ArrowsPlanned;
}

public class ScoreService(ApplicationDbContext db)
{
    public const int MaxRounds = 500;

    public const int PageSize = 25;

    public async Task<PagedResult<RoundSummary>> GetAsync(string userId, int page = 1, CancellationToken ct = default)
    {
        var mine = db.ScoreRounds.AsNoTracking().Where(r => r.UserId == userId);
        var total = await mine.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)));
        var rounds = await mine.Include(r => r.Arrows).OrderByDescending(r => r.Day).ThenByDescending(r => r.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new PagedResult<RoundSummary>(rounds.Select(Summarize).ToList(), page, PageSize, total);
    }

    public Task<ScoreRound?> FindAsync(string userId, int id, CancellationToken ct = default) =>
        db.ScoreRounds.AsNoTracking().Include(r => r.Arrows.OrderBy(a => a.End).ThenBy(a => a.Id))
            .FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId, ct);

    public async Task<bool> CreateAsync(ScoreRound round)
    {
        if (await db.ScoreRounds.CountAsync(r => r.UserId == round.UserId) >= MaxRounds)
        {
            return false;
        }

        db.ScoreRounds.Add(round);
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>Stores an end, replacing what was entered for it before. False when it does not fit the round.</summary>
    public async Task<bool> SaveEndAsync(string userId, int roundId, int end, IReadOnlyList<ScoreArrow> arrows)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var mine = db.ScoreRounds.Where(r => r.Id == roundId && r.UserId == userId);

        // Locks the round, so two submits of the same end replace each other instead of both being kept.
        await mine.ExecuteUpdateAsync(set => set.SetProperty(r => r.Name, r => r.Name));
        if (await mine.AsNoTracking().FirstOrDefaultAsync() is not { } round
            || end < 1 || end > round.EndCount || arrows.Count != round.ArrowsPerEnd)
        {
            return false;
        }

        await db.ScoreArrows.Where(a => a.RoundId == roundId && a.End == end).ExecuteDeleteAsync();
        foreach (var arrow in arrows)
        {
            (arrow.RoundId, arrow.End) = (roundId, end);
            db.ScoreArrows.Add(arrow);
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    public Task DeleteAsync(string userId, int id) =>
        db.ScoreRounds.Where(r => r.Id == id && r.UserId == userId).ExecuteDeleteAsync();

    public static RoundSummary Summarize(ScoreRound round) => new(
        round.Id, round.Name, round.Day, round.Distance, round.FaceSize, round.Arrows.Count,
        round.ArrowsPerEnd * round.EndCount, round.Arrows.Sum(a => a.Score), GroupRadius(round));

    /// <summary>
    /// How tightly the arrows land together, in centimeters: their average distance from the middle of the
    /// group. Unlike the score, it ignores a sight that is off.
    /// </summary>
    public static double? GroupRadius(ScoreRound round)
    {
        var placed = round.Arrows.Where(a => a is { X: not null, Y: not null }).Select(a => (X: a.X!.Value, Y: a.Y!.Value)).ToList();
        if (placed.Count < 3)
        {
            return null;
        }

        var (x, y) = (placed.Average(p => p.X), placed.Average(p => p.Y));
        return placed.Average(p => Math.Sqrt(Math.Pow(p.X - x, 2) + Math.Pow(p.Y - y, 2))) * round.FaceSize / 2;
    }

    /// <summary>The score for a spot on the face, from the center, with 1 at its edge. Each ring is a tenth wide.</summary>
    public static (int Score, bool IsX) ScoreAt(double x, double y)
    {
        var distance = Math.Sqrt(x * x + y * y);
        return (distance > 1 ? 0 : Math.Min(10, 10 - (int)Math.Floor(distance * 10 - 1e-9)), distance <= 0.05);
    }

    /// <summary>Reads what people write on a score sheet: X, 10 to 1, or M for a miss.</summary>
    public static (int Score, bool IsX)? Parse(string? text) => text?.Trim().ToUpperInvariant() switch
    {
        "X" => (10, true),
        "M" => (0, false),
        var number when int.TryParse(number, out var score) && score is >= 1 and <= 10 => (score, false),
        _ => null,
    };
}
