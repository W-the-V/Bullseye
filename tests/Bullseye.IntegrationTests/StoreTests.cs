using System.Net;
using System.Net.Http.Json;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Bullseye.IntegrationTests;

[Collection(AppCollection.Name)]
public class StoreTests(BullseyeApp app)
{
    private record CartResponse(bool Succeeded, string Message, int Count);

    private Product AddProduct(int stock, decimal price = 25m) => app.AddProduct(stock, price);

    private int StockOf(Product product) => app.Query(db => db.Products.Single(p => p.Id == product.Id).StockQuantity);

    [Theory]
    [InlineData("/")]
    [InlineData("/shop")]
    [InlineData("/shop?q=recurve&category=recurve-bows&skill=Beginner&min=10&max=900&stock=true&sort=PriceHighToLow")]
    [InlineData("/shop?min=abc&sort=nonsense&p=-3")]
    [InlineData("/shop?q=%00")]
    [InlineData("/shop/warden-english-longbow")]
    [InlineData("/shop/warden-english-longbow?reviews=nonsense&rp=x")]
    [InlineData("/shop/warden-english-longbow/reviews?reviews=lowest&rp=2")]
    [InlineData("/shop?sort=TopRated")]
    [InlineData("/account/login")]
    [InlineData("/cart")]
    [InlineData("/search/suggest?q=long")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Public_pages_load(string url) =>
        Assert.Equal(HttpStatusCode.OK, (await app.OpenBrowser().GetAsync(url)).StatusCode);

    [Fact]
    public async Task Search_works_on_postgres_and_encodes_what_was_typed()
    {
        Assert.Contains("Warden English Longbow", await app.OpenBrowser().ReadAsync("/shop?q=LONGBOW"));

        var response = await app.OpenBrowser().GetAsync("/shop?q=<script>alert(1)</script>");
        Assert.DoesNotContain("<script>alert", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Unknown_pages_return_a_styled_404()
    {
        var response = await app.OpenBrowser().GetAsync("/shop/no-such-bow");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("We couldn’t find that page", System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Responses_carry_security_headers_and_pages_have_no_inline_code()
    {
        foreach (var url in new[] { "/", "/shop/warden-english-longbow", "/account/login" })
        {
            var response = await app.OpenBrowser().GetAsync(url);
            var html = await response.Content.ReadAsStringAsync();

            Assert.DoesNotContain("unsafe-inline", response.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.DoesNotContain(" style=\"", html);
            Assert.DoesNotContain("<script>", html);
        }
    }

    [Fact]
    public async Task Posts_without_an_antiforgery_token_are_refused()
    {
        var response = await app.OpenBrowser().Client.PostAsync("/cart/add",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["productId"] = "1" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Visitor_cart_follows_the_customer_through_sign_in_to_an_order()
    {
        var product = AddProduct(stock: 5);
        var (_, email) = await app.SignUpAsync();
        var browser = app.OpenBrowser();

        var added = await (await browser.AddToCartAsync(product.Id, 2)).Content.ReadFromJsonAsync<CartResponse>();
        Assert.Equal(2, added!.Count);
        Assert.StartsWith("/account/login", (await browser.GetAsync("/checkout")).Headers.Location?.PathAndQuery);

        await browser.LoginAsync(email, BullseyeApp.Password, "/checkout");
        var placed = await browser.CheckOutAsync();

        Assert.StartsWith("/orders/be-", placed.Headers.Location?.ToString());
        Assert.Contains("Thank you for your order", await browser.ReadAsync(placed.Headers.Location!.ToString()));
        Assert.Equal(3, StockOf(product));
        Assert.Contains(app.Email.To(email), m => m.Subject.EndsWith("received"));
        Assert.Contains("Your cart is empty", await browser.ReadAsync("/cart"));
    }

    [Fact]
    public async Task Invalid_address_shows_the_form_again()
    {
        var (browser, _) = await app.SignUpAsync();
        await browser.AddToCartAsync(AddProduct(stock: 5).Id);

        var response = await browser.CheckOutAsync(postalCode: "nope");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Enter a ZIP code like", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_last_item_is_sold_only_once()
    {
        var product = AddProduct(stock: 1);
        var browsers = new List<Browser>();
        for (var i = 0; i < 6; i++)
        {
            var (browser, _) = await app.SignUpAsync();
            await browser.AddToCartAsync(product.Id);
            browsers.Add(browser);
        }

        await Task.WhenAll(browsers.Select(async browser =>
        {
            // Losers may already find the cart blocked when the checkout page loads.
            var page = await browser.GetAsync("/checkout");
            if (page.StatusCode == HttpStatusCode.OK)
            {
                try { await browser.CheckOutAsync(); }
                catch (Xunit.Sdk.XunitException) { /* sold out between page load and submit */ }
            }
        }));

        Assert.Equal(0, StockOf(product));
        Assert.Equal(1, app.Query(db => db.OrderItems.Count(i => i.ProductId == product.Id)));
    }

    [Fact]
    public async Task Parallel_submits_of_one_cart_create_one_order()
    {
        var product = AddProduct(stock: 10);
        var (browser, email) = await app.SignUpAsync();
        await browser.AddToCartAsync(product.Id);
        var userId = app.Query(db => db.Users.Single(u => u.Email == email).Id);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
        {
            using var scope = app.Services.CreateScope();
            var provider = scope.ServiceProvider;
            var totals = provider.GetRequiredService<PricingCalculator>().Calculate(25m);
            return await provider.GetRequiredService<OrderService>().PlaceOrderAsync(
                userId, email,
                new ShippingAddress { FullName = "R", Line1 = "L", City = "C", State = "CO", PostalCode = "80202" },
                totals.Total);
        })));

        Assert.Single(results, r => r.Order is not null);
        Assert.Equal(9, StockOf(product));
    }

    [Fact]
    public async Task Customers_get_404_for_other_peoples_orders()
    {
        var (owner, _) = await app.SignUpAsync();
        await owner.AddToCartAsync(AddProduct(stock: 5).Id);
        var url = (await owner.CheckOutAsync()).Headers.Location!.ToString();
        var (stranger, _) = await app.SignUpAsync();

        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(url)).StatusCode);
    }

    private async Task<T[]> InParallelAsync<T>(int count, Func<CartService, int, Task<T>> action) =>
        await Task.WhenAll(Enumerable.Range(0, count).Select(i => Task.Run(async () =>
        {
            using var scope = app.Services.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<CartService>(), i);
        })));

    [Fact]
    public async Task Parallel_sign_ins_merge_a_cart_once()
    {
        var product = AddProduct(stock: 20);
        var (_, email) = await app.SignUpAsync();
        var userId = app.Query(db => db.Users.Single(u => u.Email == email).Id);
        var added = await InParallelAsync(1, (carts, _) => carts.AddAsync(new CartOwner(null, null), product.Id, 2));

        await InParallelAsync(6, (carts, _) => carts.MergeAsync(added[0].CartId!.Value, userId));

        Assert.Equal(2, (await InParallelAsync(1, (carts, _) => carts.CountAsync(new CartOwner(userId, null)))).Single());
    }

    [Fact]
    public async Task Parallel_sign_ins_with_the_same_products_in_another_order_do_not_block_each_other()
    {
        var products = Enumerable.Range(0, 8).Select(_ => AddProduct(stock: 20)).ToList();
        for (var round = 0; round < 5; round++)
        {
            var (_, userId) = await app.SignUpWithIdAsync();
            var extra = AddProduct(stock: 5); // The account has a cart already; creating one would hide the problem.
            await InParallelAsync(1, (service, _) => service.AddAsync(new CartOwner(userId, null), extra.Id, 1));
            var carts = new List<Guid>();
            foreach (var order in new[] { products, products.AsEnumerable().Reverse().ToList() })
            {
                Guid? id = null;
                foreach (var product in order)
                {
                    id = (await InParallelAsync(1, (service, _) => service.AddAsync(new CartOwner(null, id), product.Id, 1)))[0].CartId;
                }

                carts.Add(id!.Value);
            }

            await InParallelAsync(2, (service, i) => service.MergeAsync(carts[i], userId));

            Assert.Equal(17, (await InParallelAsync(1, (service, _) => service.CountAsync(new CartOwner(userId, null))))[0]);
        }
    }

    [Fact]
    public async Task The_next_checkout_starts_with_the_last_address()
    {
        var (browser, _) = await app.SignUpAsync();
        await browser.AddToCartAsync(AddProduct(stock: 5).Id);
        Assert.DoesNotContain("1 Range Road", await browser.ReadAsync("/checkout"));
        await browser.CheckOutAsync();
        await browser.AddToCartAsync(AddProduct(stock: 5).Id);

        Assert.Contains("1 Range Road", await browser.ReadAsync("/checkout"));
    }

    [Fact]
    public async Task Parallel_adds_to_an_account_cart_all_count()
    {
        var product = AddProduct(stock: 20);
        var (_, email) = await app.SignUpAsync();
        var owner = new CartOwner(app.Query(db => db.Users.Single(u => u.Email == email).Id), null);
        await InParallelAsync(1, (carts, _) => carts.AddAsync(owner, product.Id, 1));

        await InParallelAsync(8, (carts, _) => carts.AddAsync(owner, product.Id, 1));

        Assert.Equal(9, (await InParallelAsync(1, (carts, _) => carts.CountAsync(owner))).Single());
    }

    [Fact]
    public async Task Changing_and_removing_a_line_together_never_fails()
    {
        var product = AddProduct(stock: 20);
        var (_, email) = await app.SignUpAsync();
        var owner = new CartOwner(app.Query(db => db.Users.Single(u => u.Email == email).Id), null);

        for (var round = 0; round < 10; round++)
        {
            await InParallelAsync(1, (carts, _) => carts.AddAsync(owner, product.Id, 1));
            await InParallelAsync(4, async (carts, i) =>
            {
                if (i % 2 == 0) await carts.RemoveAsync(owner, product.Id);
                else await carts.SetQuantityAsync(owner, product.Id, 3);
                return 0;
            });
        }

        Assert.Equal(0, (await InParallelAsync(1, (carts, _) => carts.CountAsync(owner))).Single());
    }

    [Theory]
    [InlineData("/shop?q=")]
    [InlineData("/search/suggest?q=")]
    public async Task A_search_cut_in_the_middle_of_an_emoji_still_works(string url) =>
        Assert.Equal(HttpStatusCode.OK, (await app.OpenBrowser().GetAsync(
            url + Uri.EscapeDataString(new string('a', 99) + "🏹"))).StatusCode);

    [Theory]
    [InlineData("/")]
    [InlineData("/shop")]
    [InlineData("/shop/warden-english-longbow")]
    public async Task Public_pages_answer_HEAD(string url) =>
        Assert.Equal(HttpStatusCode.OK, (await app.OpenBrowser().Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Head, url))).StatusCode);

    [Fact]
    public async Task A_post_after_the_session_ended_returns_to_its_page_after_sign_in()
    {
        var browser = app.OpenBrowser();
        browser.Client.DefaultRequestHeaders.Referrer = new Uri("http://localhost/orders/be-2222222222");

        var response = await browser.SubmitAsync("/shop", "/orders/be-2222222222/cancel", []);

        Assert.Equal("/account/login?ReturnUrl=%2Forders%2Fbe-2222222222", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Unreadable_form_data_gets_an_error_page_not_a_blank_one()
    {
        var response = await app.OpenBrowser().Client.PostAsync("/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Email"] = "a\0b" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("didn’t go through", System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }
}
