using Microsoft.AspNetCore.Identity;

namespace Bullseye.Web.Domain;

public class ApplicationUser : IdentityUser
{
    public required string FirstName { get; set; }
    public required string LastName { get; set; }

    /// <summary>File name, without extension, of one of the pictures in wwwroot/images/avatars.</summary>
    public string Avatar { get; set; } = Avatars.Default;

    /// <summary>A visitor's temporary account behind "Try the demo". It has no password and gets no email.</summary>
    public bool IsDemo { get; set; }

    /// <summary>
    /// Opened for a checkout without sign-up. It has no password and a made-up user name, so the address
    /// in <see cref="ContactEmail"/> stays free for a real account.
    /// </summary>
    public bool IsGuest { get; set; }

    public string? ContactEmail { get; set; }

    /// <summary>Where this customer gets email, or null when nothing can be delivered.</summary>
    public string? DeliveryEmail => IsGuest ? ContactEmail : Email;

    /// <summary>How the customer appears to others, such as "Robin A."</summary>
    public string PublicName => LastName.Length > 0 ? $"{FirstName} {LastName[..1]}." : FirstName;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class Avatars
{
    public const string Default = "archer";

    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        [Default] = "Hooded archer",
        ["fox"] = "Fox with a quiver",
        ["owl"] = "Sharp-eyed owl",
        ["stag"] = "Stag",
        ["bear"] = "Bear with a headband",
    };

    public static string Url(string avatar) => $"/images/avatars/{(All.ContainsKey(avatar) ? avatar : Default)}.svg";
}

public static class Roles
{
    public const string Admin = "Admin";
}
