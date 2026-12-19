using Bullseye.Web.Domain;
using Bullseye.Web.Options;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bullseye.Web.Data;

/// <summary>Prepares the database at startup: migrations, sample catalog and reviews, and first admin, each optional.</summary>
public class DbInitializer(
    ApplicationDbContext db,
    RoleManager<IdentityRole> roles,
    UserManager<ApplicationUser> users,
    IConfiguration configuration,
    IOptions<AdminOptions> admin,
    PricingCalculator pricing,
    ILogger<DbInitializer> logger)
{
    /// <summary>Any fixed number; PostgreSQL only needs every copy of the app to use the same one.</summary>
    private const long StartupLockKey = 0x42756C6C73;

    public async Task InitializeAsync()
    {
        // A database that does not exist yet has nothing to lock; migrating creates it.
        if (!db.Database.IsNpgsql() || !await db.Database.CanConnectAsync())
        {
            await InitializeUnlockedAsync();
            return;
        }

        // Each step checks whether its data exists and then adds it. Copies of the app starting together
        // on a new database would both find it empty, so they take turns here. The lock belongs to the
        // connection, which therefore stays open until the end.
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({StartupLockKey})");
            try
            {
                await InitializeUnlockedAsync();
            }
            finally
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({StartupLockKey})");
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task InitializeUnlockedAsync()
    {
        if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            await db.Database.MigrateAsync();
        }

        if (configuration.GetValue<bool>("Database:SeedCatalog"))
        {
            await SeedCatalogAsync();
            await SeedReviewsAsync();
            await SeedOptionsAsync();
            await SeedOrdersAsync();
        }

        await EnsureAdminAsync();
    }

    private async Task SeedCatalogAsync()
    {
        if (await db.Categories.AnyAsync())
        {
            return;
        }

        db.Categories.AddRange(SeedCatalog.Create());
        await db.SaveChangesAsync();
        logger.LogInformation("Seeded the sample catalog");
    }

    /// <summary>Separate from the catalog, so shops seeded before reviews existed get them too.</summary>
    private async Task SeedReviewsAsync()
    {
        if (await db.Users.AnyAsync(u => u.UserName == SeedReviews.ReviewerEmail(1)))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var reviewers = SeedReviews.CreateReviewers(now);
        db.Users.AddRange(reviewers);
        foreach (var product in await db.Products.Include(p => p.Category).OrderBy(p => p.Id).ToListAsync())
        {
            var reviews = SeedReviews.CreateFor(product, product.Category.Name, reviewers, now);
            db.Reviews.AddRange(reviews);
            product.RatingCount += reviews.Count;
            product.RatingSum += reviews.Sum(r => r.Rating);
        }

        // One SaveChanges is one transaction, so a crash here leaves nothing half done.
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        logger.LogInformation("Seeded sample reviews");
    }

    private async Task SeedOptionsAsync()
    {
        if (await db.BowSpecs.AnyAsync() || await db.DiscountCodes.AnyAsync())
        {
            return;
        }

        var products = await db.Products.Include(p => p.Variants).OrderBy(p => p.Id).ToListAsync();
        SeedOptions.Apply(products);
        db.Bundles.AddRange(SeedOptions.CreateBundles(products));
        db.DiscountCodes.AddRange(SeedOptions.CreateCodes());
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        logger.LogInformation("Seeded product options, packages and discount codes");
    }

    private async Task SeedOrdersAsync()
    {
        var reviewers = Enumerable.Range(1, SeedReviews.ReviewerCount).Select(SeedReviews.ReviewerEmail).ToList();
        if (await db.Orders.AnyAsync(o => reviewers.Contains(o.User.UserName!)))
        {
            return;
        }

        var reviews = await db.Reviews.AsNoTrackingWithIdentityResolution().AsSplitQuery()
            .Include(r => r.User).Include(r => r.Product).ThenInclude(p => p.Variants)
            .Where(r => reviewers.Contains(r.User.UserName!)).ToListAsync();
        db.Orders.AddRange(SeedOrders.Create(reviews, pricing));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        logger.LogInformation("Seeded past orders of the sample reviewers");
    }

    private async Task EnsureAdminAsync()
    {
        var (email, password) = (admin.Value.Email, admin.Value.Password);
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        if (!await roles.RoleExistsAsync(Roles.Admin))
        {
            ThrowIfFailed(await roles.CreateAsync(new IdentityRole(Roles.Admin)));
        }

        if (await users.FindByEmailAsync(email) is { } existing)
        {
            // Never promote an existing account: a stranger could have signed up with this address first.
            if (!await users.IsInRoleAsync(existing, Roles.Admin))
            {
                logger.LogWarning("The account for Admin:Email already exists and is not an admin; left unchanged");
            }

            return;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = "Store",
            LastName = "Admin",
        };
        ThrowIfFailed(await users.CreateAsync(user, password));
        ThrowIfFailed(await users.AddToRoleAsync(user, Roles.Admin));
        logger.LogInformation("Created the initial admin account");
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create the admin account: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
