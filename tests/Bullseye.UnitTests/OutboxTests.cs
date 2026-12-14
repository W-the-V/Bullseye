using Bullseye.Web.Services.Email;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;

namespace Bullseye.UnitTests;

public sealed class OutboxTests : IDisposable
{
    private static readonly EmailMessage Message = new("robin@example.com", "Hello", "<p>Hi</p>", "Hi");

    private readonly TestDatabase _db = new();
    private readonly FakeTransport _transport = new();

    public void Dispose() => _db.Dispose();

    private Task DeliverAsync(int minutes = 0) =>
        new EmailDelivery(_db.CreateContext(), _transport, NullLogger<EmailDelivery>.Instance)
            .DeliverDueAsync(DateTime.UtcNow.AddMinutes(minutes), default);

    private int Waiting() => _db.Query(db => db.OutboxEmails.Count());

    [Fact]
    public async Task A_sent_message_leaves_the_outbox()
    {
        await new EmailOutbox(_db.CreateContext()).EnqueueAsync(Message);

        await DeliverAsync();
        await DeliverAsync(60);

        Assert.Equal([Message], _transport.Sent);
        Assert.Equal(0, Waiting());
    }

    [Fact]
    public async Task A_mail_server_that_is_down_is_tried_again_later()
    {
        await new EmailOutbox(_db.CreateContext()).EnqueueAsync(Message);
        _transport.Failure = new IOException();
        await DeliverAsync();
        _transport.Failure = null;

        await DeliverAsync(); // Too soon.
        Assert.Empty(_transport.Sent);
        await DeliverAsync(1);

        Assert.Single(_transport.Sent);
    }

    [Fact]
    public async Task A_refused_address_is_given_up_on()
    {
        await new EmailOutbox(_db.CreateContext()).EnqueueAsync(Message);
        _transport.Failure = new ParseException("x", 0, 0);

        await DeliverAsync();
        _transport.Failure = null;
        await DeliverAsync(6000);

        Assert.Empty(_transport.Sent);
        Assert.Equal(1, Waiting()); // Kept, so someone can find out what went wrong.
    }

    [Fact]
    public async Task Sample_accounts_get_no_mail()
    {
        await new EmailOutbox(_db.CreateContext()).EnqueueAsync(Message with { To = "reviewer1@sample.invalid" });

        Assert.Equal(0, Waiting());
    }

    private sealed class FakeTransport : IMailTransport
    {
        public List<EmailMessage> Sent { get; } = [];
        public Exception? Failure { get; set; }

        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}
