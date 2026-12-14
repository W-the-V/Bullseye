using System.Net;
using System.Text.RegularExpressions;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.IntegrationTests;

/// <summary>One test for each mistake that a review of the code found, so that it does not come back.</summary>
[Collection(AppCollection.Name)]
public partial class RegressionTests(BullseyeApp app)
{
    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private async Task<Browser> SignInAsAdminAsync()
    {
        var browser = app.OpenBrowser();
        await browser.LoginAsync(BullseyeApp.AdminEmail, BullseyeApp.Password);
        return browser;
    }

    private async Task<Browser> OrderAsGuestAsync(string email, Product product)
    {
        var guest = app.OpenBrowser();
        await guest.AddToCartAsync(product.Id);
        await guest.SubmitAsync("/account/login?returnUrl=%2Fcheckout", "/account/guest", new() { ["GuestEmail"] = email, ["returnUrl"] = "/checkout" });
        await guest.CheckOutAsync();
        return guest;
    }

    private async Task TurnOnTwoFactorAsync(Browser browser)
    {
        var key = AuthenticatorKey().Match(await browser.ReadAsync("/account/security")).Groups[1].Value;
        await browser.SubmitAsync("/account/security", "/account/security/enable", new() { ["code"] = Totp.Now(key), ["password"] = BullseyeApp.Password });
    }

    // ---- Accounts ----

    [Fact]
    public async Task Looking_at_the_security_page_does_not_sign_out_other_devices()
    {
        var (browser, email) = await app.SignUpAsync();
        string? Stamp() => app.Query(db => db.Users.Single(u => u.Email == email).SecurityStamp);
        var before = Stamp();

        var key = AuthenticatorKey().Match(await browser.ReadAsync("/account/security")).Groups[1].Value;

        Assert.Equal(before, Stamp());
        Assert.Equal(key, AuthenticatorKey().Match(await browser.ReadAsync("/account/security")).Groups[1].Value);
    }

    [Fact]
    public async Task The_right_password_never_locks_an_account_with_two_step_sign_in()
    {
        var (browser, email) = await app.SignUpAsync();
        await TurnOnTwoFactorAsync(browser);

        for (var i = 0; i < AccountGuard.MaxAttempts + 2; i++)
        {
            var response = await app.OpenBrowser().LoginAsync(email, BullseyeApp.Password);
            Assert.StartsWith("/account/login/code", response.Headers.Location?.OriginalString);
        }
    }

    [Fact]
    public async Task Wrong_codes_lock_an_account_even_between_right_passwords()
    {
        var (browser, email) = await app.SignUpAsync();
        await TurnOnTwoFactorAsync(browser);
        for (var i = 0; i < AccountGuard.MaxAttempts; i++)
        {
            var thief = app.OpenBrowser();
            await thief.LoginAsync(email, BullseyeApp.Password);
            await thief.SubmitAsync("/account/login/code", "/account/login/code", new() { ["Code"] = "000000" });
        }

        Assert.NotNull(app.Query(db => db.Users.Single(u => u.Email == email).LockoutEnd));
        Assert.Equal(HttpStatusCode.OK, (await app.OpenBrowser().LoginAsync(email, BullseyeApp.Password)).StatusCode);
    }

    [Fact]
    public async Task An_admin_helps_a_customer_who_lost_their_phone()
    {
        var (browser, email) = await app.SignUpAsync();
        await TurnOnTwoFactorAsync(browser);
        var id = app.Query(db => db.Users.Single(u => u.Email == email).Id);

        await (await SignInAsAdminAsync()).SubmitAsync($"/admin/customers/details/{id}", $"/admin/customers/turnofftwofactor/{id}", []);

        var again = app.OpenBrowser();
        await again.LoginAsync(email, BullseyeApp.Password);
        Assert.True(await again.IsSignedInAsync());
        Assert.True(app.Query(db => db.AuditEntries.Any(a => a.Action.Contains(email))));
    }

    // ---- Guests ----

