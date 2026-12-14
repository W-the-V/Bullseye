using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public class SlugGeneratorTests
{
    [Theory]
    [InlineData("Fledgling 62 Takedown Recurve", "fledgling-62-takedown-recurve")]
    [InlineData("  Archer's  Friend -- v2! ", "archers-friend-v2")]
    [InlineData("Flèche Légère", "fleche-legere")]
    [InlineData("Field Points, 12 pack", "field-points-12-pack")]
    [InlineData("***", "")]
    public void Creates_url_safe_slugs(string name, string expected) =>
        Assert.Equal(expected, SlugGenerator.Create(name));
}
