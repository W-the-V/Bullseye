using Bullseye.Web.Options;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Infrastructure;

/// <summary>Short lists of products kept in the visitor's browser: what they looked at and what they compare.</summary>
public class ProductLists(IHttpContextAccessor accessor, IOptions<SiteOptions> site)
{
    public const int MaxCompared = 4;
    private const int MaxViewed = 9;

    public IReadOnlyList<int> Viewed => Read("bullseye.viewed", MaxViewed);
    public IReadOnlyList<int> Compared => Read("bullseye.compare", MaxCompared);

    public void AddViewed(int productId) =>
        Write("bullseye.viewed", Viewed.Where(id => id != productId).Prepend(productId).Take(MaxViewed));

    /// <summary>False when the list is full.</summary>
    public bool AddCompared(int productId)
    {
        var ids = Compared;
        if (ids.Contains(productId))
        {
            return true;
        }

        if (ids.Count >= MaxCompared)
        {
            return false;
        }

        Write("bullseye.compare", ids.Append(productId));
        return true;
    }

    /// <summary>Forgets products that have left the shop, which would take up room without being shown.</summary>
    public void KeepCompared(IEnumerable<int> existing)
    {
        var kept = Compared.Intersect(existing).ToList();
        if (kept.Count < Compared.Count)
        {
            Write("bullseye.compare", kept);
        }
    }

    public void RemoveCompared(int productId) => Write("bullseye.compare", Compared.Where(id => id != productId));

    public void ClearCompared() => Write("bullseye.compare", []);

    private HttpContext Http => accessor.HttpContext ?? throw new InvalidOperationException("Needs an active request.");

    private List<int> Read(string cookie, int max) =>
        (Http.Items[cookie] as string ?? Http.Request.Cookies[cookie] ?? "").Split('-', max + 1, StringSplitOptions.RemoveEmptyEntries)
        .Select(text => int.TryParse(text, out var id) ? id : 0).Where(id => id > 0).Distinct().Take(max).ToList();

    private void Write(string cookie, IEnumerable<int> ids)
    {
        var value = string.Join('-', ids);
        Http.Items[cookie] = value; // What this request reads from now on.
        var options = new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = site.Value.RequireHttps,
            MaxAge = TimeSpan.FromDays(30),
        };
        if (value.Length == 0)
        {
            Http.Response.Cookies.Delete(cookie, options);
        }
        else
        {
            Http.Response.Cookies.Append(cookie, value, options);
        }
    }
}
