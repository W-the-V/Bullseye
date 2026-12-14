using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace Bullseye.Web.Services;

public enum ProductSort
{
    Featured,
    PriceLowToHigh,
    PriceHighToLow,
    TopRated,
    Newest,
    Name,
}

public record ProductQuery
{
    public string? Search { get; init; }
    public string? Category { get; init; }
    public SkillLevel? Skill { get; init; }
    public decimal? MinPrice { get; init; }
    public decimal? MaxPrice { get; init; }
    public int? MinRating { get; init; }
    public bool InStockOnly { get; init; }
    public ProductSort Sort { get; init; }
    public int Page { get; init; } = 1;
}

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));

    /// <summary>Nothing matched the search exactly, so these are products with a similar name.</summary>
    public bool IsApproximate { get; init; }
}

public class CatalogService(ApplicationDbContext db)
{
    private IReadOnlyList<Category>? _categories;

    public const int PageSize = 12;
    public const int MaxSearchLength = 100;

    /// <summary>The words PostgreSQL leaves out of its English index. A search that needs one would never find anything.</summary>
    private static readonly HashSet<string> IgnoredWords = [.. """
        i me my myself we our ours ourselves you your yours yourself yourselves he him his himself she her hers herself
        it its itself they them their theirs themselves what which who whom this that these those am is are was were be
        been being have has had having do does did doing a an the and but if or because as until while of at by for with
        about against between into through during before after above below to from up down in out on off over under again
        further then once here there when where why how all any both each few more most other some such no nor not only
        own same so than too very s t can will just don should now
        """.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>What customers say, and what the shop calls it.</summary>
    private static readonly Dictionary<string, string> Synonyms = new()
    {
        ["kid"] = "youth",
        ["kids"] = "youth",
        ["child"] = "youth",
        ["children"] = "youth",
        ["junior"] = "youth",
        ["glove"] = "tab",
        ["gloves"] = "tab",
        ["bag"] = "case",
        ["scope"] = "sight",
        ["bracer"] = "armguard",
        ["arrowhead"] = "points",
        ["arrowheads"] = "points",
        ["butt"] = "target",
        ["horse"] = "horsebow",
        ["wooden"] = "cedar",
        ["wood"] = "cedar",
    };

    public async Task<PagedResult<Product>> SearchAsync(ProductQuery query, CancellationToken ct = default)
    {
        var words = SplitWords(query.Search);
        var products = words.Count == 0 && !string.IsNullOrWhiteSpace(query.Search)
            ? ActiveProducts().Where(_ => false) // Only punctuation, or words like "the".
            : ApplyFilters(ApplySearch(ActiveProducts(), words), query);
        var total = await products.CountAsync(ct);
        var approximate = total == 0 && words.Count > 0 && db.Database.IsNpgsql();
        if (approximate)
        {
            products = ApplyFilters(SimilarlyNamed(words), query);
            total = await products.CountAsync(ct);
            approximate = total > 0;
        }

        var lastPage = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        var page = Math.Clamp(query.Page, 1, lastPage);

        // Id is the tie-breaker: without it, equal prices could repeat or vanish between pages.
        IOrderedQueryable<Product> ordered = query.Sort switch
        {
            ProductSort.PriceLowToHigh => products.OrderBy(p => p.Price),
            ProductSort.PriceHighToLow => products.OrderByDescending(p => p.Price),
            // As if each product had ten more reviews of 4 stars, so one 5-star review does not beat 90 good ones.
            ProductSort.TopRated => products
                .OrderByDescending(p => p.RatingCount > 0)
                .ThenByDescending(p => (p.RatingSum + 40.0) / (p.RatingCount + 10)),
            ProductSort.Newest => products.OrderByDescending(p => p.CreatedAt),
            ProductSort.Name => products.OrderBy(p => p.Name),
            ProductSort.Featured when words.Count > 0 && approximate => OrderBySimilarity(products, string.Join(' ', words)),
            ProductSort.Featured when words.Count > 0 && db.Database.IsNpgsql() => OrderByRelevance(products, words),
            _ => products.OrderByDescending(p => p.StockQuantity > 0).ThenByDescending(p => p.IsFeatured).ThenBy(p => p.Category.SortOrder),
        };

        var items = await ordered.ThenBy(p => p.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);

        return new PagedResult<Product>(items, page, PageSize, total) { IsApproximate = approximate };
    }

    private static IQueryable<Product> ApplyFilters(IQueryable<Product> products, ProductQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            products = products.Where(p => p.Category.Slug == query.Category);
        }

        if (query.Skill is { } skill && skill != SkillLevel.Any)
        {
            products = products.Where(p => p.SkillLevel == skill || p.SkillLevel == SkillLevel.Any);
        }

        if (query.MinPrice is { } min)
        {
            products = products.Where(p => p.Price >= min);
        }

        if (query.MaxPrice is { } max)
        {
            products = products.Where(p => p.Price <= max);
        }

        if (query.InStockOnly)
        {
            products = products.Where(p => p.StockQuantity > 0);
        }

        // Averages are shown with one decimal, so 3.96 counts as 4.0 here too.
        if (query.MinRating is { } rating)
        {
            products = products.Where(p => p.RatingCount > 0 && p.RatingSum >= (rating - 0.05) * p.RatingCount);
        }

        return products;
    }

