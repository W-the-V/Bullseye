using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Services;

public record WalletChange(bool Succeeded, string Message);

/// <summary>
/// Every change is one conditional UPDATE plus its history row in the same transaction, so parallel
/// orders cannot spend the same money twice and the history always explains the balance.
/// </summary>
public class WalletService(ApplicationDbContext db, IOptions<ShopOptions> shop)
{
    public const int HistoryPageSize = 15;

    /// <summary>The current balance. A customer's wallet is opened the first time it is needed.</summary>
    public async Task<decimal> GetBalanceAsync(string userId, CancellationToken ct = default)
    {
        if (await ReadBalanceAsync(userId, ct) is { } balance)
        {
            return balance;
        }

        await OpenAsync(userId, ct);
        return await ReadBalanceAsync(userId, ct) ?? 0;
    }

    public async Task<PagedResult<WalletTransaction>> GetHistoryAsync(string userId, int page, CancellationToken ct = default)
    {
        var query = db.WalletTransactions.AsNoTracking().Where(t => t.UserId == userId);
        var total = await query.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)HistoryPageSize)));
        var items = await query.OrderByDescending(t => t.Id)
            .Skip((page - 1) * HistoryPageSize).Take(HistoryPageSize).ToListAsync(ct);
        return new PagedResult<WalletTransaction>(items, page, HistoryPageSize, total);
    }

    public async Task<WalletChange> AddFundsAsync(string userId, decimal amount)
    {
        if (amount <= 0 || amount != decimal.Round(amount, 2))
        {
            return new WalletChange(false, "Enter an amount above zero, with at most two decimals.");
        }

        await GetBalanceAsync(userId);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var limit = Wallet.MaxBalance - amount;
        var updated = await db.Wallets.Where(w => w.UserId == userId && w.Balance <= limit)
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.Balance, w => w.Balance + amount));
        if (updated == 0)
        {
            return new WalletChange(false, $"A balance can be at most {StoreCurrency.Format(Wallet.MaxBalance)}.");
        }

        await RecordAsync(userId, WalletTransactionType.Added, amount);
        await transaction.CommitAsync();
        return new WalletChange(true, $"{StoreCurrency.Format(amount)} added.");
    }

    /// <summary>
    /// Replaces the balance. <paramref name="expectedBalance"/> is what the customer saw: if an order
    /// changed it since, nothing happens, so the edit cannot undo a purchase.
    /// </summary>
    public async Task<WalletChange> SetBalanceAsync(string userId, decimal balance, decimal expectedBalance)
    {
        if (balance is < 0 or > Wallet.MaxBalance || balance != decimal.Round(balance, 2))
        {
            return new WalletChange(false,
                $"Enter a balance from 0 to {StoreCurrency.Format(Wallet.MaxBalance)}, with at most two decimals.");
        }

        await GetBalanceAsync(userId);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var updated = await db.Wallets.Where(w => w.UserId == userId && w.Balance == expectedBalance)
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.Balance, balance));
        if (updated == 0)
        {
            return new WalletChange(false, "Your balance changed in the meantime. Check it and try again.");
        }

        if (balance != expectedBalance)
        {
            await RecordAsync(userId, WalletTransactionType.Adjusted, balance - expectedBalance);
        }

        await transaction.CommitAsync();
        return new WalletChange(true, $"Your balance is now {StoreCurrency.Format(balance)}.");
    }

    /// <summary>Takes payment for an order, inside the caller's transaction. False when funds are short.</summary>
    public async Task<bool> PayAsync(string userId, decimal amount, string orderNumber, CancellationToken ct)
    {
        EnsureTransaction();
        var updated = await db.Wallets.Where(w => w.UserId == userId && w.Balance >= amount)
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.Balance, w => w.Balance - amount), ct);
        if (updated == 0)
        {
            return false;
        }

        await RecordAsync(userId, WalletTransactionType.Purchase, -amount, orderNumber, ct);
        return true;
    }

    /// <summary>Returns what an order cost, inside the caller's transaction. Not held to the maximum.</summary>
    public async Task RefundAsync(string userId, decimal amount, string orderNumber, CancellationToken ct)
    {
        EnsureTransaction();
        await GetBalanceAsync(userId, ct); // An order placed as a guest can belong to an account that has no wallet yet.
        await db.Wallets.Where(w => w.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.Balance, w => w.Balance + amount), ct);
        await RecordAsync(userId, WalletTransactionType.Refund, amount, orderNumber, ct);
    }

    /// <summary>Takes or adds the amount of a gift card, inside the caller's transaction. False when funds are short or the balance is full.</summary>
    public async Task<bool> MoveGiftCardAsync(string userId, WalletTransactionType type, decimal amount)
    {
        EnsureTransaction();
        var updated = await db.Wallets
            .Where(w => w.UserId == userId && w.Balance + amount >= 0 && (amount < 0 || w.Balance + amount <= Wallet.MaxBalance))
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.Balance, w => w.Balance + amount));
        if (updated == 0)
        {
            return false;
        }

        await RecordAsync(userId, type, amount);
        return true;
    }

    private void EnsureTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Payments must share the transaction of what they pay for.");
        }
    }

    private Task<decimal?> ReadBalanceAsync(string userId, CancellationToken ct) =>
        db.Wallets.Where(w => w.UserId == userId).Select(w => (decimal?)w.Balance).FirstOrDefaultAsync(ct);

    private async Task OpenAsync(string userId, CancellationToken ct)
    {
        var opening = shop.Value.StartingBalance;
        var wallet = new Wallet { UserId = userId, Balance = opening };
        var welcome = new WalletTransaction
        {
            UserId = userId,
            Type = WalletTransactionType.Welcome,
            Amount = opening,
            BalanceAfter = opening,
        };
        db.AddRange(wallet, welcome);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A parallel request opened it first. Detach only our rows; the caller may be tracking others.
            db.Entry(wallet).State = EntityState.Detached;
            db.Entry(welcome).State = EntityState.Detached;
        }
    }

    /// <summary>Runs after the balance UPDATE, whose row lock makes the balance read here final.</summary>
    private async Task RecordAsync(
        string userId, WalletTransactionType type, decimal amount, string? orderNumber = null, CancellationToken ct = default)
    {
        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = userId,
            Type = type,
            Amount = amount,
            BalanceAfter = await ReadBalanceAsync(userId, ct) ?? 0,
            OrderNumber = orderNumber,
        });
        await db.SaveChangesAsync(ct);
    }
}
