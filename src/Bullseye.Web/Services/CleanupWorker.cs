using Bullseye.Web.Data;
using Bullseye.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Services;

/// <summary>Every hour, deletes expired demo accounts, guests who never ordered, visitors' carts whose cookie has expired, and emails that could not be sent.</summary>
public class CleanupWorker(
    IServiceScopeFactory scopes, IOptions<DemoOptions> demo, ILogger<CleanupWorker> logger) : BackgroundService
{
    public static readonly TimeSpan AnonymousCartLifetime = TimeSpan.FromDays(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var now = DateTime.UtcNow;
                var cutoff = now - AnonymousCartLifetime;
                var carts = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Carts
                    .Where(c => c.UserId == null && c.UpdatedAt < cutoff)
                    .ExecuteDeleteAsync(stoppingToken);
                var demos = await scope.ServiceProvider.GetRequiredService<DemoService>()
                    .DeleteCreatedBeforeAsync(demo.Value.Enabled ? now - DemoService.Lifetime : now, stoppingToken);
                await scope.ServiceProvider.GetRequiredService<GuestService>()
                    .DeleteUnusedAsync(now - GuestService.UnusedLifetime, stoppingToken);
                await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxEmails
                    .Where(e => e.NextAttemptAt == null && e.CreatedAt < cutoff) // Given up on.
                    .ExecuteDeleteAsync(stoppingToken);
                if (carts + demos > 0)
                {
                    logger.LogInformation("Removed {Carts} expired carts and {Demos} demo accounts", carts, demos);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Cleanup failed; it will run again at the next interval");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
