using System.Net;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bullseye.IntegrationTests;

[Collection(AppCollection.Name)]
public class AccountTests(BullseyeApp app)
{
    private const string NewPassword = "a different long phrase";

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    [Fact]
    public async Task Sign_up_confirm_sign_in_and_sign_out()
    {
        var browser = app.OpenBrowser();
        var email = NewEmail();

        var registered = await browser.RegisterAsync(email, BullseyeApp.Password);
        Assert.Equal("/account/check-email", registered.Headers.Location?.ToString());
        Assert.False(await browser.IsSignedInAsync());

        // Whoever opens the email but did not choose the password cannot activate someone else's account.
        var link = app.Email.LinkFor(email, "Confirm your");
        await browser.ConfirmAsync(link, "not the password");
        Assert.False(app.Query(db => db.Users.Single(u => u.Email == email).EmailConfirmed));

        Assert.Equal(HttpStatusCode.Redirect, (await browser.ConfirmAsync(link)).StatusCode);
        Assert.True(await browser.IsSignedInAsync());

        await browser.SubmitAsync("/shop", "/account/logout", []);
        Assert.False(await browser.IsSignedInAsync());

        await browser.LoginAsync(email, BullseyeApp.Password);
        Assert.True(await browser.IsSignedInAsync());
    }

