using System.Net;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;

namespace Bullseye.IntegrationTests;

/// <summary>What demo visitors may see of the admin area when Demo:AdminTour is on. It is off for the other tests.</summary>
[Collection(AppCollection.Name)]
public class AdminTourTests(BullseyeApp app)
{
    private async Task WithTourAsync(Func<Browser, Task> test)
    {
        using var open = app.WithWebHostBuilder(builder => builder.UseSetting("Demo:AdminTour", "true"));
        var browser = app.OpenBrowser(open);
        await browser.SubmitAsync("/account/login", "/account/demo", []);
        await test(browser);
    }

    private async Task<(string UserId, string Email, string Order)> BuyAsCustomerAsync()
    {
        var (customer, email) = await app.SignUpAsync();
        await customer.AddToCartAsync(app.AddProduct().Id);
        await customer.CheckOutAsync();
        var id = app.Query(db => db.Users.Single(u => u.Email == email).Id);
        return (id, email, app.Query(db => db.Orders.Single(o => o.UserId == id).OrderNumber));
    }

    [Fact]
    public Task A_demo_visitor_looks_around_but_sees_no_real_customer() => WithTourAsync(async demo =>
    {
        var (id, email, order) = await BuyAsCustomerAsync();
        var product = app.AddProduct().Id;
        var sample = app.Query(db => db.Orders.First(o => o.User.UserName == SeedReviews.ReviewerEmail(1)).OrderNumber);

        foreach (var url in new[]
        {
            "/admin", "/admin/orders", "/admin/customers", "/admin/offers", "/admin/products", $"/admin/products/edit/{product}",
            $"/admin/options/index/{product}", $"/admin/orders?q={order}", $"/admin/customers?q={email}", $"/admin/orders/details/{sample}",
        })
        {
            var html = await demo.ReadAsync(url);
            Assert.Contains("you can’t change anything", html);
            Assert.DoesNotContain($"/admin/orders/details/{order}", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain($"/admin/customers/details/{id}", html, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await demo.GetAsync($"/admin/orders/details/{order}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await demo.GetAsync($"/admin/customers/details/{id}")).StatusCode);
    });

    [Theory]
    [InlineData("/admin/orders/export")]
    [InlineData("/admin/returns")]
    [InlineData("/admin/reports")]
    [InlineData("/admin/bookings")]
    [InlineData("/admin/audit")]
    [InlineData("/admin/products/create")]
    public Task Other_admin_pages_stay_closed(string url) => WithTourAsync(async demo =>
        Assert.Equal("/admin", (await demo.GetAsync(url)).Headers.Location?.OriginalString.TrimEnd('/'), ignoreCase: true));

    [Fact]
    public Task Nothing_can_be_changed() => WithTourAsync(async demo =>
    {
        var product = app.AddProduct(stock: 5, price: 25);
        var (_, _, order) = await BuyAsCustomerAsync();

        foreach (var (action, fields) in new (string, Dictionary<string, string>)[]
        {
            ($"/admin/products/edit/{product.Id}", new() { ["Name"] = "Changed", ["Price"] = "1", ["Version"] = $"{product.Version}" }),
            ($"/admin/options/save/{product.Id}", new() { ["Name"] = "Changed", ["StockQuantity"] = "1" }),
            ($"/admin/orders/setstatus/{order}", new() { ["status"] = "Cancelled" }),
        })
        {
            var response = await demo.SubmitAsync("/admin", action, fields);
            Assert.Equal("/admin", response.Headers.Location?.OriginalString.TrimEnd('/'), ignoreCase: true);
        }

        Assert.Equal(product.Name, app.Query(db => db.Products.Single(p => p.Id == product.Id).Name));
        Assert.False(app.Query(db => db.ProductVariants.Any(v => v.ProductId == product.Id)));
        Assert.Equal(OrderStatus.Pending, app.Query(db => db.Orders.Single(o => o.OrderNumber == order).Status));
    });
}
