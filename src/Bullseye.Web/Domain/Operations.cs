namespace Bullseye.Web.Domain;

/// <summary>
/// An uploaded picture of a product or in a review. Never the uploaded file itself: PhotoService decodes
/// it and stores a newly encoded image. Kept in the database, so it is backed up with the rest and
/// deleted with its owner.
/// </summary>
public class Photo
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int? ProductId { get; set; }
    public int? ReviewId { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public PhotoContent Content { get; set; } = null!;
    public string Url => $"/media/{Id:N}";
}

/// <summary>In its own table, so listing photos does not read the pictures.</summary>
public class PhotoContent
{
    public Guid PhotoId { get; set; }
    public required byte[] Bytes { get; set; }
}

public class ReviewReport
{
    public int ReviewId { get; set; }
    public Review Review { get; set; } = null!;
    public required string UserId { get; set; }
    public required string Reason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>An email waiting to be sent. Deleted once the mail server has accepted it.</summary>
public class OutboxEmail
{
    public int Id { get; set; }
    public required string To { get; set; }
    public required string Subject { get; set; }
    public required string HtmlBody { get; set; }
    public required string TextBody { get; set; }
    public int Attempts { get; set; }

    /// <summary>Null when it has been given up on, or belongs to a demo account and is only shown on the site.</summary>
    public DateTime? NextAttemptAt { get; set; } = DateTime.UtcNow;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Who changed what in the admin area. Rows are only ever added.</summary>
public class AuditEntry
{
    public int Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;

    /// <summary>The email address at the time, kept as text so the entry outlives the account.</summary>
    public required string Admin { get; set; }

    public required string Action { get; set; }
}
