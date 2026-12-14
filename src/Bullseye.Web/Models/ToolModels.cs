using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.Web.Models;

public record GiftCardPage(decimal Balance, IReadOnlyList<GiftCard> Cards);

public class ArrowFinderForm
{
    [Range(10.0, 90.0, ErrorMessage = "Enter a draw weight from 10 to 90 pounds."), Display(Name = "Draw weight in pounds")]
    public double DrawWeight { get; set; } = 30;

    [Range(22.0, 34.0, ErrorMessage = "Enter an arrow length from 22 to 34 inches."), Display(Name = "Arrow length in inches")]
    public double ArrowLength { get; set; } = 29;

    [Range(50.0, 300.0, ErrorMessage = "Enter a point weight from 50 to 300 grains."), Display(Name = "Point weight in grains")]
    public double PointWeight { get; set; } = 100;
}

public record ArrowMatch(Product Product, ProductVariant? Option, int Spine);

public record ArrowFinderPage(ArrowFinderForm Form, int? Spine, IReadOnlyList<ArrowMatch> Matches);

public class RoundForm
{
    [Required(ErrorMessage = "Give the session a name."), StringLength(60)]
    public string Name { get; set; } = "Practice";

    [Display(Name = "Date")]
    public DateOnly Day { get; set; }

    [Range(5, 100, ErrorMessage = "Enter a distance from 5 to 100 meters."), Display(Name = "Distance in meters")]
    public int Distance { get; set; } = 18;

    [AllowedValues(40, 60, 80, 122, ErrorMessage = "Choose a target face."), Display(Name = "Target face")]
    public int FaceSize { get; set; } = 40;

    [Range(1, 12, ErrorMessage = "Enter 1 to 12 arrows."), Display(Name = "Arrows per end")]
    public int ArrowsPerEnd { get; set; } = 3;

    [Range(1, 24, ErrorMessage = "Enter 1 to 24 ends."), Display(Name = "Number of ends")]
    public int EndCount { get; set; } = 10;

    public ScoreRound ToRound(string userId) => new()
    {
        UserId = userId,
        Name = Name.Trim(),
        Day = Day,
        Distance = Distance,
        FaceSize = FaceSize,
        ArrowsPerEnd = ArrowsPerEnd,
        EndCount = EndCount,
    };
}

/// <param name="CurrentEnd">The end being entered, or 0 when the round is finished.</param>
public record RoundPage(ScoreRound Round, RoundSummary Summary, int CurrentEnd);

public static class EndForm
{
    /// <summary>
    /// Reads the form of one end. A position such as "0.12,-0.4" decides the score when there is one, so the
    /// two can never disagree. Null when a score is missing or unreadable.
    /// </summary>
    public static IReadOnlyList<ScoreArrow>? Read(IReadOnlyList<string?> scores, IReadOnlyList<string?> positions)
    {
        var arrows = new List<ScoreArrow>();
        for (var i = 0; i < scores.Count; i++)
        {
            if (ReadPosition(positions.ElementAtOrDefault(i)) is var (x, y))
            {
                var (score, isX) = ScoreService.ScoreAt(x, y);
                arrows.Add(new ScoreArrow { Score = score, IsX = isX, X = x, Y = y });
            }
            else if (ScoreService.Parse(scores[i]) is var (written, inner))
            {
                arrows.Add(new ScoreArrow { Score = written, IsX = inner });
            }
            else
            {
                return null;
            }
        }

        return arrows;
    }

    private static (double X, double Y)? ReadPosition(string? text)
    {
        var parts = (text ?? "").Split(',');
        return parts.Length == 2
               && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
               && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
               && Math.Abs(x) <= 1.5 && Math.Abs(y) <= 1.5
            ? (x, y)
            : null;
    }
}

public class BookingForm
{
    [Required]
    public WorkshopService? Service { get; set; }

    /// <summary>Like "2026-06-04 14".</summary>
    [Required]
    public string Slot { get; set; } = "";

    [StringLength(500)]
    public string? Notes { get; set; }

    public (DateOnly Day, int Hour)? ReadSlot() =>
        Slot.Split(' ') is [var day, var hour]
        && DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
        && int.TryParse(hour, out var h) ? (d, h) : null;
}

public record WorkshopPage(WorkshopService? Service, IReadOnlyList<BookingDay> Days, IReadOnlyList<Booking> Upcoming);
