using System.ComponentModel.DataAnnotations;

namespace Bullseye.Web.Options;

public class SiteOptions
{
    public const string Section = "Site";

    /// <summary>
    /// Origin used for links in emails. Never derived from the request's Host header, which a caller
    /// controls and could use to send a victim a password-reset link pointing at another site.
    /// </summary>
    [Required, Url]
    public string PublicBaseUrl { get; set; } = "";

    /// <summary>Redirect to HTTPS, send HSTS and mark cookies Secure. Turn off only for local HTTP.</summary>
    public bool RequireHttps { get; set; } = true;

    /// <summary>CIDR ranges of reverse proxies whose X-Forwarded-* headers are trusted.</summary>
    public string[] TrustedProxyNetworks { get; set; } = [];

    /// <summary>
    /// How many proxies in a row add to X-Forwarded-For. 1 for a host's own proxy; 2 with a CDN such as
    /// Cloudflare or Azure Front Door in front of it. Too low, and every visitor shares one rate limit.
    /// </summary>
    [Range(1, 10)]
    public int ForwardLimit { get; set; } = 1;

    /// <summary>Address of a local mail catcher, linked from the "check your email" pages when set.</summary>
    public string? DevInboxUrl { get; set; }
}

public class ShopOptions
{
    public const string Section = "Store";

    [Range(0, 1000)]
    public decimal FlatShippingRate { get; set; } = 9.95m;

    [Range(0, 100000)]
    public decimal FreeShippingThreshold { get; set; } = 150m;

    /// <summary>Bullseye Bucks in a new customer's wallet.</summary>
    [Range(0, 1000000)]
    public decimal StartingBalance { get; set; } = 1000m;

    /// <summary>Single flat rate applied to every order, for example 0.07 for 7%.</summary>
    [Range(typeof(decimal), "0", "1", ParseLimitsInInvariantCulture = true)]
    public decimal TaxRate { get; set; }
}

public enum EmailSecurity
{
    /// <summary>Connect in clear, then require an upgrade. Usually port 587.</summary>
    StartTls,

    /// <summary>Encrypted from the start. Usually port 465.</summary>
    Tls,

    /// <summary>Only for a local mail catcher.</summary>
    None,
}

/// <summary>Required at startup: without working email no customer can confirm an account.</summary>
public class EmailOptions : IValidatableObject
{
    public const string Section = "Email";

    [Required]
    public string Host { get; set; } = "";

    public int Port { get; set; } = 587;
    public string? UserName { get; set; }
    public string? Password { get; set; }

    public EmailSecurity Security { get; set; } = EmailSecurity.StartTls;

    public string FromName { get; set; } = "Bullseye";

    [Required, EmailAddress]
    public string FromAddress { get; set; } = "";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Security == EmailSecurity.None && !string.IsNullOrEmpty(UserName))
        {
            yield return new ValidationResult("Email:UserName would be sent unencrypted with Email:Security None.");
        }
    }
}

public class DemoOptions
{
    public const string Section = "Demo";

    /// <summary>Show "Try the demo" on the sign-in page. Turning it off also deletes existing demo accounts.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Let demo visitors look at part of the admin area. They can change nothing, and see only the orders
    /// and customers of the sample data and their own.
    /// </summary>
    public bool AdminTour { get; set; }
}

/// <summary>Moves orders along by themselves, so a demo shows tracking and returns without an admin.</summary>
public class FulfillmentOptions
{
    public const string Section = "Fulfillment";

    public bool Automatic { get; set; }

    [Range(0, 100000)] public int PackAfterMinutes { get; set; } = 2;
    [Range(0, 100000)] public int ShipAfterMinutes { get; set; } = 3;
    [Range(0, 100000)] public int DeliverAfterMinutes { get; set; } = 5;
    [Range(0, 100000)] public int ApproveReturnsAfterMinutes { get; set; } = 2;
}

/// <summary>What the About page says. The defaults are placeholders to replace.</summary>
public class AboutOptions
{
    public const string Section = "About";

    private const string Placeholder = "Your Name";

    public bool IsFilledIn => Name != Placeholder;

    public string Name { get; set; } = Placeholder;
    public string Role { get; set; } = "Software developer";
    public string[] Bio { get; set; } = [];

    /// <summary>Only http and https addresses are shown as links.</summary>
    [Url] public string LinkedInUrl { get; set; } = "https://www.linkedin.com/";
    [Url] public string GitHubUrl { get; set; } = "https://github.com/";
    [Url] public string WebsiteUrl { get; set; } = "https://example.com/";
}

public class PasswordCheckOptions
{
    public const string Section = "PasswordCheck";

    /// <summary>Refuse passwords known from data breaches. Only the first 5 characters of a hash are sent out.</summary>
    public bool Enabled { get; set; }
}

public class AdminOptions
{
    public const string Section = "Admin";

    public string? Email { get; set; }
    public string? Password { get; set; }

    /// <summary>Admins must turn on two-step sign-in before they can open the admin area.</summary>
    public bool RequireTwoFactor { get; set; } = true;
}

public class RateLimitOptions
{
    public const string Section = "RateLimits";

    [Range(1, int.MaxValue)]
    public int AuthPerMinute { get; set; } = 10;

    [Range(1, int.MaxValue)]
    public int CartPerMinute { get; set; } = 90;

    [Range(1, int.MaxValue)]
    public int ToolsPerMinute { get; set; } = 180;

    [Range(1, int.MaxValue)]
    public int UploadsPerMinute { get; set; } = 10;
}