    [Fact]
    public async Task Unconfirmed_account_cannot_sign_in_but_gets_a_new_link()
    {
        var browser = app.OpenBrowser();
        var email = NewEmail();
        await browser.RegisterAsync(email, BullseyeApp.Password);

        var response = await browser.LoginAsync(email, BullseyeApp.Password);

        Assert.Contains("Confirm your email", await response.Content.ReadAsStringAsync());
        Assert.False(await browser.IsSignedInAsync());
        Assert.Equal(2, app.Email.To(email).Count);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("aaaaaaaaaaaaaaaa")]
    public async Task Weak_passwords_are_refused(string password)
    {
        var email = NewEmail();

        var response = await app.OpenBrowser().RegisterAsync(email, password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(app.Email.To(email));
    }

    [Fact]
    public async Task Signing_up_with_a_taken_address_looks_the_same_and_changes_nothing()
    {
        var (_, email) = await app.SignUpAsync();

        var response = await app.OpenBrowser().RegisterAsync(email, NewPassword);

        Assert.Equal("/account/check-email", response.Headers.Location?.ToString());
        Assert.Contains(app.Email.To(email), m => m.Subject.StartsWith("You already have"));
        Assert.Contains("incorrect", await (await app.OpenBrowser().LoginAsync(email, NewPassword)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Owner_of_an_address_someone_else_signed_up_chooses_their_own_password()
    {
        var email = NewEmail();
        await app.OpenBrowser().RegisterAsync(email, "password the stranger knows");

        await app.OpenBrowser().RegisterAsync(email, NewPassword);
        await app.OpenBrowser().ResetPasswordAsync(app.Email.LinkFor(email, "Finish setting up"), NewPassword);

        var stranger = app.OpenBrowser();
        await stranger.LoginAsync(email, "password the stranger knows");
        Assert.False(await stranger.IsSignedInAsync());
        var owner = app.OpenBrowser();
        await owner.LoginAsync(email, NewPassword);
        Assert.True(await owner.IsSignedInAsync());
    }

    [Fact]
    public async Task Forgotten_password_can_be_reset_once()
    {
        var (_, email) = await app.SignUpAsync();
        var browser = app.OpenBrowser();

        await browser.SubmitAsync("/account/forgot-password", "/account/forgot-password", new() { ["Email"] = email });
        var link = app.Email.LinkFor(email, "Reset your");
        var reset = await browser.ResetPasswordAsync(link, NewPassword);

        Assert.Equal("/account/login", reset.Headers.Location?.ToString());
        Assert.Contains(app.Email.To(email), m => m.Subject.Contains("was changed"));
        await browser.LoginAsync(email, BullseyeApp.Password);
        Assert.False(await browser.IsSignedInAsync());
        await browser.LoginAsync(email, NewPassword);
        Assert.True(await browser.IsSignedInAsync());

        var reuse = await app.OpenBrowser().ResetPasswordAsync(link, "yet another long phrase");
        Assert.Contains("no longer works", await reuse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Forgot_password_answers_the_same_for_unknown_addresses()
    {
        var email = NewEmail();

        var response = await app.OpenBrowser().SubmitAsync(
            "/account/forgot-password", "/account/forgot-password", new() { ["Email"] = email });

        Assert.Equal("/account/forgot-password/sent", response.Headers.Location?.ToString());
        Assert.Empty(app.Email.To(email));
    }

    [Theory]
    [InlineData("/account/reset-password")]
    [InlineData("/account/confirm-email")]
    public async Task Incomplete_links_show_the_expired_page(string url) =>
        Assert.Contains("no longer works", await app.OpenBrowser().ReadAsync(url));

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_without_revealing_it()
    {
        var (_, email) = await app.SignUpAsync();
        var browser = app.OpenBrowser();
        for (var i = 0; i < 5; i++)
        {
            await browser.LoginAsync(email, "wrong wrong wrong");
        }

        var locked = await (await browser.LoginAsync(email, BullseyeApp.Password)).Content.ReadAsStringAsync();
        var unknown = await (await browser.LoginAsync(NewEmail(), BullseyeApp.Password)).Content.ReadAsStringAsync();

        Assert.False(await browser.IsSignedInAsync());
        Assert.Contains("Email or password is incorrect", locked);
        Assert.Contains("Email or password is incorrect", unknown);
    }

    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example/")]
    [InlineData("/\\evil.example/")]
    public async Task Sign_in_does_not_redirect_to_other_sites(string returnUrl)
    {
        var (_, email) = await app.SignUpAsync();

        var response = await app.OpenBrowser().LoginAsync(email, BullseyeApp.Password, returnUrl);

        Assert.Equal("/", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Repeated_sign_in_attempts_are_rate_limited()
    {
        await using var limited = app.WithWebHostBuilder(b => b.UseSetting("RateLimits:AuthPerMinute", "3"));
        var browser = app.OpenBrowser(limited);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await browser.LoginAsync("nobody@example.com", "wrong wrong wrong")).StatusCode);
        }

        var response = await browser.LoginAsync("nobody@example.com", "wrong wrong wrong");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Contains("Too many attempts", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Parallel_guesses_cannot_outrun_the_lockout()
    {
        var (_, email) = await app.SignUpAsync();
        var userId = app.Query(db => db.Users.Single(u => u.Email == email).Id);

        var allowed = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            using var scope = app.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AccountGuard>().TryBeginSignInAsync(userId);
        })));

        Assert.Equal(AccountGuard.MaxAttempts, allowed.Count(a => a));
        var browser = app.OpenBrowser();
        await browser.LoginAsync(email, BullseyeApp.Password);
        Assert.False(await browser.IsSignedInAsync());
    }

    [Fact]
    public async Task Lockout_ends_after_its_time_and_a_correct_password_clears_the_count()
    {
        var (_, email) = await app.SignUpAsync();
        app.Query(db => db.Users.Where(u => u.Email == email).ExecuteUpdate(set => set
            .SetProperty(u => u.AccessFailedCount, AccountGuard.MaxAttempts)
            .SetProperty(u => u.LockoutEnd, DateTimeOffset.UtcNow.AddSeconds(-1))));
        var browser = app.OpenBrowser();

        await browser.LoginAsync(email, BullseyeApp.Password);

        Assert.True(await browser.IsSignedInAsync());
        Assert.Equal(0, app.Query(db => db.Users.Single(u => u.Email == email).AccessFailedCount));
    }

    [Fact]
    public async Task A_stranger_cannot_get_a_new_confirmation_link_sent_after_the_owner_signs_up()
    {
        const string strangersPassword = "password the stranger knows";
        var email = NewEmail();
        await app.OpenBrowser().RegisterAsync(email, strangersPassword);
        var strangersLink = app.Email.LinkFor(email, "Confirm your");
        await app.OpenBrowser().RegisterAsync(email, NewPassword);
        var sent = app.Email.To(email).Count;

        await app.OpenBrowser().LoginAsync(email, strangersPassword);
        var confirm = await app.OpenBrowser().ConfirmAsync(strangersLink);

        Assert.Equal(sent, app.Email.To(email).Count);
        Assert.Contains("no longer works", await confirm.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Addresses_with_an_apostrophe_can_sign_up()
    {
        var email = $"o'brien-{Guid.NewGuid():N}@example.com";

        var response = await app.OpenBrowser().RegisterAsync(email, BullseyeApp.Password);

        Assert.Equal("/account/check-email", response.Headers.Location?.ToString());
        Assert.Single(app.Email.To(email));
    }

    [Fact]
    public async Task Undeliverable_addresses_are_refused() =>
        Assert.Contains("Enter a valid email address",
            await (await app.OpenBrowser().RegisterAsync("x@-..", BullseyeApp.Password)).Content.ReadAsStringAsync());

    [Fact]
    public async Task Behind_a_trusted_proxy_cookies_are_secure_and_plain_http_redirects()
    {
        await using var secure = app.WithWebHostBuilder(b =>
        {
            b.UseSetting("Site:RequireHttps", "true");
            b.UseSetting("Site:TrustedProxyNetworks:0", "10.0.0.0/8");
            b.ConfigureTestServices(s => s.AddSingleton<IStartupFilter>(new FakeProxyAddress()));
        });
        var client = app.OpenBrowser(secure).Client;

        Assert.Equal(HttpStatusCode.TemporaryRedirect, (await client.GetAsync("/account/login")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);

        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        var response = await client.GetAsync("/account/login");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.All(response.Headers.GetValues("Set-Cookie"), cookie => Assert.Contains("secure", cookie));
    }

    private sealed class FakeProxyAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => builder =>
        {
            builder.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
                return following(context);
            });
            next(builder);
        };
    }
}
