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

public class AuditController(ApplicationDbContext db) : AdminController
{
    public async Task<IActionResult> Index(int p = 1, CancellationToken ct = default) =>
        View(await PageAsync(db.AuditEntries.AsNoTracking().OrderByDescending(e => e.Id), p, ct));
}
