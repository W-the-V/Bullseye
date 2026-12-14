using System.Net;
using System.Text.RegularExpressions;

namespace Bullseye.IntegrationTests;

/// <summary>Keeps cookies and submits forms the way a browser does, including hidden fields.</summary>
public sealed partial class Browser(HttpClient client)
{
    public HttpClient Client { get; } = client;

    public Task<HttpResponseMessage> GetAsync(string url) => Client.GetAsync(url);

    public async Task<string> ReadAsync(string url)
    {
        var response = await Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        // SubmitAsync sends any token on the page, so it would not notice a form that lacks its own.
        Assert.All(PostForm().Matches(html), form => Assert.Matches(Token(), form.Value));
        return WebUtility.HtmlDecode(html);
    }

    /// <summary>Loads a page for its antiforgery token, then posts the fields to <paramref name="action"/>.</summary>
    public async Task<HttpResponseMessage> SubmitAsync(
        string page, string action, Dictionary<string, string> fields, bool ajax = false)
    {
        var html = await ReadAsync(page);
        var request = new HttpRequestMessage(HttpMethod.Post, action)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(fields)
            {
                ["__RequestVerificationToken"] = Token().Match(html).Groups[1].Value,
            }),
        };
        if (ajax)
        {
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        }

        return await Client.SendAsync(request);
    }

    public Task<HttpResponseMessage> RegisterAsync(string email, string password) =>
        SubmitAsync("/account/register", "/account/register", new()
        {
            ["FirstName"] = "Robin",
            ["LastName"] = "Archer",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
        });

    public Task<HttpResponseMessage> LoginAsync(string email, string password, string returnUrl = "") =>
        SubmitAsync("/account/login", "/account/login", new()
        {
            ["Email"] = email,
            ["Password"] = password,
            ["ReturnUrl"] = returnUrl,
        });

    /// <summary>Confirms the address, which also signs in.</summary>
    public Task<HttpResponseMessage> ConfirmAsync(string link, string password = BullseyeApp.Password)
    {
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri("https://x" + link).Query);
        return SubmitAsync(link, "/account/confirm-email", new()
        {
            ["userId"] = query["userId"]!,
            ["code"] = query["code"]!,
            ["password"] = password,
        });
    }

    public Task<HttpResponseMessage> ResetPasswordAsync(string link, string password)
    {
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri("https://x" + link).Query);
        return SubmitAsync(link, "/account/reset-password", new()
        {
            ["UserId"] = query["userId"]!,
            ["Code"] = query["code"]!,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
        });
    }

    public Task<HttpResponseMessage> AddToCartAsync(int productId, int quantity = 1) =>
        SubmitAsync("/shop", "/cart/add", new()
        {
            ["productId"] = productId.ToString(),
            ["quantity"] = quantity.ToString(),
        }, ajax: true);

    public async Task<HttpResponseMessage> CheckOutAsync(string postalCode = "80202")
    {
        var html = await ReadAsync("/checkout");
        return await SubmitAsync("/checkout", "/checkout", new()
        {
            ["Form.FullName"] = "Robin Archer",
            ["Form.Line1"] = "1 Range Road",
            ["Form.City"] = "Denver",
            ["Form.State"] = "CO",
            ["Form.PostalCode"] = postalCode,
            ["Form.ExpectedTotal"] = ExpectedTotal().Match(html).Groups[1].Value,
        });
    }

    public async Task<bool> IsSignedInAsync() =>
        (await Client.GetAsync("/account/profile")).StatusCode == HttpStatusCode.OK;

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Token();

    [GeneratedRegex("<form[^>]*method=\"post\".*?</form>", RegexOptions.Singleline)]
    private static partial Regex PostForm();

    [GeneratedRegex("name=\"Form.ExpectedTotal\" value=\"([^\"]+)\"")]
    private static partial Regex ExpectedTotal();
}
