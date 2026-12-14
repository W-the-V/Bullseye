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

public class CustomersController(
    ApplicationDbContext db, UserManager<ApplicationUser> users, IEmailQueue email, SiteLinks links) : AdminController
{
    [AdminTour]
    public async Task<IActionResult> Index(string? q, CustomerKind? kind, int p = 1, CancellationToken ct = default)
    {
        q = q?.Replace("\0", "").Trim(); // PostgreSQL rejects NUL characters.
        kind ??= CustomerKind.Member;
        var found = Visible(db.Users.AsNoTracking()).Where(u =>
            kind == CustomerKind.Demo ? u.IsDemo : kind == CustomerKind.Guest ? u.IsGuest : !u.IsDemo && !u.IsGuest);
        if (!string.IsNullOrEmpty(q))
        {
            var term = q.ToLowerInvariant();
            found = found.Where(u => (u.FirstName + " " + u.LastName).ToLower().Contains(term)
                                     || (u.IsGuest ? u.ContactEmail! : u.Email!).ToLower().Contains(term));
        }

        return View(new CustomersPage(await PageAsync(Rows(found.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id)), p, ct), q, kind.Value));
    }

    [AdminTour]
    public async Task<IActionResult> Details(string? id, CancellationToken ct) =>
        await Rows(Visible(db.Users.AsNoTracking()).Where(u => u.Id == id)).FirstOrDefaultAsync(ct) is not { } customer
            ? NotFound()
            : View(new CustomerPage(
                customer,
                await db.Wallets.Where(w => w.UserId == id).Select(w => (decimal?)w.Balance).FirstOrDefaultAsync(ct),
                await db.Reviews.CountAsync(r => r.UserId == id, ct),
                await db.Orders.AsNoTracking().Where(o => o.UserId == id).OrderByDescending(o => o.PlacedAt).Take(50).ToListAsync(ct)));

    /// <summary>For someone who lost both their phone and their recovery codes, once they have shown who they are.</summary>
    [HttpPost]
    public async Task<IActionResult> TurnOffTwoFactor(string? id)
    {
        if (id is null || id == User.FindUserId() || await users.FindByIdAsync(id) is not { TwoFactorEnabled: true } user)
        {
            return NotFound();
        }

        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user);
        await email.EnqueueAsync(EmailTemplates.TwoFactorChanged(user.Email!, false, links.Action("Account", "ForgotPassword")));
        await AuditAsync($"Turned off two-step sign-in of {user.Email}");
        Notify(true, "Two-step sign-in is off. They can sign in with their password now.");
        return RedirectToAction(nameof(Details), new { id });
    }

    private IQueryable<CustomerRow> Rows(IQueryable<ApplicationUser> users) => users.Select(u => new CustomerRow(
        u.Id, (u.FirstName + " " + u.LastName).Trim(), u.IsGuest ? u.ContactEmail : u.Email,
        u.IsDemo ? CustomerKind.Demo : u.IsGuest ? CustomerKind.Guest : CustomerKind.Member,
        u.EmailConfirmed, u.TwoFactorEnabled, u.CreatedAt,
        db.Orders.Count(o => o.UserId == u.Id && o.Status != OrderStatus.Cancelled),
        db.Orders.Where(o => o.UserId == u.Id && o.Status != OrderStatus.Cancelled).Sum(o => o.Total - o.AmountRefunded)));
}
