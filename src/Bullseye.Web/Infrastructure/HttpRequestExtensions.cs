namespace Bullseye.Web.Infrastructure;

public static class HttpRequestExtensions
{
    /// <summary>True for jQuery requests, which get JSON or a fragment instead of a redirect.</summary>
    public static bool IsAjax(this HttpRequest request) =>
        request.Headers.XRequestedWith == "XMLHttpRequest";
}
