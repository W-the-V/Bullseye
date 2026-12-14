using Bullseye.Web.Domain;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using SkiaSharp;

namespace Bullseye.UnitTests;

public class ArcheryTests
{
    private static readonly ShotSetup Recurve = new(BowStyle.Recurve, 40, 8.5, 350, 5.5);

    [Theory]
    [InlineData(BowStyle.Recurve, 40, 8.5, 350, 28, 175, 200)]
    [InlineData(BowStyle.Compound, 70, 6.5, 350, 30, 315, 350)]
    [InlineData(BowStyle.Longbow, 45, 7.0, 500, 28, 145, 170)]
    public void Arrow_speeds_are_what_such_bows_reach(
        BowStyle style, double weight, double brace, double mass, double draw, double from, double to) =>
        Assert.InRange(FlightCalculator.LaunchSpeed(new(style, weight, brace, mass, 6), draw) * 3.28084, from, to);

    [Theory]
    [InlineData(18)]
    [InlineData(50)]
    [InlineData(70)]
    public void A_full_draw_hits_the_center_and_an_early_release_lands_lower(int distance)
    {
        var full = FlightCalculator.Calculate(Recurve, 28, distance);
        var early = FlightCalculator.Calculate(Recurve, 28, distance, 0.9);

        Assert.Equal(distance, full.Path[^1].X, 3);
        Assert.Equal(FlightCalculator.TargetHeight, full.Path[^1].Y, 3);
        Assert.True(early.Path[^1].X < distance || early.Path[^1].Y < full.Path[^1].Y);
        Assert.True(full.ArrivalSpeed < full.LaunchSpeed);
    }

    [Fact]
    public void A_heavier_arrow_is_slower_and_drops_more_but_carries_more_energy()
    {
        var light = FlightCalculator.Calculate(Recurve, 28, 50);
        var heavy = FlightCalculator.Calculate(Recurve with { ArrowMass = 500 }, 28, 50);

        Assert.True(heavy.LaunchSpeed < light.LaunchSpeed);
        Assert.True(heavy.Drops[1].Centimeters > light.Drops[1].Centimeters);
        Assert.True(heavy.Energy > light.Energy);
    }

    [Fact]
    public void Spine_gets_stiffer_with_weight_length_and_point()
    {
        Assert.Equal(700, SpineFinder.Recommend(30, 29, 100));
        Assert.Equal(400, SpineFinder.Recommend(50, 29, 100));
        Assert.True(SpineFinder.Recommend(40, 31, 100) < SpineFinder.Recommend(40, 28, 100));
        Assert.True(SpineFinder.Recommend(40, 29, 200) < SpineFinder.Recommend(40, 29, 100));
        Assert.Equal(SpineMatch.Good, SpineFinder.Compare(500, 500));
        Assert.Equal(SpineMatch.TooWeak, SpineFinder.Compare(900, 500));
        Assert.Equal(SpineMatch.TooStiff, SpineFinder.Compare(300, 500));
    }

    [Fact]
    public void Dangerous_combinations_are_named_first()
    {
        var youth = new ArrowSpec { Mass = 200, Diameter = 8, MaxDrawWeight = 15, Color = "#000000" };

        var warnings = SpineFinder.Warnings(BowStyle.Compound, 60, 28, youth, null);

        Assert.Equal(2, warnings.Count);
        Assert.All(warnings, w => Assert.StartsWith("Not safe", w));
    }

    [Theory]
    [InlineData(0, 0, 10, true)]
    [InlineData(0.07, 0, 10, false)]
    [InlineData(0, -0.15, 9, false)]
    [InlineData(0.99, 0, 1, false)]
    [InlineData(0.8, 0.8, 0, false)]
    public void The_spot_on_the_face_decides_the_score(double x, double y, int score, bool isX) =>
        Assert.Equal((score, isX), ScoreService.ScoreAt(x, y));

    [Fact]
    public void An_end_is_read_from_scores_or_positions_and_refused_when_unreadable()
    {
        var arrows = EndForm.Read(["1", "m", "X"], ["0.15,0", "", null])!;

        Assert.Equal([9, 0, 10], arrows.Select(a => a.Score)); // The position wins over the score.
        Assert.Null(EndForm.Read(["11"], []));
        Assert.Null(EndForm.Read([""], [""]));
        Assert.Null(EndForm.Read([null], ["NaN,NaN"]));
    }

    [Fact]
    public void Appointments_start_the_day_after_tomorrow_from_tuesday_to_saturday()
    {
        var friday = new DateOnly(2026, 6, 5);

        Assert.False(BookingService.IsOpen(friday.AddDays(1), friday)); // Too soon.
        Assert.False(BookingService.IsOpen(friday.AddDays(3), friday)); // Monday.
        Assert.True(BookingService.IsOpen(friday.AddDays(4), friday));
        Assert.False(BookingService.IsOpen(friday.AddDays(25), friday)); // Too far ahead.
    }

    [Fact]
    public void Photos_are_shrunk_and_encoded_again()
    {
        using var bitmap = new SKBitmap(3000, 1000);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        var photo = PhotoService.Convert(png.ToArray())!;

        Assert.Equal((1400, 466), (photo.Width, photo.Height));
        Assert.Equal("RIFF"u8.ToArray(), photo.Content.Bytes[..4]);
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>")]
    [InlineData("GIF89a")]
    [InlineData("")]
    public void Anything_that_is_not_a_photo_is_refused(string content) =>
        Assert.Null(PhotoService.Convert(System.Text.Encoding.UTF8.GetBytes(content)));
}
