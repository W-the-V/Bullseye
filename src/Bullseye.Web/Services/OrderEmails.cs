using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services.Email;

namespace Bullseye.Web.Services;

public interface IOrderEmails
{
    /// <summary>Queues the email that belongs to the order's current status, in the caller's transaction.</summary>
    Task SendAsync(Order order, ApplicationUser customer);

    Task SendReturnDecidedAsync(ReturnRequest request, ApplicationUser customer);
}

public class OrderEmails(IEmailQueue queue, SiteLinks links, GuestOrderLinks guestLinks) : IOrderEmails
{
    public Task SendAsync(Order order, ApplicationUser customer) =>
        EmailTemplates.ForOrder(order, LinkTo(order, customer), customer.IsGuest) is { } message ? QueueAsync(message, customer) : Task.CompletedTask;

    public Task SendReturnDecidedAsync(ReturnRequest request, ApplicationUser customer) =>
        QueueAsync(EmailTemplates.ReturnDecided(request, LinkTo(request.Order, customer)), customer);

    private Task QueueAsync(EmailMessage message, ApplicationUser customer) =>
        customer.DeliveryEmail is null ? Task.CompletedTask : queue.EnqueueAsync(message);

    private string LinkTo(Order order, ApplicationUser customer) => customer.IsGuest
        ? guestLinks.Create(order.OrderNumber)
        : links.Action("Orders", "Details", new { orderNumber = order.OrderNumber });
}
