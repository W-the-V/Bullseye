using System.Net;
using Bullseye.Web.Domain;

namespace Bullseye.IntegrationTests;

[Collection(AppCollection.Name)]
public class AdminTests(BullseyeApp app)
{
    private async Task<Browser> SignInAsAdminAsync()
    {
        var browser = app.OpenBrowser();
        await browser.LoginAsync(BullseyeApp.AdminEmail, BullseyeApp.Password);
        return browser;
    }

    private static Dictionary<string, string> Form(string name, int categoryId, int stock = 5, int version = 0) => new()
    {
        ["Name"] = name,
        ["Brand"] = "Test",
        ["CategoryId"] = categoryId.ToString(),
        ["SkillLevel"] = "Any",
        ["ShortDescription"] = "Short",
        ["Description"] = "Long",
        ["Price"] = "19.99",
        ["StockQuantity"] = stock.ToString(),
        ["ImageUrl"] = "/images/products/points.svg",
        ["IsActive"] = "true",
        ["Version"] = version.ToString(),
    };

    private int CategoryId => app.Query(db => db.Categories.First().Id);

    private Product Find(string name) => app.Query(db => db.Products.Single(p => p.Name == name));

    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/orders")]
    [InlineData("/admin/products")]
    [InlineData("/admin/products/create")]
    [InlineData("/admin/products/edit/1")]
    public async Task Only_admins_can_open_admin_pages(string url)
    {
        var visitor = await app.OpenBrowser().GetAsync(url);
        Assert.StartsWith("/account/login", visitor.Headers.Location?.PathAndQuery);

        var (customer, _) = await app.SignUpAsync();
        Assert.StartsWith("/account/access-denied", (await customer.GetAsync(url)).Headers.Location?.PathAndQuery);

        Assert.Equal(HttpStatusCode.OK, (await (await SignInAsAdminAsync()).GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Admin_can_create_edit_and_hide_a_product()
    {
        var admin = await SignInAsAdminAsync();
        var name = $"Admin bow {Guid.NewGuid():N}";
        await admin.SubmitAsync("/admin/products/create", "/admin/products/create", Form(name, CategoryId));
        var product = Find(name);
        Assert.Contains(name, await app.OpenBrowser().ReadAsync($"/shop/{product.Slug}"));

        var edit = Form(name, CategoryId);
        edit["IsActive"] = "false";
        await admin.SubmitAsync($"/admin/products/edit/{product.Id}", $"/admin/products/edit/{product.Id}", edit);

        Assert.Equal(HttpStatusCode.NotFound, (await app.OpenBrowser().GetAsync($"/shop/{product.Slug}")).StatusCode);
    }

    [Fact]
    public async Task Two_products_created_at_once_with_one_name_give_one_product_and_one_message()
    {
        var admin = await SignInAsAdminAsync();
        var name = $"Twin {Guid.NewGuid():N}";
        var form = Form(name, CategoryId);

        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            admin.SubmitAsync("/admin/products/create", "/admin/products/create", form)));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.Redirect);
        Assert.All(answers, a => Assert.True((int)a.StatusCode < 400));
        Assert.Equal(1, app.Query(db => db.Products.Count(p => p.Name == name)));
    }

    [Fact]
    public async Task An_outdated_edit_does_not_overwrite_stock()
    {
        var admin = await SignInAsAdminAsync();
        var name = $"Stock bow {Guid.NewGuid():N}";
        await admin.SubmitAsync("/admin/products/create", "/admin/products/create", Form(name, CategoryId, stock: 5));
        var product = Find(name);

        // The admin has the form open while a customer buys one.
        var (customer, _) = await app.SignUpAsync();
        await customer.AddToCartAsync(product.Id);
        await customer.CheckOutAsync();
        var url = $"/admin/products/edit/{product.Id}";
        var response = await admin.SubmitAsync(url, url, Form(name, CategoryId, stock: 5, version: product.Version));

        Assert.Equal(url, response.Headers.Location?.ToString());
        Assert.Contains("Not saved", await admin.ReadAsync(url));
        Assert.Equal(4, Find(name).StockQuantity);
    }

    [Theory]
    [InlineData("ImageUrl", "https://evil.example/x.svg")]
    [InlineData("Price", "-1")]
    [InlineData("StockQuantity", "-1")]
    [InlineData("CategoryId", "99999")]
    [InlineData("Name", "Warden English Longbow")]
    public async Task Invalid_products_are_refused(string field, string value)
    {
        var admin = await SignInAsAdminAsync();
        var form = Form($"Invalid {Guid.NewGuid():N}", CategoryId);
        form[field] = value;
        var before = app.Query(db => db.Products.Count());

        var response = await admin.SubmitAsync("/admin/products/create", "/admin/products/create", form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before, app.Query(db => db.Products.Count()));
    }

    [Fact]
    public async Task Admin_moves_an_order_along_and_cannot_skip_steps()
    {
        var (customer, _) = await app.SignUpAsync();
        await customer.AddToCartAsync(app.AddProduct().Id);
        var number = (await customer.CheckOutAsync()).Headers.Location!.ToString().Split('/').Last().ToUpperInvariant();
        var admin = await SignInAsAdminAsync();
        OrderStatus Status() => app.Query(db => db.Orders.Single(o => o.OrderNumber == number).Status);
        Task SetAsync(OrderStatus status) => admin.SubmitAsync($"/admin/orders/details/{number}",
            $"/admin/orders/setstatus/{number}", new() { ["status"] = status.ToString() });

        await SetAsync(OrderStatus.Delivered);
        Assert.Equal(OrderStatus.Pending, Status());

        await SetAsync(OrderStatus.Processing);
        Assert.Equal(OrderStatus.Processing, Status());
    }

    [Theory]
    [InlineData("/admin/orders/details", HttpStatusCode.NotFound)]
    [InlineData("/admin/products?q=%00", HttpStatusCode.OK)]
    public async Task Malformed_admin_addresses_do_not_crash(string url, HttpStatusCode expected) =>
        Assert.Equal(expected, (await (await SignInAsAdminAsync()).GetAsync(url)).StatusCode);
}
