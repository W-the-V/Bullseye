namespace Bullseye.Web.Domain;

/// <summary>
/// A cart belongs to a user, or to nobody, in which case its id is the secret held in the visitor's cookie.
/// </summary>
public class Cart
{
    public const int MaxQuantityPerLine = 20;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string? UserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? DiscountCodeId { get; set; }
    public DiscountCode? DiscountCode { get; set; }
    public List<CartItem> Items { get; } = [];
}

public class CartItem
{
    public int Id { get; set; }
    public Guid CartId { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int? VariantId { get; set; }
    public ProductVariant? Variant { get; set; }
    public int Quantity { get; set; }
}
