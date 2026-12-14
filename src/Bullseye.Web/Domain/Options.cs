namespace Bullseye.Web.Domain;

/// <summary>
/// One way to order a product, such as "Left hand, 30 lb". Products without options have none.
/// <see cref="Product.StockQuantity"/> is always the sum over the options on offer, so lists need no
/// join. Stock changes go through StockService, which keeps the two in step.
/// </summary>
public class ProductVariant
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public required string Name { get; set; }

    /// <summary>Added to the product's price. Never negative, so the product's own price is the lowest.</summary>
    public decimal PriceDifference { get; set; }

    public int StockQuantity { get; set; }

    /// <summary>For bows, in pounds. Overrides <see cref="BowSpec.DrawWeight"/>.</summary>
    public int? DrawWeight { get; set; }

    /// <summary>For arrows. Overrides <see cref="ArrowSpec.Spine"/>.</summary>
    public int? Spine { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Withdrawn rather than deleted, so past orders keep their reference.</summary>
    public bool IsActive { get; set; } = true;
}

public enum BowStyle
{
    Recurve = 0,
    Compound = 1,
    Longbow = 2,
    Horsebow = 3,
}

/// <summary>The numbers behind a bow's flight calculation, and how to draw it in the bow builder.</summary>
public class BowSpec
{
    public int ProductId { get; set; }
    public BowStyle Style { get; set; }

    /// <summary>Tip to tip, or axle to axle for a compound, in inches.</summary>
    public double Length { get; set; }

    /// <summary>In pounds, at 28 inches of draw, or the peak weight of a compound.</summary>
    public int DrawWeight { get; set; }

    /// <summary>From grip to string at rest, in inches.</summary>
    public double BraceHeight { get; set; }

    /// <summary>The longest draw it is built for, in inches.</summary>
    public double MaxDrawLength { get; set; }

    /// <summary>Like "#c4161f".</summary>
    public required string Color { get; set; }
}

public class ArrowSpec
{
    public int ProductId { get; set; }

    /// <summary>Complete arrow with its point, in grains.</summary>
    public double Mass { get; set; }

    /// <summary>Outside diameter in millimeters.</summary>
    public double Diameter { get; set; }

    /// <summary>Bend in thousandths of an inch: a lower number is a stiffer arrow. Null when not rated.</summary>
    public int? Spine { get; set; }

    /// <summary>The strongest bow it is safe on, in pounds, when the maker sets a limit.</summary>
    public int? MaxDrawWeight { get; set; }

    public required string Color { get; set; }
}

/// <summary>Accessories the bow builder can attach.</summary>
public enum BowAttachment
{
    None = 0,
    Sight = 1,
    Stabilizer = 2,
}
