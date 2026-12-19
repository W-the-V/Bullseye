using System.Net;
using System.Net.Http.Json;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Bullseye.IntegrationTests;

/// <summary>Funds, the demo account, profiles and reviews.</summary>
[Collection(AppCollection.Name)]
public class CommunityTests(BullseyeApp app)
{
    private record VoteResponse(int Up, int Down, string Mine);

    private static Dictionary<string, string> ReviewFields(int productId, int rating = 4, string title = "Good bow") => new()
    {
        ["ProductId"] = productId.ToString(),
        ["Rating"] = rating.ToString(),
        ["Title"] = title,
        ["Body"] = "It shoots well and looks good.",
    };

    private static async Task<HttpResponseMessage> ReviewAsync(Browser browser, Product product, int rating = 4, string title = "Good bow") =>
        await browser.SubmitAsync($"/shop/{product.Slug}", "/reviews/create", ReviewFields(product.Id, rating, title));

    private Review ReviewBy(string userId, Product product) =>
        app.Query(db => db.Reviews.Single(r => r.UserId == userId && r.ProductId == product.Id));

    private (int Count, int Sum) TotalsOf(Product product) =>
        app.Query(db => db.Products.Where(p => p.Id == product.Id).Select(p => new { p.RatingCount, p.RatingSum })
            .AsEnumerable().Select(p => (p.RatingCount, p.RatingSum)).Single());

    private decimal BalanceOf(string userId) => app.Query(db => db.Wallets.Single(w => w.UserId == userId).Balance);

    // ---- Funds ----

    [Theory]
    [InlineData("/wallet")]
    [InlineData("/reviews")]
    [InlineData("/reviews/1/edit")]
    public async Task Personal_pages_need_a_sign_in(string url) =>
        Assert.StartsWith("/account/login", (await app.OpenBrowser().GetAsync(url)).Headers.Location?.PathAndQuery);

    [Fact]
    public async Task Funds_can_be_added_and_edited_and_show_in_the_navbar()
    {
        var (browser, userId) = await app.SignUpWithIdAsync();
        Assert.Contains("B$1,000.00", await browser.ReadAsync("/"));

        await browser.SubmitAsync("/wallet", "/wallet/add", new() { ["amount"] = "250.50" });
        Assert.Contains("B$1,250.50", await browser.ReadAsync("/"));

        await browser.SubmitAsync("/wallet", "/wallet/set", new() { ["balance"] = "42", ["expectedBalance"] = "1250.50" });
        var page = await browser.ReadAsync("/wallet");
        Assert.Contains("Your balance is now B$42.00.", page);
        Assert.Contains("Balance edited", page);
        Assert.Equal(42m, BalanceOf(userId));
    }

    [Theory]
    [InlineData("/wallet/add", "amount", "lots")]
    [InlineData("/wallet/add", "amount", "-5")]
    [InlineData("/wallet/add", "amount", "79228162514264337593543950335", "A balance can be at most")]
    [InlineData("/wallet/set", "balance", "")]
    [InlineData("/wallet/set", "balance", "abc")]
    [InlineData("/wallet/set", "balance", "-1")]
    public async Task Unusable_amounts_are_explained_and_change_nothing(
        string action, string field, string value, string message = "Enter a")
    {
        var (browser, userId) = await app.SignUpWithIdAsync();

        await browser.SubmitAsync("/wallet", action, new() { [field] = value, ["expectedBalance"] = "1000" });

        Assert.Contains(message, await browser.ReadAsync("/wallet"));
        Assert.Equal(1000m, BalanceOf(userId));
    }

