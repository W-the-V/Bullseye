namespace Bullseye.Web.Domain;

public enum ReturnStatus
{
    Requested = 0,
    Approved = 1,
    Declined = 2,
}

public class ReturnRequest
{
    public const int MaxAnswerLength = 500;
    public static readonly TimeSpan Window = TimeSpan.FromDays(30);

    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public required string Reason { get; set; }
    public ReturnStatus Status { get; set; }

    /// <summary>What the shop told the customer with its decision.</summary>
    public string? Answer { get; set; }

    public decimal RefundAmount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedAt { get; set; }
    public List<ReturnItem> Items { get; } = [];
}

public class ReturnItem
{
    public int ReturnRequestId { get; set; }
    public int OrderItemId { get; set; }
    public OrderItem OrderItem { get; set; } = null!;
    public int Quantity { get; set; }
}

/// <summary>One step on the order's timeline.</summary>
public class OrderEvent
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public OrderStatus Status { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
