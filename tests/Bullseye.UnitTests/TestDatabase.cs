using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Options;
using Bullseye.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.UnitTests;

/// <summary>
/// A throwaway in-memory SQLite database. Behavior that depends on PostgreSQL itself, such as row
/// locking, is covered by the integration tests.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    public const decimal StartingBalance = 500m;

    public static readonly DateTime Now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly ShopOptions Shop = new()
    {
        FlatShippingRate = 10m,
        FreeShippingThreshold = 100m,
        TaxRate = 0.1m,
        StartingBalance = StartingBalance,
    };

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public TestDatabase()
    {
        _connection.Open();
        using var db = CreateContext();
        db.Database.EnsureCreated();
    }

    public PricingCalculator Pricing { get; } = new(Microsoft.Extensions.Options.Options.Create(Shop));

    public ApplicationDbContext CreateContext() =>
        new SqliteDbContext(new DbContextOptionsBuilder().UseSqlite(_connection).Options);

    /// <summary>What the shop would have emailed, as "Shipped" or "Return approved".</summary>
    public List<string> Emails { get; } = [];

    public CartService CreateCartService()
    {
        var db = CreateContext();
        return new CartService(db, new CartPricing(db, Pricing));
    }

    /// <summary>An order and its payment share one context, and so one transaction.</summary>
    public OrderService CreateOrderService()
    {
        var db = CreateContext();
        return new OrderService(db, new CartPricing(db, Pricing), Wallets(db), new StockService(db), new RecordedEmails(Emails));
    }

    public ReturnService CreateReturnService()
    {
        var db = CreateContext();
        return new ReturnService(db, Wallets(db), new StockService(db), new RecordedEmails(Emails));
    }

    public GiftCardService CreateGiftCardService()
    {
        var db = CreateContext();
        return new GiftCardService(db, Wallets(db));
    }

    public WalletService CreateWalletService() => Wallets(CreateContext());

    private static WalletService Wallets(ApplicationDbContext db) => new(db, Microsoft.Extensions.Options.Options.Create(Shop));

    public ReviewService CreateReviewService() => new(CreateContext());

    public CatalogService CreateCatalogService() => new(CreateContext());

    public string AddUser(string email = "robin@example.com")
    {
        using var db = CreateContext();
        var user = new ApplicationUser { FirstName = "Robin", LastName = "Archer", Email = email, UserName = email };
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    public Product AddProduct(string name, decimal price = 20m, int stock = 10, Action<Product>? configure = null, string category = "Bows")
    {
        using var db = CreateContext();
        var slug = SlugGenerator.Create(category);
        var parent = db.Categories.FirstOrDefault(c => c.Slug == slug)
            ?? new Category { Name = category, Slug = slug, Description = "", ImageUrl = "" };
        var product = new Product
        {
            Name = name,
            Slug = SlugGenerator.Create(name),
            Brand = "Greywater",
            ShortDescription = "Summary",
            Description = "Description",
            ImageUrl = "/x.svg",
            Price = price,
            StockQuantity = stock,
            Category = parent,
        };
        configure?.Invoke(product);
        db.Products.Add(product);
        db.SaveChanges();
        return product;
    }

    public void UpdateProduct(int id, Action<Product> change)
    {
        using var db = CreateContext();
        change(db.Products.Single(p => p.Id == id));
        db.SaveChanges();
    }

    public int StockOf(int productId)
    {
        using var db = CreateContext();
        return db.Products.Single(p => p.Id == productId).StockQuantity;
    }

    public void Add(params object[] entities)
    {
        using var db = CreateContext();
        db.AddRange(entities);
        db.SaveChanges();
    }

    public T Query<T>(Func<ApplicationDbContext, T> query)
    {
        using var db = CreateContext();
        return query(db);
    }

    public void Dispose() => _connection.Dispose();

    private sealed class RecordedEmails(List<string> sent) : IOrderEmails
    {
        public Task SendAsync(Order order, ApplicationUser customer)
        {
            sent.Add(order.Status.ToString());
            return Task.CompletedTask;
        }

        public Task SendReturnDecidedAsync(ReturnRequest request, ApplicationUser customer)
        {
            sent.Add($"Return {request.Status.ToString().ToLowerInvariant()}");
            return Task.CompletedTask;
        }
    }

    /// <summary>SQLite cannot compare or sort decimals, so this model stores them as doubles.</summary>
    private sealed class SqliteDbContext(DbContextOptions options) : ApplicationDbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
        {
            base.ConfigureConventions(configuration);
            configuration.Properties<decimal>().HaveConversion<double>();
        }
    }
}
