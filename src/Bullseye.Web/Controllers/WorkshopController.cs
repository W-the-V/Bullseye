using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Controllers;

[Route("workshop")]
public class WorkshopController(
    BookingService bookings, UserManager<ApplicationUser> users, IEmailQueue email, SiteLinks links) : StoreController
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [HttpGet("")]
    public async Task<IActionResult> Index(WorkshopService? service, CancellationToken ct) => View(new WorkshopPage(
        service is { } s && BookingService.Services.ContainsKey(s) ? s : null,
        await bookings.GetFreeAsync(Today, ct),
        User.IsMember() ? await bookings.GetUpcomingAsync(UserId, Today, ct) : []));

    [Authorize, MembersOnly, HttpPost("book"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Book(BookingForm form)
    {
        if (!ModelState.IsValid || form.ReadSlot() is not { } slot)
        {
            Notify(false, "Choose a service and a time.");
            return RedirectToAction(nameof(Index), new { form.Service });
        }

        var problem = await bookings.BookAsync(UserId, form.Service!.Value, slot.Day, slot.Hour, form.Notes?.Trim(), Today);
        if (problem is null && (await users.GetUserAsync(User))?.DeliveryEmail is { } address)
        {
            var booking = new Booking { UserId = UserId, Service = form.Service.Value, Day = slot.Day, Hour = slot.Hour };
            await email.EnqueueAsync(EmailTemplates.BookingMade(address, booking, links.Action("Workshop", "Index")));
        }

        Notify(problem is null, problem ?? $"Booked for {slot.Day:dddd, MMMM d} at {BookingService.FormatHour(slot.Hour)}.");
        return RedirectToAction(nameof(Index), problem is null ? null : new { form.Service });
    }

    [HttpGet("book")]
    public IActionResult Back() => RedirectToAction(nameof(Index));

    [Authorize, HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id)
    {
        var cancelled = await bookings.CancelAsync(id, UserId);
        Notify(cancelled, cancelled ? "Appointment cancelled." : "This appointment had been cancelled already.");
        return RedirectToAction(nameof(Index));
    }
}
