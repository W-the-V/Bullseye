using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public sealed class CatalogServiceTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Top_rated_weighs_the_number_of_reviews_and_puts_unrated_products_last()
    {
        _db.AddProduct("Rated unrated");
        _db.AddProduct("Rated poor", configure: p => (p.RatingCount, p.RatingSum) = (20, 40));
        _db.AddProduct("Rated once", configure: p => (p.RatingCount, p.RatingSum) = (1, 5));
        _db.AddProduct("Rated often", configure: p => (p.RatingCount, p.RatingSum) = (90, 414));

        var result = await _db.CreateCatalogService().SearchAsync(new ProductQuery { Search = "rated", Sort = ProductSort.TopRated });

        Assert.Equal(["Rated often", "Rated once", "Rated poor", "Rated unrated"], result.Items.Select(p => p.Name));
    }

    private async Task<string[]> SearchAsync(ProductQuery query) =>
        (await _db.CreateCatalogService().SearchAsync(query)).Items.Select(p => p.Name).ToArray();

    [Fact]
    public async Task Search_ignores_case_and_needs_every_word()
    {
        _db.AddProduct("Meridian 68 Recurve");
        _db.AddProduct("Fledgling 62 Recurve");

        Assert.Equal(["Meridian 68 Recurve"], await SearchAsync(new() { Search = "RECURVE 68" }));
    }

    [Fact]
    public async Task A_search_for_only_punctuation_finds_nothing()
    {
        _db.AddProduct("Longbow");

        Assert.Empty(await SearchAsync(new() { Search = "%" }));
    }

    [Fact]
    public async Task Hidden_products_are_not_found_anywhere()
    {
        var hidden = _db.AddProduct("Secret Bow", configure: p => { p.IsActive = false; p.IsFeatured = true; });
        var catalog = _db.CreateCatalogService();

        Assert.Empty(await SearchAsync(new()));
        Assert.Empty(await catalog.SuggestAsync("secret"));
        Assert.Empty(await catalog.GetFeaturedAsync());
        Assert.Null(await catalog.FindBySlugAsync(hidden.Slug));
    }

    [Fact]
    public async Task Filters_combine()
    {
        _db.AddProduct("Cheap Bow", 50m);
        _db.AddProduct("Good Bow", 150m);
        _db.AddProduct("Sold Out Bow", 150m, stock: 0);
        _db.AddProduct("Arrow", 150m, category: "Arrows");

        Assert.Equal(["Good Bow"], await SearchAsync(
            new() { Category = "bows", MinPrice = 100, MaxPrice = 150, InStockOnly = true }));
    }

    [Fact]
    public async Task Skill_filter_includes_products_for_everyone()
    {
        _db.AddProduct("Beginner Bow", configure: p => p.SkillLevel = SkillLevel.Beginner);
        _db.AddProduct("Advanced Bow", configure: p => p.SkillLevel = SkillLevel.Advanced);
        _db.AddProduct("Universal Target");

        Assert.Equal(["Beginner Bow", "Universal Target"],
            await SearchAsync(new() { Skill = SkillLevel.Beginner, Sort = ProductSort.Name }));
    }

    [Fact]
    public async Task Sorts_by_price()
    {
        _db.AddProduct("Middle", 100m);
        _db.AddProduct("High", 1000m);
        _db.AddProduct("Low", 20m);

        Assert.Equal(["Low", "Middle", "High"], await SearchAsync(new() { Sort = ProductSort.PriceLowToHigh }));
        Assert.Equal(["High", "Middle", "Low"], await SearchAsync(new() { Sort = ProductSort.PriceHighToLow }));
    }

    [Theory]
    [InlineData(-5, 1)]
    [InlineData(1, 1)]
    [InlineData(99, 2)]
    public async Task Page_numbers_outside_the_range_are_clamped(int requested, int expected)
    {
        for (var i = 0; i < CatalogService.PageSize + 1; i++)
        {
            _db.AddProduct($"Bow {i}");
        }

        var result = await _db.CreateCatalogService().SearchAsync(new() { Page = requested });

        Assert.Equal(expected, result.Page);
        Assert.Equal(2, result.TotalPages);
        Assert.NotEmpty(result.Items);
    }
}
