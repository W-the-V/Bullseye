using System.Collections.Concurrent;
using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Bullseye.IntegrationTests;

/// <summary>The real application on a real PostgreSQL container, with outgoing email captured.</summary>
public sealed class BullseyeApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@example.com";
    public const string Password = "correct horse battery";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public CapturedEmail Email { get; } = new();

    public async Task InitializeAsync() => await _postgres.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseStaticWebAssets(); // Otherwise found only in Development or after publishing.
        builder.UseSetting("ConnectionStrings:Default", _postgres.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Database:SeedCatalog", "true");
        builder.UseSetting("Demo:Enabled", "true");
        builder.UseSetting("Site:PublicBaseUrl", "https://shop.test");
        builder.UseSetting("Site:RequireHttps", "false");
        builder.UseSetting("Email:Host", "unused.invalid");
        builder.UseSetting("Email:FromAddress", "shop@example.com");
        builder.UseSetting("Admin:Email", AdminEmail);
        builder.UseSetting("Admin:Password", Password);
        builder.UseSetting("RateLimits:AuthPerMinute", "10000");
        builder.UseSetting("RateLimits:CartPerMinute", "10000");
        builder.UseSetting("RateLimits:ToolsPerMinute", "10000");
        builder.UseSetting("RateLimits:UploadsPerMinute", "10000");
        builder.UseSetting("Admin:RequireTwoFactor", "false"); // Has its own test.
        builder.UseSetting("PasswordCheck:Enabled", "false"); // Tests make no calls to the internet.
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailQueue>(Email));
    }

    public Browser OpenBrowser(WebApplicationFactory<Program>? app = null) => new((app ?? this).CreateClient(
        new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }));

    /// <summary>Signs up, confirms and signs in a new customer.</summary>
    public async Task<(Browser Browser, string Email)> SignUpAsync()
    {
        var browser = OpenBrowser();
        var email = $"{Guid.NewGuid():N}@example.com";
        await browser.RegisterAsync(email, Password);
        await browser.ConfirmAsync(Email.LinkFor(email, "Confirm your"));
        return (browser, email);
    }

    public async Task<(Browser Browser, string UserId)> SignUpWithIdAsync()
    {
        var (browser, email) = await SignUpAsync();
        return (browser, Query(db => db.Users.Single(u => u.Email == email).Id));
    }

    public Product AddProduct(int stock = 10, decimal price = 25m) => Query(db =>
    {
        var name = $"Test product {Guid.NewGuid():N}";
        var product = new Product
        {
            Name = name,
            Slug = name.Replace(' ', '-').ToLowerInvariant(),
            Brand = "Test",
            ShortDescription = "x",
            Description = "x",
            ImageUrl = "/images/products/points.svg",
            Price = price,
            StockQuantity = stock,
            CategoryId = db.Categories.First().Id,
        };
        db.Products.Add(product);
        db.SaveChanges();
        return product;
    });

    /// <summary>Runs an action many times at once, each with its own services, as parallel requests would.</summary>
    public Task<T[]> InParallelAsync<T>(int count, Func<IServiceProvider, int, Task<T>> action) =>
        Task.WhenAll(Enumerable.Range(0, count).Select(i => Task.Run(async () =>
        {
            using var scope = Services.CreateScope();
            return await action(scope.ServiceProvider, i);
        })));

    public T Query<T>(Func<ApplicationDbContext, T> query)
    {
        using var scope = Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

public sealed class CapturedEmail : IEmailQueue
{
    private readonly ConcurrentQueue<EmailMessage> _messages = new();

    public Task EnqueueAsync(EmailMessage message)
    {
        _messages.Enqueue(message);
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> To(string address) => _messages.Where(m => m.To == address).ToList();

    /// <summary>Path and query of the link in the newest matching email.</summary>
    public string LinkFor(string address, string subjectStart)
    {
        var message = To(address).Last(m => m.Subject.StartsWith(subjectStart));
        var link = message.TextBody[message.TextBody.LastIndexOf("https://", StringComparison.Ordinal)..].Trim();
        Assert.StartsWith("https://shop.test/", link);
        return new Uri(link).PathAndQuery;
    }
}

[CollectionDefinition(Name)]
public class AppCollection : ICollectionFixture<BullseyeApp>
{
    public const string Name = "Bullseye app";
}