    public async Task<IReadOnlyList<Product>> SuggestAsync(string? term, int count = 6, CancellationToken ct = default)
    {
        var words = SplitWords(term);
        if (words.Sum(w => w.Length) < 2)
        {
            return [];
        }

        // The same order as on the results page.
        return (await SearchAsync(new ProductQuery { Search = term }, ct)).Items.Take(count).ToList();
    }

    public Task<Product?> FindBySlugAsync(string slug, CancellationToken ct = default) =>
        ActiveProducts().Include(p => p.Photos.OrderBy(x => x.CreatedAt)).Include(p => p.Bow).Include(p => p.Arrow)
            .AsSplitQuery().FirstOrDefaultAsync(p => p.Slug == slug, ct);

    /// <summary>In the order of the ids. Products that are gone are left out.</summary>
    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyList<int> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var found = await ActiveProducts().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        return ids.Where(found.ContainsKey).Select(id => found[id]).ToList();
    }

    /// <summary>What other customers ordered along with a product, most often first, judged by its latest orders.</summary>
    public async Task<IReadOnlyList<Product>> GetBoughtTogetherAsync(int productId, int count = 4, CancellationToken ct = default)
    {
        var ids = await db.Orders
            .Where(o => o.Status != OrderStatus.Cancelled && o.Items.Any(i => i.ProductId == productId))
            .OrderByDescending(o => o.Id).Take(500)
            .SelectMany(o => o.Items)
            .Where(i => i.ProductId != productId && i.Product.IsActive && i.Product.StockQuantity > 0)
            .GroupBy(i => i.ProductId)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => g.Key).Take(count).ToListAsync(ct);
        return await GetByIdsAsync(ids, ct);
    }

    /// <summary>The packages on offer whose products can all be bought, optionally only those with one product.</summary>
    public async Task<IReadOnlyList<Bundle>> GetBundlesAsync(int? productId = null, CancellationToken ct = default) =>
        await db.Bundles.AsNoTracking().AsSplitQuery()
            .Include(b => b.Items).ThenInclude(i => i.Product).ThenInclude(p => p.Variants.Where(v => v.IsActive))
            .Where(b => b.IsActive && b.Items.Any() && b.Items.All(i => i.Product.IsActive && i.Product.StockQuantity > 0)
                        && (productId == null || b.Items.Any(i => i.ProductId == productId)))
            .OrderBy(b => b.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<Product>> GetRelatedAsync(Product product, int count = 4, CancellationToken ct = default) =>
        await ActiveProducts()
            .Where(p => p.CategoryId == product.CategoryId && p.Id != product.Id)
            .OrderByDescending(p => p.IsFeatured).ThenBy(p => p.Id)
            .Take(count)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Product>> GetFeaturedAsync(int count = 8, CancellationToken ct = default) =>
        await ActiveProducts()
            .Where(p => p.IsFeatured)
            .OrderBy(p => p.Category.SortOrder).ThenBy(p => p.Id)
            .Take(count)
            .ToListAsync(ct);

    /// <summary>Header, footer and filters all need these, so each request reads them only once.</summary>
    public async Task<IReadOnlyList<Category>> GetCategoriesAsync(CancellationToken ct = default) =>
        _categories ??= await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(ct);

    private IQueryable<Product> ActiveProducts() =>
        db.Products.AsNoTracking().Include(p => p.Category)
            .Include(p => p.Variants.Where(v => v.IsActive).OrderBy(v => v.SortOrder).ThenBy(v => v.Id))
            .Where(p => p.IsActive);

    /// <summary>The words of a search in lower case, without punctuation.</summary>
    private static List<string> SplitWords(string? search)
    {
        var text = search?.Trim().ToLowerInvariant() ?? "";
        text = text[..Math.Min(text.Length, MaxSearchLength)];
        return new string(text.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !IgnoredWords.Contains(word)).Distinct().Take(8).ToList();
    }

    /// <summary>Every word must match somewhere, so "recurve 68" finds a 68-inch recurve bow.</summary>
    private IQueryable<Product> ApplySearch(IQueryable<Product> products, List<string> words)
    {
        if (!db.Database.IsNpgsql())
        {
            return words.Aggregate(products, (query, word) => query.Where(p =>
                p.Name.ToLower().Contains(word)
                || p.Brand.ToLower().Contains(word)
                || p.ShortDescription.ToLower().Contains(word)
                || p.Category.Name.ToLower().Contains(word)));
        }

        // ":*" also finds words that only begin with the search, for results while typing. The plain text
        // comparison is for names: the index reduces words to their stem, which half a word may not share.
        return words.Aggregate(products, (query, word) =>
        {
            var terms = Synonyms.TryGetValue(word, out var other) ? $"{word}:* | {other}:*" : word + ":*";
            return query.Where(p =>
                EF.Property<NpgsqlTsVector>(p, ApplicationDbContext.SearchVector).Matches(EF.Functions.ToTsQuery("english", terms))
                || p.Name.ToLower().Contains(word)
                || p.Brand.ToLower().Contains(word)
                || p.Category.Name.ToLower().Contains(word));
        });
    }

    private static IOrderedQueryable<Product> OrderByRelevance(IQueryable<Product> products, List<string> words)
    {
        // In "recurve bow" the last word says what it is. Without this, "bow" would find a bow case first.
        var (any, kind) = (string.Join(" | ", words.Select(word => word + ":*")), words[^1]);
        return products.OrderByDescending(p => p.StockQuantity > 0).ThenByDescending(p => p.Category.Name.ToLower().Contains(kind)).ThenByDescending(p =>
            EF.Property<NpgsqlTsVector>(p, ApplicationDbContext.SearchVector).Rank(EF.Functions.ToTsQuery("english", any)));
    }

    /// <summary>For misspelled searches: every word must share many three-letter pieces with the name, brand or category.</summary>
    private IQueryable<Product> SimilarlyNamed(List<string> words) =>
        words.Aggregate(ActiveProducts(), (query, word) => query.Where(p =>
            EF.Functions.TrigramsWordSimilarity(word, p.Name + " " + p.Brand + " " + p.Category.Name) >= 0.35));

    private static IOrderedQueryable<Product> OrderBySimilarity(IQueryable<Product> products, string text) =>
        products.OrderByDescending(p => p.StockQuantity > 0).ThenByDescending(p => EF.Functions.TrigramsWordSimilarity(text, p.Name));
}
