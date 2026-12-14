using System.ComponentModel.DataAnnotations;
using Bullseye.Web.Domain;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Bullseye.Web.Models;

public class RegisterModel
{
    [Required(ErrorMessage = "Enter your first name."), StringLength(60), Display(Name = "First name")]
    public string FirstName { get; set; } = "";

    [Required(ErrorMessage = "Enter your last name."), StringLength(60), Display(Name = "Last name")]
    public string LastName { get; set; } = "";

    [Required(ErrorMessage = "Enter your email address."), EmailAddress(ErrorMessage = "Enter a valid email address."), DeliverableEmail]
    [StringLength(256), Display(Name = "Email")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Choose a password."), DataType(DataType.Password)]
    [StringLength(128, MinimumLength = 12, ErrorMessage = "Use at least 12 characters.")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Enter your password again."), DataType(DataType.Password), Display(Name = "Confirm password")]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";
}

public class LoginModel
{
    [Required(ErrorMessage = "Enter your email address."), EmailAddress(ErrorMessage = "Enter a valid email address."), DeliverableEmail]
    [StringLength(256)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter your password."), DataType(DataType.Password), StringLength(128)]
    public string Password { get; set; } = "";

    [Display(Name = "Keep me signed in")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }

    [BindNever]
    public bool ShowDemo { get; set; }

    [BindNever]
    public bool ShowGuest { get; set; }
}

public class GuestModel
{
    [Required, EmailAddress, DeliverableEmail, StringLength(256)]
    public string GuestEmail { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public class LoginCodeModel
{
    [Required(ErrorMessage = "Enter the code."), StringLength(20), Display(Name = "Code")]
    public string Code { get; set; } = "";

    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

/// <param name="Key">The secret in groups of four, for typing into an app.</param>
/// <param name="QrCode">The same as an image, in a data address.</param>
public record AuthenticatorSetup(string Key, string QrCode);

public record SecurityPage(bool IsEnabled, int RecoveryCodesLeft, AuthenticatorSetup? Setup, bool IsRequired);

public class DeleteAccountModel
{
    [Required(ErrorMessage = "Enter your password."), DataType(DataType.Password), StringLength(128)]
    public string Password { get; set; } = "";
}

public class ForgotPasswordModel
{
    [Required(ErrorMessage = "Enter your email address."), EmailAddress(ErrorMessage = "Enter a valid email address."), DeliverableEmail]
    [StringLength(256)]
    public string Email { get; set; } = "";
}

public class ResetPasswordModel
{
    [Required]
    public string UserId { get; set; } = "";

    [Required]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "Choose a password."), DataType(DataType.Password), Display(Name = "New password")]
    [StringLength(128, MinimumLength = 12, ErrorMessage = "Use at least 12 characters.")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Enter your password again."), DataType(DataType.Password), Display(Name = "Confirm new password")]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";
}

public record ConfirmEmailModel(string UserId, string Code);

public class ProfileModel : IValidatableObject
{
    [Display(Name = "Profile picture")]
    public string Avatar { get; set; } = Avatars.Default;

    [BindNever]
    public bool IsDemo { get; set; }

    [Required(ErrorMessage = "Enter your first name."), StringLength(60), Display(Name = "First name")]
    public string FirstName { get; set; } = "";

    [Required(ErrorMessage = "Enter your last name."), StringLength(60), Display(Name = "Last name")]
    public string LastName { get; set; } = "";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Avatars.All.ContainsKey(Avatar ?? ""))
        {
            yield return new ValidationResult("Choose one of the pictures.", [nameof(Avatar)]);
        }
    }
}

public class ChangePasswordModel
{
    [Required(ErrorMessage = "Enter your current password."), DataType(DataType.Password), Display(Name = "Current password")]
    [StringLength(128)]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Choose a password."), DataType(DataType.Password), Display(Name = "New password")]
    [StringLength(128, MinimumLength = 12, ErrorMessage = "Use at least 12 characters.")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = "Enter your password again."), DataType(DataType.Password), Display(Name = "Confirm new password")]
    [Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";
}
