using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Bullseye.IntegrationTests;

/// <summary>Options, offers, guests, returns, tools, photos and the admin pages around them.</summary>
[Collection(AppCollection.Name)]
public partial class FeatureTests(BullseyeApp app)
{
    private async Task<Browser> SignInAsAdminAsync()
    {
        var browser = app.OpenBrowser();
        await browser.LoginAsync(BullseyeApp.AdminEmail, BullseyeApp.Password);
        return browser;
    }

    private Product AddWithOptions(params int[] stock)
    {
        var product = app.AddProduct(stock.Sum());
        app.Query(db =>
        {
            db.ProductVariants.AddRange(stock.Select((s, i) => new ProductVariant
            {
                ProductId = product.Id,
                Name = $"Option {i}",
                StockQuantity = s,
                SortOrder = i,
                PriceDifference = i * 5,
            }));
            return db.SaveChanges();
        });
        return product;
    }

    private int OptionOf(Product product, int index) =>
        app.Query(db => db.ProductVariants.Single(v => v.ProductId == product.Id && v.SortOrder == index).Id);

    private static async Task<string> FollowAsync(Browser browser, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return await browser.ReadAsync(response.Headers.Location!.OriginalString);
    }

    /// <summary>An order that has arrived, with its number.</summary>
    private async Task<Order> DeliverAsync(Browser browser, string userId, Product product, int quantity = 1)
    {
        await browser.AddToCartAsync(product.Id, quantity);
        await browser.CheckOutAsync();
        var order = app.Query(db => db.Orders.OrderByDescending(o => o.Id).First(o => o.UserId == userId));
        foreach (var status in new[] { OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered })
        {
            await app.InParallelAsync(1, async (services, _) =>
            {
                var orders = services.GetRequiredService<OrderService>();
                return await orders.ChangeStatusAsync((await orders.FindAnyAsync(order.OrderNumber))!, status);
            });
        }

        return order;
    }

    // ---- Pages ----

    [Theory]
    [InlineData("/about")]
    [InlineData("/help")]
    [InlineData("/packages")]
    [InlineData("/tools")]
    [InlineData("/tools/arrow-finder?DrawWeight=40&ArrowLength=29&PointWeight=100")]
    [InlineData("/workshop")]
    [InlineData("/compare")]
    [InlineData("/shop?rating=4&sort=toprated")]
    public async Task Public_pages_open_for_everyone(string url) =>
        Assert.Contains("<h1", await app.OpenBrowser().ReadAsync(url));

    [Theory]
    [InlineData("/wishlist")]
    [InlineData("/gift-cards")]
    [InlineData("/scores")]
    [InlineData("/scores/new")]
    [InlineData("/account/addresses")]
    [InlineData("/account/addresses/new")]
    [InlineData("/account/security")]
    [InlineData("/account/data")]
    public async Task Account_pages_open_for_members_only(string url)
    {
        Assert.StartsWith("/account/login", (await app.OpenBrowser().GetAsync(url)).Headers.Location?.PathAndQuery);
        Assert.Contains("<h1", await (await app.SignUpAsync()).Browser.ReadAsync(url));
    }

    [Theory]
    [InlineData("/admin/offers")]
    [InlineData("/admin/returns")]
    [InlineData("/admin/reports")]
    [InlineData("/admin/bookings")]
    [InlineData("/admin/audit")]
    [InlineData("/admin/options/index/1")]
    [InlineData("/admin/customers")]
    [InlineData("/admin/customers?kind=Demo&q=x")]
    [InlineData("/admin/orders?q=be-&status=Delivered")]
    public async Task New_admin_pages_open_for_admins_only(string url)
    {
        Assert.StartsWith("/account/access-denied", (await (await app.SignUpAsync()).Browser.GetAsync(url)).Headers.Location?.PathAndQuery);
        Assert.Contains("<h1", await (await SignInAsAdminAsync()).ReadAsync(url));
    }

