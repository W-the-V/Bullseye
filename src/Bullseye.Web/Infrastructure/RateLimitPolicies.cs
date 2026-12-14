using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Bullseye.Web.Options;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Infrastructure;

public static class RateLimitPolicies
{
    /// <summary>Sign-in, sign-up and password posts, shared per client address.</summary>
    public const string Auth = "auth";

    /// <summary>Cart, checkout, wallet and review writes, and search suggestions.</summary>
    public const string Cart = "cart";

    /// <summary>Flight calculations in the bow builder, which take more computing than a page.</summary>
    public const string Tools = "tools";

    /// <summary>Forms that take photos, which are decoded and stored.</summary>
    public const string Uploads = "uploads";

    public static IServiceCollection AddBullseyeRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                return ValueTask.CompletedTask;
            };
            limiter.AddPolicy(Auth, http => PerClient(http, o => o.AuthPerMinute));
            limiter.AddPolicy(Cart, http => PerClient(http, o => o.CartPerMinute));
            limiter.AddPolicy(Tools, http => PerClient(http, o => o.ToolsPerMinute));
            limiter.AddPolicy(Uploads, http => PerClient(http, o => o.UploadsPerMinute));
        });

    /// <summary>An IPv6 customer controls a whole /64, so the key is that network, not the address.</summary>
    public static string ClientKey(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8))
            : address.ToString();
    }

    private static RateLimitPartition<string> PerClient(HttpContext http, Func<RateLimitOptions, int> limit)
    {
        var options = http.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetSlidingWindowLimiter(
            ClientKey(http.Connection.RemoteIpAddress),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = limit(options),
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6,
            });
    }
}
