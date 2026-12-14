using Bullseye.Web.Options;
using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public class PricingCalculatorTests
{
    private static PricingCalculator Create(decimal taxRate = 0.07m) => new(Microsoft.Extensions.Options.Options.Create(
        new ShopOptions { FlatShippingRate = 9.95m, FreeShippingThreshold = 150m, TaxRate = taxRate }));

    [Theory]
    [InlineData(149.99, 9.95)]
    [InlineData(150.00, 0)]
    [InlineData(500.00, 0)]
    public void Shipping_is_free_from_the_threshold(decimal subtotal, decimal expected) =>
        Assert.Equal(expected, Create().Calculate(subtotal).Shipping);

    [Fact]
    public void Empty_cart_costs_nothing() => Assert.Equal(0, Create().Calculate(0).Total);

    [Fact]
    public void Half_cents_of_tax_round_up() =>
        // 12.50 × 5% = 0.625, which banker's rounding would turn into 0.62.
        Assert.Equal(0.63m, Create(0.05m).Calculate(12.50m).Tax);

    [Fact]
    public void Total_adds_subtotal_shipping_and_tax() =>
        Assert.Equal(100m + 9.95m + 7m, Create().Calculate(100m).Total);
}
