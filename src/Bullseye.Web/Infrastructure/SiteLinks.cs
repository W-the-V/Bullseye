using Bullseye.Web.Options;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Infrastructure;

/// <summary>Absolute links for emails, always on the configured public origin.</summary>
public class SiteLinks(LinkGenerator links, IOptions<SiteOptions> site)
{
    public string Action(string controller, string action, object? values = null)
    {
        var path = links.GetPathByAction(action, controller, values)
            ?? throw new InvalidOperationException($"No route for {controller}.{action}.");
        return Absolute(path);
    }

    /// <param name="path">Starts with a slash.</param>
    public string Absolute(string path) => site.Value.PublicBaseUrl.TrimEnd('/') + path;
}
