using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Models;

namespace Bullseye.UnitTests;

public class DomainTests
{
    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Processing, true)]
    [InlineData(OrderStatus.Pending, OrderStatus.Cancelled, true)]
    [InlineData(OrderStatus.Processing, OrderStatus.Cancelled, true)]
    [InlineData(OrderStatus.Pending, OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.Shipped, OrderStatus.Cancelled, false)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Pending, false)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Cancelled, false)]
    public void Order_status_only_moves_along_allowed_steps(OrderStatus from, OrderStatus to, bool allowed) =>
        Assert.Equal(allowed, OrderStatusRules.CanTransition(from, to));

    [Fact]
    public void Specifications_keep_colons_in_values_and_skip_malformed_lines()
    {
        var product = SeedCatalog.Create()[0].Products[0];
        product.Specifications = "Ratio: 1:2\r\nno separator\n\nHand: Right";

        Assert.Equal([("Ratio", "1:2"), ("Hand", "Right")], product.ParseSpecifications());
    }

    [Fact]
    public void Seed_catalog_has_unique_slugs_and_existing_images()
    {
        var categories = SeedCatalog.Create();
        var products = categories.SelectMany(c => c.Products).ToList();
        var webRoot = Path.Combine(FindRepositoryRoot(), "src", "Bullseye.Web", "wwwroot");

        Assert.Equal(products.Count, products.Select(p => p.Slug).Distinct().Count());
        Assert.All(products, p => Assert.True(File.Exists(webRoot + p.ImageUrl), p.ImageUrl));
        Assert.All(categories, c => Assert.True(File.Exists(webRoot + c.ImageUrl), c.ImageUrl));
        Assert.All(products.Where(p => p.CompareAtPrice is not null), p => Assert.True(p.IsOnSale, p.Name));
    }

    [Theory]
    [InlineData("CA", true)]
    [InlineData("ca", false)]
    [InlineData("ZZ", false)]
    public void State_must_be_a_known_code(string state, bool valid) =>
        Assert.Equal(valid, new UsStateAttribute().IsValid(state));

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Bullseye.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Bullseye.slnx not found above the test output.");
    }
}
