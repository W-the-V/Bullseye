using Bullseye.Web.Domain;
using Bullseye.Web.Services.Email;

namespace Bullseye.UnitTests;

public class EmailTemplateTests
{
    [Fact]
    public void Html_body_encodes_links_and_product_names()
    {
        var order = new Order
        {
            OrderNumber = "BE-TEST",
            UserId = "1",
            Email = "robin@example.com",
            Total = 12.5m,
            ShippingAddress = new() { FullName = "R", Line1 = "L", City = "C", State = "CO", PostalCode = "80202" },
        };
        order.Items.Add(new OrderItem { ProductName = "<script>x</script>", UnitPrice = 12.5m, Quantity = 1 });

        var message = EmailTemplates.ForOrder(order, "https://shop.test/?a=1&b=2")!;

        Assert.DoesNotContain("<script>", message.HtmlBody);
        Assert.Contains("https://shop.test/?a=1&amp;b=2", message.HtmlBody);
        Assert.Contains("$12.50", message.TextBody);
    }
}
