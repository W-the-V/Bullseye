using System.Security.Cryptography;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

public class GiftCardService(ApplicationDbContext db, WalletService wallets)
{
    public const decimal MinAmount = 5;
    public const decimal MaxAmount = 1000;

    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ"; // Nothing that is easy to misread.

    public async Task<IReadOnlyList<GiftCard>> GetBoughtAsync(string userId, CancellationToken ct = default) =>
        await db.GiftCards.AsNoTracking().Where(c => c.BuyerId == userId)
            .OrderBy(c => c.RedeemedAt != null).ThenByDescending(c => c.CreatedAt).Take(50).ToListAsync(ct);

    public async Task<WalletChange> BuyAsync(string userId, decimal amount)
    {
        if (amount is < MinAmount or > MaxAmount || amount != decimal.Round(amount, 2))
        {
            return new WalletChange(false, $"Choose an amount from {StoreCurrency.Format(MinAmount)} to {StoreCurrency.Format(MaxAmount)}.");
        }

        await wallets.GetBalanceAsync(userId);
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!await wallets.MoveGiftCardAsync(userId, WalletTransactionType.GiftCardBought, -amount))
        {
            return new WalletChange(false, "Your balance is too low for this gift card.");
        }

        var card = new GiftCard { Code = NewCode(), Amount = amount, BuyerId = userId };
        db.GiftCards.Add(card);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new WalletChange(true, $"Your gift card is ready. The code is {card.Code}.");
    }

    public async Task<WalletChange> RedeemAsync(string userId, string? text)
    {
        var code = Normalize(text);
        await wallets.GetBalanceAsync(userId);
        await using var transaction = await db.Database.BeginTransactionAsync();

        // The condition on RedeemedAt lets only one of two parallel attempts through.
        if (await db.GiftCards.Where(c => c.Code == code && c.RedeemedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.RedeemedAt, DateTime.UtcNow)) == 0)
        {
            return new WalletChange(false, "This code is not valid, or has been used.");
        }

        var amount = await db.GiftCards.Where(c => c.Code == code).Select(c => c.Amount).SingleAsync();
        if (!await wallets.MoveGiftCardAsync(userId, WalletTransactionType.GiftCardRedeemed, amount))
        {
            return new WalletChange(false, $"A balance can be at most {StoreCurrency.Format(Wallet.MaxBalance)}.");
        }

        await transaction.CommitAsync();
        return new WalletChange(true, $"{StoreCurrency.Format(amount)} added from your gift card.");
    }

    /// <summary>Accepts codes typed in lower case, with spaces, or without dashes.</summary>
    public static string Normalize(string? text)
    {
        var letters = new string((text ?? "").ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).Take(17).ToArray());
        return letters.Length == 16 ? string.Join('-', letters.Chunk(4).Select(c => new string(c))) : "";
    }

    private static string NewCode() => Normalize(RandomNumberGenerator.GetString(Alphabet, 16));
}