    [Fact]
    public async Task Adding_funds_leads_back_to_checkout_but_never_to_another_site()
    {
        var (browser, _) = await app.SignUpAsync();

        var back = await browser.SubmitAsync("/wallet", "/wallet/add", new() { ["amount"] = "5", ["returnUrl"] = "/checkout" });
        var away = await browser.SubmitAsync("/wallet", "/wallet/add", new() { ["amount"] = "5", ["returnUrl"] = "//evil.example" });

        Assert.Equal("/checkout", back.Headers.Location?.ToString());
        Assert.StartsWith("/wallet", away.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Checkout_shows_the_balance_takes_payment_and_refunds_a_cancelled_order()
    {
        var (browser, userId) = await app.SignUpWithIdAsync();
        await browser.AddToCartAsync(app.AddProduct(price: 200m).Id);

        var checkout = await browser.ReadAsync("/checkout");
        Assert.Contains("B$1,000.00", checkout);
        Assert.Contains("B$786.00", checkout); // 200 with free shipping and 7% tax is 214.

        var order = (await browser.CheckOutAsync()).Headers.Location!.ToString();
        Assert.Equal(786m, BalanceOf(userId));
        Assert.Contains("Paid with Bullseye Bucks", await browser.ReadAsync(order));

        await browser.SubmitAsync(order, $"{order}/cancel", []);
        Assert.Equal(1000m, BalanceOf(userId));
        Assert.Contains("Refund for order", await browser.ReadAsync("/wallet"));
    }

    [Fact]
    public async Task A_customer_short_of_funds_is_sent_to_add_some()
    {
        var product = app.AddProduct(stock: 3, price: 2000m);
        var (browser, userId) = await app.SignUpWithIdAsync();
        await browser.AddToCartAsync(product.Id);

        var page = await browser.ReadAsync("/checkout");
        Assert.Contains("Still needed", page);
        Assert.DoesNotContain("Place order", page);

        var response = await browser.CheckOutAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("You don’t have enough Bullseye Bucks", System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Equal(3, app.Query(db => db.Products.Single(p => p.Id == product.Id).StockQuantity));
        Assert.Equal(1000m, BalanceOf(userId));
    }

    [Fact]
    public async Task Parallel_payments_cannot_spend_the_same_money_twice()
    {
        var (_, userId) = await app.SignUpWithIdAsync();

        var paid = await app.InParallelAsync(8, async (services, i) =>
        {
            await using var transaction = await services.GetRequiredService<ApplicationDbContext>().Database.BeginTransactionAsync();
            await services.GetRequiredService<WalletService>().GetBalanceAsync(userId);
            var ok = await services.GetRequiredService<WalletService>().PayAsync(userId, 300m, $"BE-P{i}", CancellationToken.None);
            await transaction.CommitAsync();
            return ok;
        });

        Assert.Equal(3, paid.Count(ok => ok));
        Assert.Equal(100m, BalanceOf(userId));
        Assert.Equal(100m, app.Query(db => db.WalletTransactions.Where(t => t.UserId == userId).Sum(t => t.Amount)));
    }

    [Fact]
    public async Task Opening_a_wallet_in_parallel_gives_one_welcome_gift()
    {
        var userId = app.Query(db =>
        {
            var user = new ApplicationUser { FirstName = "A", LastName = "B", UserName = $"{Guid.NewGuid():N}" };
            db.Users.Add(user);
            db.SaveChanges();
            return user.Id;
        });

        var balances = await app.InParallelAsync(8, (services, _) => services.GetRequiredService<WalletService>().GetBalanceAsync(userId));

        Assert.All(balances, b => Assert.Equal(1000m, b));
        Assert.Equal(1, app.Query(db => db.WalletTransactions.Count(t => t.UserId == userId)));
    }

    // ---- Demo account ----

    private static Task<HttpResponseMessage> StartDemoAsync(Browser browser, string returnUrl = "") =>
        browser.SubmitAsync("/account/login", "/account/demo", new() { ["returnUrl"] = returnUrl });

    private async Task<(Browser Browser, ApplicationUser User)> OpenDemoAsync()
    {
        var browser = app.OpenBrowser();
        await StartDemoAsync(browser);
        return (browser, app.Query(db => db.Users.Where(u => u.IsDemo).OrderByDescending(u => u.CreatedAt).First()));
    }

    [Fact]
    public async Task The_demo_button_signs_in_without_an_account_and_keeps_the_cart()
    {
        var product = app.AddProduct();
        var browser = app.OpenBrowser();
        await browser.AddToCartAsync(product.Id);
        Assert.Contains("Try the demo", await browser.ReadAsync("/account/login"));

        var response = await StartDemoAsync(browser, "/cart");

        Assert.Equal("/cart", response.Headers.Location?.ToString());
        Assert.Contains(product.Name, await browser.ReadAsync("/cart"));
        Assert.Contains("Solstice 66 Club Recurve", await browser.ReadAsync("/orders"));
        Assert.Contains("1 Example Lane", await browser.ReadAsync("/checkout"));
        Assert.Equal(HttpStatusCode.Redirect, (await browser.GetAsync("/admin")).StatusCode);
    }

    [Fact]
    public async Task Demo_visitors_do_not_share_anything()
    {
        var (first, firstUser) = await OpenDemoAsync();
        await first.AddToCartAsync(app.AddProduct(price: 5m).Id);
        await first.SubmitAsync("/wallet", "/wallet/set", new() { ["balance"] = "0", ["expectedBalance"] = $"{BalanceOf(firstUser.Id)}" });

        var (second, secondUser) = await OpenDemoAsync();

        Assert.Contains("Your cart is empty", await second.ReadAsync("/cart"));
        Assert.Equal(0m, BalanceOf(firstUser.Id));
        Assert.True(BalanceOf(secondUser.Id) > 1000m);
    }

    [Fact]
    public async Task Demo_orders_work_but_demo_accounts_get_no_password()
    {
        var (browser, user) = await OpenDemoAsync();
        await browser.AddToCartAsync(app.AddProduct(price: 5m).Id);

        var placed = await browser.CheckOutAsync();
        Assert.Contains("/account/messages", await browser.ReadAsync(placed.Headers.Location!.ToString()));

        await browser.SubmitAsync("/account/change-password", "/account/change-password", new()
        {
            ["CurrentPassword"] = BullseyeApp.Password,
            ["NewPassword"] = "another long phrase",
            ["ConfirmPassword"] = "another long phrase",
        });
        await app.OpenBrowser().SubmitAsync("/account/forgot-password", "/account/forgot-password", new() { ["Email"] = user.Email! });

        Assert.Null(app.Query(db => db.Users.Single(u => u.Id == user.Id).PasswordHash));
        Assert.StartsWith("Order ", Assert.Single(app.Email.To(user.Email!)).Subject); // And no link to reset a password.
    }

    [Fact]
    public async Task An_expired_demo_account_is_deleted_with_everything_it_did()
    {
        var (bought, cancelled, reviewed) = (app.AddProduct(stock: 10, price: 5m), app.AddProduct(stock: 10, price: 5m), app.AddProduct());
        var sample = app.Query(db => db.Products.Single(p => p.Name == "Carbon Long Rod Stabilizer").StockQuantity);
        var (author, authorId) = await app.SignUpWithIdAsync();
        await ReviewAsync(author, reviewed, 5);
        var (browser, user) = await OpenDemoAsync();
        await browser.AddToCartAsync(bought.Id, 3);
        await browser.CheckOutAsync();
        await browser.AddToCartAsync(cancelled.Id, 2);
        var order = (await browser.CheckOutAsync()).Headers.Location!.ToString();
        await browser.SubmitAsync(order, $"{order}/cancel", []);
        await browser.AddToCartAsync(bought.Id);
        await ReviewAsync(browser, reviewed, 1);
        await browser.SubmitAsync("/shop", $"/reviews/{ReviewBy(authorId, reviewed).Id}/vote", new() { ["choice"] = "Down" });
        Assert.Equal((2, 6), TotalsOf(reviewed));

        int StockOf(Product product) => app.Query(db => db.Products.Single(p => p.Id == product.Id).StockQuantity);
        Task<int[]> CleanAsync(DateTime cutoff) => app.InParallelAsync(1, (services, _) =>
            services.GetRequiredService<DemoService>().DeleteCreatedBeforeAsync(cutoff));

        await CleanAsync(user.CreatedAt.AddSeconds(-1));
        Assert.True(app.Query(db => db.Users.Any(u => u.Id == user.Id)));

        await CleanAsync(user.CreatedAt.AddSeconds(1));
        Assert.False(app.Query(db => db.Users.Any(u => u.Id == user.Id)));
        Assert.Equal((10, 10), (StockOf(bought), StockOf(cancelled)));
        Assert.Equal(sample, app.Query(db => db.Products.Single(p => p.Name == "Carbon Long Rod Stabilizer").StockQuantity));
        Assert.Equal((1, 5), TotalsOf(reviewed));
        Assert.True(app.Query(db => db.Users.Any(u => u.Id == authorId)));
    }

    [Fact]
    public async Task The_demo_can_be_turned_off()
    {
        using var off = app.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "false"));
        var browser = app.OpenBrowser(off);

        Assert.DoesNotContain("Try the demo", await browser.ReadAsync("/account/login"));
        Assert.Equal(HttpStatusCode.NotFound, (await StartDemoAsync(browser)).StatusCode);
    }

    // ---- Profile ----

    [Fact]
    public async Task Name_and_picture_can_be_changed_and_show_on_reviews()
    {
        var product = app.AddProduct();
        var (browser, _) = await app.SignUpAsync();
        await ReviewAsync(browser, product);

        await browser.SubmitAsync("/account/profile", "/account/profile", new()
        {
            ["FirstName"] = "Marian",
            ["LastName"] = "Fitzwalter",
            ["Avatar"] = "owl",
        });

        Assert.Contains("/images/avatars/owl.svg", await browser.ReadAsync("/"));
        var page = await app.OpenBrowser().ReadAsync($"/shop/{product.Slug}");
        Assert.Contains("Marian F.", page);
        Assert.DoesNotContain("Fitzwalter", page);
        Assert.Contains("/images/avatars/owl.svg", page);
    }

    [Fact]
    public async Task Only_the_five_pictures_can_be_chosen()
    {
        var (browser, userId) = await app.SignUpWithIdAsync();

        var response = await browser.SubmitAsync("/account/profile", "/account/profile", new()
        {
            ["FirstName"] = "Robin",
            ["LastName"] = "Archer",
            ["Avatar"] = "https://evil.example/x",
        });

        Assert.Contains("Choose one of the pictures.", await response.Content.ReadAsStringAsync());
        Assert.Equal(Avatars.Default, app.Query(db => db.Users.Single(u => u.Id == userId).Avatar));
    }

    [Fact]
    public async Task A_password_can_be_changed_with_the_current_one()
    {
        const string next = "another long phrase";
        var (browser, email) = await app.SignUpAsync();

        Task<HttpResponseMessage> ChangeAsync(string current) =>
            browser.SubmitAsync("/account/change-password", "/account/change-password", new()
            {
                ["CurrentPassword"] = current,
                ["NewPassword"] = next,
                ["ConfirmPassword"] = next,
            });

        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync("wrong password here")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await ChangeAsync(BullseyeApp.Password)).StatusCode);
        Assert.True(await browser.IsSignedInAsync());

