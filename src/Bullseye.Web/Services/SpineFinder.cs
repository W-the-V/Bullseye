using Bullseye.Web.Domain;

namespace Bullseye.Web.Services;

public enum SpineMatch
{
    Unknown,
    Good,
    TooWeak,
    TooStiff,
}

/// <summary>
/// Which arrow stiffness suits a bow. An arrow bends around the bow as it is shot: too weak or too stiff
/// and it flies off to one side. A rule of thumb for a starting point, not a maker's chart.
/// </summary>
public static class SpineFinder
{
    /// <summary>From this effective weight upward, in pounds, use this spine.</summary>
    private static readonly (double From, int Spine)[] Chart =
        [(0, 1000), (20, 900), (25, 800), (30, 700), (35, 600), (40, 500), (50, 400), (62, 340), (75, 300)];

    /// <param name="drawWeight">At the archer's own draw length, in pounds.</param>
    /// <param name="arrowLength">In inches.</param>
    /// <param name="pointWeight">In grains.</param>
    public static int Recommend(double drawWeight, double arrowLength, double pointWeight)
    {
        // A longer shaft or a heavier point makes an arrow bend more, as a stronger bow would.
        var effective = drawWeight + (arrowLength - 29) * 4 + (pointWeight - 100) / 25 * 3;
        return Chart.Last(row => row.From == 0 || effective >= row.From).Spine;
    }

    public static SpineMatch Compare(int? spine, int recommended)
    {
        if (spine is null)
        {
            return SpineMatch.Unknown;
        }

        var ratio = spine.Value / (double)recommended;
        return ratio > 1.26 ? SpineMatch.TooWeak : ratio < 0.79 ? SpineMatch.TooStiff : SpineMatch.Good;
    }

    /// <summary>
    /// Reasons not to shoot this arrow from this bow, most serious first. Bows can break when an arrow is
    /// too light to take up their energy.
    /// </summary>
    public const string NotSafe = "Not safe";

    public static IReadOnlyList<string> Warnings(
        BowStyle style, double drawWeight, double drawLength, ArrowSpec arrow, int? spine)
    {
        var warnings = new List<string>();
        if (arrow.MaxDrawWeight < drawWeight)
        {
            warnings.Add($"{NotSafe}: these arrows are made for bows up to {arrow.MaxDrawWeight} lb.");
        }

        if (arrow.Mass < drawWeight * 5)
        {
            warnings.Add($"{NotSafe}: this bow needs an arrow of at least {drawWeight * 5:0} grains, and this one weighs {arrow.Mass:0}.");
        }

        var recommended = Recommend(drawWeight, drawLength + 1, 100);
        switch (Compare(spine, recommended))
        {
            case SpineMatch.TooWeak:
                warnings.Add($"These arrows bend too much for this bow. Look for a spine around {recommended}.");
                break;
            case SpineMatch.TooStiff:
                warnings.Add($"These arrows are too stiff for this bow. Look for a spine around {recommended}.");
                break;
        }

        return warnings;
    }
}
