using System.Net;
using System.Text.RegularExpressions;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bullseye.IntegrationTests;

/// <summary>Details that make the shop pleasant: search that forgives, forms that keep what was typed, messages that help.</summary>
[Collection(AppCollection.Name)]
public class RefinementTests(BullseyeApp app)
{
    private async Task<Browser> SignInAsAdminAsync()
    {
        var browser = app.OpenBrowser();
        await browser.LoginAsync(BullseyeApp.AdminEmail, BullseyeApp.Password);
        return browser;
    }

    private async Task<(Browser Browser, Order Order, int Item)> ReceiveOrderAsync(Product product)
    {
        var (browser, userId) = await app.SignUpWithIdAsync();
        await browser.AddToCartAsync(product.Id);
        await browser.CheckOutAsync();
        var order = app.Query(db => db.Orders.Include(o => o.Items).Single(o => o.UserId == userId));
        app.Query(db => db.Orders.Where(o => o.Id == order.Id).ExecuteUpdate(set => set
            .SetProperty(o => o.Status, OrderStatus.Delivered).SetProperty(o => o.DeliveredAt, DateTime.UtcNow)));
        return (browser, order, order.Items.Single().Id);
    }

    // ---- Search ----

    [Theory]
    [InlineData("recruve bow", "Recurve")]
    [InlineData("recrve", "Recurve")]
    public async Task A_misspelled_search_says_that_it_guessed(string search, string found)
    {
        var html = await app.OpenBrowser().ReadAsync($"/shop?q={Uri.EscapeDataString(search)}");

        Assert.Contains("These come close", html);
        Assert.Contains(found, html);
    }

    [Fact]
    public async Task Filters_are_listed_and_removed_one_by_one()
    {
        var html = await app.OpenBrowser().ReadAsync("/shop?category=arrows&min=10&stock=true");

        var chips = Regex.Matches(html, "<a href=\"([^\"]*)\" aria-label=\"Remove the filter [^\"]*\"").Select(m => m.Groups[1].Value).ToList();
        Assert.True(chips.Count >= 2);
        Assert.Contains(chips, c => c.Contains("min=10") && !c.Contains("stock="));
    }

    [Fact]
    public async Task A_search_without_results_suggests_where_to_look() =>
        Assert.Contains("/shop?category=arrows", Regex.Match(await app.OpenBrowser().ReadAsync("/shop?q=zzqqxxyy"), "No products match.*?</ul>", RegexOptions.Singleline).Value);

    [Fact]
    public async Task The_bow_builder_starts_with_the_wanted_bow_and_safe_arrows()
    {
        var browser = app.OpenBrowser();
        foreach (var bow in app.Query(db => db.Products.Where(p => p.Bow != null && p.IsActive).Select(p => p.Id).ToList()))
        {
            var start = Regex.Match(await browser.ReadAsync($"/bow-builder?bow={bow}"), "\"start\":\\{\"bow\":(\\d+),\"arrow\":(\\d+),\"arrowOption\":(\\d+|null)");
            Assert.Equal($"{bow}", start.Groups[1].Value);
            var option = start.Groups[3].Value == "null" ? "" : $"&arrowOption={start.Groups[3].Value}";
            Assert.DoesNotContain("Not safe", await browser.ReadAsync($"/bow-builder/flight?bow={bow}&arrow={start.Groups[2].Value}{option}"));
        }

        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/bow-builder?bow=nonsense")).StatusCode);
    }

    // ---- Cart and returns ----

    [Fact]
    public async Task A_wrong_discount_code_is_explained_beside_the_field()
    {
        var browser = app.OpenBrowser();
        await browser.AddToCartAsync(app.AddProduct().Id);
        await browser.SubmitAsync("/cart", "/cart/code", new() { ["code"] = "NOSUCHCODE" });

        Assert.Contains("NOSUCHCODE", await browser.ReadAsync("/cart"));
        Assert.DoesNotContain("NOSUCHCODE", await browser.ReadAsync("/cart")); // Only once.
    }