    [Fact]
    public async Task The_about_page_links_to_three_profiles_in_a_new_tab()
    {
        var page = await app.OpenBrowser().ReadAsync("/about");

        foreach (var name in new[] { "LinkedIn", "GitHub", "Personal website" })
        {
            Assert.Matches($"<a [^>]*href=\"https://[^\"]+\"[^>]*aria-label=\"{name}", page);
        }

        Assert.Contains("rel=\"noopener", page);
    }

    [Fact]
    public async Task Search_engines_and_shared_links_get_full_addresses()
    {
        var browser = app.OpenBrowser();
        var product = app.AddProduct();
        app.Query(db => db.Products.Where(p => p.Id == product.Id).ExecuteUpdate(set => set.SetProperty(p => p.Name, "</script><b>x")));
        var address = $"https://shop.test/shop/{product.Slug}";

        Assert.Contains("Sitemap: https://shop.test/sitemap.xml", await browser.ReadAsync("/robots.txt"));
        Assert.Contains($"<loc>{address}</loc>", await browser.ReadAsync("/sitemap.xml"));
        var page = await (await browser.GetAsync($"/shop/{product.Slug}")).Content.ReadAsStringAsync();
        Assert.Contains($"<link rel=\"canonical\" href=\"{address}\">", page);
        Assert.DoesNotContain("</script><b>", page);
        using var data = JsonDocument.Parse(Regex.Split(page, "application/ld(?:\\+|&#x2B;)json\">")[1].Split("</script>")[0]);
        Assert.Equal("</script><b>x", data.RootElement.GetProperty("name").GetString());
    }

    // ---- Search ----

    [Theory]
    [InlineData("recurves", "Recurve")] // Another form of the word.
    [InlineData("meridan", "Meridian")] // A typing mistake.
    public async Task Search_forgives_word_forms_and_mistakes(string search, string found) =>
        Assert.Contains(found, await app.OpenBrowser().ReadAsync($"/shop?q={search}"));

    [Theory]
    [InlineData("!!! ' & | ( :*")]
    [InlineData("a:b&c|!d")]
    [InlineData("\\")]
    public async Task Search_survives_its_own_operators(string search) =>
        Assert.Equal(HttpStatusCode.OK, (await app.OpenBrowser().GetAsync($"/shop?q={Uri.EscapeDataString(search)}")).StatusCode);

    // ---- Options and offers ----

    [Fact]
    public async Task An_option_is_chosen_ordered_and_shown_on_the_order()
    {
        var product = AddWithOptions(3, 2);
        var (browser, userId) = await app.SignUpWithIdAsync();
        Assert.Contains("Option 1", await browser.ReadAsync($"/shop/{product.Slug}"));

        await browser.SubmitAsync($"/shop/{product.Slug}", "/cart/add", new()
        {
            ["productId"] = product.Id.ToString(),
            ["variantId"] = OptionOf(product, 1).ToString(),
            ["quantity"] = "2",
        });
        await browser.CheckOutAsync();

        var order = app.Query(db => db.Orders.Single(o => o.UserId == userId));
        Assert.Contains("Option 1", await browser.ReadAsync($"/orders/{order.OrderNumber}"));
        Assert.Equal((3, 0), app.Query(db => (db.Products.Single(p => p.Id == product.Id).StockQuantity,
            db.ProductVariants.Single(v => v.ProductId == product.Id && v.SortOrder == 1).StockQuantity)));
    }

    [Fact]
    public async Task The_last_item_of_an_option_is_sold_once()
    {
        var product = AddWithOptions(1, 50);
        var option = OptionOf(product, 0);
        var buyers = new List<(Browser Browser, string UserId)>();
        for (var i = 0; i < 4; i++)
        {
            var buyer = await app.SignUpWithIdAsync();
            await buyer.Browser.SubmitAsync($"/shop/{product.Slug}", "/cart/add", new()
            {
                ["productId"] = product.Id.ToString(),
                ["variantId"] = option.ToString(),
                ["quantity"] = "1",
            });
            buyers.Add(buyer);
        }

        await Task.WhenAll(buyers.Select(b => b.Browser.CheckOutAsync()));

        var ids = buyers.Select(b => b.UserId).ToList();
        Assert.Equal(1, app.Query(db => db.Orders.Count(o => ids.Contains(o.UserId!))));
        Assert.Equal((50, 0), app.Query(db => (db.Products.Single(p => p.Id == product.Id).StockQuantity,
            db.ProductVariants.Single(v => v.Id == option).StockQuantity)));
    }

