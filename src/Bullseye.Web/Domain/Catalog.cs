namespace Bullseye.Web.Domain;

public enum SkillLevel
{
    Any = 0,
    Beginner = 1,
    Intermediate = 2,
    Advanced = 3,
}

public class Category
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public required string Description { get; set; }
    public required string ImageUrl { get; set; }
    public int SortOrder { get; set; }
    public List<Product> Products { get; } = [];
}

public class Product
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public required string Brand { get; set; }
    public required string ShortDescription { get; set; }
    public required string Description { get; set; }

    /// <summary>One "Label: value" pair per line.</summary>
    public string Specifications { get; set; } = "";

    public decimal Price { get; set; }

    /// <summary>Former price, shown struck through when higher than <see cref="Price"/>.</summary>
    public decimal? CompareAtPrice { get; set; }

    public int StockQuantity { get; set; }
    public required string ImageUrl { get; set; }
    public SkillLevel SkillLevel { get; set; }
    public bool IsFeatured { get; set; }

    /// <summary>Products are archived rather than deleted so past orders keep their reference.</summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Optimistic concurrency token. Every write, including stock changes made at checkout, must
    /// increment it so an admin cannot save a stale stock figure over a sale.
    /// </summary>
    public int Version { get; set; }

    /// <summary>Kept in step by ReviewService, so product lists need no count over all reviews.</summary>
    public int RatingCount { get; set; }

    public int RatingSum { get; set; }
    public double AverageRating => RatingCount == 0 ? 0 : (double)RatingSum / RatingCount;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public List<ProductVariant> Variants { get; } = [];
    public List<Photo> Photos { get; } = [];
    public BowSpec? Bow { get; set; }
    public ArrowSpec? Arrow { get; set; }
    public BowAttachment Attachment { get; set; }

    public bool IsOnSale => CompareAtPrice > Price;

    public IEnumerable<(string Label, string Value)> ParseSpecifications() =>
        Specifications
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(':', 2, StringSplitOptions.TrimEntries))
            .Where(parts => parts.Length == 2)
            .Select(parts => (parts[0], parts[1]));
}
