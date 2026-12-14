using System.ComponentModel.DataAnnotations;
using MimeKit;

namespace Bullseye.Web.Models;

/// <summary>
/// Accepts only addresses the mail library can send to; [EmailAddress] just looks for an "@". Nothing is ever
/// delivered to .invalid, which the sample accounts use.
/// </summary>
public class DeliverableEmailAttribute() : ValidationAttribute("Enter a valid email address.")
{
    public override bool IsValid(object? value) =>
        value is null or ""
        || (value is string text && !text.TrimEnd().EndsWith(".invalid", StringComparison.OrdinalIgnoreCase)
            && MailboxAddress.TryParse(text.Trim(), out var mailbox) && mailbox.Address == text.Trim());
}