    [Fact]
    public async Task A_package_is_added_at_once_for_less()
    {
        var (first, second) = (app.AddProduct(price: 100), AddWithOptions(5));
        app.Query(db =>
        {
            db.Bundles.Add(new Bundle
            {
                Name = $"Set {first.Id}",
                Description = "x",
                PercentOff = 20,
                Items = { new() { ProductId = first.Id }, new() { ProductId = second.Id } },
            });
            return db.SaveChanges();
        });
        var browser = app.OpenBrowser();

        await browser.SubmitAsync("/packages", "/cart/add-set", new()
        {
            [$"items[{first.Id}]"] = "",
            [$"items[{second.Id}]"] = OptionOf(second, 0).ToString(),
        });

        Assert.Contains("-B$25.00", await browser.ReadAsync("/cart")); // 20% of 125.
    }

    [Fact]
    public async Task A_code_for_one_use_works_once_even_for_parallel_orders()
    {
        var code = $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        app.Query(db =>
        {
            db.DiscountCodes.Add(new DiscountCode { Code = code, Percent = 50, UsesPerCustomer = 1 });
            return db.SaveChanges();
        });
        var product = app.AddProduct(price: 40);
        var (browser, userId) = await app.SignUpWithIdAsync();
        await browser.AddToCartAsync(product.Id);
        await browser.SubmitAsync("/cart", "/cart/code", new() { ["code"] = code });
        Assert.Contains(code, await browser.ReadAsync("/checkout"));

        await Task.WhenAll(browser.CheckOutAsync(), browser.CheckOutAsync());
        await browser.AddToCartAsync(product.Id);
        await browser.SubmitAsync("/cart", "/cart/code", new() { ["code"] = code });
        Assert.Contains("already used", await browser.ReadAsync("/cart"));

        Assert.Equal(1, app.Query(db => db.Orders.Count(o => o.UserId == userId && o.DiscountCode == code)));
    }

    [Fact]
    public async Task A_gift_card_is_redeemed_once_by_parallel_requests()
    {
        var (buyer, _) = await app.SignUpAsync();
        await buyer.SubmitAsync("/gift-cards", "/gift-cards/buy", new() { ["amount"] = "100" });
        var code = GiftCode().Match(await buyer.ReadAsync("/gift-cards")).Value;
        var (friend, friendId) = await app.SignUpWithIdAsync();
        Assert.Contains("B$1,000.00", await friend.ReadAsync("/"));

        await app.InParallelAsync(6, (services, _) => services.GetRequiredService<GiftCardService>().RedeemAsync(friendId, code));

        Assert.Contains("B$1,100.00", await friend.ReadAsync("/wallet"));
    }

    // ---- Guests ----

