using System.ComponentModel.DataAnnotations;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Controllers;

public record BuilderOption(int Id, string Name, decimal Extra, int Stock);

public record BuilderPart(
    int Id, string Name, string Image, string Url, decimal Price, int Stock, IReadOnlyList<BuilderOption> Options,
    object? Model = null, double? MaxDraw = null);

public record BuilderPage(
    IReadOnlyList<BuilderPart> Bows, IReadOnlyList<BuilderPart> Arrows,
    IReadOnlyList<BuilderPart> Sights, IReadOnlyList<BuilderPart> Stabilizers, BuilderStart Start);

/// <summary>What is chosen when the page opens. The address may name something else.</summary>
public record BuilderStart(int? Bow, int? Arrow, int? ArrowOption);

public record ShotQuery
{
    public int Bow { get; init; }
    public int? BowOption { get; init; }
    public int Arrow { get; init; }
    public int? ArrowOption { get; init; }

    /// <summary>The archer's draw length in inches.</summary>
    [Range(22.0, 32.0)] public double Draw { get; init; } = 28;

    /// <summary>In meters.</summary>
    [Range(5, 90)] public int Distance { get; init; } = 18;

    /// <summary>How far the string was pulled, from 0 to 1.</summary>
    [Range(0.0, 1.0)] public double Pull { get; init; } = 1;
}

/// <summary>The 3D bow builder. All physics are here: the browser asks for a flight and draws it.</summary>
[Route("bow-builder")]
public class BuilderController(ApplicationDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int? bow, CancellationToken ct)
    {
        var parts = await db.Products.AsNoTracking()
            .Include(p => p.Bow).Include(p => p.Arrow)
            .Include(p => p.Variants.Where(v => v.IsActive).OrderBy(v => v.SortOrder).ThenBy(v => v.Id))
            .Where(p => p.IsActive && (p.Bow != null || p.Arrow != null || p.Attachment != BowAttachment.None))
            .OrderBy(p => p.Price).ToListAsync(ct);
        return View(new BuilderPage(
            parts.Where(p => p.Bow is not null).Select(p => Part(p, new
            {
                Style = p.Bow!.Style.ToString(),
                p.Bow.Length,
                Brace = p.Bow.BraceHeight,
                p.Bow.Color,
            }, p.Bow!.MaxDrawLength)).ToList(),
            parts.Where(p => p.Arrow is not null).Select(p => Part(p, new { p.Arrow!.Color, p.Arrow.Diameter })).ToList(),
            parts.Where(p => p.Attachment == BowAttachment.Sight).Select(p => Part(p)).ToList(),
            parts.Where(p => p.Attachment == BowAttachment.Stabilizer).Select(p => Part(p)).ToList(),
            Suggest(parts, bow)));
    }

    /// <summary>A bow that is in stock, with the arrows that suit it best.</summary>
    private static BuilderStart Suggest(List<Product> parts, int? wanted)
    {
        var bows = parts.Where(p => p.Bow is not null).ToList();
        var bow = bows.FirstOrDefault(p => p.Id == wanted) ?? bows.FirstOrDefault(p => p.StockQuantity > 0) ?? bows.FirstOrDefault();
        if (bow is null)
        {
            return new(null, null, null);
        }

        var weight = bow.Variants.FirstOrDefault(v => v.StockQuantity > 0)?.DrawWeight ?? bow.Bow!.DrawWeight;
        var draw = Math.Min(new ShotQuery().Draw, bow.Bow!.MaxDrawLength);
        var best = parts.Where(p => p.Arrow is not null && p.StockQuantity > 0)
            .SelectMany(p => p.Variants.Where(v => v.StockQuantity > 0).Cast<ProductVariant?>().DefaultIfEmpty(), (Arrow, Option) => (Arrow, Option))
            .OrderBy(x => SpineFinder.Warnings(bow.Bow.Style, weight, draw, x.Arrow.Arrow!, x.Option?.Spine ?? x.Arrow.Arrow!.Spine)
                .Sum(w => w.StartsWith(SpineFinder.NotSafe, StringComparison.Ordinal) ? 10 : 1))
            .FirstOrDefault();
        return new(bow.Id, best.Arrow?.Id, best.Option?.Id);
    }

    [HttpGet("flight"), EnableRateLimiting(RateLimitPolicies.Tools)]
    public async Task<IActionResult> Flight(ShotQuery query, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem();
        }

        var bow = await FindAsync(query.Bow, ct);
        var arrow = await FindAsync(query.Arrow, ct);
        if (bow?.Bow is null || arrow?.Arrow is null)
        {
            return NotFound();
        }

        var weight = bow.Variants.FirstOrDefault(v => v.Id == query.BowOption)?.DrawWeight ?? bow.Bow.DrawWeight;
        var spine = arrow.Variants.FirstOrDefault(v => v.Id == query.ArrowOption)?.Spine ?? arrow.Arrow.Spine;
        var setup = new ShotSetup(bow.Bow.Style, weight, bow.Bow.BraceHeight, arrow.Arrow.Mass, arrow.Arrow.Diameter);
        var draw = Math.Min(query.Draw, bow.Bow.MaxDrawLength);
        var flight = FlightCalculator.Calculate(setup, draw, query.Distance, query.Pull);
        return Json(new
        {
            DrawLength = draw,
            MetersPerSecond = flight.LaunchSpeed,
            FeetPerSecond = flight.LaunchSpeed * 3.28084,
            Joules = flight.Energy,
            flight.ArrivalSpeed,
            flight.Distance,
            flight.Drops,
            TargetHeight = FlightCalculator.TargetHeight,
            Path = flight.Path.Select(p => new[] { Math.Round(p.T, 4), Math.Round(p.X, 3), Math.Round(p.Y, 4) }),
            Warnings = SpineFinder.Warnings(bow.Bow.Style, weight, draw, arrow.Arrow, spine),
        });
    }

    private Task<Product?> FindAsync(int id, CancellationToken ct) =>
        db.Products.AsNoTracking().Include(p => p.Bow).Include(p => p.Arrow).Include(p => p.Variants.Where(v => v.IsActive))
            .FirstOrDefaultAsync(p => p.Id == id && p.IsActive, ct);

    private static BuilderPart Part(Product p, object? model = null, double? maxDraw = null) => new(
        p.Id, p.Name, p.ImageUrl, $"/shop/{p.Slug}", p.Price, p.StockQuantity,
        p.Variants.Select(v => new BuilderOption(v.Id, v.Name, v.PriceDifference, v.StockQuantity)).ToList(), model, maxDraw);
}
