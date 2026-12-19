using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Options;
using Bullseye.Web.Services;
using Bullseye.Web.Services.Email;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;
var site = builder.Configuration.GetSection(SiteOptions.Section).Get<SiteOptions>() ?? new SiteOptions();

// Validated at startup, so a missing setting stops the deploy instead of failing a customer's request.
services.AddOptions<SiteOptions>().BindConfiguration(SiteOptions.Section).ValidateDataAnnotations().ValidateOnStart();
services.AddOptions<ShopOptions>().BindConfiguration(ShopOptions.Section).ValidateDataAnnotations().ValidateOnStart();
services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.Section).ValidateDataAnnotations().ValidateOnStart();
services.AddOptions<DemoOptions>().BindConfiguration(DemoOptions.Section);
services.AddOptions<FulfillmentOptions>().BindConfiguration(FulfillmentOptions.Section).ValidateDataAnnotations().ValidateOnStart();
services.AddOptions<AboutOptions>().BindConfiguration(AboutOptions.Section).ValidateDataAnnotations().ValidateOnStart();
services.AddOptions<PasswordCheckOptions>().BindConfiguration(PasswordCheckOptions.Section);
services.AddOptions<AdminOptions>().BindConfiguration(AdminOptions.Section);
services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.Section).ValidateDataAnnotations().ValidateOnStart();

services.AddDbContext<ApplicationDbContext>((provider, options) => options.UseNpgsql(
    provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.")));
services.AddDataProtection().SetApplicationName("Bullseye").PersistKeysToDbContext<ApplicationDbContext>();

services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;

        // The email is the user name. Empty means any character; the default would refuse o'brien@example.com.
        options.User.AllowedUserNameCharacters = "";
        options.SignIn.RequireConfirmedEmail = true;

        // Length over composition rules, following NIST SP 800-63B.
        options.Password.RequiredLength = 12;
        options.Password.RequiredUniqueChars = 5;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddClaimsPrincipalFactory<AccountClaimsFactory>()
    .AddPasswordValidator<BreachedPasswordValidator>()
    .AddDefaultTokenProviders();

services.AddHttpClient(BreachedPasswordValidator.ClientName, client =>
{
    client.BaseAddress = new Uri("https://api.pwnedpasswords.com/");
    client.Timeout = TimeSpan.FromSeconds(2);
    client.DefaultRequestHeaders.Add("Add-Padding", "true"); // Hides from the network how many matches came back.
    client.DefaultRequestHeaders.UserAgent.ParseAdd("password-check/1.0");
});
services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));

// How soon a password reset signs out other devices.
services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));

var cookiePolicy = site.RequireHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "bullseye.auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookiePolicy;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
    options.LoginPath = "/account/login";
    options.AccessDeniedPath = "/account/access-denied";
    options.Events.OnRedirectToLogin = LoginRedirect.HandleAsync;
});
services.AddAntiforgery(options =>
{
    options.Cookie.Name = "bullseye.csrf";
    options.Cookie.SecurePolicy = cookiePolicy;
});

services.AddControllersWithViews(options =>
    {
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        options.Filters.Add(new RejectNulCharacters());
    })
    .AddCookieTempDataProvider(options =>
    {
        options.Cookie.Name = "bullseye.notice";
        options.Cookie.SecurePolicy = cookiePolicy;
    });
services.AddRouting(options => options.LowercaseUrls = true);
services.AddHttpContextAccessor();
services.AddBullseyeRateLimits();
services.AddHealthChecks().AddDbContextCheck<ApplicationDbContext>("database");
services.AddHttpsRedirection(options => options.HttpsPort = 443);
services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

services.AddSingleton<PricingCalculator>();
services.AddSingleton<DeliveryEstimate>();
services.AddScoped<AccountGuard>();
services.AddScoped<AccountDataService>();
services.AddScoped<AdminAccess>();
services.AddScoped<AddressService>();
services.AddScoped<BookingService>();
services.AddScoped<CartPricing>();
services.AddScoped<GiftCardService>();
services.AddScoped<GuestService>();
services.AddScoped<PhotoService>();
services.AddScoped<ReturnService>();
services.AddScoped<ScoreService>();
services.AddScoped<StockService>();
services.AddScoped<WishlistService>();
services.AddScoped<BackInStockNotifier>();
services.AddScoped<FulfillmentService>();
services.AddScoped<IOrderEmails, OrderEmails>();
services.AddScoped<ProductLists>();
services.AddSingleton<GuestOrderLinks>();
services.AddScoped<CatalogService>();
services.AddScoped<CartService>();
services.AddScoped<OrderService>();
services.AddScoped<WalletService>();
services.AddScoped<ReviewService>();
services.AddScoped<DemoService>();
services.AddScoped<CartSession>();
services.AddSingleton<SiteLinks>();
services.AddSingleton<ProductImageCatalog>();
services.AddScoped<DbInitializer>();
services.AddScoped<IEmailQueue, EmailOutbox>();
services.AddScoped<EmailDelivery>();
services.AddSingleton<IMailTransport, SmtpTransport>();
services.AddHostedService<EmailWorker>();
services.AddHostedService<CleanupWorker>();
services.AddHostedService<ShopWorker>();
builder.AddBullseyeTelemetry();

var app = builder.Build();

if (site.TrustedProxyNetworks.Length > 0)
{
    var forwarded = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        ForwardLimit = site.ForwardLimit,
    };
    foreach (var network in site.TrustedProxyNetworks)
    {
        forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }

    app.UseForwardedHeaders(forwarded);
}

app.UseSecurityHeaders();

// Before the HTTPS redirect: probes call the container over plain HTTP.
app.UseHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.UseHealthChecks("/health/ready");

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error/500");
}

if (site.RequireHttps)
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// One culture for everyone, whatever the server or browser is set to: English, with the store's currency.
var culture = StoreCurrency.Culture;
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new(culture),
    SupportedCultures = [culture],
    SupportedUICultures = [culture],
});

app.UseStatusCodePagesWithReExecute("/error/{0}");
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapControllers().WithStaticAssets(); // For actions with their own address, which the two below leave out.
app.MapControllerRoute("areas", "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}").WithStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<DbInitializer>().InitializeAsync();
}

await app.RunAsync();

/// <summary>Visible to the integration tests' WebApplicationFactory.</summary>
public partial class Program;