    [Fact]
    public async Task A_guest_orders_follows_the_emailed_link_and_keeps_the_order_after_signing_up()
    {
        var product = app.AddProduct();
        var email = $"{Guid.NewGuid():N}@example.com";
        var guest = app.OpenBrowser();
        await guest.AddToCartAsync(product.Id);
        await guest.SubmitAsync("/account/login?returnUrl=%2Fcheckout", "/account/guest", new() { ["GuestEmail"] = email, ["returnUrl"] = "/checkout" });
        await guest.CheckOutAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await guest.GetAsync("/wishlist")).StatusCode); // Members only.

        var link = app.Email.LinkFor(email, "Order ");
        Assert.Contains(product.Name, await app.OpenBrowser().ReadAsync(link));
        Assert.DoesNotContain(product.Name, await (await app.OpenBrowser().GetAsync(link[..^3] + "abc")).Content.ReadAsStringAsync());

        var owner = app.OpenBrowser();
        await owner.RegisterAsync(email, BullseyeApp.Password);
        await owner.ConfirmAsync(app.Email.LinkFor(email, "Confirm your"));
        var number = app.Query(db => db.Orders.Single(o => o.Email == email).OrderNumber);
        Assert.Contains(number, await owner.ReadAsync("/orders"));
    }

    // ---- After the order ----

    [Fact]
    public async Task Items_are_returned_decided_by_an_admin_and_refunded()
    {
        var product = app.AddProduct(price: 50);
        var (browser, userId) = await app.SignUpWithIdAsync();
        var order = await DeliverAsync(browser, userId, product, 2);
        var page = $"/orders/{order.OrderNumber}";
        Assert.Contains("Delivered", await browser.ReadAsync(page));
        var item = app.Query(db => db.Orders.Where(o => o.Id == order.Id).SelectMany(o => o.Items).Single().Id);

        await browser.SubmitAsync($"{page}/return", $"{page}/return", new() { [$"quantities[{item}]"] = "1", ["reason"] = "One too many" });
        var request = app.Query(db => db.ReturnRequests.Single(r => r.OrderId == order.Id).Id);
        await (await SignInAsAdminAsync()).SubmitAsync("/admin/returns", $"/admin/returns/decide/{request}", new() { ["approve"] = "true" });

        Assert.Contains("Refund", await browser.ReadAsync(page));
        Assert.InRange(app.Query(db => db.Orders.Single(o => o.Id == order.Id).AmountRefunded), 50m, 60m); // One item with its tax.
    }

    [Fact]
    public async Task An_order_can_be_bought_again()
    {
        var product = app.AddProduct();
        var (browser, userId) = await app.SignUpWithIdAsync();
        var order = await DeliverAsync(browser, userId, product);

        var cart = await FollowAsync(browser, await browser.SubmitAsync(
            $"/orders/{order.OrderNumber}", $"/orders/{order.OrderNumber}/buy-again", []));

        Assert.Contains(product.Name, cart);
    }

    // ---- What belongs to someone else ----

    [Fact]
    public async Task Other_customers_orders_addresses_and_sessions_stay_private()
    {
        var (owner, ownerId) = await app.SignUpWithIdAsync();
        var order = await DeliverAsync(owner, ownerId, app.AddProduct());
        await owner.SubmitAsync("/account/addresses/new", "/account/addresses/new", new()
        {
            ["FullName"] = "Robin Archer",
            ["Line1"] = "1 Private Road",
            ["City"] = "Denver",
            ["State"] = "CO",
            ["PostalCode"] = "80202",
        });
        await owner.SubmitAsync("/scores/new", "/scores/new", NewRound());
        var (address, round) = app.Query(db => (db.SavedAddresses.First(a => a.UserId == ownerId).Id, db.ScoreRounds.Single(r => r.UserId == ownerId).Id));
        var (stranger, _) = await app.SignUpAsync();

        foreach (var url in new[] { $"/orders/{order.OrderNumber}", $"/orders/{order.OrderNumber}/return", $"/account/addresses/{address}", $"/scores/{round}" })
        {
            Assert.Equal((url, HttpStatusCode.OK), (url, (await owner.GetAsync(url)).StatusCode));
            Assert.Equal((url, HttpStatusCode.NotFound), (url, (await stranger.GetAsync(url)).StatusCode));
        }

        await stranger.SubmitAsync("/account/addresses/new", $"/account/addresses/{address}/delete", []);
        await stranger.SubmitAsync("/scores/new", $"/scores/{round}/delete", []);
        await stranger.SubmitAsync("/scores/new", $"/scores/{round}/ends/1", new() { ["scores[0]"] = "10", ["scores[1]"] = "10", ["scores[2]"] = "10" });
        Assert.Equal((1, 1, 0), app.Query(db => (db.SavedAddresses.Count(a => a.Id == address),
            db.ScoreRounds.Count(r => r.Id == round), db.ScoreArrows.Count(a => a.RoundId == round))));
    }

    // ---- Wish list and compare ----

    [Fact]
    public async Task Someone_who_asked_is_emailed_once_when_a_product_is_back()
    {
        var product = app.AddProduct(stock: 0);
        var (browser, email) = await app.SignUpAsync();
        await browser.SubmitAsync($"/shop/{product.Slug}", "/wishlist/add", new() { ["productId"] = product.Id.ToString(), ["notify"] = "true" });
        Task SendAsync() => app.InParallelAsync(1, async (services, _) =>
        {
            await services.GetRequiredService<BackInStockNotifier>().SendAsync(default);
            return true;
        });
        int Count() => app.Email.To(email).Count(m => m.Subject.Contains(product.Name) || m.TextBody.Contains(product.Name));

        await SendAsync();
        Assert.Equal(0, Count());
        app.Query(db =>
        {
            db.Products.Single(p => p.Id == product.Id).StockQuantity = 3;
            return db.SaveChanges();
        });
        await SendAsync();
        await SendAsync();

        Assert.Equal(1, Count());
    }

    [Fact]
    public async Task Up_to_four_products_are_compared_side_by_side()
    {
        var browser = app.OpenBrowser();
        var products = Enumerable.Range(0, 5).Select(_ => app.AddProduct()).ToList();
        foreach (var product in products)
        {
            await browser.SubmitAsync("/shop", "/compare/add", new() { ["productId"] = product.Id.ToString() });
        }

        var page = await browser.ReadAsync("/compare");

        Assert.All(products.Take(4), p => Assert.Contains($"/shop/{p.Slug}\"", page));
        Assert.DoesNotContain($"/shop/{products[4].Slug}\"", page);
    }

    // ---- Photos and reports ----

    private static async Task<HttpResponseMessage> ReviewWithFileAsync(Browser browser, Product product, byte[] file, string name)
    {
        var token = Token().Match(await browser.ReadAsync($"/shop/{product.Slug}")).Groups[1].Value;
        var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent(product.Id.ToString()), "ProductId" },
            { new StringContent("5"), "Rating" },
            { new StringContent("With a photo"), "Title" },
            { new StringContent("It looks like this."), "Body" },
        };
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(content, "Photos", name);
        return await browser.Client.PostAsync("/reviews/create", form);
    }

    [Fact]
    public async Task A_review_photo_is_shown_and_goes_with_the_review()
    {
        using var bitmap = new SKBitmap(60, 40);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var product = app.AddProduct();
        var (browser, userId) = await app.SignUpWithIdAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await ReviewWithFileAsync(browser, product, png.ToArray(), "photo.png")).StatusCode);

        var url = MediaUrl().Match(await app.OpenBrowser().ReadAsync($"/shop/{product.Slug}")).Value;
        var image = await app.OpenBrowser().GetAsync(url);
        Assert.StartsWith("image/", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", image.Headers.GetValues("X-Content-Type-Options").Single());

        var review = app.Query(db => db.Reviews.Single(r => r.UserId == userId).Id);
        await browser.SubmitAsync("/reviews", $"/reviews/{review}/delete", []);
        Assert.Equal(HttpStatusCode.NotFound, (await app.OpenBrowser().GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task A_file_that_is_not_a_photo_is_refused()
    {
        var product = app.AddProduct();
        var (browser, userId) = await app.SignUpWithIdAsync();

        await ReviewWithFileAsync(browser, product, "<script>alert(1)</script>"u8.ToArray(), "photo.png");

        Assert.Equal(0, app.Query(db => db.Reviews.Count(r => r.UserId == userId)));
    }

    [Fact]
    public async Task A_reported_review_is_judged_by_an_admin()
    {
        var product = app.AddProduct();
        var (author, authorId) = await app.SignUpWithIdAsync();
        await author.SubmitAsync($"/shop/{product.Slug}", "/reviews/create", new()
        {
            ["ProductId"] = product.Id.ToString(),
            ["Rating"] = "1",
            ["Title"] = "Buy at my shop",
            ["Body"] = "Cheaper elsewhere, trust me.",
        });
        var review = app.Query(db => db.Reviews.Single(r => r.UserId == authorId).Id);
        var (reader, _) = await app.SignUpAsync();
        for (var i = 0; i < 2; i++) // Twice is still one report.
        {
            await reader.SubmitAsync($"/shop/{product.Slug}", $"/reviews/{review}/report", new() { ["reason"] = "An advertisement" });
        }

        Assert.Equal(1, app.Query(db => db.ReviewReports.Count(r => r.ReviewId == review)));
        var admin = await SignInAsAdminAsync();
        Assert.Contains("An advertisement", await admin.ReadAsync("/admin/reports"));
        await admin.SubmitAsync("/admin/reports", $"/admin/reports/decide/{review}", new() { ["delete"] = "true" });

        Assert.Equal(0, app.Query(db => db.Reviews.Count(r => r.Id == review)));
        Assert.Equal(0, app.Query(db => db.Products.Single(p => p.Id == product.Id).RatingCount));
        Assert.Contains($"review {review}", await admin.ReadAsync("/admin/audit"));
    }

    // ---- Tools ----

    private static Dictionary<string, string> NewRound() => new()
    {
        ["Name"] = "Evening",
        ["Day"] = "2026-06-01",
        ["Distance"] = "18",
        ["FaceSize"] = "40",
        ["ArrowsPerEnd"] = "3",
        ["EndCount"] = "2",
    };

    [Fact]
    public async Task A_session_is_scored_end_by_end()
    {
        var (browser, userId) = await app.SignUpWithIdAsync();
        await browser.SubmitAsync("/scores/new", "/scores/new", NewRound());
        var id = app.Query(db => db.ScoreRounds.Single(r => r.UserId == userId).Id);
        Task EndAsync(int end, params string[] scores) => browser.SubmitAsync($"/scores/{id}?end={end}", $"/scores/{id}/ends/{end}",
            scores.Select((s, i) => (s, i)).ToDictionary(x => $"scores[{x.i}]", x => x.s));
        int Total() => app.Query(db => db.ScoreArrows.Where(a => a.RoundId == id).Sum(a => a.Score));

        await EndAsync(1, "X", "9", "m");
        await EndAsync(1, "X", "10", "9"); // Corrected.
        await EndAsync(2, "8", "8", "12"); // Refused as a whole.
        Assert.Equal(29, Total());
        await EndAsync(2, "8", "8", "8");

        Assert.Equal(53, Total());
        Assert.Contains("53", await browser.ReadAsync("/scores"));
    }

    [Fact]
    public async Task An_hour_at_the_workshop_is_given_to_one_customer()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var day = Enumerable.Range(2, 10).Select(today.AddDays).First(d => BookingService.IsOpen(d, today));
        var customers = new List<Browser>();
        for (var i = 0; i < 4; i++)
        {
            customers.Add((await app.SignUpAsync()).Browser);
        }

        await Task.WhenAll(customers.Select(c => c.SubmitAsync("/workshop", "/workshop/book",
            new() { ["Service"] = "Tuning", ["Slot"] = $"{day:yyyy-MM-dd} 11" })));

        Assert.Equal(1, app.Query(db => db.Bookings.Count(b => b.Day == day)));
    }

    [Fact]
    public async Task The_server_calculates_the_flight_of_an_arrow()
    {
        var (bow, arrow) = app.Query(db => (db.Products.First(p => p.Bow != null && p.Bow.Style == BowStyle.Recurve).Id, db.Products.First(p => p.Arrow != null).Id));
        var browser = app.OpenBrowser();

        using var flight = JsonDocument.Parse(await browser.ReadAsync($"/bow-builder/flight?bow={bow}&arrow={arrow}&draw=28&distance=18&pull=1"));

        var last = flight.RootElement.GetProperty("path").EnumerateArray().Last();
        Assert.Equal(18, last[1].GetDouble(), 1.0);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"/bow-builder/flight?bow={arrow}&arrow={arrow}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync($"/bow-builder/flight?bow={bow}&arrow={arrow}&distance=100000")).StatusCode);
    }

    // ---- Account ----

    private async Task<bool> PasswordSignsInAsync(string email)
    {
        var browser = app.OpenBrowser();
        await browser.LoginAsync(email, BullseyeApp.Password);
        return await browser.IsSignedInAsync();
    }

    [Fact]
    public async Task Two_step_sign_in_asks_for_a_code_and_accepts_each_recovery_code_once()
    {
        var (browser, email) = await app.SignUpAsync();
        var key = AuthenticatorKey().Match(await browser.ReadAsync("/account/security")).Groups[1].Value;
        bool IsOn() => app.Query(db => db.Users.Single(u => u.Email == email).TwoFactorEnabled);
        await browser.SubmitAsync("/account/security", "/account/security/enable", new() { ["code"] = "000000", ["password"] = BullseyeApp.Password });
        Assert.False(IsOn());
        await browser.SubmitAsync("/account/security", "/account/security/enable", new() { ["code"] = Totp.Now(key), ["password"] = "wrong" });
        Assert.False(IsOn());
        var enabled = await browser.SubmitAsync("/account/security", "/account/security/enable", new() { ["code"] = Totp.Now(key), ["password"] = BullseyeApp.Password });
        Assert.True(IsOn());
        var recovery = RecoveryCode().Matches(await enabled.Content.ReadAsStringAsync())[0].Groups[1].Value;

        async Task<bool> SignInAsync(string code)
        {
            var other = app.OpenBrowser();
            Assert.StartsWith("/account/login/code", (await other.LoginAsync(email, BullseyeApp.Password)).Headers.Location?.OriginalString);
            Assert.False(await other.IsSignedInAsync()); // The password alone is not enough.
            await other.SubmitAsync("/account/login/code", "/account/login/code", new() { ["Code"] = code });
            return await other.IsSignedInAsync();
        }

        Assert.False(await SignInAsync("123456"));
        Assert.True(await SignInAsync(Totp.Now(key))); // Also clears the count of failed tries.
        Assert.True(await SignInAsync(recovery));
        Assert.False(await SignInAsync(recovery));

        await browser.SubmitAsync("/account/security", "/account/security/disable", new() { ["password"] = "wrong" });
        Assert.True(IsOn());
        await browser.SubmitAsync("/account/security", "/account/security/disable", new() { ["password"] = BullseyeApp.Password });
        Assert.True(await PasswordSignsInAsync(email));
    }

    [Fact]
    public async Task Admins_need_two_step_sign_in_unless_it_is_switched_off()
    {
        await using var strict = app.WithWebHostBuilder(b => b.UseSetting("Admin:RequireTwoFactor", "true"));
        var admin = app.OpenBrowser(strict);
        await admin.LoginAsync(BullseyeApp.AdminEmail, BullseyeApp.Password);

        Assert.StartsWith("/account/security", (await admin.GetAsync("/admin")).Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task A_customer_takes_their_data_and_deletes_the_account()
    {
        var product = app.AddProduct();
        var (browser, email) = await app.SignUpAsync();
        var userId = app.Query(db => db.Users.Single(u => u.Email == email).Id);
        var order = await DeliverAsync(browser, userId, product);

        var export = await browser.SubmitAsync("/account/data", "/account/data/export", []);
        Assert.Contains(order.OrderNumber, await export.Content.ReadAsStringAsync());

        await browser.SubmitAsync("/account/data", "/account/data/delete", new() { ["Password"] = "wrong password" });
        Assert.True(app.Query(db => db.Users.Any(u => u.Id == userId)));
        await browser.SubmitAsync("/account/data", "/account/data/delete", new() { ["Password"] = BullseyeApp.Password });

        Assert.False(await PasswordSignsInAsync(email));
        Assert.False(app.Query(db => db.Users.Any(u => u.Email == email)));
        Assert.NotEqual(email, app.Query(db => db.Orders.Single(o => o.Id == order.Id).Email));
    }

    // ---- Admin ----

    [Fact]
    public async Task An_admin_finds_a_customer_their_orders_and_downloads_them()
    {
        var product = app.AddProduct(price: 40);
        var (browser, email) = await app.SignUpAsync();
        var userId = app.Query(db => db.Users.Single(u => u.Email == email).Id);
        await browser.AddToCartAsync(product.Id);
        await browser.CheckOutAsync();
        var order = app.Query(db => db.Orders.Single(o => o.UserId == userId));
        var admin = await SignInAsAdminAsync();

        Assert.Contains($"/admin/customers/details/{userId}", await admin.ReadAsync($"/admin/customers?q={email[..20]}"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains(order.OrderNumber, await admin.ReadAsync($"/admin/customers/details/{userId}"));
        Assert.Contains(order.OrderNumber, await admin.ReadAsync($"/admin/orders?q={order.OrderNumber.ToLowerInvariant()}"));

        var export = await admin.GetAsync($"/admin/orders/export?q={email}");
        Assert.Equal("text/csv", export.Content.Headers.ContentType?.MediaType);
        Assert.Contains(order.OrderNumber, Assert.Single((await export.Content.ReadAsStringAsync()).Trim().Split("\r\n").Skip(1)));
        Assert.StartsWith("/account/access-denied", (await browser.GetAsync("/admin/orders/export")).Headers.Location?.PathAndQuery);
    }

    [Fact]
    public async Task An_admin_adds_options_and_the_stock_adds_up()
    {
        var admin = await SignInAsAdminAsync();
        var product = app.AddProduct(stock: 7);
        var page = $"/admin/options/index/{product.Id}";
        int Stock() => app.Query(db => db.Products.Single(p => p.Id == product.Id).StockQuantity);
        Dictionary<string, string> Option(string name, int stock, int expected = 0) => new()
        {
            ["Name"] = name,
            ["PriceDifference"] = "2.50",
            ["StockQuantity"] = stock.ToString(),
            ["ExpectedStock"] = expected.ToString(),
            ["SortOrder"] = "0",
            ["IsActive"] = "true",
        };

        await admin.SubmitAsync(page, $"/admin/options/save/{product.Id}", Option("Small", 4));
        await admin.SubmitAsync(page, $"/admin/options/save/{product.Id}", Option("Large", 5));
        await admin.SubmitAsync(page, $"/admin/options/save/{product.Id}", Option("Large", 5)); // The name is taken.
        Assert.Equal(9, Stock());

        var large = app.Query(db => db.ProductVariants.Single(v => v.ProductId == product.Id && v.Name == "Large").Id);
        await admin.SubmitAsync(page, $"/admin/options/save/{product.Id}?option={large}", Option("Large", 50, expected: 4)); // It changed meanwhile.
        Assert.Equal(9, Stock());
    }

    [Fact]
    public async Task An_admin_creates_a_code_with_either_a_percentage_or_an_amount()
    {
        var code = $"A{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        var admin = await SignInAsAdminAsync();

        await admin.SubmitAsync("/admin/offers", "/admin/offers/addcode", new()
        {
            ["NewCode.Code"] = code,
            ["NewCode.Percent"] = "15",
            ["NewCode.MinimumSubtotal"] = "0",
        });
        await admin.SubmitAsync("/admin/offers", "/admin/offers/addcode", new()
        {
            ["NewCode.Code"] = code + "B",
            ["NewCode.Percent"] = "15",
            ["NewCode.Amount"] = "5",
            ["NewCode.MinimumSubtotal"] = "0",
        });

        Assert.Equal([code], app.Query(db => db.DiscountCodes.Where(c => c.Code.StartsWith(code)).Select(c => c.Code).ToList()));
    }

    [GeneratedRegex("[2-9A-HJ-Z]{4}(-[2-9A-HJ-Z]{4}){3}")] private static partial Regex GiftCode();
    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")] private static partial Regex Token();
    [GeneratedRegex("/media/[0-9a-f-]{32,36}")] private static partial Regex MediaUrl();
    [GeneratedRegex("<code[^>]*>([A-Za-z2-7 ]{20,})</code>")] private static partial Regex AuthenticatorKey();
    [GeneratedRegex("<li><code>([^<]+)</code></li>")] private static partial Regex RecoveryCode();
}
