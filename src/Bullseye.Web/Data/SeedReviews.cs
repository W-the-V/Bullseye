using Bullseye.Web.Domain;

namespace Bullseye.Web.Data;

/// <summary>
/// Sample reviewers, with 50 to 98 reviews for each sample product, mostly positive. The same input
/// always gives the same text and ratings, so every installation and test run starts alike.
/// </summary>
public static class SeedReviews
{
    public const int ReviewerCount = 120;
    public const int MinPerProduct = 50;
    public const int MaxPerProduct = 98; // Leaves room for a visitor or two before 100.
    private const int DaysOfHistory = 540;

    /// <summary>Accounts nobody can sign in to: no password, and .invalid addresses receive no email.</summary>
    public static List<ApplicationUser> CreateReviewers(DateTime now)
    {
        var random = new Random(1);
        var pictures = Avatars.All.Keys.ToArray();
        return Enumerable.Range(0, ReviewerCount).Select(i =>
        {
            var email = ReviewerEmail(i + 1);
            return new ApplicationUser
            {
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                EmailConfirmed = true,
                // With 40 first and 30 last names, this pairing never repeats a full name.
                FirstName = SeedReviewText.FirstNames[i % 40],
                LastName = SeedReviewText.LastNames[(i * 7 + i / 40) % 30],
                Avatar = pictures[random.Next(pictures.Length)],
                CreatedAt = now.AddDays(-DaysOfHistory - 2),
            };
        }).ToList();
    }

    /// <summary>For LIKE. No one else can have an address under .invalid and confirm it.</summary>
    public const string ReviewerPattern = "reviewer%@sample.invalid";

    public static string ReviewerEmail(int number) => $"reviewer{number}@sample.invalid";

    /// <summary>Reviews for one sample product. None for a product this class does not know.</summary>
    public static List<Review> CreateFor(Product product, string category, IReadOnlyList<ApplicationUser> reviewers, DateTime now)
    {
        if (!SeedReviewText.Products.TryGetValue(product.Name, out var text))
        {
            return [];
        }

        var more = SeedReviewText.Categories.GetValueOrDefault(category, ([], []));
        var random = new Random(StableHash(product.Name));
        var writer = new Writer(random, [.. text.Good, .. more.Good], [.. text.Bad, .. more.Bad]);
        var authors = reviewers.ToArray();
        random.Shuffle(authors);

        // Between 44% and 60% five stars, so products do not all end up with the same average.
        var fiveStars = 0.44 + random.NextDouble() * 0.16;
        var count = random.Next(MinPerProduct, MaxPerProduct + 1);
        return authors.Take(count).Select(author =>
        {
            var rating = random.NextDouble() switch
            {
                var roll when roll < fiveStars => 5,
                < 0.82 => 4,
                < 0.91 => 3,
                < 0.965 => 2,
                _ => 1,
            };
            var (title, body) = writer.Write(rating);
            var review = new Review
            {
                ProductId = product.Id,
                UserId = author.Id,
                Rating = rating,
                Title = title,
                Body = body,
                CreatedAt = now.AddDays(-Math.Pow(random.NextDouble(), 1.4) * DaysOfHistory).AddMinutes(-random.Next(1440)),
            };
            AddVotes(review, reviewers, random, now);
            return review;
        }).ToList();
    }

    /// <summary>Older reviews have more votes, and reasonable ones more thumbs up.</summary>
    private static void AddVotes(Review review, IReadOnlyList<ApplicationUser> reviewers, Random random, DateTime now)
    {
        var age = Math.Clamp((now - review.CreatedAt).TotalDays / 180, 0.1, 1);
        var votes = (int)(random.NextDouble() * random.NextDouble() * 14 * age);
        var first = random.Next(reviewers.Count);
        for (var i = 0; i < votes; i++)
        {
            var voter = reviewers[(first + i) % reviewers.Count];
            if (voter.Id != review.UserId)
            {
                review.Votes.Add(new ReviewVote
                {
                    UserId = voter.Id,
                    IsUp = random.NextDouble() < (review.Rating >= 3 ? 0.88 : 0.6),
                });
            }
        }
    }

    /// <summary>string.GetHashCode differs in every process.</summary>
    private static int StableHash(string text) => text.Aggregate(17, (hash, c) => unchecked(hash * 31 + c));

    private sealed class Writer(Random random, string[] good, string[] bad)
    {
        private readonly HashSet<string> _used = [];
        private readonly Deck _good = new(random, good);
        private readonly Deck _bad = new(random, bad);
        private readonly Deck _context = new(random, SeedReviewText.Context);

        private readonly Dictionary<int, Deck> _titles = new()
        {
            [5] = new(random, SeedReviewText.LovedTitles),
            [4] = new(random, SeedReviewText.LikedTitles),
            [3] = new(random, SeedReviewText.MixedTitles),
            [2] = new(random, SeedReviewText.DislikedTitles),
        };

        private readonly Dictionary<int, Deck> _openers = new()
        {
            [5] = new(random, SeedReviewText.Loved),
            [4] = new(random, SeedReviewText.Liked),
            [3] = new(random, SeedReviewText.Mixed),
            [2] = new(random, SeedReviewText.Disliked),
        };

        private readonly Dictionary<int, Deck> _closers = new()
        {
            [5] = new(random, SeedReviewText.Recommend),
            [3] = new(random, SeedReviewText.Shrug),
            [2] = new(random, SeedReviewText.Regret),
        };

        public (string Title, string Body) Write(int rating)
        {
            string body;
            do
            {
                body = string.Join(' ', Sentences(rating));
            }
            while (!_used.Add(body));

            return (_titles[Math.Max(rating, 2)].Next(), body);
        }

        private IEnumerable<string> Sentences(int rating)
        {
            if (Chance(0.45))
            {
                yield return _context.Next();
            }

            yield return _openers[Math.Max(rating, 2)].Next();
            if (rating >= 3)
            {
                yield return _good.Next();
            }

            if (rating == 5 && Chance(0.35))
            {
                yield return _good.Next();
            }

            if (rating <= 3 || (rating == 4 && Chance(0.4)))
            {
                yield return _bad.Next();
            }

            if (Chance(0.5))
            {
                yield return _closers[rating >= 4 ? 5 : Math.Max(rating, 2)].Next();
            }
        }

        private bool Chance(double probability) => random.NextDouble() < probability;
    }

    /// <summary>Deals every sentence once before repeating any.</summary>
    private sealed class Deck(Random random, string[] cards)
    {
        private readonly string[] _cards = [.. cards];
        private int _next = cards.Length;

        public string Next()
        {
            if (_next == _cards.Length)
            {
                var last = _cards[^1];
                random.Shuffle(_cards);
                if (_cards[0] == last)
                {
                    (_cards[0], _cards[^1]) = (_cards[^1], _cards[0]);
                }

                _next = 0;
            }

            return _cards[_next++];
        }
    }
}
