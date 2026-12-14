using Bullseye.Web.Domain;
using Bullseye.Web.Options;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Services;

public record OrderTotals(
    decimal Subtotal, decimal Shipping, decimal Tax,
    decimal BundleDiscount = 0, decimal CodeDiscount = 0, string? Code = null)
{
    /// <summary>What the goods cost after discounts, before tax and shipping.</summary>
    public decimal Goods => Subtotal - BundleDiscount - CodeDiscount;

    public decimal Total => Goods + Shipping + Tax;
}

public class PricingCalculator(IOptions<ShopOptions> options)
{
    private readonly ShopOptions _store = options.Value;

    public decimal FreeShippingThreshold => _store.FreeShippingThreshold;

    public OrderTotals Calculate(decimal subtotal, decimal bundleDiscount = 0, DiscountCode? code = null)
    {
        if (subtotal <= 0)
        {
            return new OrderTotals(0, 0, 0);
        }

        var afterBundles = subtotal - bundleDiscount;
        var codeDiscount = code switch
        {
            { Percent: { } percent } => RoundMoney(afterBundles * percent / 100),
            { Amount: { } amount } => Math.Min(amount, afterBundles),
            _ => 0,
        };
        var goods = afterBundles - codeDiscount;
        var shipping = goods >= _store.FreeShippingThreshold ? 0 : _store.FlatShippingRate;
        return new OrderTotals(subtotal, shipping, RoundMoney(goods * _store.TaxRate), bundleDiscount, codeDiscount, code?.Code);
    }

    /// <summary>
    /// The discount for every complete set in the cart. An item counts toward one set only, and the most
    /// expensive option of a product is used first, which is best for the customer.
    /// </summary>
    public static decimal BundleDiscount(IEnumerable<CartLine> lines, IEnumerable<Bundle> bundles)
    {
        var units = lines
            .GroupBy(l => l.Product.Id)
            .ToDictionary(g => g.Key, g => new Queue<decimal>(
                g.SelectMany(l => Enumerable.Repeat(l.UnitPrice, l.Quantity)).OrderDescending()));

        var discount = 0m;
        foreach (var bundle in bundles.Where(b => b.Items.Count > 0).OrderByDescending(b => b.PercentOff).ThenBy(b => b.Id))
        {
            while (bundle.Items.All(i => units.TryGetValue(i.ProductId, out var left) && left.Count > 0))
            {
                discount += RoundMoney(bundle.Items.Sum(i => units[i.ProductId].Dequeue()) * bundle.PercentOff / 100);
            }
        }

        return discount;
    }

    public static decimal RoundMoney(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
