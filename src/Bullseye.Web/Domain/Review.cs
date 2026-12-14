namespace Bullseye.Web.Domain;

/// <summary>One per customer and product. <see cref="Product.RatingCount"/> must change with it.</summary>
public class Review
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public required string UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    /// <summary>1 to 5 stars.</summary>
    public int Rating { get; set; }

    public required string Title { get; set; }
    public required string Body { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EditedAt { get; set; }
    public List<ReviewVote> Votes { get; } = [];
    public List<Photo> Photos { get; } = [];
}

/// <summary>Another customer's thumbs up or thumbs down.</summary>
public class ReviewVote
{
    public int ReviewId { get; set; }
    public required string UserId { get; set; }
    public bool IsUp { get; set; }
}
