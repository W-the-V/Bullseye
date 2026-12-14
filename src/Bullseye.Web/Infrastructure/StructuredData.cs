using System.Globalization;
using Bullseye.Web.Domain;

namespace Bullseye.Web.Infrastructure;

/// <summary>Describes a product in the schema.org vocabulary, so a search result can show its rating and stock.</summary>
public static class StructuredData
{
    public static Dictionary<string, object> For(Product product, SiteLinks links)
    {
        var data = new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Product",
            ["name"] = product.Name,
            ["description"] = product.ShortDescription,
            ["image"] = links.Absolute(product.ImageUrl),
            ["brand"] = new Dictionary<string, object> { ["@type"] = "Brand", ["name"] = product.Brand },
            // There is no code for play money, so the price is left out.
            ["offers"] = new Dictionary<string, object>
            {
                ["@type"] = "Offer",
                ["url"] = links.Absolute($"/shop/{product.Slug}"),
                ["availability"] = $"https://schema.org/{(product.StockQuantity > 0 ? "InStock" : "OutOfStock")}",
            },
        };
        if (product.RatingCount > 0)
        {
            data["aggregateRating"] = new Dictionary<string, object>
            {
                ["@type"] = "AggregateRating",
                ["ratingValue"] = product.AverageRating.ToString("0.0", CultureInfo.InvariantCulture),
                ["reviewCount"] = product.RatingCount,
            };
        }

        return data;
    }
}
