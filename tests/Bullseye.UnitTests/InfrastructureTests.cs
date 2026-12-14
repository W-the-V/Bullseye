using System.Net;
using System.Net.Sockets;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services.Email;
using MailKit.Net.Smtp;
using MimeKit;

namespace Bullseye.UnitTests;

public class InfrastructureTests
{
    [Fact]
    public void Csv_quotes_text_and_disarms_formulas()
    {
        var text = System.Text.Encoding.UTF8.GetString(Csv.Write(["A", "B", "C"], [["=1+1", "a \"b\", c", -2.5m]]));

        Assert.Equal("\uFEFFA,B,C\r\n'=1+1,\"a \"\"b\"\", c\",-2.5\r\n", text);
    }

    [Fact]
    public void Rate_limits_group_an_ipv6_network_and_keep_ipv4_addresses_apart()
    {
        static string Key(string address) => RateLimitPolicies.ClientKey(IPAddress.Parse(address));

        Assert.Equal(Key("2001:db8:1:2::1"), Key("2001:db8:1:2:ffff::9"));
        Assert.NotEqual(Key("2001:db8:1:2::1"), Key("2001:db8:1:3::1"));
        Assert.NotEqual(Key("203.0.113.1"), Key("203.0.113.2"));
        Assert.Equal(Key("203.0.113.1"), Key("::ffff:203.0.113.1"));
    }

    [Theory]
    [InlineData("robin@example.com", true)]
    [InlineData("o'brien+shop@example.co.uk", true)]
    [InlineData("x@-..", false)]
    [InlineData("Robin <robin@example.com>", false)]
    public void Only_deliverable_addresses_are_accepted(string address, bool valid) =>
        Assert.Equal(valid, new DeliverableEmailAttribute().IsValid(address));

    [Fact]
    public void Only_temporary_email_errors_are_retried()
    {
        static SmtpCommandException Smtp(SmtpStatusCode code) => new(SmtpErrorCode.RecipientNotAccepted, code, "x");

        Assert.True(SmtpTransport.IsPermanent(new ParseException("x", 0, 0)));
        Assert.True(SmtpTransport.IsPermanent(Smtp(SmtpStatusCode.MailboxUnavailable)));
        Assert.False(SmtpTransport.IsPermanent(Smtp(SmtpStatusCode.MailboxBusy)));
        Assert.False(SmtpTransport.IsPermanent(new SocketException()));
    }
}
