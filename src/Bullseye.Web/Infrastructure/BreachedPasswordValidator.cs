using System.Security.Cryptography;
using System.Text;
using Bullseye.Web.Domain;
using Bullseye.Web.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Infrastructure;

/// <summary>
/// Refuses passwords that are known from data breaches, using the Have I Been Pwned range service. It is
/// sent the first 5 of the 40 characters of the password's hash and answers with every match, so it learns
/// neither the password nor whether it was on the list. When it cannot be reached the password is accepted.
/// </summary>
public class BreachedPasswordValidator(
    IHttpClientFactory clients, IOptions<PasswordCheckOptions> options, ILogger<BreachedPasswordValidator> logger)
    : IPasswordValidator<ApplicationUser>
{
    public const string ClientName = "breached-passwords";

    private (string Hash, bool IsBreached)? _last;

    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
    {
        if (!options.Value.Enabled || string.IsNullOrEmpty(password) || !await IsBreachedAsync(password))
        {
            return IdentityResult.Success;
        }

        return IdentityResult.Failed(new IdentityError
        {
            Code = "PasswordBreached",
            Description = "This password has appeared in a data breach at another site. Choose a different one.",
        });
    }

    private async Task<bool> IsBreachedAsync(string password)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
        if (_last?.Hash == hash)
        {
            return _last.Value.IsBreached; // Sign-up validates twice.
        }

        try
        {
            var matches = await clients.CreateClient(ClientName).GetStringAsync($"range/{hash[..5]}");
            var breached = matches.Split('\n').Any(line =>
                line.StartsWith(hash[5..], StringComparison.OrdinalIgnoreCase) && !line.TrimEnd().EndsWith(":0"));
            _last = (hash, breached);
            return breached;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("The breached-password service did not answer; accepted the password without it");
            return false;
        }
    }
}