    [Fact]
    public async Task A_return_form_keeps_what_was_typed()
    {
        var (browser, order, item) = await ReceiveOrderAsync(app.AddProduct());
        var page = $"/orders/{order.OrderNumber}/return";

        var response = await browser.SubmitAsync(page, page, new() { [$"quantities[{item}]"] = "0", ["reason"] = "Wrong length for me" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Wrong length for me", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_shop_answers_a_return_in_its_own_words()
    {
        var (browser, order, item) = await ReceiveOrderAsync(app.AddProduct());
        var page = $"/orders/{order.OrderNumber}/return";
        await browser.SubmitAsync(page, page, new() { [$"quantities[{item}]"] = "1", ["reason"] = "Not for me" });
        var request = app.Query(db => db.ReturnRequests.Single(r => r.OrderId == order.Id).Id);
        var admin = await SignInAsAdminAsync();

        await admin.SubmitAsync("/admin/returns", $"/admin/returns/decide/{request}", new() { ["approve"] = "false", ["answer"] = new string('x', 501) });
        Assert.Equal(ReturnStatus.Requested, app.Query(db => db.ReturnRequests.Single(r => r.Id == request).Status));

        await admin.SubmitAsync("/admin/returns", $"/admin/returns/decide/{request}", new() { ["approve"] = "false", ["answer"] = "The <b>shaft</b> was cut." });
        Assert.Contains("From the shop: The <b>shaft</b> was cut.", await browser.ReadAsync($"/orders/{order.OrderNumber}")); // ReadAsync decodes.
        Assert.Contains("&lt;b&gt;shaft", await (await browser.GetAsync($"/orders/{order.OrderNumber}")).Content.ReadAsStringAsync());
        Assert.Contains(app.Email.To(order.Email), m => m.TextBody.Contains("The <b>shaft</b> was cut.") && !m.HtmlBody.Contains("<b>shaft"));
    }

    [Fact]
    public async Task Delivered_products_wait_for_a_review()
    {
        var product = app.AddProduct();
        var (browser, _, _) = await ReceiveOrderAsync(product);
        Assert.Contains($"Review <strong>{product.Name}", await browser.ReadAsync("/reviews"));

        await browser.SubmitAsync($"/shop/{product.Slug}", "/reviews/create", new() { ["ProductId"] = $"{product.Id}", ["Rating"] = "5", ["Title"] = "Good", ["Body"] = "Does what it should." });

        Assert.DoesNotContain($"Review <strong>{product.Name}", await browser.ReadAsync("/reviews"));
    }

    // ---- Demo inbox ----

    [Fact]
    public async Task Emails_to_a_demo_account_are_shown_in_its_inbox_and_never_sent()
    {
        using var real = app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped<IEmailQueue, EmailOutbox>()));
        var demo = app.OpenBrowser(real);
        await demo.SubmitAsync("/account/login", "/account/demo", []);
        await demo.AddToCartAsync(app.AddProduct(price: 5).Id);
        var number = (await demo.CheckOutAsync()).Headers.Location!.ToString().Split('/').Last().ToUpperInvariant();

        Assert.Contains(number, await demo.ReadAsync("/account/messages"));
        var email = app.Query(db => db.OutboxEmails.AsNoTracking().Single(e => e.Subject.Contains(number)));
        Assert.Null(email.NextAttemptAt);

        var (customer, _) = await app.SignUpAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync("/account/messages")).StatusCode);
    }

    // ---- Admin ----

    [Fact]
    public async Task An_admin_gives_a_product_the_numbers_for_the_arrow_finder()
    {
        var admin = await SignInAsAdminAsync();
        var product = app.AddProduct();
        var url = $"/admin/products/edit/{product.Id}";
        Product Saved() => app.Query(db => db.Products.Include(p => p.Bow).Include(p => p.Arrow).AsNoTracking().Single(p => p.Id == product.Id));
        async Task<HttpResponseMessage> SaveAsync(Dictionary<string, string> more) => await admin.SubmitAsync(url, url, new(more)
        {
            ["Name"] = product.Name,
            ["Brand"] = "Test",
            ["CategoryId"] = $"{product.CategoryId}",
            ["SkillLevel"] = "Any",
            ["ShortDescription"] = "x",
            ["Description"] = "x",
            ["Price"] = "25",
            ["StockQuantity"] = "10",
            ["ImageUrl"] = product.ImageUrl,
            ["IsActive"] = "true",
            ["Version"] = $"{Saved().Version}",
        });

        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(new() { ["ModelKind"] = "Bow", ["Length"] = "66" })).StatusCode); // The rest is missing.
        Assert.Null(Saved().Bow);

        Dictionary<string, string> bow = new()
        {
            ["ModelKind"] = "Bow",
            ["Style"] = "Longbow",
            ["Color"] = "#112233",
            ["Length"] = "66.5",
            ["DrawWeight"] = "35",
            ["BraceHeight"] = "7",
            ["MaxDrawLength"] = "30",
        };
        await SaveAsync(bow);
        await SaveAsync(new(bow) { ["DrawWeight"] = "38" }); // A second time changes it instead of adding another.
        Assert.Equal((BowStyle.Longbow, 66.5, 38), (Saved().Bow!.Style, Saved().Bow!.Length, Saved().Bow!.DrawWeight));

        await SaveAsync(new() { ["ModelKind"] = "Arrow", ["Mass"] = "400", ["Diameter"] = "6.2" });
        Assert.Null(Saved().Bow);
        Assert.Equal(400, Saved().Arrow!.Mass);

        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(new(bow) { ["Color"] = "red;}" })).StatusCode);
        await SaveAsync(new() { ["ModelKind"] = "None" });
        Assert.Null(Saved().Arrow);
    }

    [Fact]
    public async Task Admin_products_are_filtered_and_an_option_form_keeps_what_was_typed()
    {
        var admin = await SignInAsAdminAsync();
        var (low, full) = (app.AddProduct(stock: 1), app.AddProduct(stock: 50));
        var list = await admin.ReadAsync($"/admin/products?q=Test product&state=LowStock&category={low.CategoryId}");
        Assert.DoesNotContain(full.Name, list);
        Assert.Contains(low.Name, await admin.ReadAsync($"/admin/products?q={low.Name}&state=LowStock"));

        var page = $"/admin/options/index/{low.Id}";
        var response = await admin.SubmitAsync(page, $"/admin/options/save/{low.Id}", new() { ["Name"] = "Left hand", ["PriceDifference"] = "-5", ["StockQuantity"] = "3" });
        Assert.Contains("value=\"Left hand\"", await response.Content.ReadAsStringAsync());
    }
}
