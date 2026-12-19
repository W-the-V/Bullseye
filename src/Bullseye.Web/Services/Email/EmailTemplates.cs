using System.Text;
using System.Text.Encodings.Web;
using Bullseye.Web.Domain;

namespace Bullseye.Web.Services.Email;

/// <summary>Builds every email the shop sends. User-supplied values are HTML-encoded here.</summary>
public static class EmailTemplates
{
    // Account emails greet nobody by name: the name was typed by whoever filled in the sign-up form,
    // who may not own the address, so it would let a stranger put their own words in our email.
    private const string Greeting = "Hello,";

    public static EmailMessage ConfirmEmail(string to, string link) => Build(
        to, "Confirm your Bullseye account", Greeting,
        ["Confirm your email address to finish creating your account. The link works for 2 hours.",
         "If you didn’t sign up for Bullseye, don’t use the link, and no account will be activated."],
        "Confirm email", link);

    public static EmailMessage ResetPassword(string to, string link) => Build(
        to, "Reset your Bullseye password", Greeting,
        ["Use this link to choose a new password. It works once, within 2 hours.",
         "If you didn’t ask for this, ignore this email. Your password stays the same."],
        "Choose a new password", link);

    public static EmailMessage FinishSignUp(string to, string link) => Build(
        to, "Finish setting up your Bullseye account", Greeting,
        ["This address was signed up before but never confirmed. Choose a password to activate the account. The link works for 2 hours.",
         "If you didn’t sign up for Bullseye, ignore this email."],
        "Choose a password", link);

    public static EmailMessage AccountExists(string to, string link) => Build(
        to, "You already have a Bullseye account", Greeting,
        ["Someone tried to sign up with this email address, but it already has an account.",
         "If that was you, sign in, or use \"Forgot password?\" on the sign-in page. If not, you can ignore this email."],
        "Sign in", link);

    public static EmailMessage PasswordChanged(string to, string link) => Build(
        to, "Your Bullseye password was changed", Greeting,
        ["The password for your account was just changed.",
         "If you didn’t do this, reset your password now."],
        "Reset password", link);

    public static EmailMessage TwoFactorChanged(string to, bool enabled, string link) => Build(
        to, $"Two-step sign-in is {(enabled ? "on" : "off")}", Greeting,
        [enabled
            ? "Signing in to your Bullseye account now also asks for a code from your authenticator app."
            : "Signing in to your Bullseye account no longer asks for a code from your authenticator app.",
         "If this wasn’t you, reset your password now."],
        "Reset password", link);

    public static EmailMessage AccountDeleted(string to, string link) => Build(
        to, "Your Bullseye account was deleted", Greeting,
        ["Your profile, reviews and saved details are gone. We keep past orders without your name and address."],
        "Visit the shop", link);

    public static EmailMessage BookingMade(string to, Booking booking, string link) => Build(
        to, $"Workshop appointment on {booking.Day:MMMM d}", Greeting,
        [$"{BookingService.Services[booking.Service].Name}, {booking.Day:dddd, MMMM d} at {BookingService.FormatHour(booking.Hour)}.",
         "This is a demo store, so there’s no workshop to visit. You can cancel on the page below."],
        "View your appointments", link);

    public static EmailMessage BookingCancelled(string to, Booking booking, string link) => Build(
        to, "Your workshop appointment was cancelled", Greeting,
        [$"We had to cancel {BookingService.Services[booking.Service].Name} on {booking.Day:dddd, MMMM d} at {BookingService.FormatHour(booking.Hour)}. We’re sorry. Choose another time if you like."],
        "Choose another time", link);

    public static EmailMessage BackInStock(string to, string product, string link) => Build(
        to, $"{product} is back in stock", "Good news.",
        [$"{product} from your wish list is available again. This is the only reminder we send, and we can’t hold one for you."],
        "View product", link);