    [Fact]
    public async Task A_guest_order_moves_into_an_existing_account_and_can_be_cancelled_by_an_admin()
    {
        var (_, email) = await app.SignUpAsync();
        var userId = app.Query(db => db.Users.Single(u => u.Email == email).Id);
        await OrderAsGuestAsync(email.ToUpperInvariant(), app.AddProduct());
        var order = app.Query(db => db.Orders.AsNoTracking().Single(o => o.Email.ToLower() == email.ToLower()));
        Assert.NotEqual(userId, order.UserId);

        await app.OpenBrowser().LoginAsync(email, BullseyeApp.Password);
        Assert.Equal(userId, app.Query(db => db.Orders.Single(o => o.Id == order.Id).UserId));

        app.Query(db => db.WalletTransactions.Where(t => t.UserId == userId).ExecuteDelete());
        app.Query(db => db.Wallets.Where(w => w.UserId == userId).ExecuteDelete()); // An account that never opened one.
        var admin = await SignInAsAdminAsync();
        var page = $"/admin/orders/details/{order.OrderNumber}";
        var response = await admin.SubmitAsync(page, $"/admin/orders/setstatus/{order.OrderNumber}", new() { ["status"] = "Cancelled" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(OrderStatus.Cancelled, app.Query(db => db.Orders.Single(o => o.Id == order.Id).Status));
    }

    [Fact]
    public async Task An_address_gets_only_so_many_guest_orders_an_hour()
    {
        var email = NewEmail();
        var product = app.AddProduct(stock: 50);

        for (var i = 0; i < GuestService.MaxOrdersPerHour + 1; i++)
        {
            await OrderAsGuestAsync(email, product);
        }

        Assert.Equal(GuestService.MaxOrdersPerHour, app.Query(db => db.Orders.Count(o => o.Email == email)));
    }

    // ---- Input ----

    [Theory]
    [InlineData("/tools/arrow-finder?DrawWeight=NaN&ArrowLength=29&PointWeight=100", HttpStatusCode.OK)]
    [InlineData("/tools/arrow-finder?DrawWeight=1e10&ArrowLength=29&PointWeight=100", HttpStatusCode.OK)]
    [InlineData("/bow-builder/flight?bow=1&arrow=1&draw=NaN", HttpStatusCode.BadRequest)]
    [InlineData("/bow-builder/flight?bow=1&arrow=1&pull=1e10", HttpStatusCode.BadRequest)]
    public async Task Numbers_that_are_none_are_refused(string url, HttpStatusCode expected) =>
        Assert.Equal(expected, (await app.OpenBrowser().GetAsync(url)).StatusCode);

    [Fact]
    public async Task A_form_with_a_nul_character_is_refused()
    {
        var response = await app.OpenBrowser().LoginAsync("someone\0@example.com", "a\0b");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Search_ignores_common_words_and_finds_half_a_name()
    {
        var name = app.Query(db => db.Products.Where(p => p.IsActive && p.Description != "").OrderBy(p => p.Id).First().Name);
        var longest = name.Split(' ').MaxBy(w => w.Length)!;
        var browser = app.OpenBrowser();

        Assert.Contains(name, await browser.ReadAsync($"/shop?q={Uri.EscapeDataString($"what is the {longest}")}"));
        Assert.Contains(name, await browser.ReadAsync($"/shop?q={Uri.EscapeDataString(longest[..^1])}"));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/shop")]
    [InlineData("/account/login")]
    public async Task Scripts_and_styles_have_names_that_browsers_may_keep_for_good(string url)
    {
        var browser = app.OpenBrowser();
        var match = Regex.Match(await browser.ReadAsync(url), "href=\"(/css/site\\.[a-z0-9]{6,}\\.css)\"");

        Assert.True(match.Success);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(match.Groups[1].Value)).StatusCode);
    }

    // ---- Addresses and comparing ----

    [Fact]
    public async Task Deleting_the_default_address_makes_another_one_the_default()
    {
        var (browser, userId) = await app.SignUpWithIdAsync();
        foreach (var line in new[] { "1 First Road", "2 Second Road" })
        {
            await browser.SubmitAsync("/account/addresses/new", "/account/addresses/new", new()
            {
                ["FullName"] = "Robin Archer",
                ["Line1"] = line,
                ["City"] = "Denver",
                ["State"] = "CO",
                ["PostalCode"] = "80202",
            });
        }

        var first = app.Query(db => db.SavedAddresses.Single(a => a.UserId == userId && a.IsDefault).Id);
        await browser.SubmitAsync("/account/addresses", $"/account/addresses/{first}/delete", []);

        Assert.True(app.Query(db => db.SavedAddresses.Single(a => a.UserId == userId).IsDefault));
    }

    [Fact]
    public async Task Comparing_answers_scripts_with_the_bar_and_forgets_hidden_products()
    {
        var browser = app.OpenBrowser();
        var products = Enumerable.Range(0, 5).Select(_ => app.AddProduct()).ToList();
        async Task<HttpResponseMessage> AddAsync(Product p) =>
            await browser.SubmitAsync("/shop", "/compare/add", new() { ["productId"] = p.Id.ToString(), ["returnUrl"] = "/shop?page=2" }, ajax: true);

        var bar = await (await AddAsync(products[0])).Content.ReadAsStringAsync();
        Assert.Contains($"data-compared=\"{products[0].Id}\"", bar);
        Assert.Contains("value=\"/shop?page=2\"", bar);
        foreach (var product in products[1..4])
        {
            await AddAsync(product);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await AddAsync(products[4])).StatusCode);
        app.Query(db => db.Products.Where(p => p.Id == products[0].Id).ExecuteUpdate(set => set.SetProperty(p => p.IsActive, false)));
        Assert.Equal(HttpStatusCode.OK, (await AddAsync(products[4])).StatusCode);
    }

    [GeneratedRegex("<code[^>]*>([A-Za-z2-7 ]{20,})</code>")]
    private static partial Regex AuthenticatorKey();
}
