using Bullseye.Web.Data;
using Bullseye.Web.Domain;

namespace Bullseye.UnitTests;

public class SeedDataTests
{
    private static readonly List<Product> Products = SeedCatalog.Create().SelectMany(c => c.Products).ToList();
    private static readonly List<ApplicationUser> Reviewers = SeedReviews.CreateReviewers(TestDatabase.Now);

    public static TheoryData<string> ProductNames => new(Products.Select(p => p.Name));

    private static List<Review> ReviewsOf(string name) =>
        SeedReviews.CreateFor(Products.Single(p => p.Name == name),
            SeedCatalog.Create().Single(c => c.Products.Any(p => p.Name == name)).Name, Reviewers, TestDatabase.Now);

    [Theory, MemberData(nameof(ProductNames))]
    public void Every_product_has_50_to_100_varied_and_mostly_positive_reviews(string name)
    {
        var reviews = ReviewsOf(name);

        Assert.InRange(reviews.Count, 50, 98);
        Assert.True(reviews.Count(r => r.Rating >= 4) > reviews.Count * 0.65, "Most reviews should have 4 or 5 stars.");
        Assert.Contains(reviews, r => r.Rating <= 3);
        Assert.All(reviews, r => Assert.InRange(r.Rating, 1, 5));
        Assert.Equal(reviews.Count, reviews.Select(r => r.Body).Distinct().Count());
        Assert.Equal(reviews.Count, reviews.Select(r => r.UserId).Distinct().Count());
        Assert.All(reviews, r => Assert.True(r.CreatedAt <= TestDatabase.Now));
        Assert.All(reviews, r => Assert.DoesNotContain(r.Votes, v => v.UserId == r.UserId));
    }

    [Fact]
    public void Sample_reviews_are_the_same_every_time() =>
        Assert.Equal(ReviewsOf(Products[0].Name).Select(r => r.Body), ReviewsOf(Products[0].Name).Select(r => r.Body));

    [Fact]
    public void Nobody_can_sign_in_as_a_sample_reviewer()
    {
        Assert.Equal(SeedReviews.ReviewerCount, Reviewers.Select(r => (r.FirstName, r.LastName)).Distinct().Count());
        Assert.All(Reviewers, r => Assert.Null(r.PasswordHash));
        Assert.All(Reviewers, r => Assert.EndsWith(".invalid", r.Email));
    }

    [Fact]
    public void All_five_profile_pictures_exist_and_are_used()
    {
        var images = Path.Combine(FindRepository(), "src", "Bullseye.Web", "wwwroot");

        Assert.Equal(5, Avatars.All.Count);
        Assert.All(Avatars.All.Keys, key => Assert.True(File.Exists(images + Avatars.Url(key)), key));
        Assert.Equal(Avatars.All.Keys.Order(), Reviewers.Select(r => r.Avatar).Distinct().Order());
        Assert.Equal(Avatars.Url(Avatars.Default), Avatars.Url("../../secret"));
    }

    private static string FindRepository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "Bullseye.slnx")))
        {
            directory = directory.Parent;
        }

        return directory.FullName;
    }
}
