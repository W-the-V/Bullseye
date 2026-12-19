using Bullseye.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services.Email;

/// <summary>Sends what is due in the outbox.</summary>
public class EmailDelivery(ApplicationDbContext db, IMailTransport transport, ILogger<EmailDelivery> logger)
{
    private const int BatchSize = 20;

    /// <summary>A message taken by a process that then dies is tried again after this long.</summary>
    private static readonly TimeSpan ClaimTime = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30), TimeSpan.FromHours(2),
    ];

    public async Task DeliverDueAsync(DateTime now, CancellationToken ct)
    {
        var due = await db.OutboxEmails.AsNoTracking().Where(e => e.NextAttemptAt <= now)
            .OrderBy(e => e.NextAttemptAt).Take(BatchSize).ToListAsync(ct);
        foreach (var email in due)
        {
            // Claims the message, so a second server does not send it as well.
            var row = db.OutboxEmails.Where(e => e.Id == email.Id);
            if (await row.Where(e => e.Attempts == email.Attempts).ExecuteUpdateAsync(set => set
                    .SetProperty(e => e.Attempts, e => e.Attempts + 1)
                    .SetProperty(e => e.NextAttemptAt, now + ClaimTime), ct) == 0)
            {
                continue;
            }

            try
            {
                await transport.SendAsync(new EmailMessage(email.To, email.Subject, email.HtmlBody, email.TextBody), ct);
                await row.ExecuteDeleteAsync(CancellationToken.None);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // The body is never logged: it can contain a password-reset link.
                DateTime? retryAt = SmtpTransport.IsPermanent(ex) || email.Attempts >= RetryDelays.Length
                    ? null
                    : now + RetryDelays[email.Attempts];
                logger.LogError(ex, "Sending \"{Subject}\" failed on attempt {Attempt}; {Outcome}",
                    email.Subject, email.Attempts + 1, retryAt is null ? "giving up" : "will retry");
                await row.ExecuteUpdateAsync(set => set.SetProperty(e => e.NextAttemptAt, retryAt), ct);
            }
        }
    }
}

public class EmailWorker(IServiceScopeFactory scopes, ILogger<EmailWorker> logger) : BackgroundService
{
    /// <summary>
    /// Once a minute, so a database that pauses when idle (such as a serverless one) can pause.
    /// An email waits at most this long before it is sent.
    /// </summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<EmailDelivery>().DeliverDueAsync(DateTime.UtcNow, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reading the email outbox failed; it will be read again shortly");
            }
        }
    }
}
