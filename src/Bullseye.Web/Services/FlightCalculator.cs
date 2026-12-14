using Bullseye.Web.Domain;

namespace Bullseye.Web.Services;

/// <param name="DrawWeight">In pounds, at 28 inches of draw, or the peak weight of a compound.</param>
/// <param name="BraceHeight">In inches.</param>
/// <param name="ArrowMass">In grains.</param>
/// <param name="ArrowDiameter">In millimeters.</param>
public record ShotSetup(BowStyle Style, double DrawWeight, double BraceHeight, double ArrowMass, double ArrowDiameter);

/// <summary>Distances in meters and times in seconds. X is toward the target and Y is up from the ground.</summary>
public record FlightPoint(double T, double X, double Y);

public record Drop(int Distance, double Centimeters, double Seconds);

/// <param name="LaunchSpeed">In meters per second.</param>
/// <param name="Energy">Of the arrow as it leaves the bow, in joules.</param>
/// <param name="Drops">How far the arrow falls below a level shot.</param>
/// <param name="Path">With the sight set for <paramref name="Distance"/> at full draw.</param>
public record Flight(
    double LaunchSpeed, double Energy, int Distance, double ArrivalSpeed,
    IReadOnlyList<Drop> Drops, IReadOnlyList<FlightPoint> Path);

/// <summary>
/// How an arrow leaves the bow and flies. The bow is a spring: part of its stored energy goes into the
/// arrow and the rest into moving its own limbs. From there gravity and air resistance take over.
/// The constants per style are tuned to typical published arrow speeds, so results are good for
/// comparing setups, not for setting a real sight.
/// </summary>
public static class FlightCalculator
{
    public const double LaunchHeight = 1.5;
    public const double TargetHeight = 1.3; // The center of an outdoor target face.
    public static readonly int[] Distances = [18, 50, 70];

    private const double Gravity = 9.81;
    private const double AirDensity = 1.204; // At 20 °C and sea level.
    private const double DragCoefficient = 2.0; // For a fletched arrow, by the area of its shaft.
    private const double NewtonsPerPound = 4.44822;
    private const double MetersPerInch = 0.0254;
    private const double KilogramsPerGrain = 6.479891e-5;
    private const double NominalDraw = 28;
    private const double GripToPivot = 1.75; // Draw length is measured to a point this far in front of the grip.
    private const double Step = 0.001;
    private const double SampleEvery = 0.01;

    /// <param name="StoredShare">Stored energy as a share of peak force times power stroke. A straight line gives one half.</param>
    /// <param name="Efficiency">What is left after friction inside the limbs.</param>
    /// <param name="MovingMass">The limbs and string, as if it were extra arrow mass, in kilograms.</param>
    private record Mechanics(double StoredShare, double Efficiency, double MovingMass);

    private static Mechanics For(BowStyle style) => style switch
    {
        BowStyle.Compound => new(0.80, 0.95, 0.0030),
        BowStyle.Horsebow => new(0.56, 0.88, 0.0052),
        BowStyle.Longbow => new(0.50, 0.85, 0.0060),
        _ => new(0.60, 0.90, 0.0045),
    };

    /// <summary>In meters per second.</summary>
    public static double LaunchSpeed(ShotSetup setup, double drawLength)
    {
        var (storedShare, efficiency, movingMass) = For(setup.Style);
        var stroke = drawLength - GripToPivot - setup.BraceHeight;
        if (stroke <= 0)
        {
            return 0;
        }

        // A compound reaches its peak weight at any draw length it is set to. Other bows keep getting
        // heavier as they are drawn, by about the same amount for each inch.
        var force = setup.Style == BowStyle.Compound
            ? setup.DrawWeight
            : setup.DrawWeight * stroke / (NominalDraw - GripToPivot - setup.BraceHeight);
        var stored = storedShare * force * NewtonsPerPound * stroke * MetersPerInch;
        return Math.Sqrt(2 * efficiency * stored / (setup.ArrowMass * KilogramsPerGrain + movingMass));
    }

