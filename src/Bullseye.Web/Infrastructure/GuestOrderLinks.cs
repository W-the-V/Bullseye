using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Bullseye.Web.Infrastructure;

/// <summary>
/// Links that open one order without signing in, for customers who checked out as a guest. The key is
/// the encrypted order number and expires, so it cannot be guessed or turned into another order's key.
/// </summary>
public class GuestOrderLinks(IDataProtectionProvider protection, SiteLinks links)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    private readonly ITimeLimitedDataProtector _protector =
        protection.CreateProtector("Bullseye.GuestOrder").ToTimeLimitedDataProtector();

    public string Create(string orderNumber) =>
        links.Action("Orders", "Guest", new { key = _protector.Protect(orderNumber, Lifetime) });

    public string? ReadOrderNumber(string? key)
    {
        try
        {
            return string.IsNullOrEmpty(key) ? null : _protector.Unprotect(key);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
