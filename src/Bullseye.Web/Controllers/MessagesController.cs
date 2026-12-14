using Bullseye.Web.Data;
using Bullseye.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Controllers;

/// <summary>The emails a demo account would have received.</summary>
[Authorize, Route("account/messages")]
public class MessagesController(ApplicationDbContext db) : StoreController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => User.IsDemo()
        ? View(await db.OutboxEmails.AsNoTracking()
            .Where(e => db.Users.Any(u => u.Id == UserId && u.Email == e.To))
            .OrderByDescending(e => e.Id).Take(50).ToListAsync(ct))
        : NotFound();
}
