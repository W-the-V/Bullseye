using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public class DeliveryEstimateTests
{
    [Theory]
    [InlineData("2026-12-07", 3, "2026-12-10")] // Monday to Thursday.
    [InlineData("2026-12-11", 1, "2026-12-14")] // Friday to Monday.
    [InlineData("2026-12-12", 5, "2026-12-18")] // From a Saturday.
    public void Weekends_do_not_count(string from, int days, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), DeliveryEstimate.AddWorkingDays(DateOnly.Parse(from), days));
}
