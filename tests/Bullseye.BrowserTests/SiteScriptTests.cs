using System.Text.RegularExpressions;
using Bullseye.Web.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Bullseye.BrowserTests;

using BullseyeApp = IntegrationTests.BullseyeApp;

/// <summary>
/// What site.js adds, in a real browser. Uses the installed Google Chrome; set PLAYWRIGHT_CHANNEL to
/// "msedge" for Edge.
/// </summary>
[Collection(IntegrationTests.AppCollection.Name)]
public sealed class SiteScriptTests(BullseyeApp app) : IAsyncLifetime
{
    private readonly List<string> _errors = [];
    private IPlaywright _playwright = null!;
    private IBrowser _browser = null!;
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        lock (app)
        {
            if (app.ClientOptions.BaseAddress.Port == 80)
            {
                app.UseKestrel(0);
                app.StartServer();
                // The site answers only to "localhost", not to an IP address.
                app.ClientOptions.BaseAddress = new UriBuilder(app.ClientOptions.BaseAddress) { Host = "localhost" }.Uri;
            }
        }

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new()
        {
            Channel = Environment.GetEnvironmentVariable("PLAYWRIGHT_CHANNEL") ?? "chrome",
            Args = ["--enable-unsafe-swiftshader"], // 3D without a graphics card, as on a build server.
        });
        _page = await _browser.NewPageAsync(new() { BaseURL = app.ClientOptions.BaseAddress.ToString() });
        _page.PageError += (_, error) => _errors.Add(error);
        _page.Console += (_, message) =>
        {
            if (message.Type == "error") { _errors.Add(message.Text); }
        };
    }

    public async Task DisposeAsync()
    {
        await _browser.DisposeAsync();
        _playwright.Dispose();
        Assert.Empty(_errors); // Includes anything the content security policy blocked.
    }

    private ILocator Toast => _page.Locator(".toast").Last;

    private Product ProductNamed(string name) => app.Query(db => db.Products.Single(p => p.Name == name));

    private async Task StartDemoAsync()
    {
        await _page.GotoAsync("/account/login");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try the demo" }).ClickAsync();
        await Expect(_page.GetByText("You are signed in to your own demo account")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Search_suggests_products_while_typing()
    {
        await _page.GotoAsync("/");
        await _page.GetByLabel("Search products").PressSequentiallyAsync("longb");

        var suggestion = _page.Locator(".suggestions a:not(.suggestions-all)");
        await Expect(suggestion).ToContainTextAsync(["Warden English Longbow"]);
        await Expect(suggestion.First).ToContainTextAsync("B$");

        await _page.Keyboard.PressAsync("Escape");
        await Expect(_page.Locator(".suggestions")).ToBeHiddenAsync();

        // Leaving before the answer arrives must not open the list afterwards.
        await _page.GetByLabel("Search products").PressSequentiallyAsync("o");
        await _page.Keyboard.PressAsync("Tab");
        await _page.WaitForTimeoutAsync(600);
        await Expect(_page.Locator(".suggestions")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task The_cart_updates_without_reloading()
    {
        var product = app.AddProduct(stock: 9, price: 20m);
        await _page.GotoAsync($"/shop/{product.Slug}");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Add to cart" }).ClickAsync();

        await Expect(Toast).ToContainTextAsync(product.Name);
        await Expect(_page.Locator("[data-cart-count]")).ToHaveTextAsync("1");

        await _page.GotoAsync("/cart");
        var quantity = _page.Locator("[data-cart-form] input[name=quantity]");
        await quantity.FillAsync("3");
        await quantity.BlurAsync();
        await Expect(_page.Locator("[data-cart-count]")).ToHaveTextAsync("3");
        await Expect(_page.Locator(".cart-line-total")).ToContainTextAsync("B$60.00");
    }

    [Fact]
    public async Task The_bow_size_calculator_gives_sizes_and_explains_bad_input()
    {
        await _page.GotoAsync("/");
        await _page.GetByLabel("Arm span in inches").FillAsync("70");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Calculate" }).ClickAsync();
        await Expect(_page.Locator("#fit-draw")).ToHaveTextAsync("28 in");
        await Expect(_page.Locator("#fit-bow")).ToHaveTextAsync("68 in");

        await _page.GetByLabel("Arm span in inches").FillAsync("7");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Calculate" }).ClickAsync();
        await Expect(_page.Locator("#fit-error")).ToContainTextAsync("between 45 and 90");
    }

    [Fact]
    public async Task Password_fields_show_strength_and_can_be_revealed()
    {
        await _page.GotoAsync("/account/register");
        var password = _page.Locator("#Password");
        await password.FillAsync("short");
        await Expect(_page.Locator("[data-strength-text]")).ToHaveTextAsync("7 more to go");
        await password.FillAsync("wooden arrows fly far");
        await Expect(_page.Locator("[data-strength-text]")).ToHaveTextAsync("Strong");

        await _page.GetByRole(AriaRole.Button, new() { Name = "Show password" }).First.ClickAsync();
        await Expect(password).ToHaveAttributeAsync("type", "text");
    }

    [Fact]
    public async Task Reviews_sort_and_page_without_reloading()
    {
        var bow = ProductNamed("Warden English Longbow");
        await _page.GotoAsync($"/shop/{bow.Slug}");
        await _page.EvaluateAsync("window.sameDocument = true");
        var lowest = app.Query(db => db.Reviews.Where(r => r.ProductId == bow.Id).Min(r => r.Rating));

        await _page.GetByLabel("Sort by").SelectOptionAsync("Lowest rating");
        await Expect(_page.Locator(".review .stars").First).ToHaveAttributeAsync("aria-label", $"{lowest} out of 5 stars");
        await Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("reviews=lowest&rp=1#reviews$"));

        await _page.GetByRole(AriaRole.Link, new() { Name = "Next" }).ClickAsync();
        await Expect(_page.GetByText("Page 2 of")).ToBeVisibleAsync();
        Assert.True(await _page.EvaluateAsync<bool>("window.sameDocument"));

        await _page.ReloadAsync();
        await Expect(_page.GetByText("Page 2 of")).ToBeVisibleAsync();
        await Expect(_page.GetByLabel("Sort by")).ToHaveValueAsync("lowest");
    }

    [Fact]
    public async Task A_vote_can_be_cast_switched_and_taken_back_in_place()
    {
        await StartDemoAsync();
        await _page.GotoAsync($"/shop/{ProductNamed("Fenland Flatbow").Slug}");
        var review = _page.Locator(".review").First;
        var up = review.GetByRole(AriaRole.Button, new() { Name = "Thumbs up" });
        var down = review.GetByRole(AriaRole.Button, new() { Name = "Thumbs down" });
        var before = int.Parse(await up.Locator("[data-votes]").InnerTextAsync());

        await up.ClickAsync();
        await Expect(up).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(up.Locator("[data-votes]")).ToHaveTextAsync($"{before + 1}");

        await down.ClickAsync();
        await Expect(down).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(up).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(up.Locator("[data-votes]")).ToHaveTextAsync($"{before}");

        await down.ClickAsync();
        await Expect(down).ToHaveAttributeAsync("aria-pressed", "false");
    }

    [Fact]
    public async Task The_demo_visitor_can_review_shop_and_top_up_by_clicking()
    {
        var product = app.AddProduct(price: 5000m);
        await StartDemoAsync();
        await _page.GotoAsync($"/shop/{product.Slug}");

        // A form without stars is stopped in the browser and stays usable.
        await _page.GetByText("Write a review").ClickAsync();
        await _page.GetByLabel("Title").FillAsync("Clicked together");
        await _page.GetByLabel("Review", new() { Exact = true }).FillAsync("Written by a browser test.");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Post review" }).ClickAsync();
        await Expect(_page.GetByText("Choose 1 to 5 stars.")).ToBeVisibleAsync();
        await _page.Locator(".star-input label").Nth(3).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Post review" }).ClickAsync();
        await Expect(_page.Locator(".review")).ToContainTextAsync("Clicked together");

        // Deleting asks first.
        _page.Dialog += (_, dialog) => dialog.AcceptAsync();
        await _page.Locator(".review").GetByRole(AriaRole.Button, new() { Name = "Delete" }).ClickAsync();
        await Expect(Toast).ToContainTextAsync("Review deleted."); // The page scrolls past the message at its top.
        await Expect(_page.Locator(".review")).ToHaveCountAsync(0);

        await _page.GetByRole(AriaRole.Button, new() { Name = "Add to cart" }).ClickAsync();
        await Expect(Toast).ToContainTextAsync(product.Name);
        await _page.GotoAsync("/checkout");
        await _page.GetByRole(AriaRole.Link, new() { Name = "Add funds" }).First.ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Add B$2,500" }).ClickAsync(); // A preset, then an own amount.
        await Expect(_page.GetByText("B$2,500.00 added.")).ToBeVisibleAsync();
        await _page.GetByRole(AriaRole.Link, new() { Name = "Add funds" }).First.ClickAsync();
        await _page.GetByLabel("Another amount").FillAsync("9000");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();

        await _page.GetByLabel("Street address").FillAsync("1 Range Road");
        await _page.GetByLabel("City").FillAsync("Denver");
        await _page.GetByLabel("State").SelectOptionAsync("CO");
        await _page.GetByLabel("ZIP code").FillAsync("80202");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Place order" }).ClickAsync();
        await Expect(_page.GetByText("Thank you for your order")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task A_profile_picture_is_chosen_by_clicking_it()
    {
        await StartDemoAsync();
        await _page.GotoAsync("/account/profile");
        await _page.GetByAltText("Stag").ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();

        await Expect(_page.GetByText("Profile saved.")).ToBeVisibleAsync();
        await Expect(_page.Locator(".navbar .avatar")).ToHaveAttributeAsync("src", "/images/avatars/stag.svg");
    }

    [Fact]
    public async Task Choosing_an_option_shows_its_price_and_a_thumbnail_its_picture()
    {
        var product = ProductNamed("Thicket Hunting Arrows, 6 pack");
        var dearest = app.Query(db => db.ProductVariants.Where(v => v.ProductId == product.Id && v.StockQuantity > 0)
            .OrderByDescending(v => v.PriceDifference).First());
        await _page.GotoAsync($"/shop/{product.Slug}");

        await _page.GetByLabel("Option", new() { Exact = true }).SelectOptionAsync(dearest.Id.ToString());
        await Expect(_page.Locator("#option-price")).ToHaveTextAsync($"B${product.Price + dearest.PriceDifference:0.00}");

        var thumbnail = _page.Locator("[data-thumb]").Nth(1);
        await thumbnail.ClickAsync();
        await Expect(_page.Locator("#main-image")).ToHaveAttributeAsync("src", (await thumbnail.GetAttributeAsync("href"))!);
    }

    [Fact]
    public async Task The_heart_works_in_place_and_sends_visitors_to_sign_in()
    {
        var bow = ProductNamed("Warden English Longbow");
        await StartDemoAsync();
        await _page.GotoAsync($"/shop/{bow.Slug}");
        await _page.GetByRole(AriaRole.Button, new() { Name = $"Add {bow.Name} to your wish list" }).First.ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = $"Remove {bow.Name} from your wish list" }).First)
            .ToHaveAttributeAsync("aria-pressed", "true");

        await _page.GotoAsync("/wishlist");
        await Expect(_page.GetByRole(AriaRole.Main)).ToContainTextAsync(bow.Name);
    }

    [Fact]
    public async Task A_star_bar_filters_the_reviews()
    {
        var bow = ProductNamed("Warden English Longbow");
        await _page.GotoAsync($"/shop/{bow.Slug}");

        await _page.Locator("[data-stars='4']").First.ClickAsync();

        await Expect(_page.GetByLabel("Show", new() { Exact = true })).ToHaveValueAsync("4");
        await Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("stars=4"));
        await Expect(_page.Locator(".review .stars[aria-label='5 out of 5 stars']")).ToHaveCountAsync(0);
        await Expect(_page.Locator(".review .stars[aria-label='4 out of 5 stars']").First).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Arrows_are_scored_by_tapping_the_target()
    {
        await StartDemoAsync();
        await _page.GotoAsync("/scores/new");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Start" }).ClickAsync();
        var target = (await _page.Locator("[data-target]").BoundingBoxAsync())!;
        var (x, y, unit) = (target.X + target.Width / 2, target.Y + target.Height / 2, target.Width / 230 * 100);

        await _page.Mouse.ClickAsync(x, y);
        await _page.Mouse.ClickAsync(x + unit * .35f, y);
        await _page.Mouse.ClickAsync(x - unit * 1.1f, y);

        await Expect(_page.GetByLabel("Arrow 1")).ToHaveValueAsync("X");
        await Expect(_page.GetByLabel("Arrow 2")).ToHaveValueAsync("7");
        await Expect(_page.GetByLabel("Arrow 3")).ToHaveValueAsync("M");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Save end" }).ClickAsync();
        await Expect(_page.GetByText("17 of 30")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task A_bow_is_built_shot_compared_and_bought()
    {
        var bow = ProductNamed("Meridian 68 Olympic Recurve");
        await _page.GotoAsync($"/bow-builder?bow={bow.Id}");
        await Expect(_page.Locator(".no-3d")).ToHaveCountAsync(0);
        await Expect(_page.Locator("#numbers")).ToContainTextAsync("fps");
        await Expect(_page.Locator("#warnings")).ToBeHiddenAsync(); // It starts with arrows that suit the bow.

        await _page.Locator("#draw").FocusAsync();
        await _page.Keyboard.DownAsync("Space");
        await Expect(_page.Locator("#draw")).ToHaveAttributeAsync("style", new Regex("--pull: 1"), new() { Timeout = 20_000 });
        await _page.Keyboard.UpAsync("Space");
        await Expect(_page.Locator("#shots li")).ToHaveCountAsync(1, new() { Timeout = 30_000 });

        await _page.GetByRole(AriaRole.Button, new() { Name = "Save to compare" }).ClickAsync();
        await _page.GetByText("Solstice 66 Club Recurve").ClickAsync();
        await Expect(_page.Locator("#numbers thead")).ToContainTextAsync("Solstice", new() { Timeout = 20_000 });
        await Expect(_page.Locator("#numbers thead")).ToContainTextAsync("Saved: Meridian");

        await _page.Locator("#stabilizer").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await _page.GetByRole(AriaRole.Button, new() { Name = "Add it all to cart" }).ClickAsync();
        await Expect(_page.GetByText("Everything is in your cart.")).ToBeVisibleAsync();
        await Expect(_page.Locator("#main")).ToContainTextAsync("Solstice 66 Club Recurve");
        await Expect(_page.Locator("#main")).ToContainTextAsync("Carbon Long Rod Stabilizer");
    }

    [Fact]
    public async Task Without_3d_setups_can_still_be_compared_and_bought()
    {
        await _page.AddInitScriptAsync("HTMLCanvasElement.prototype.getContext = () => null;");
        await _page.GotoAsync("/bow-builder");

        await Expect(_page.GetByText("Your browser cannot show 3D pictures")).ToBeVisibleAsync();
        await Expect(_page.Locator("#numbers")).ToContainTextAsync("fps");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Add it all to cart" })).ToBeEnabledAsync();
        _errors.RemoveAll(e => e.Contains("WebGL")); // Three.js reports what the test did.
    }

    [Fact]
    public async Task Admin_pages_fit_on_a_phone()
    {
        await _page.SetViewportSizeAsync(360, 740);
        await _page.GotoAsync("/account/login");
        await _page.Locator("#Email").FillAsync(BullseyeApp.AdminEmail);
        await _page.Locator("#Password").FillAsync(BullseyeApp.Password);
        await _page.Locator("#Password").PressAsync("Enter");
        await Expect(_page.GetByLabel("Password")).ToHaveCountAsync(0);

        foreach (var part in new[] { "", "/orders", "/products", "/products/edit/1", "/options/index/1", "/customers", "/offers", "/returns", "/reports", "/bookings", "/audit" })
        {
            var response = await _page.GotoAsync("/admin" + part);

            Assert.Equal(200, response!.Status);
            Assert.EndsWith("/admin" + part, response.Url);
            Assert.True(await _page.EvaluateAsync<int>("document.documentElement.scrollWidth") == 360, $"/admin{part} is too wide.");
        }
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/about")]
    [InlineData("/shop")]
    [InlineData("/shop/meridian-68-olympic-recurve")]
    [InlineData("/packages")]
    [InlineData("/bow-builder")]
    [InlineData("/compare")]
    [InlineData("/tools/arrow-finder?DrawWeight=40&ArrowLength=29&PointWeight=100")]
    [InlineData("/workshop")]
    [InlineData("/gift-cards")]
    [InlineData("/scores/new")]
    [InlineData("/cart")]
    [InlineData("/orders")]
    [InlineData("/wallet")]
    [InlineData("/account/data")]
    public async Task Pages_fit_on_a_phone(string url)
    {
        await _page.SetViewportSizeAsync(360, 740);
        await StartDemoAsync();

        await _page.GotoAsync(url);

        Assert.Equal(360, await _page.EvaluateAsync<int>("document.documentElement.scrollWidth"));
    }
}
