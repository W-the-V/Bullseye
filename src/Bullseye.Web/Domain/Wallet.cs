namespace Bullseye.Web.Domain;

public enum WalletTransactionType
{
    Welcome = 0,
    Added = 1,
    Adjusted = 2,
    Purchase = 3,
    Refund = 4,
    GiftCardBought = 5,
    GiftCardRedeemed = 6,
}

/// <summary>
/// A customer's Bullseye Bucks. Kept apart from the user record, because Identity saves every user
/// column at once and would write an old balance back over a purchase made at the same moment.
/// </summary>
public class Wallet
{
    public const decimal MaxBalance = 1_000_000m;

    public required string UserId { get; set; }
    public decimal Balance { get; set; }
}

/// <summary>One change to a balance. The amounts of a wallet always add up to its balance.</summary>
public class WalletTransaction
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public WalletTransactionType Type { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string? OrderNumber { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