    /// <param name="drawLength">The archer's full draw in inches. The sight is set for it.</param>
    /// <param name="pull">How much of the way to full draw the string was pulled, from 0 to 1.</param>
    public static Flight Calculate(ShotSetup setup, double drawLength, int distance, double pull = 1)
    {
        var fullSpeed = LaunchSpeed(setup, drawLength);
        var angle = SightAngle(setup, fullSpeed, distance);

        // Letting go early: the string has moved less far, and a spring stores energy by the square.
        var speed = fullSpeed * Math.Clamp(pull, 0, 1);
        var path = Fly(setup, speed, angle, distance);
        var last = path[^1];
        var previous = path.Count > 1 ? path[^2] : last;
        var arrival = last.T > previous.T
            ? Math.Sqrt(Math.Pow(last.X - previous.X, 2) + Math.Pow(last.Y - previous.Y, 2)) / (last.T - previous.T)
            : speed;

        var drops = Distances.Select(d =>
        {
            var end = Fly(setup, fullSpeed, 0, d, endless: true)[^1];
            return new Drop(d, (LaunchHeight - end.Y) * 100, end.T);
        }).ToList();
        return new Flight(speed, setup.ArrowMass * KilogramsPerGrain * speed * speed / 2, distance, arrival, drops, path);
    }

    /// <summary>The upward angle, in radians, that hits the center. The flattest one when there are two.</summary>
    private static double SightAngle(ShotSetup setup, double speed, int distance)
    {
        double low = -0.1, high = Math.PI / 4;
        if (HeightAt(high) < TargetHeight)
        {
            return high; // Out of range: the best this bow can do.
        }

        for (var i = 0; i < 40; i++)
        {
            var middle = (low + high) / 2;
            if (HeightAt(middle) < TargetHeight) { low = middle; } else { high = middle; }
        }

        return (low + high) / 2;

        double HeightAt(double angle) => Fly(setup, speed, angle, distance, endless: true) is var path && path[^1].X >= distance - 1e-6
            ? path[^1].Y
            : double.NegativeInfinity;
    }

    /// <summary>Stops at the target or, unless <paramref name="endless"/>, at the ground.</summary>
    private static List<FlightPoint> Fly(ShotSetup setup, double speed, double angle, int distance, bool endless = false)
    {
        var radius = setup.ArrowDiameter / 2000;
        var drag = AirDensity * DragCoefficient * Math.PI * radius * radius / 2 / (setup.ArrowMass * KilogramsPerGrain);
        double t = 0, x = 0, y = LaunchHeight, vx = speed * Math.Cos(angle), vy = speed * Math.Sin(angle);
        var path = new List<FlightPoint> { new(0, 0, y) };
        var nextSample = SampleEvery;

        while (t < 10)
        {
            // Midpoint method: the acceleration halfway through the step moves the arrow for all of it.
            var v = Math.Sqrt(vx * vx + vy * vy);
            var midX = vx - drag * v * vx * Step / 2;
            var midY = vy - (Gravity + drag * v * vy) * Step / 2;
            var mid = Math.Sqrt(midX * midX + midY * midY);
            var (nextX, nextY) = (x + midX * Step, y + midY * Step);

            var hitsTarget = nextX >= distance;
            var hitsGround = !endless && nextY <= 0;
            if (hitsTarget || hitsGround)
            {
                // The exact moment lies within this step.
                var part = Math.Min(hitsTarget ? (distance - x) / (nextX - x) : 1, hitsGround ? y / (y - nextY) : 1);
                path.Add(new(t + Step * part, x + (nextX - x) * part, y + (nextY - y) * part));
                return path;
            }

            (x, y) = (nextX, nextY);
            vx -= drag * mid * midX * Step;
            vy -= (Gravity + drag * mid * midY) * Step;
            t += Step;
            if (t >= nextSample)
            {
                path.Add(new(t, x, y));
                nextSample += SampleEvery;
            }
        }

        return path;
    }
}
