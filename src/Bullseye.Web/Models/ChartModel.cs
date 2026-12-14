namespace Bullseye.Web.Models;

/// <param name="Text">What to show when the point is hovered or focused, such as "Jun 1: $420.00".</param>
public record ChartPoint(string Label, double Value, string Text);

/// <summary>One series, drawn on the server as SVG. Put a table with the same numbers next to it.</summary>
public record ChartModel(string Title, IReadOnlyList<ChartPoint> Points, bool IsLine, Func<double, string> Format, double? Max = null)
{
    public const int Width = 720, Height = 240, Left = 72, Right = 12, Top = 30, Bottom = 28;

    /// <summary>The top of the axis: 1, 2, 2.5 or 5 times a power of ten.</summary>
    public double AxisTop => Max ?? Nice(Points.Count == 0 ? 0 : Points.Max(p => p.Value));

    public double Step => (Width - Left - Right) / (double)Math.Max(1, Points.Count);
    public double X(int index) => Math.Round(Left + Step * (index + 0.5), 1);
    public double Y(double value) => Math.Round(Height - Bottom - value / AxisTop * (Height - Top - Bottom), 1);

    public static double Nice(double value)
    {
        if (value <= 0)
        {
            return 1;
        }

        var power = Math.Pow(10, Math.Floor(Math.Log10(value)));
        return new[] { 1, 2, 2.5, 5, 10 }.First(f => f * power >= value) * power;
    }
}
