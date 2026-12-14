namespace Bullseye.Web.Domain;

public class WishlistItem
{
    public required string UserId { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    /// <summary>Send one email when the product is in stock again. Cleared once sent.</summary>
    public bool NotifyWhenBack { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class SavedAddress
{
    public const int MaxPerCustomer = 10;

    public int Id { get; set; }
    public required string UserId { get; set; }
    public required ShippingAddress Address { get; set; }
    public bool IsDefault { get; set; }
}

/// <summary>A practice session in the score tracker.</summary>
public class ScoreRound
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public required string Name { get; set; }
    public DateOnly Day { get; set; }

    /// <summary>In meters.</summary>
    public int Distance { get; set; }

    /// <summary>Diameter of the target face in centimeters.</summary>
    public int FaceSize { get; set; }

    public int ArrowsPerEnd { get; set; }
    public int EndCount { get; set; }
    public List<ScoreArrow> Arrows { get; } = [];
}

public class ScoreArrow
{
    public int Id { get; set; }
    public int RoundId { get; set; }
    public int End { get; set; }

    /// <summary>0 for a miss to 10.</summary>
    public int Score { get; set; }

    /// <summary>The innermost ring, which counts 10 and breaks ties.</summary>
    public bool IsX { get; set; }

    /// <summary>Where it landed, from the center, with 1 at the edge of the face. Null when only the score was entered.</summary>
    public double? X { get; set; }
    public double? Y { get; set; }
}

public enum WorkshopService
{
    Tuning = 0,
    Restringing = 1,
    Fitting = 2,
    Lesson = 3,
}

/// <summary>One hour at the workshop. The day and hour are the shop's own, so no time zone is involved.</summary>
public class Booking
{
    public int Id { get; set; }
    public required string UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public WorkshopService Service { get; set; }
    public DateOnly Day { get; set; }
    public int Hour { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
