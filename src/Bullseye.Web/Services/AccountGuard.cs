using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

/// <summary>
/// Account changes that must hold when requests overlap. Each is a single UPDATE: Identity's own methods
/// read, change and save, and a parallel request can make that save fail without an exception.
/// </summary>
public class AccountGuard(ApplicationDbContext db)
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan LockoutTime = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Counts an attempt before the password is checked, so parallel guesses cannot outrun the limit.
    /// False means the account is locked. Call <see cref="ClearAttemptsAsync"/> after a correct password.
    /// </summary>
    public async Task<bool> TryBeginSignInAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        var lockedUntil = now + LockoutTime;

        await db.Users.Where(u => u.Id == userId && u.LockoutEnd != null && u.LockoutEnd <= now)
            .ExecuteUpdateAsync(set => set
                .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
                .SetProperty(u => u.AccessFailedCount, 0));

        // The last allowed attempt locks the account up front; a correct password unlocks it again.
        return await db.Users.Where(u => u.Id == userId && u.LockoutEnd == null && u.AccessFailedCount < MaxAttempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(u => u.LockoutEnd, u => u.AccessFailedCount + 1 >= MaxAttempts ? lockedUntil : null)
                .SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1)) == 1;
    }

    /// <summary>Asks a signed-in customer for their password again, with the same limit as signing in.</summary>
    public async Task<bool> CheckPasswordAsync(UserManager<ApplicationUser> users, ApplicationUser user, string? password)
    {
        if (string.IsNullOrEmpty(password) || !await TryBeginSignInAsync(user.Id) || !await users.CheckPasswordAsync(user, password))
        {
            return false;
        }

        await ClearAttemptsAsync(user.Id);
        await ReloadAsync(user); // So that saving the user later does not write the old counter back.
        return true;
    }

    /// <summary>
    /// Takes back what <see cref="TryBeginSignInAsync"/> counted, once the password was right but a code is
    /// still to come. Every wrong code counts, so this gives nobody extra tries.
    /// </summary>
    public Task ReturnAttemptAsync(string userId) =>
        db.Users.Where(u => u.Id == userId && u.AccessFailedCount > 0).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
            .SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount - 1));

    public Task ClearAttemptsAsync(string userId) =>
        db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
            .SetProperty(u => u.AccessFailedCount, 0));

    /// <summary>
    /// Drops the password of an account nobody has confirmed, along with every link sent for it. Whoever
    /// opened it may not own the address; only a new link to that mailbox can activate it now.
    /// </summary>
    public Task DiscardUnconfirmedPasswordAsync(string userId)
    {
        var securityStamp = Guid.NewGuid().ToString("N").ToUpperInvariant();
        var concurrencyStamp = Guid.NewGuid().ToString();
        return db.Users.Where(u => u.Id == userId && !u.EmailConfirmed).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.PasswordHash, (string?)null)
            .SetProperty(u => u.SecurityStamp, securityStamp)
            .SetProperty(u => u.ConcurrencyStamp, concurrencyStamp));
    }

    /// <summary>Using an emailed password link proves ownership, so it also confirms and unlocks.</summary>
    public Task ActivateAsync(string userId) =>
        db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(set => set
            .SetProperty(u => u.EmailConfirmed, true)
            .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
            .SetProperty(u => u.AccessFailedCount, 0));

    public Task ReloadAsync(ApplicationUser user) => db.Entry(user).ReloadAsync();
}
