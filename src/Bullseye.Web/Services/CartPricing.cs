using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

/// <summary>Prices a cart the same way on the cart page and at checkout: lines, packages, then the code.</summary>
public class CartPricing(ApplicationDbContext db, PricingCalculator calculator)
{
    /// <summary>A code that cannot be used is left out of the totals, with the reason in CodeProblem.</summary>
    public async Task<(OrderTotals Totals, string? CodeProblem)> PriceAsync(
        IReadOnlyCollection<CartLine> lines, DiscountCode? code, string? userId, CancellationToken ct)
    {
        var productIds = lines.Select(l => l.Product.Id).Distinct().ToList();
        var bundles = productIds.Count < 2
            ? []
            : await db.Bundles.AsNoTracking().Include(b => b.Items)
                .Where(b => b.IsActive && b.Items.All(i => productIds.Contains(i.ProductId)))
                .ToListAsync(ct);

        var subtotal = lines.Sum(l => l.LineTotal);
        var bundleDiscount = PricingCalculator.BundleDiscount(lines, bundles);
        var problem = code is null ? null : await FindProblemAsync(code, subtotal - bundleDiscount, userId, ct);
        return (calculator.Calculate(subtotal, bundleDiscount, problem is null ? code : null), problem);
    }

    private async Task<string?> FindProblemAsync(DiscountCode code, decimal goods, string? userId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (!code.IsActive || code.StartsAt > now || code.EndsAt <= now)
        {
            return $"The code {code.Code} is not valid at the moment.";
        }

        if (goods < code.MinimumSubtotal)
        {
            return $"The code {code.Code} works on orders over {StoreCurrency.Format(code.MinimumSubtotal)}.";
        }

        if (userId is null || code.UsesPerCustomer is not { } limit)
        {
            return null;
        }

        // By address as well, because every visit as a guest is a new customer. At checkout the cart is
        // locked, so a customer cannot pass this check twice at the same moment.
        var address = (await db.Users.Where(u => u.Id == userId).Select(u => u.IsGuest ? u.ContactEmail : u.Email).FirstOrDefaultAsync(ct))?.ToLowerInvariant();
        return await db.Orders.CountAsync(o => (o.UserId == userId || o.Email.ToLower() == address) && o.DiscountCode == code.Code
                                               && o.Status != OrderStatus.Cancelled, ct) >= limit
            ? $"You have already used the code {code.Code}."
            : null;
    }
}
