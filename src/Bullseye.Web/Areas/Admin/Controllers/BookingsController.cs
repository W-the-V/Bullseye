using System.ComponentModel.DataAnnotations;
using Bullseye.Web.Areas.Admin.Models;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Areas.Admin.Controllers;

public class BookingsController(ApplicationDbContext db, BookingService bookings, IEmailQueue email, SiteLinks links) : AdminController
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return View(await db.Bookings.AsNoTracking().Include(b => b.User).Where(b => b.Day >= today)
            .OrderBy(b => b.Day).ThenBy(b => b.Hour).ToListAsync(ct));
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int id)
    {
        var booking = await db.Bookings.AsNoTracking().Include(b => b.User).FirstOrDefaultAsync(b => b.Id == id);
        var cancelled = await bookings.CancelAsync(id, null);
        if (cancelled && booking is not null)
        {
            if (booking.User.DeliveryEmail is { } address)
            {
                await email.EnqueueAsync(EmailTemplates.BookingCancelled(address, booking, links.Action("Workshop", "Index")));
            }

            await AuditAsync($"Cancelled appointment {id}");
        }

        Notify(cancelled, cancelled ? "Appointment cancelled." : "This appointment was already cancelled.");
        return RedirectToAction(nameof(Index));
    }
}
