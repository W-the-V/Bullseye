using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Services.Email;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

/// <summary>Returns of delivered items: asked for by the customer, decided by an admin, refunded to the balance.</summary>
public class ReturnService(
    ApplicationDbContext db, WalletService wallets, StockService stock, IOrderEmails emails)
{
    public static bool IsOpenFor(Order order, DateTime now) =>
        order.Status == OrderStatus.Delivered && order.DeliveredAt > now - ReturnRequest.Window
        && order.Items.Any(i => Returnable(order, i) > 0);

    /// <summary>How many of an item have not been returned or asked about yet. Needs the order's returns loaded.</summary>
    public static int Returnable(Order order, OrderItem item) =>
        item.Quantity - order.Returns.Where(r => r.Status != ReturnStatus.Declined)
            .SelectMany(r => r.Items).Where(i => i.OrderItemId == item.Id).Sum(i => i.Quantity);

    /// <summary>
    /// The share of what was paid for the goods, without shipping. Worked out from the running total of
    /// returned value, so that returning everything in parts refunds exactly the full amount.
    /// </summary>
    public static decimal Refund(Order order, decimal valueReturnedBefore, decimal valueNow)
    {
        var refundable = order.Total - order.Shipping;
        decimal UpTo(decimal value) => PricingCalculator.RoundMoney(refundable * value / order.Subtotal);
        return UpTo(valueReturnedBefore + valueNow) - UpTo(valueReturnedBefore);
    }

    /// <summary>Null when the request was stored, otherwise what is wrong with it.</summary>
    public async Task<string?> RequestAsync(
        string userId, string orderNumber, IReadOnlyDictionary<int, int> quantities, string reason)
    {
        var wanted = quantities.Where(q => q.Value > 0).ToList();
        if (wanted.Count == 0)
        {
            return "Choose at least one item to return.";
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await LoadLockedAsync(db.Orders.Where(o => o.OrderNumber == orderNumber && o.UserId == userId)) is not { } order
            || !IsOpenFor(order, DateTime.UtcNow))
        {
            return "This order can no longer be returned.";
        }

        var request = new ReturnRequest { OrderId = order.Id, Reason = reason };
        foreach (var (itemId, quantity) in wanted)
        {
            if (order.Items.FirstOrDefault(i => i.Id == itemId) is not { } item || quantity > Returnable(order, item))
            {
                return "You cannot return more than you received.";
            }

            request.Items.Add(new ReturnItem { OrderItemId = itemId, Quantity = quantity });
        }

        request.RefundAmount = Refund(order, ApprovedValue(order), Value(order, request));
        db.ReturnRequests.Add(request);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return null;
    }

    /// <summary>False when the request is gone or was decided before.</summary>
    public async Task<bool> DecideAsync(int requestId, bool approve, string? answer = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await LoadLockedAsync(db.Orders.Where(o => o.Returns.Any(r => r.Id == requestId))) is not { } order)
        {
            return false;
        }

        var request = order.Returns.Single(r => r.Id == requestId);
        if (request.Status != ReturnStatus.Requested)
        {
            return false;
        }

        var refund = approve ? Refund(order, ApprovedValue(order), Value(order, request)) : 0;
        var status = approve ? ReturnStatus.Approved : ReturnStatus.Declined;
        await db.ReturnRequests.Where(r => r.Id == requestId).ExecuteUpdateAsync(set => set
            .SetProperty(r => r.Status, status)
            .SetProperty(r => r.Answer, answer)
            .SetProperty(r => r.RefundAmount, refund)
            .SetProperty(r => r.DecidedAt, DateTime.UtcNow));
        var customer = await db.Users.AsNoTracking().SingleAsync(u => u.Id == order.UserId);
        if (approve)
        {
            // A demo account's sample orders are older than the account and never took stock.
            foreach (var (item, quantity) in request.Items
                         .Select(i => (Item: order.Items.Single(o => o.Id == i.OrderItemId), i.Quantity))
                         .Where(_ => order.PlacedAt >= customer.CreatedAt || !customer.IsDemo)
                         .OrderBy(i => i.Item.ProductId))
            {
                await stock.PutBackAsync(item.ProductId, item.VariantId, quantity, CancellationToken.None);
            }

            await db.Orders.Where(o => o.Id == order.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.AmountRefunded, o => o.AmountRefunded + refund));
            if (refund > 0)
            {
                await wallets.RefundAsync(order.UserId, refund, order.OrderNumber, CancellationToken.None);
            }
        }

        (request.Order, request.Status, request.RefundAmount, request.Answer) = (order, status, refund, answer);
        await emails.SendReturnDecidedAsync(request, customer);
        await transaction.CommitAsync();
        return true;
    }

    private static decimal ApprovedValue(Order order) =>
        order.Returns.Where(r => r.Status == ReturnStatus.Approved).Sum(r => Value(order, r));

    private static decimal Value(Order order, ReturnRequest request) =>
        request.Items.Sum(i => order.Items.Single(o => o.Id == i.OrderItemId).UnitPrice * i.Quantity);

    /// <summary>One change to an order's returns at a time, so nothing is returned or refunded twice.</summary>
    private async Task<Order?> LoadLockedAsync(IQueryable<Order> query)
    {
        await query.ExecuteUpdateAsync(set => set.SetProperty(o => o.UpdatedAt, o => o.UpdatedAt));
        return await query.AsNoTracking().AsSplitQuery()
            .Include(o => o.Items).Include(o => o.Returns).ThenInclude(r => r.Items).FirstOrDefaultAsync();
    }
}
