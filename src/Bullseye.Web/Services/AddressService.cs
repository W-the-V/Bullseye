using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

public class AddressService(ApplicationDbContext db)
{
    public async Task<IReadOnlyList<SavedAddress>> GetAsync(string userId, CancellationToken ct = default) =>
        await db.SavedAddresses.AsNoTracking().Where(a => a.UserId == userId)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id).ToListAsync(ct);

    public Task<SavedAddress?> FindAsync(string userId, int id, CancellationToken ct = default) =>
        db.SavedAddresses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId, ct);

    /// <summary>Adds an address, or replaces one when <paramref name="id"/> is given. False when that is not possible.</summary>
    public async Task<bool> SaveAsync(string userId, int? id, ShippingAddress address, bool makeDefault)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockUserAsync(userId);
        var mine = await db.SavedAddresses.Where(a => a.UserId == userId).ToListAsync();
        var saved = mine.FirstOrDefault(a => a.Id == id);
        if (id is null && mine.Count < SavedAddress.MaxPerCustomer)
        {
            saved = new SavedAddress { UserId = userId, Address = address, IsDefault = mine.Count == 0 };
            db.SavedAddresses.Add(saved);
        }

        if (saved is null)
        {
            return false;
        }

        saved.Address = address;
        if (makeDefault)
        {
            mine.ForEach(a => a.IsDefault = false);
            saved.IsDefault = true;
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>Saves an address used at checkout, unless the customer has it already.</summary>
    public async Task RememberAsync(string userId, ShippingAddress address)
    {
        if (!(await GetAsync(userId)).Any(a => IsSame(a.Address, address)))
        {
            await SaveAsync(userId, null, address, makeDefault: false);
        }
    }

    /// <summary>When the default address goes, the oldest of the others takes its place.</summary>
    public async Task DeleteAsync(string userId, int id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockUserAsync(userId);
        var mine = db.SavedAddresses.Where(a => a.UserId == userId);
        await mine.Where(a => a.Id == id).ExecuteDeleteAsync();
        if (!await mine.AnyAsync(a => a.IsDefault))
        {
            await mine.Where(a => a.Id == mine.Min(b => b.Id)).ExecuteUpdateAsync(set => set.SetProperty(a => a.IsDefault, true));
        }

        await transaction.CommitAsync();
    }

    private static bool IsSame(ShippingAddress a, ShippingAddress b) =>
        (a.FullName, a.Line1, a.Line2 ?? "", a.City, a.State, a.PostalCode)
        == (b.FullName, b.Line1, b.Line2 ?? "", b.City, b.State, b.PostalCode);
}
