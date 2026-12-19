# Bullseye

An online store for archery equipment, built with ASP.NET Core, Entity Framework Core and PostgreSQL.

| | |
| --- | --- |
| ![Home page](docs/images/home.png) | ![3D bow builder](docs/images/bow-builder.png) |
| ![Product page](docs/images/product.png) | ![Admin overview](docs/images/admin.png) |

> This is a demo store. Orders are paid with **Bullseye Bucks (B$)**, which are not real money. Products, brands and sample reviews are fictional.

## What to look at

In five minutes, after [starting it](#run-it):

1. **Sign in > Try the demo.** You get your own account with funds, orders and addresses. No sign-up.
2. Open the **Bow builder**. Put a bow together, hold the button to draw, and let go when the green ring is in the middle.
3. Search for `recruve`. Misspellings are forgiven.
4. Buy something, and open **Account > Inbox** for the emails. The order ships and arrives within ten minutes by itself.
5. Open **Admin**. Demo visitors can look at most of it, with sample data, and change nothing.

In the code:

- [`OrderService.PlaceOrderAsync`](src/Bullseye.Web/Services/OrderService.cs): stock, money, codes and the order in one transaction that holds under parallel requests
- [`FlightCalculator`](src/Bullseye.Web/Services/FlightCalculator.cs): how an arrow leaves a bow and flies. The browser only draws it: [`range.js`](src/Bullseye.Web/wwwroot/js/bow-builder/range.js), [`bow-model.js`](src/Bullseye.Web/wwwroot/js/bow-builder/bow-model.js)
- [`RegressionTests`](tests/Bullseye.IntegrationTests/RegressionTests.cs): bugs that a review found, each with a test on a real database
- [Architecture](docs/ARCHITECTURE.md): the decisions and why

## Run it

You need [Docker Desktop](https://www.docker.com/products/docker-desktop/), or Docker Engine with Compose.

1. Create your settings file.

   ```powershell
   Copy-Item .env.example .env
   ```

2. Build and start everything.

   ```powershell
   docker compose up -d --build
   ```

| What | Where |
| --- | --- |
| Store | http://localhost:8080 |
| Caught emails (Mailpit) | http://localhost:8025 |
| PostgreSQL | `localhost:5432`, database and user `bullseye` |

The first start creates the database, loads a sample catalog of 26 products with 50 to 100 reviews each, and creates an admin account from `ADMIN_EMAIL` and `ADMIN_PASSWORD` in `.env`. Sign in with it and choose **Admin** in the menu.

New customers must confirm their email address. No email leaves your machine: open Mailpit to find the confirmation and password-reset links.

If a port is taken, change it in `.env` and start again.

To update a copy you already run, use the same `docker compose up -d --build`. It upgrades the database. Your data stays, and so do the sample reviews: newer sample texts only appear in a new database.

Stop the app and keep its data:

```powershell
docker compose down
```

Stop it and **delete the database**:

```powershell
docker compose down -v
```

## What is in the store

| Area | Features |
| --- | --- |
| **Finding things** | Search with suggestions, word forms and misspellings. Filters, comparing up to four products, recently viewed, often bought together, wish list, "email me when it is back" |
| **Products** | Options with their own price and stock, several photos, packages at a lower price |
| **Reviews** | One per customer and product, with stars and photos. Votes, sorting by helpfulness, "verified purchase", reporting. Edit and delete your own |
| **Buying** | Cart with or without an account, guest checkout, discount codes, gift cards, saved addresses |
| **Bullseye Bucks** | Every account starts with B$1,000. The balance is in the navigation bar and at checkout. Select it to add funds or set any balance up to B$1,000,000 |
| **After the order** | Tracking, emails, cancelling, buying again, returns with a refund |
| **Account** | Five profile pictures, two-step sign-in with recovery codes, download or delete your data |
| **For archers** | 3D bow builder that shoots, bow size calculator, arrow finder, score tracker with a target to tap, workshop appointments |
| **Demo account** | One for each visitor, deleted after 24 hours together with everything it did |
| **Admin** | Overview with charts, orders and export, products and options, customers, codes and packages, returns, reported reviews, appointments, activity log. Two-step sign-in is required, except in the local Compose file |
| **About page** | Placeholder text with links to LinkedIn, GitHub and a personal website. [Make it yours](#the-about-page) |

### The About page

Set your details in the `About` section of [`appsettings.json`](src/Bullseye.Web/appsettings.json): `Name`, `Role`, `Bio` and the three addresses. Once the name is changed, the icons also appear in the footer.

## Run the tests

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

Unit tests take a few seconds and need nothing else:

```powershell
dotnet test tests/Bullseye.UnitTests
```

Integration tests run the whole application against a temporary PostgreSQL container, so Docker must be running:

```powershell
dotnet test tests/Bullseye.IntegrationTests
```

Browser tests click through the site in the Google Chrome you have installed. They also need Docker:

```powershell
dotnet test tests/Bullseye.BrowserTests
```

To use Microsoft Edge instead, set `PLAYWRIGHT_CHANNEL` first:

```powershell
$env:PLAYWRIGHT_CHANNEL = "msedge"
```

Everything, one suite after the other:

```powershell
dotnet test
```

A coverage report for the unit and integration tests, in `TestResults`:

```powershell
dotnet test --collect:"XPlat Code Coverage" --results-directory TestResults
```

| Suite | Covers |
| --- | --- |
| Unit | Pricing, offers, cart rules, orders and refunds, funds, returns, reviews, arrow flight and arrow finder, stored emails, sample data |
| Integration | Everything that needs the real database or the request pipeline: accounts and two-step sign-in, permissions, the demo and its look at the admin area, search, forms, security headers, and parallel orders, payments, codes, gift cards, votes and bookings |
| Browser | What needs JavaScript: suggestions, cart, options, reviews, votes, scoring, building and shooting a bow, and one visit from demo sign-in to a paid order. Store and admin pages must fit on a phone. Any script error or blocked resource fails the test |

## Develop

Run the database and mail catcher in Docker, and the app with the SDK:

```powershell
docker compose up -d db mail
```

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Database=bullseye;Username=bullseye;Password=local-only-database" --project src/Bullseye.Web
```

```powershell
dotnet watch --project src/Bullseye.Web
```

The app is then at http://localhost:5275. Use the password from your `.env` if you changed it.

After changing an entity, add a migration:

```powershell
dotnet tool restore
```

```powershell
dotnet ef migrations add DescribeTheChange --project src/Bullseye.Web --output-dir Data/Migrations
```

### Layout

```
src/Bullseye.Web/
  Areas/Admin/      Admin pages, all behind one check
  Controllers/      Store, cart, checkout, account and tools
  Data/             EF Core context, migrations, sample catalog, reviews and demo data
  Domain/           Entities, order status rules, store currency
  Infrastructure/   Security headers, rate limits, cart cookie, email links
  Services/         The rules: orders, funds, stock, reviews, offers, returns, email
  Views/, wwwroot/  Razor views, styles, scripts, images
tests/              Unit, integration and browser tests
docs/               Architecture, audit, roadmap and CI/CD plan
```

### Technology

| Area | Used |
| --- | --- |
| Application | .NET 10, ASP.NET Core MVC |
| Data | Entity Framework Core 10, PostgreSQL 17 |
| Accounts | ASP.NET Core Identity |
| Front end | Bootstrap 5.3, jQuery 3.7, Three.js for the bow builder, Bootstrap Icons, Archivo font. All served locally, no CDN |
| Email | MailKit, with Mailpit locally |
| Images | SkiaSharp for uploaded photos, QRCoder for two-step sign-in |
| Monitoring | OpenTelemetry, when `OTEL_EXPORTER_OTLP_ENDPOINT` is set |
| Tests | xUnit, SQLite in memory, Testcontainers, Playwright |

### Things to know before changing code

- **No inline scripts or styles.** The content security policy blocks them. Put them in `site.js` and `site.css`.
- **Stock changes only through `StockService`.** It keeps options and product in step, and raises `Product.Version`, which stops an admin's outdated form from overwriting a sale.
- **Balances change only through `WalletService`**, in one conditional update plus a history entry. Payments share the order's transaction.
- **Reviews change only through `ReviewService`**, which keeps `RatingCount` and `RatingSum` on the product correct.
- **A form with its own `action` needs `asp-antiforgery="true"`.** Without it every post is refused.
- **An admin page is closed to demo visitors** unless its action has `[AdminTour]`. Use `Visible(...)` there for orders and customers, so that no real data shows.
- **Links in emails use `Site:PublicBaseUrl`**, never the address of the request.

## Configuration

Set these as environment variables. `Section:Key` becomes `Section__Key`.

| Setting | Default | Purpose |
| --- | --- | --- |
| `ConnectionStrings:Default` | | PostgreSQL connection. Required |
| `Site:PublicBaseUrl` | | Address used in email links, such as `https://shop.example.com`. Required |
| `Site:RequireHttps` | `true` | Redirect to HTTPS, send HSTS, and mark cookies secure |
| `Site:TrustedProxyNetworks:0` | | Address range of your reverse proxy, such as `10.0.0.0/8` |
| `Site:ForwardLimit` | `1` | Proxies in a row in front of the app. `2` with a CDN such as Cloudflare in front of the host's own proxy |
| `AllowedHosts` | `localhost` | Host names the app answers to, separated by `;` |
| `Database:MigrateOnStartup` | `false` | Apply migrations when the app starts |
| `Database:SeedCatalog` | `false` | Load the sample catalog into an empty database, and sample reviews if there are none |
| `Demo:Enabled` | `false` | Show **Try the demo** on the sign-in page. On in Docker Compose and development. Turning it off deletes existing demo accounts |
| `Demo:AdminTour` | `false` | Let demo visitors look at part of the admin area, with sample data only. On in Docker Compose |
| `Fulfillment:Automatic` | `false` | Orders pack, ship and arrive by themselves, and returns are approved. The times are `PackAfterMinutes`, `ShipAfterMinutes`, `DeliverAfterMinutes` and `ApproveReturnsAfterMinutes`. On in Docker Compose and development |
| `Store:StartingBalance` | `1000` | Bullseye Bucks a new account starts with |
| `Admin:Email`, `Admin:Password` | | First admin account. Remove once it exists |
| `Admin:RequireTwoFactor` | `true` | Admins need an authenticator app to open the admin area. Off in Docker Compose and development |
| `PasswordCheck:Enabled` | `true` | Refuse passwords known from data breaches. Asks Have I Been Pwned with the first 5 characters of a hash, never the password |
| `Email:Host`, `Email:FromAddress` | | SMTP server and sender. Required |
| `Email:Port`, `Email:Security` | `587`, `StartTls` | Use `465` with `Tls`, or `None` for a local mail catcher |
| `Email:UserName`, `Email:Password` | | SMTP login, if the server needs one |
| `Store:FlatShippingRate`, `FreeShippingThreshold`, `TaxRate` | `9.95`, `150`, `0.07` | Order pricing |
| `RateLimits:AuthPerMinute`, `CartPerMinute`, `ToolsPerMinute`, `UploadsPerMinute` | `10`, `90`, `180`, `10` | Requests per client address |

### Deploying

To put the demo on Azure Container Apps, with deploys from GitHub Actions, follow [deploy/azure](deploy/azure/README.md).

The Compose file is for local use. Read the open items in the [audit](docs/AUDIT.md) first. For a public site anywhere else:

- Put a reverse proxy with a TLS certificate in front, and leave `Site:RequireHttps` on.
- Set `Site:TrustedProxyNetworks`. Without it, every visitor shares one rate limit and HTTPS redirects loop.
- Set `AllowedHosts` to your domain plus `localhost`, which the container's health check uses.
- Apply migrations, either with `Database:MigrateOnStartup` or as a step of your deployment.
- Leave `Admin:RequireTwoFactor` on.
- Use new passwords. The ones in `.env.example` are public.

Health checks: `/health/live` says the process is up, `/health/ready` also checks the database.

## More documents

- [Architecture](docs/ARCHITECTURE.md): how it fits together, and why
- [Audit](docs/AUDIT.md): known security issues, bugs and limits
- [Roadmap](docs/ROADMAP.md): what is missing and what could come next
- [CI/CD plan](docs/CI-CD-PLAN.md): automating tests and deployment with GitHub Actions

## License

[MIT](LICENSE). Bundled libraries keep their own licenses, in `src/Bullseye.Web/wwwroot/lib`.
