using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Services;

/// <summary>
/// Plays the part of the warehouse in a demo: orders get packed, shipped and delivered, and returns
/// approved, after a few minutes each. Off by default.
/// </summary>
public class FulfillmentService(
    ApplicationDbContext db, OrderService orders, ReturnService returns, IOptions<FulfillmentOptions> options,
    ILogger<FulfillmentService> logger)
{
    public async Task AdvanceAsync(DateTime now, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.Automatic)
        {
            return;
        }

        var steps = new[]
        {
            (From: OrderStatus.Pending, To: OrderStatus.Processing, Minutes: settings.PackAfterMinutes),
            (From: OrderStatus.Processing, To: OrderStatus.Shipped, Minutes: settings.ShipAfterMinutes),
            (From: OrderStatus.Shipped, To: OrderStatus.Delivered, Minutes: settings.DeliverAfterMinutes),
        };

        // Backwards, so that no order takes two steps in one run.
        foreach (var (from, to, minutes) in steps.Reverse())
        {
            var cutoff = now.AddMinutes(-minutes);
            var due = await db.Orders.AsNoTracking().Include(o => o.Items)
                .Where(o => o.Status == from && o.UpdatedAt < cutoff)
                .OrderBy(o => o.UpdatedAt).Take(50).ToListAsync(ct);
            foreach (var order in due)
            {
                await TryAsync(() => orders.ChangeStatusAsync(order, to, ct), $"order {order.OrderNumber}");
            }
        }

        var returnCutoff = now.AddMinutes(-settings.ApproveReturnsAfterMinutes);
        foreach (var id in await db.ReturnRequests
                     .Where(r => r.Status == ReturnStatus.Requested && r.CreatedAt < returnCutoff)
                     .OrderBy(r => r.Id).Select(r => r.Id).Take(50).ToListAsync(ct))
        {
            await TryAsync(() => returns.DecideAsync(id, approve: true), $"return {id}");
        }
    }

    /// <summary>One order that cannot move on must not hold up all the others.</summary>
    private async Task TryAsync(Func<Task> step, string what)
    {
        try
        {
            await step();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not move {What} on", what);
            db.ChangeTracker.Clear();
        }
    }
}

public class ShopWorker(IServiceScopeFactory scopes, ILogger<ShopWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunAsync<FulfillmentService>(s => s.AdvanceAsync(DateTime.UtcNow, stoppingToken));
            await RunAsync<BackInStockNotifier>(s => s.SendAsync(stoppingToken));
        }
    }

    private async Task RunAsync<T>(Func<T, Task> job) where T : notnull
    {
        try
        {
            using var scope = scopes.CreateScope();
            await job(scope.ServiceProvider.GetRequiredService<T>());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "{Job} failed; it will run again shortly", typeof(T).Name);
        }
    }
}
