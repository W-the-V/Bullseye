using Bullseye.Web.Areas.Admin.Models;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Areas.Admin.Controllers;

public class OrdersController(ApplicationDbContext db, OrderService orders) : AdminController
{
    private const int MaxExported = 10_000;

    [AdminTour]
    public async Task<IActionResult> Index(OrderStatus? status, string? q, int p = 1, CancellationToken ct = default) =>
        View(new OrdersPage(await PageAsync(Find(status, q), p, ct), status, q));

    /// <summary>The same orders as on the page, newest first, for a spreadsheet.</summary>
    public async Task<IActionResult> Export(OrderStatus? status, string? q, CancellationToken ct)
    {
        var rows = (await Find(status, q).Take(MaxExported).ToListAsync(ct)).Select(o => new object?[]
        {
            o.OrderNumber, o.PlacedAt, o.Email, o.Status, o.Subtotal, o.BundleDiscount + o.CodeDiscount, o.DiscountCode,
            o.Shipping, o.Tax, o.Total, o.AmountRefunded,
        });
        var file = Csv.Write(
            ["Order", "Placed (UTC)", "Email", "Status", "Subtotal", "Discount", "Code", "Shipping", "Tax", "Total", "Refunded"], rows);
        await AuditAsync("Exported orders");
        return File(file, "text/csv; charset=utf-8", $"orders-{DateTime.UtcNow:yyyy-MM-dd}.csv");
    }

    private IQueryable<Order> Find(OrderStatus? status, string? q)
    {
        var term = q?.Replace("\0", "").Trim().ToLowerInvariant(); // PostgreSQL rejects NUL characters.
        return Visible(db.Orders.AsNoTracking())
            .Where(o => status == null || o.Status == status)
            .Where(o => string.IsNullOrEmpty(term) || o.OrderNumber.ToLower().Contains(term) || o.Email.ToLower().Contains(term)
                        || o.ShippingAddress.FullName.ToLower().Contains(term))
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id);
    }

    [AdminTour]
    public async Task<IActionResult> Details(string? id, CancellationToken ct) =>
        id is not null && await orders.FindAnyAsync(id, ct) is { } order && await Visible(db.Orders).AnyAsync(o => o.Id == order.Id, ct)
            ? View(order)
            : NotFound();

    [HttpPost]
    public async Task<IActionResult> SetStatus(string? id, OrderStatus status, CancellationToken ct)
    {
        if (id is null || await orders.FindAnyAsync(id, ct) is not { } order)
        {
            return NotFound();
        }

        var from = order.Status;
        if (await orders.ChangeStatusAsync(order, status, ct))
        {
            await AuditAsync($"Moved order {order.OrderNumber} from {from.Label()} to {status.Label()}");
            TempData["Notice"] = $"Order {order.OrderNumber} is now {status.Label().ToLowerInvariant()}.";
        }
        else
        {
            TempData["Problem"] = "The order's status changed in the meantime. Check it and try again.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
