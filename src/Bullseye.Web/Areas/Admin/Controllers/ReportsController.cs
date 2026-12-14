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

public class ReportsController(ApplicationDbContext db, ReviewService reviews) : AdminController
{
    public async Task<IActionResult> Index(int p = 1, CancellationToken ct = default) =>
        View(await PageAsync(db.ReviewReports.AsNoTracking()
            .Include(r => r.Review).ThenInclude(r => r.Product).Include(r => r.Review).ThenInclude(r => r.User)
            .Include(r => r.Review).ThenInclude(r => r.Photos).AsSplitQuery()
            .OrderBy(r => r.CreatedAt), p, ct));

    [HttpPost]
    public async Task<IActionResult> Decide(int id, bool? delete)
    {
        var done = delete switch
        {
            true => await reviews.DeleteAsync(id, User.FindUserId()!, asAdmin: true),
            false => await db.ReviewReports.Where(r => r.ReviewId == id).ExecuteDeleteAsync() > 0,
            null => false,
        };
        if (done)
        {
            await AuditAsync($"{(delete == true ? "Deleted" : "Kept")} reported review {id}");
        }

        Notify(done, !done ? "This report has been dealt with already."
            : delete == true ? "Review deleted." : "Review kept, and its reports cleared.");
        return RedirectToAction(nameof(Index));
    }
}
