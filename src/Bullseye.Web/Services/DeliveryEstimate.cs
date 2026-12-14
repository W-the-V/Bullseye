using Bullseye.Web.Options;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Services;

/// <summary>When an order should arrive: in three to five working days, or within minutes when the demo moves orders along by itself.</summary>
public class DeliveryEstimate(IOptions<FulfillmentOptions> options)
{
    public bool IsAutomatic => options.Value.Automatic;

    public int Minutes => options.Value.PackAfterMinutes + options.Value.ShipAfterMinutes + options.Value.DeliverAfterMinutes;

    /// <summary>For after "Arrives".</summary>
    public string Describe(DateTime ordered)
    {
        if (IsAutomatic)
        {
            return $"about {Minutes} minutes after you order, because this is a demo";
        }

        var day = DateOnly.FromDateTime(ordered);
        var (from, to) = (AddWorkingDays(day, 3), AddWorkingDays(day, 5));
        return from.Month == to.Month ? $"{from:MMMM d} to {to.Day}" : $"{from:MMMM d} to {to:MMMM d}";
    }

    public static DateOnly AddWorkingDays(DateOnly day, int count)
    {
        while (count > 0)
        {
            day = day.AddDays(1);
            count -= day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0 : 1;
        }

        return day;
    }
}
