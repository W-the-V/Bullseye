using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public sealed class ReviewServiceTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly Product _bow;
    private readonly string _robin;
    private readonly string _marian;

    public ReviewServiceTests()
    {
        _bow = _db.AddProduct("Bow");
        _robin = _db.AddUser();
        _marian = _db.AddUser("marian@example.com");
    }

    public void Dispose() => _db.Dispose();

    private static ReviewText Text(int rating, string title = "Title") => new(rating, title, "A review of this product.");

    private Task<bool> CreateAsync(string userId, int rating) => _db.CreateReviewService().CreateAsync(_bow.Id, userId, Text(rating));

    private async Task<IReadOnlyList<ReviewItem>> ListAsync(ReviewSort sort = ReviewSort.Newest, string? viewer = null, int page = 1) =>
        (await _db.CreateReviewService().GetForProductAsync(_bow.Id, viewer, sort, page)).Items;

    private (int Count, int Sum) Totals()
    {
        using var db = _db.CreateContext();
        var product = db.Products.Single(p => p.Id == _bow.Id);
        return (product.RatingCount, product.RatingSum);
    }

    [Fact]
    public async Task A_customer_can_review_a_product_once()
    {
        Assert.True(await CreateAsync(_robin, 5));
        Assert.False(await CreateAsync(_robin, 1));

        Assert.Equal(5, Assert.Single(await ListAsync()).Review.Rating);
        Assert.Equal((1, 5), Totals());
    }

    [Fact]
    public async Task Rating_totals_follow_edits_and_deletions()
    {
        await CreateAsync(_robin, 5);
        await CreateAsync(_marian, 2);
        Assert.Equal((2, 7), Totals());

        var id = (await _db.CreateReviewService().FindByAuthorAsync(_bow.Id, _robin))!.Id;
        Assert.True(await _db.CreateReviewService().UpdateAsync(id, _robin, Text(3, "Changed my mind")));
        Assert.Equal((2, 5), Totals());
        Assert.NotNull((await _db.CreateReviewService().FindOwnAsync(id, _robin))!.EditedAt);

        Assert.True(await _db.CreateReviewService().DeleteAsync(id, _robin));
        Assert.Equal((1, 2), Totals());
        Assert.Equal("01000", string.Concat(await _db.CreateReviewService().GetDistributionAsync(_bow.Id)));
    }

    [Fact]
    public async Task Reviews_do_not_count_as_a_product_edit()
    {
        await CreateAsync(_robin, 5);

        using var db = _db.CreateContext();
        Assert.Equal(_bow.Version, db.Products.Single(p => p.Id == _bow.Id).Version);
    }

    [Fact]
    public async Task Only_the_author_can_edit_and_only_the_author_or_an_admin_can_delete()
    {
        await CreateAsync(_robin, 4);
        var id = (await ListAsync())[0].Review.Id;

        Assert.Null(await _db.CreateReviewService().FindOwnAsync(id, _marian));
        Assert.False(await _db.CreateReviewService().UpdateAsync(id, _marian, Text(1)));
        Assert.False(await _db.CreateReviewService().DeleteAsync(id, _marian));
        Assert.Equal((1, 4), Totals());

        Assert.True(await _db.CreateReviewService().DeleteAsync(id, _marian, asAdmin: true));
        Assert.Equal((0, 0), Totals());
    }

    [Fact]
    public async Task Votes_can_be_cast_switched_and_taken_back()
    {
        await CreateAsync(_robin, 4);
        var id = (await ListAsync())[0].Review.Id;

        Assert.Equal((1, 0), await _db.CreateReviewService().VoteAsync(id, _marian, VoteChoice.Up));
        Assert.Equal((1, 0), await _db.CreateReviewService().VoteAsync(id, _marian, VoteChoice.Up));
        Assert.Equal(VoteChoice.Up, (await ListAsync(viewer: _marian))[0].MyVote);
        Assert.Equal((0, 1), await _db.CreateReviewService().VoteAsync(id, _marian, VoteChoice.Down));
        Assert.Equal((0, 0), await _db.CreateReviewService().VoteAsync(id, _marian, VoteChoice.None));
        Assert.Equal(VoteChoice.None, (await ListAsync(viewer: _marian))[0].MyVote);
    }

    [Fact]
    public async Task Authors_cannot_vote_on_their_own_review()
    {
        await CreateAsync(_robin, 4);
        var id = (await ListAsync())[0].Review.Id;

        Assert.Null(await _db.CreateReviewService().VoteAsync(id, _robin, VoteChoice.Up));
        Assert.Null(await _db.CreateReviewService().VoteAsync(id + 1, _marian, VoteChoice.Up));
    }

    [Fact]
    public async Task Reviews_sort_by_date_and_by_rating()
    {
        AddReviews((3, 1), (5, 2), (1, 3), (5, 4)); // Rating and age in days.

        async Task<string> AgesAsync(ReviewSort sort) =>
            string.Concat((await ListAsync(sort)).Select(i => (int)(TestDatabase.Now - i.Review.CreatedAt).TotalDays));

        Assert.Equal("1234", await AgesAsync(ReviewSort.Newest));
        Assert.Equal("4321", await AgesAsync(ReviewSort.Oldest));
        Assert.Equal("2413", await AgesAsync(ReviewSort.Highest));
        Assert.Equal("3124", await AgesAsync(ReviewSort.Lowest));
    }

    [Fact]
    public async Task Reviews_are_paged_without_gaps_or_repeats()
    {
        AddReviews(Enumerable.Repeat((5, 1), ReviewService.PageSize + 3).ToArray());

        var ids = (await ListAsync()).Concat(await ListAsync(page: 2)).Select(i => i.Review.Id).ToList();

        Assert.Equal(ReviewService.PageSize + 3, ids.Distinct().Count());
        Assert.Equal(3, (await ListAsync(page: 50)).Count);
    }

    [Fact]
    public async Task Customers_see_all_of_their_own_reviews_and_nobody_elses()
    {
        var arrow = _db.AddProduct("Arrow");
        await CreateAsync(_robin, 4);
        await CreateAsync(_marian, 5);
        await _db.CreateReviewService().CreateAsync(arrow.Id, _robin, Text(2));

        var mine = await _db.CreateReviewService().GetByUserAsync(_robin, 1);

        Assert.Equal(["Arrow", "Bow"], mine.Items.Select(i => i.Review.Product.Name));
    }

    [Fact]
    public void Public_names_hide_most_of_the_last_name() =>
        Assert.Equal("Robin A.", new ApplicationUser { FirstName = "Robin", LastName = "Archer" }.PublicName);

    private void AddReviews(params (int Rating, int DaysAgo)[] reviews)
    {
        using var db = _db.CreateContext();
        for (var i = 0; i < reviews.Length; i++)
        {
            db.Reviews.Add(new Review
            {
                ProductId = _bow.Id,
                UserId = _db.AddUser($"reviewer{i}@example.com"),
                Rating = reviews[i].Rating,
                Title = "Title",
                Body = "Body",
                CreatedAt = TestDatabase.Now.AddDays(-reviews[i].DaysAgo),
            });
        }

        db.SaveChanges();
    }
}
