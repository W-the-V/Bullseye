using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

public class GuestService(ApplicationDbContext db, UserManager<ApplicationUser> users)
{
    public const int MaxOrdersPerHour = 5;
    public static readonly TimeSpan UnusedLifetime = TimeSpan.FromHours(24);

    public async Task<ApplicationUser> CreateAsync(string contactEmail)
    {
        var name = $"guest-{Guid.NewGuid():N}@sample.invalid";
        var user = new ApplicationUser
        {
            UserName = name,
            Email = name,
            EmailConfirmed = true,
            IsGuest = true,
            ContactEmail = contactEmail,
            FirstName = "Guest",
            LastName = "",
        };
        var result = await users.CreateAsync(user);
        return result.Succeeded
            ? user
            : throw new InvalidOperationException("Could not start a guest checkout: " + string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    /// <summary>
    /// Moves orders placed as a guest to the account with the same address. Call only once the customer has
    /// proved that the address is theirs.
    /// </summary>
    public Task<int> ClaimOrdersAsync(ApplicationUser user)
    {
        var email = user.Email!.ToLowerInvariant();
        return db.Orders.Where(o => o.User.IsGuest && o.Email.ToLower() == email)
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.UserId, user.Id));
    }

    /// <summary>
    /// Nobody has shown that a guest's address is theirs, and every order sends emails to it. So an address
    /// gets only so many orders an hour, whoever places them.
    /// </summary>
    public Task<bool> HasReachedLimitAsync(string contactEmail, DateTime now)
    {
        var (email, since) = (contactEmail.ToLowerInvariant(), now.AddHours(-1));
        return db.Orders.Where(o => o.User.IsGuest && o.Email.ToLower() == email && o.PlacedAt > since).Skip(MaxOrdersPerHour - 1).AnyAsync();
    }

    /// <summary>Guests who left without ordering.</summary>
    public Task<int> DeleteUnusedAsync(DateTime createdBefore, CancellationToken ct) =>
        db.Users.Where(u => u.IsGuest && u.CreatedAt < createdBefore && !db.Orders.Any(o => o.UserId == u.Id))
            .ExecuteDeleteAsync(ct);
}
