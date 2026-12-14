using Bullseye.Web.Options;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Bullseye.Web.Services.Email;

public interface IMailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

public class SmtpTransport(IOptions<EmailOptions> options) : IMailTransport
{
    private readonly EmailOptions _options = options.Value;

    /// <summary>Errors that would be the same next time: a bad address or an outright rejection.</summary>
    public static bool IsPermanent(Exception error) =>
        error is ParseException or NotSupportedException || error is SmtpCommandException { StatusCode: >= (SmtpStatusCode)500 };

    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        using var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();

        using var client = new SmtpClient { Timeout = 15_000 };
        await client.ConnectAsync(_options.Host, _options.Port, _options.Security switch
        {
            EmailSecurity.StartTls => SecureSocketOptions.StartTls,
            EmailSecurity.Tls => SecureSocketOptions.SslOnConnect,
            _ => SecureSocketOptions.None,
        }, ct);
        if (!string.IsNullOrEmpty(_options.UserName))
        {
            await client.AuthenticateAsync(_options.UserName, _options.Password ?? "", ct);
        }

        await client.SendAsync(mime, ct);
        await client.DisconnectAsync(true, ct);
    }
}
