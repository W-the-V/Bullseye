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

public class DashboardController(ApplicationDbContext db) : AdminController
{
    public const int LowStockThreshold = 5;

    [AdminTour]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddDays(-30);
        var recent = db.Orders.Where(o => o.PlacedAt >= since && o.Status != OrderStatus.Cancelled);
        return View(new DashboardPage(
            OpenOrders: await db.Orders.CountAsync(
                o => o.Status == OrderStatus.Pending || o.Status == OrderStatus.Processing, ct),
            RevenueLast30Days: await recent.SumAsync(o => o.Total - o.AmountRefunded, ct),
            OrdersLast30Days: await recent.CountAsync(ct),
            OpenReturns: await db.ReturnRequests.CountAsync(r => r.Status == ReturnStatus.Requested, ct),
            Reports: await db.ReviewReports.CountAsync(ct),
            Weeks: await GetWeeksAsync(ct),
            BestSellers: await GetBestSellersAsync(since, ct),
            LowStock: await db.Products.AsNoTracking()
                .Where(p => p.IsActive && p.StockQuantity <= LowStockThreshold)
                .OrderBy(p => p.StockQuantity).ThenBy(p => p.Name).Take(8).ToListAsync(ct),
            RecentOrders: await Visible(db.Orders.AsNoTracking()).OrderByDescending(o => o.PlacedAt).Take(8).ToListAsync(ct)));
    }

    /// <summary>Order value of each of the last 12 weeks, oldest first, the last one ending today.</summary>
    private async Task<IReadOnlyList<WeekSales>> GetWeeksAsync(CancellationToken ct)
    {
        const int count = 12;
        var tomorrow = DateTime.UtcNow.Date.AddDays(1);
        var start = tomorrow.AddDays(-7 * count);
        var days = await db.Orders.Where(o => o.PlacedAt >= start && o.Status != OrderStatus.Cancelled)
            .GroupBy(o => o.PlacedAt.Date)
            .Select(g => new { Day = g.Key, Value = g.Sum(o => o.Total - o.AmountRefunded), Orders = g.Count() }).ToListAsync(ct);
        return Enumerable.Range(0, count).Select(week =>
        {
            var from = start.AddDays(7 * week);
            var inWeek = days.Where(d => d.Day >= from && d.Day < from.AddDays(7)).ToList();
            return new WeekSales(DateOnly.FromDateTime(from), inWeek.Sum(d => d.Value), inWeek.Sum(d => d.Orders));
        }).ToList();
    }

    private async Task<IReadOnlyList<BestSeller>> GetBestSellersAsync(DateTime since, CancellationToken ct) =>
        (await db.Orders.Where(o => o.PlacedAt >= since && o.Status != OrderStatus.Cancelled).SelectMany(o => o.Items)
            .GroupBy(i => new { i.ProductId, i.Product.Name })
            .Select(g => new { g.Key.ProductId, g.Key.Name, Sold = g.Sum(i => i.Quantity) })
            .OrderByDescending(g => g.Sold).ThenBy(g => g.Name).Take(5).ToListAsync(ct))
        .Select(g => new BestSeller(g.ProductId, g.Name, g.Sold)).ToList();
}
