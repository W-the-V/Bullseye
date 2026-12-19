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

public class ReturnsController(ApplicationDbContext db, ReturnService returns) : AdminController
{
    public async Task<IActionResult> Index(int p = 1, CancellationToken ct = default) =>
        View(await PageAsync(db.ReturnRequests.AsNoTracking().AsSplitQuery()
            .Include(r => r.Order).Include(r => r.Items).ThenInclude(i => i.OrderItem)
            .OrderBy(r => r.Status == ReturnStatus.Requested ? 0 : 1).ThenByDescending(r => r.Id), p, ct));

    [HttpPost]
    public async Task<IActionResult> Decide(int id, bool? approve, [StringLength(ReturnRequest.MaxAnswerLength)] string? answer)
    {
        if (!ModelState.IsValid)
        {
            Notify(false, $"Not saved: a message can be at most {ReturnRequest.MaxAnswerLength} characters long.");
            return RedirectToAction(nameof(Index));
        }

        var done = approve is not null && await returns.DecideAsync(id, approve.Value, answer?.Trim());
        if (done)
        {
            await AuditAsync($"{(approve == true ? "Approved" : "Declined")} return {id}");
        }

        Notify(done, done ? $"Return {(approve == true ? "approved and refunded" : "declined")}." : "This return has already been decided.");
        return RedirectToAction(nameof(Index));
    }
}