    public static EmailMessage ReturnDecided(ReturnRequest request, string link) => Build(
        request.Order.Email,
        $"Your return for order {request.Order.OrderNumber} was {(request.Status == ReturnStatus.Approved ? "approved" : "declined")}",
        "Hello,",
        [request.Status == ReturnStatus.Approved
            ? $"{StoreCurrency.Format(request.RefundAmount)} is back in your balance."
            : "We couldn’t accept this return. Nothing was refunded.",
         .. string.IsNullOrEmpty(request.Answer) ? [] : new[] { $"From the shop: {request.Answer}" }],
        "View your order", link);

    /// <summary>Null for a status that customers get no email about.</summary>
    public static EmailMessage? ForOrder(Order order, string link, bool isGuest = false) => order.Status switch
    {
        OrderStatus.Pending => Build(
            order.Email, $"Order {order.OrderNumber} received", "Thanks for your order.",
            [$"Your order number is {order.OrderNumber}.",
             .. order.Items.Select(i => $"{i.Quantity} × {i.FullName}: {StoreCurrency.Format(i.LineTotal)}"),
             .. order.BundleDiscount + order.CodeDiscount > 0 ? new[] { $"Discount: −{StoreCurrency.Format(order.BundleDiscount + order.CodeDiscount)}" } : [],
             $"Shipping: {StoreCurrency.Format(order.Shipping)}. Tax: {StoreCurrency.Format(order.Tax)}",
             $"Total: {StoreCurrency.Format(order.Total)}",
             "Ships to: " + string.Join(", ", new[]
             {
                 order.ShippingAddress.FullName, order.ShippingAddress.Line1, order.ShippingAddress.Line2, order.ShippingAddress.City,
                 $"{order.ShippingAddress.State} {order.ShippingAddress.PostalCode}",
             }.Where(line => !string.IsNullOrEmpty(line)))],
            "View your order", link),
        OrderStatus.Shipped => Build(
            order.Email, $"Order {order.OrderNumber} is on its way", "Your order has shipped.",
            [$"Tracking number: {order.TrackingNumber}. This is a demo store, so no parcel is really on its way."],
            "Track your order", link),
        OrderStatus.Delivered => Build(
            order.Email, $"Order {order.OrderNumber} was delivered", "Your order has arrived.",
            [isGuest
                ? $"Not right? Create an account with this email address within {ReturnRequest.Window.Days} days. The order moves into it, and you can ask to return items there."
                : $"Not right? You can ask to return items within {ReturnRequest.Window.Days} days."],
            "View your order", link),
        OrderStatus.Cancelled => Build(
            order.Email, $"Order {order.OrderNumber} was cancelled", "Your order has been cancelled.",
            [$"{StoreCurrency.Format(order.AmountPaid)} is back in your balance."],
            "View your order", link),
        _ => null,
    };

    private static EmailMessage Build(
        string to, string subject, string greeting, string[] paragraphs, string action, string link)
    {
        static string E(string value) => HtmlEncoder.Default.Encode(value);

        var html = new StringBuilder()
            .Append("<div style=\"font-family:Arial,sans-serif;max-width:520px;margin:0 auto;color:#15181b;line-height:1.5\">")
            .Append("<p style=\"font-size:22px;font-weight:bold\">Bullseye</p>")
            .Append($"<p>{E(greeting)}</p>");
        foreach (var paragraph in paragraphs)
        {
            html.Append($"<p>{E(paragraph)}</p>");
        }

        html.Append($"<p><a href=\"{E(link)}\" style=\"display:inline-block;background:#ffd21f;color:#15181b;padding:12px 20px;border-radius:6px;font-weight:bold;text-decoration:none\">{E(action)}</a></p></div>");

        var text = $"{greeting}\n\n{string.Join("\n\n", paragraphs)}\n\n{action}: {link}\n";
        return new EmailMessage(to, subject, html.ToString(), text);
    }
}
