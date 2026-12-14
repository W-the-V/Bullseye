namespace Bullseye.Web.Domain;

/// <summary>Takes either a percentage or a fixed amount off the goods, never off shipping.</summary>
public class DiscountCode
{
    public int Id { get; set; }

    /// <summary>Always upper case.</summary>
    public required string Code { get; set; }

    public int? Percent { get; set; }
    public decimal? Amount { get; set; }
    public decimal MinimumSubtotal { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }

    /// <summary>Counted over a customer's orders that were not cancelled. Null means no limit.</summary>
    public int? UsesPerCustomer { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>Products that cost less together. The discount applies whenever a cart holds all of them.</summary>
public class Bundle
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public int PercentOff { get; set; }
    public bool IsActive { get; set; } = true;
    public List<BundleItem> Items { get; } = [];
}

public class BundleItem
{
    public int BundleId { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
}

/// <summary>Moves money from one balance to another. Only the buyer ever sees the code.</summary>
public class GiftCard
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public decimal Amount { get; set; }

    /// <summary>Null once the buyer's account is deleted. The card still works.</summary>
    public string? BuyerId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RedeemedAt { get; set; }
}
