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

/// <summary>Base for all admin pages, so none can be added without the role check and the second sign-in step.</summary>
[Area("Admin"), Authorize]
public abstract class AdminController : Controller
{
    protected const int PageSize = 25;

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!Access.CanOpen(User))
        {
            context.Result = Forbid();
            return;
        }

        if (IsTour)
        {
            if (!HttpMethods.IsGet(Request.Method) || !context.ActionDescriptor.EndpointMetadata.OfType<AdminTourAttribute>().Any())
            {
                Notify(false, "You are looking around as a demo visitor. This page is closed, and nothing can be changed.");
                context.Result = RedirectToAction("Index", "Dashboard", new { area = "Admin" });
                return;
            }

            await next();
            return;
        }

        if (!await Access.IsAllowedAsync(User))
        {
            TempData["Problem"] = "Turn on two-step sign-in to use the admin area.";
            context.Result = RedirectToAction("Index", "Security", new { area = "" });
            return;
        }

        await next();
    }

    protected void Notify(bool succeeded, string message) => TempData[succeeded ? "Notice" : "Problem"] = message;

    /// <summary>Records what the admin did. Call it after the change has been made.</summary>
    protected Task AuditAsync(string action) => Access.AuditAsync(User, action);

    /// <summary>A demo visitor, who may look but not change anything.</summary>
    protected bool IsTour => Access.IsTour(User);

    /// <summary>On a tour, only customers from the sample data and the visitor's own account.</summary>
    protected IQueryable<ApplicationUser> Visible(IQueryable<ApplicationUser> users)
    {
        var id = User.FindUserId();
        return IsTour ? users.Where(u => u.Id == id || EF.Functions.Like(u.UserName!, SeedReviews.ReviewerPattern)) : users;
    }

    protected IQueryable<Order> Visible(IQueryable<Order> orders)
    {
        var id = User.FindUserId();
        return IsTour ? orders.Where(o => o.UserId == id || EF.Functions.Like(o.User.UserName!, SeedReviews.ReviewerPattern)) : orders;
    }

    private AdminAccess Access => HttpContext.RequestServices.GetRequiredService<AdminAccess>();

    protected static async Task<PagedResult<T>> PageAsync<T>(IQueryable<T> query, int page, CancellationToken ct)
    {
        var total = await query.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)));
        var items = await query.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new PagedResult<T>(items, page, PageSize, total);
    }
}
