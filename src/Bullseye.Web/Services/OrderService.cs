using System.Security.Cryptography;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

public enum CheckoutError
{
    None,
    EmptyCart,
    ItemUnavailable,
    TotalChanged,
    InsufficientFunds,
}

public record CheckoutResult(Order? Order, CheckoutError Error = CheckoutError.None, string? Message = null);

public class OrderService(
    ApplicationDbContext db, CartPricing pricing, WalletService wallets, StockService stock, IOrderEmails emails)
{
    public const int PageSize = 10;

    // No 0/O or 1/I/L, so a number can be read over the phone.
    private const string OrderNumberAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    /// <summary>
    /// Turns the user's cart into an order. <paramref name="expectedTotal"/> is the total the customer
    /// saw; if prices moved since, nothing is placed and they are asked to review the new total.
    /// </summary>
    public async Task<CheckoutResult> PlaceOrderAsync(
        string userId, string email, ShippingAddress address, decimal expectedTotal, CancellationToken ct = default)
    {
        await wallets.GetBalanceAsync(userId, ct); // Opens the wallet of a customer who never looked at it.

        // Every early return below disposes the transaction uncommitted, which rolls it back.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // One checkout or sign-in merge at a time per cart. A second submit of the same cart waits here
        // and then finds it empty, so a double click cannot create two orders.
        await db.Carts.Where(c => c.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.UpdatedAt, DateTime.UtcNow), ct);

        var code = await db.Carts.AsNoTracking().Where(c => c.UserId == userId).Select(c => c.DiscountCode).FirstOrDefaultAsync(ct);
        var items = await db.CartItems.AsNoTracking()
            .Include(i => i.Product)
            .Include(i => i.Variant)
            .Where(i => db.Carts.Any(c => c.Id == i.CartId && c.UserId == userId))
            .OrderBy(i => i.ProductId).ThenBy(i => i.VariantId) // Consistent lock order, so parallel checkouts cannot deadlock.
            .ToListAsync(ct);

        if (items.Count == 0)
        {
            return new CheckoutResult(null, CheckoutError.EmptyCart, "Your cart is empty.");
        }

        foreach (var item in items)
        {
            // With the quantity as a condition, a change made in another tab since the read is not lost.
            if (await db.CartItems.Where(i => i.Id == item.Id && i.Quantity == item.Quantity).ExecuteDeleteAsync(ct) == 0)
            {
                return new CheckoutResult(null, CheckoutError.ItemUnavailable,
                    "Your cart changed while you were checking out. Review it and try again.");
            }

            // Price, options and stock may all have been edited since the read above.
            if (!await stock.TryTakeAsync(item, ct))
            {
                return new CheckoutResult(null, CheckoutError.ItemUnavailable,
                    $"{item.Product.Name} changed while you were checking out. Review your cart and try again.");
            }
        }

        var lines = items.Select(i => new CartLine(i.Product, i.Quantity, i.Variant)).ToList();
        var (totals, _) = await pricing.PriceAsync(lines, code, userId, ct);
        if (totals.Total != expectedTotal)
        {
            return new CheckoutResult(null, CheckoutError.TotalChanged,
                "Your order total has changed. Check the new total, then place your order again.");
        }

        var orderNumber = NewOrderNumber();
        if (!await wallets.PayAsync(userId, totals.Total, orderNumber, ct))
        {
            return new CheckoutResult(null, CheckoutError.InsufficientFunds,
                $"You do not have enough {StoreCurrency.Name} for this order. Add funds, then place it again.");
        }

        var order = new Order
        {
            OrderNumber = orderNumber,
            UserId = userId,
            Email = email,
            ShippingAddress = address,
            Subtotal = totals.Subtotal,
            BundleDiscount = totals.BundleDiscount,
            CodeDiscount = totals.CodeDiscount,
            DiscountCode = totals.Code,
            Shipping = totals.Shipping,
            Tax = totals.Tax,
            Total = totals.Total,
            AmountPaid = totals.Total,
        };
        order.Items.AddRange(lines.Select(l => new OrderItem
        {
            ProductId = l.Product.Id,
            ProductName = l.Product.Name,
            VariantId = l.Variant?.Id,
            VariantName = l.Variant?.Name,
            UnitPrice = l.UnitPrice,
            Quantity = l.Quantity,
        }));
        order.Events.Add(new OrderEvent { Status = OrderStatus.Pending, At = order.PlacedAt });

        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        await db.Carts.Where(c => c.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.DiscountCodeId, (int?)null), ct);
        await SendEmailAsync(order, ct);
        await transaction.CommitAsync(ct);
        return new CheckoutResult(order);
    }

    public static string NewOrderNumber() => $"BE-{RandomNumberGenerator.GetString(OrderNumberAlphabet, 10)}";

    /// <summary>Where the customer's latest order went, to fill in the next checkout.</summary>
    public Task<ShippingAddress?> GetLastAddressAsync(string userId, CancellationToken ct = default) =>
        db.Orders.AsNoTracking().Where(o => o.UserId == userId)
            .OrderByDescending(o => o.PlacedAt).Select(o => o.ShippingAddress).FirstOrDefaultAsync(ct);

    public async Task<PagedResult<Order>> GetForUserAsync(string userId, int page = 1, CancellationToken ct = default)
    {
        var orders = db.Orders.AsNoTracking().Where(o => o.UserId == userId);
        var total = await orders.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)));
        var items = await orders.Include(o => o.Items).ThenInclude(i => i.Product)
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new PagedResult<Order>(items, page, PageSize, total);
    }

    public Task<Order?> FindForUserAsync(string userId, string orderNumber, CancellationToken ct = default) =>
        WithNumber(orderNumber).FirstOrDefaultAsync(o => o.UserId == userId, ct);

    /// <summary>Unscoped lookup, for admins only.</summary>
    public Task<Order?> FindAnyAsync(string orderNumber, CancellationToken ct = default) =>
        WithNumber(orderNumber).FirstOrDefaultAsync(ct);

    /// <summary>A customer can cancel their own order until the shop starts processing it.</summary>
    public async Task<bool> CancelByCustomerAsync(string userId, string orderNumber, CancellationToken ct = default)
    {
        var order = await FindForUserAsync(userId, orderNumber, ct);
        return order is { Status: OrderStatus.Pending }
               && await ChangeStatusAsync(order, OrderStatus.Cancelled, ct);
    }

    public async Task<bool> ChangeStatusAsync(Order order, OrderStatus to, CancellationToken ct = default)
    {
        if (!OrderStatusRules.CanTransition(order.Status, to))
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Conditional on the status we read: of two parallel cancels only one proceeds to restock.
        var from = order.Status;
        var now = DateTime.UtcNow;
        var tracking = to == OrderStatus.Shipped ? NewTrackingNumber() : order.TrackingNumber;
        var delivered = to == OrderStatus.Delivered ? now : order.DeliveredAt;
        var changed = await db.Orders
            .Where(o => o.Id == order.Id && o.Status == from)
            .ExecuteUpdateAsync(set => set
                .SetProperty(o => o.Status, to)
                .SetProperty(o => o.TrackingNumber, tracking)
                .SetProperty(o => o.DeliveredAt, delivered)
                .SetProperty(o => o.UpdatedAt, now), ct);
        if (changed == 0)
        {
            return false;
        }

        if (to == OrderStatus.Cancelled)
        {
            foreach (var item in order.Items.OrderBy(i => i.ProductId))
            {
                await stock.PutBackAsync(item.ProductId, item.VariantId, item.Quantity, ct);
            }

            if (order.AmountPaid > 0)
            {
                await wallets.RefundAsync(order.UserId, order.AmountPaid, order.OrderNumber, ct);
            }
        }

        db.OrderEvents.Add(new OrderEvent { OrderId = order.Id, Status = to, At = now });
        await db.SaveChangesAsync(ct);
        (order.Status, order.TrackingNumber, order.DeliveredAt, order.UpdatedAt) = (to, tracking, delivered, now);
        await SendEmailAsync(order, ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    /// <summary>Puts what an earlier order held back in the cart. Returns the names of what could not be added.</summary>
    public static async Task<IReadOnlyList<string>> BuyAgainAsync(Order order, CartOwner owner, CartService carts, CancellationToken ct)
    {
        var missing = new List<string>();
        foreach (var item in order.Items)
        {
            var quantity = Math.Min(item.Quantity, Cart.MaxQuantityPerLine);
            if (!(await carts.AddAsync(owner, item.ProductId, quantity, item.VariantId, ct)).Succeeded)
            {
                missing.Add(item.FullName);
            }
        }

        return missing;
    }

    private async Task SendEmailAsync(Order order, CancellationToken ct) =>
        await emails.SendAsync(order, await db.Users.AsNoTracking().SingleAsync(u => u.Id == order.UserId, ct));

    private static string NewTrackingNumber() => $"DEMO{RandomNumberGenerator.GetString("0123456789", 12)}";

    private IQueryable<Order> WithNumber(string orderNumber)
    {
        // Numbers are stored in upper case, but generated URLs are lower case and people type either.
        var normalized = orderNumber.ToUpperInvariant();
        return db.Orders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .Include(o => o.Events)
            .Include(o => o.User)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .Where(o => o.OrderNumber == normalized);
    }
}
