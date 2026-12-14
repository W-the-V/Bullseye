using System.Security.Claims;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Infrastructure;

/// <summary>An admin page that demo visitors may look at. It must show no real customer's data to them.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AdminTourAttribute : Attribute;

/// <summary>What every use of admin rights has in common, inside and outside the admin area.</summary>
public class AdminAccess(ApplicationDbContext db, IOptions<AdminOptions> options, IOptions<DemoOptions> demo)
{
    /// <summary>A demo visitor who may look at the pages marked with <see cref="AdminTourAttribute"/>.</summary>
    public bool IsTour(ClaimsPrincipal user) => demo.Value is { Enabled: true, AdminTour: true } && user.IsDemo() && !user.IsInRole(Roles.Admin);

    public bool CanOpen(ClaimsPrincipal user) => user.IsInRole(Roles.Admin) || IsTour(user);

    /// <summary>An admin who, if the shop asks for it, has two-step sign-in. Whoever has it on can only be signed in after passing it.</summary>
    public async Task<bool> IsAllowedAsync(ClaimsPrincipal user)
    {
        var id = user.FindUserId();
        return user.IsInRole(Roles.Admin)
               && (!options.Value.RequireTwoFactor || await db.Users.AnyAsync(u => u.Id == id && u.TwoFactorEnabled));
    }

    /// <summary>Records what the admin did. Call it after the change has been made.</summary>
    public async Task AuditAsync(ClaimsPrincipal user, string action)
    {
        db.AuditEntries.Add(new AuditEntry { Admin = user.Identity!.Name!, Action = action[..Math.Min(action.Length, 500)] });
        await db.SaveChangesAsync();
    }
}