        var other = app.OpenBrowser();
        await other.LoginAsync(email, BullseyeApp.Password);
        Assert.False(await other.IsSignedInAsync());
        await other.LoginAsync(email, next);
        Assert.True(await other.IsSignedInAsync());
    }

    // ---- Reviews ----

    [Fact]
    public async Task Sample_products_have_50_to_100_mostly_positive_reviews_and_correct_totals()
    {
        await app.OpenBrowser().ReadAsync("/");
        var products = app.Query(db => db.Products.Where(p => !p.Name.StartsWith("Test") && p.Brand != "Test" && p.RatingCount > 0)
            .Select(p => new
            {
                p.Name,
                p.RatingCount,
                p.RatingSum,
                Reviews = db.Reviews.Count(r => r.ProductId == p.Id),
                Stars = db.Reviews.Where(r => r.ProductId == p.Id).Sum(r => r.Rating),
                Positive = db.Reviews.Count(r => r.ProductId == p.Id && r.Rating >= 4),
            }).ToList());

        Assert.Equal(SeedReviewText.Products.Count, products.Count);
        Assert.All(products, p =>
        {
            Assert.InRange(p.Reviews, 50, 100);
            Assert.Equal((p.Reviews, p.Stars), (p.RatingCount, p.RatingSum));
            Assert.True(p.Positive * 2 > p.Reviews, p.Name);
        });
    }

    [Theory]
    [InlineData("/reviews/create", HttpStatusCode.Redirect)]
    [InlineData("/wallet/add", HttpStatusCode.Redirect)]
    public async Task Opening_a_form_address_directly_does_not_blame_the_server(string url, HttpStatusCode expected)
    {
        var (browser, _) = await app.SignUpAsync();
        var response = await browser.GetAsync(url);

        Assert.Equal(expected, response.StatusCode);
        Assert.DoesNotContain("wrong on our side", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_home_page_features_rated_products()
    {
        var html = await app.OpenBrowser().ReadAsync("/");
        var featured = html[html.IndexOf("Featured products", StringComparison.Ordinal)..html.IndexOf("Shop by category", StringComparison.Ordinal)];

        Assert.Equal(8, featured.Split("class=\"product-card\"").Length - 1);
        Assert.Contains("out of 5 stars", featured);
    }

    [Fact]
    public async Task A_review_can_be_written_edited_and_deleted_by_its_author()
    {
        var product = app.AddProduct();
        var (browser, userId) = await app.SignUpWithIdAsync();
        Assert.Contains("Write a review", await browser.ReadAsync($"/shop/{product.Slug}"));

        var posted = await ReviewAsync(browser, product, 5, "<b>Great</b>");
        Assert.Equal($"/shop/{product.Slug}#reviews", posted.Headers.Location?.ToString());
        var id = ReviewBy(userId, product).Id;
        var raw = await (await browser.GetAsync($"/shop/{product.Slug}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("<b>Great</b>", raw);
        Assert.Contains($"/reviews/{id}/edit", raw);
        Assert.Contains($"/reviews/{id}/delete", raw);
        Assert.DoesNotContain("Write a review", raw);
        Assert.Contains(product.Name, await browser.ReadAsync("/reviews"));

        var edited = await browser.SubmitAsync($"/reviews/{id}/edit", $"/reviews/{id}/edit",
            new(ReviewFields(product.Id, 2, "Second thoughts")) { ["ReturnUrl"] = "/reviews" });
        Assert.Equal("/reviews", edited.Headers.Location?.ToString());
        Assert.Contains("Second thoughts", await browser.ReadAsync("/reviews"));
        Assert.Equal((1, 2), TotalsOf(product));

        await browser.SubmitAsync("/reviews", $"/reviews/{id}/delete", []);
        Assert.Contains("No reviews yet", await browser.ReadAsync("/reviews"));
        Assert.Equal((0, 0), TotalsOf(product));
    }

    [Theory]
    [InlineData("Rating", "0")]
    [InlineData("Rating", "6")]
    [InlineData("Rating", "")]
    [InlineData("Title", "  ")]
    [InlineData("Body", "short")]
    public async Task Incomplete_reviews_are_explained_and_keep_what_was_typed(string field, string value)
    {
        var product = app.AddProduct();
        var (browser, _) = await app.SignUpAsync();

        var response = await browser.SubmitAsync($"/shop/{product.Slug}", "/reviews/create",
            new(ReviewFields(product.Id, title: "Typed title")) { [field] = value });

        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("field-validation-error", html);
        Assert.Contains(field == "Title" ? "It shoots well" : "Typed title", html);
        Assert.Equal((0, 0), TotalsOf(product));
    }

    [Fact]
    public async Task A_second_review_of_the_same_product_is_refused()
    {
        var product = app.AddProduct();
        var (browser, _) = await app.SignUpAsync();
        await ReviewAsync(browser, product, 5);

        await browser.SubmitAsync("/shop", "/reviews/create", ReviewFields(product.Id, 1));

        Assert.Contains("already reviewed", await browser.ReadAsync($"/shop/{product.Slug}"));
        Assert.Equal((1, 5), TotalsOf(product));
    }

    [Fact]
    public async Task Other_customers_cannot_edit_or_delete_a_review_but_an_admin_can_delete_it()
    {
        var product = app.AddProduct();
        var (author, authorId) = await app.SignUpWithIdAsync();
        await ReviewAsync(author, product);
        var id = ReviewBy(authorId, product).Id;
        var (stranger, _) = await app.SignUpAsync();

        Assert.DoesNotContain($"/reviews/{id}/delete", await stranger.ReadAsync($"/shop/{product.Slug}"));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/reviews/{id}/edit")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.SubmitAsync("/shop", $"/reviews/{id}/edit", ReviewFields(product.Id, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.SubmitAsync("/shop", $"/reviews/{id}/delete", [])).StatusCode);
        Assert.Equal((1, 4), TotalsOf(product));

        var admin = app.OpenBrowser();
        await admin.LoginAsync(BullseyeApp.AdminEmail, BullseyeApp.Password);
        Assert.Contains($"/reviews/{id}/delete", await admin.ReadAsync($"/shop/{product.Slug}"));
        await admin.SubmitAsync("/shop", $"/reviews/{id}/delete", []);
        Assert.Equal((0, 0), TotalsOf(product));
    }

    [Fact]
    public async Task Other_customers_can_vote_with_and_without_javascript()
    {
        var product = app.AddProduct();
        var (author, authorId) = await app.SignUpWithIdAsync();
        await ReviewAsync(author, product);
        var vote = $"/reviews/{ReviewBy(authorId, product).Id}/vote";
        var (reader, _) = await app.SignUpAsync();

        var up = await reader.SubmitAsync("/shop", vote, new() { ["choice"] = "Up" }, ajax: true);
        Assert.Equal(new VoteResponse(1, 0, "Up"), await up.Content.ReadFromJsonAsync<VoteResponse>());

        var down = await reader.SubmitAsync("/shop", vote, new() { ["choice"] = "Down", ["returnUrl"] = $"/shop/{product.Slug}" });
        Assert.Equal($"/shop/{product.Slug}", down.Headers.Location?.ToString());
        Assert.Contains("aria-pressed=\"true\"", await reader.ReadAsync($"/shop/{product.Slug}"));

        Assert.Equal(HttpStatusCode.NotFound, (await author.SubmitAsync("/shop", vote, new() { ["choice"] = "Up" }, ajax: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.SubmitAsync("/shop", vote, new() { ["choice"] = "77" }, ajax: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.OpenBrowser().SubmitAsync("/shop", vote, new() { ["choice"] = "Up" }, ajax: true)).StatusCode);
    }

    [Fact]
    public async Task Reviews_can_be_sorted_on_the_product_page()
    {
        var product = app.AddProduct();
        foreach (var rating in new[] { 3, 5, 1 })
        {
            var (browser, _) = await app.SignUpAsync();
            await ReviewAsync(browser, product, rating, $"Gives {rating}");
        }

        async Task<string> OrderAsync(string sort)
        {
            var html = await app.OpenBrowser().ReadAsync($"/shop/{product.Slug}/reviews?reviews={sort}");
            return string.Concat(new[] { 1, 3, 5 }.OrderBy(r => html.IndexOf($"Gives {r}", StringComparison.Ordinal)));
        }

        Assert.Equal("153", await OrderAsync("newest"));
        Assert.Equal("351", await OrderAsync("oldest"));
        Assert.Equal("531", await OrderAsync("highest"));
        Assert.Equal("135", await OrderAsync("lowest"));
    }

    [Fact]
    public async Task Parallel_reviews_and_votes_all_count_once()
    {
        var product = app.AddProduct();
        var users = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            users.Add((await app.SignUpWithIdAsync()).UserId);
        }

        // Every customer submits twice at the same moment.
        var created = await app.InParallelAsync(12, (services, i) => services.GetRequiredService<ReviewService>()
            .CreateAsync(product.Id, users[i % 6], new ReviewText(4, "Title", "A review of this product.")));
        Assert.Equal(6, created.Count(ok => ok));
        Assert.Equal((6, 24), TotalsOf(product));

        var reviewId = ReviewBy(users[0], product).Id;
        await app.InParallelAsync(10, (services, i) => services.GetRequiredService<ReviewService>()
            .VoteAsync(reviewId, users[1 + i % 5], VoteChoice.Up));
        Assert.Equal(5, app.Query(db => db.ReviewVotes.Count(v => v.ReviewId == reviewId)));

        // Edits and deletions racing each other must leave the totals right.
        await app.InParallelAsync(18, (services, i) =>
        {
            var reviews = services.GetRequiredService<ReviewService>();
            var user = users[i % 6];
            var id = FindReviewId(services, user, product);
            return id is null ? Task.FromResult(false)
                : i % 6 == 5 ? reviews.DeleteAsync(id.Value, user)
                : reviews.UpdateAsync(id.Value, user, new ReviewText(1 + i % 5, "Title", "A review of this product."));
        });
        var actual = app.Query(db => db.Reviews.Where(r => r.ProductId == product.Id).Select(r => r.Rating).ToList());
        Assert.Equal((actual.Count, actual.Sum()), TotalsOf(product));
    }

    private static int? FindReviewId(IServiceProvider services, string userId, Product product) =>
        services.GetRequiredService<ApplicationDbContext>().Reviews
            .Where(r => r.UserId == userId && r.ProductId == product.Id).Select(r => (int?)r.Id).FirstOrDefault();
}
