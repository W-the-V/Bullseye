namespace Bullseye.Web.Domain;

public enum OrderStatus
{
    Pending = 0,
    Processing = 1,
    Shipped = 2,
    Delivered = 3,
    Cancelled = 4,
}

public static class OrderStatusRules
{
    /// <summary>What customers and admins read.</summary>
    public static string Label(this OrderStatus status) => status switch
    {
        OrderStatus.Pending => "Placed",
        OrderStatus.Processing => "Packed",
        _ => status.ToString(),
    };

    public static IReadOnlyList<OrderStatus> NextStatuses(OrderStatus from) => from switch
    {
        OrderStatus.Pending => [OrderStatus.Processing, OrderStatus.Cancelled],
        OrderStatus.Processing => [OrderStatus.Shipped, OrderStatus.Cancelled],
        OrderStatus.Shipped => [OrderStatus.Delivered],
        _ => [],
    };

    public static bool CanTransition(OrderStatus from, OrderStatus to) => NextStatuses(from).Contains(to);
}

public class ShippingAddress
{
    public required string FullName { get; set; }
    public required string Line1 { get; set; }
    public string? Line2 { get; set; }
    public required string City { get; set; }
    public required string State { get; set; }
    public required string PostalCode { get; set; }
    public string? Phone { get; set; }
}

public class Order
{
    public int Id { get; set; }

    /// <summary>Public, non-sequential reference used in URLs and emails.</summary>
    public required string OrderNumber { get; set; }

    public required string UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public required string Email { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public required ShippingAddress ShippingAddress { get; set; }
    public decimal Subtotal { get; set; }

    /// <summary>Taken off for products that cost less together.</summary>
    public decimal BundleDiscount { get; set; }

    public decimal CodeDiscount { get; set; }
    public string? DiscountCode { get; set; }
    public decimal Shipping { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }

    /// <summary>Bullseye Bucks taken for this order, and returned if it is cancelled.</summary>
    public decimal AmountPaid { get; set; }

    /// <summary>Paid back for approved returns so far.</summary>
    public decimal AmountRefunded { get; set; }

    /// <summary>Made up by the demo. No carrier knows it.</summary>
    public string? TrackingNumber { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public DateTime PlacedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<OrderItem> Items { get; } = [];
    public List<OrderEvent> Events { get; } = [];
    public List<ReturnRequest> Returns { get; } = [];
}

/// <summary>Name and price are copied from the product so later edits do not rewrite history.</summary>
public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int? VariantId { get; set; }
    public required string ProductName { get; set; }
    public string? VariantName { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
    public string FullName => VariantName is null ? ProductName : $"{ProductName}, {VariantName}";
}
