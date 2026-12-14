using Bullseye.Web.Data;
using Bullseye.Web.Domain;

namespace Bullseye.Web.Services.Email;

public record EmailMessage(string To, string Subject, string HtmlBody, string TextBody)
{
    /// <summary>Sample and demo accounts use .invalid addresses, which can never receive mail.</summary>
    public static bool IsUndeliverable(string address) => address.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase);

    /// <summary>Demo visitors read theirs on a page of the site instead.</summary>
    public static bool IsForDemo(string address) => IsUndeliverable(address) && address.StartsWith(SeedDemo.AddressPrefix, StringComparison.Ordinal);
}

public interface IEmailQueue
{
    /// <summary>Hands the message to the background worker. Inside a transaction it is only sent if that commits.</summary>
    Task EnqueueAsync(EmailMessage message);
}

/// <summary>
/// Stores outgoing mail in the database, so a restart or a mail server that is down loses nothing.
/// Besides that, it keeps SMTP latency out of requests.
/// </summary>
public class EmailOutbox(ApplicationDbContext db) : IEmailQueue
{
    public async Task EnqueueAsync(EmailMessage message)
    {
        var isDemo = EmailMessage.IsForDemo(message.To);
        if (EmailMessage.IsUndeliverable(message.To) && !isDemo)
        {
            return;
        }

        db.OutboxEmails.Add(new OutboxEmail
        {
            To = message.To,
            Subject = message.Subject,
            HtmlBody = message.HtmlBody,
            TextBody = message.TextBody,
            NextAttemptAt = isDemo ? null : DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }
}
