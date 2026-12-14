# Architecture

One ASP.NET Core application, one PostgreSQL database, and an SMTP server. Pages are rendered on the server; jQuery improves them where that helps.

```
browser ──> middleware ──> controller ──> service ──> EF Core ──> PostgreSQL
            headers,       reads the      rules and                    │
            rate limits,   request,       transactions                 │
            sign-in        picks a view                                │
                                                                       │
            background workers: email, clean-up, moving demo orders <──┘
```

## Where things are decided

| Question | Place |
| --- | --- |
| What does an order cost? | `PricingCalculator`, without a database, and `CartPricing`, which adds packages and codes |
| Can it be placed? | `OrderService.PlaceOrderAsync` |
| Who has how much money? | `WalletService` only |
| What is in stock? | `StockService` only |
| What do the stars say? | `ReviewService` only |
| May this person open the admin area? | `AdminAccess` and the `AdminController` base class |
| How does an arrow fly? | `FlightCalculator`. Nothing in the browser calculates physics |

## Decisions worth explaining

**Parallel requests are handled by the database.** Stock, balances, discount codes, gift cards and appointments change through one conditional `UPDATE`: "take 2 if at least 2 are left". If no row changed, someone else was faster. There is no read followed by a write that another request could slip between. Where several rows must change together, they are in one transaction and always locked in the same order: cart, then products by id, then wallet. The integration tests race real requests against a real PostgreSQL.

**The total the customer saw is part of the order.** Checkout sends it back. If a price changed in between, the order is not placed and the customer sees the new total.

**Emails are rows first.** A message is stored in the database, and a worker sends it. A restart or a mail server that is down loses nothing. Demo accounts have no address, so the same rows become their inbox.

**Demo visitors are real, short-lived accounts.** Each gets their own funds, orders and reviews, and all of it is removed after 24 hours. They may look at part of the admin area. There, every page is closed unless marked `[AdminTour]`, every request except reading is refused, and customer data is filtered in one place.

**Pages work without JavaScript.** Every form posts and redirects. Scripts send the same forms and receive a piece of the page. This keeps one set of rules, and the content security policy can forbid inline code entirely. The bow size calculator and the bow builder are the exceptions. Without 3D graphics, the builder still compares and sells setups.

**Links in emails never use the address of the request,** which an attacker controls. They use `Site:PublicBaseUrl`.

**Search is PostgreSQL's.** Full-text search finds word forms, and trigram similarity catches misspellings. No separate search server.

## What was left out on purpose

- **A layer of repositories** over EF Core. `DbContext` already is one, and the services need its transactions.
- **A single-page front end.** The store is mostly reading and forms.
- **Separate services.** One database transaction covers an order. Splitting it would make that much harder for no gain at this size.

## Tests

| Suite | Why it exists |
| --- | --- |
| Unit, on SQLite in memory | Rules, fast |
| Integration, on PostgreSQL in a container | Everything that depends on the real database or the request pipeline: races, permissions, forms, headers |
| Browser, in Chrome | What scripts add. Any script error or resource blocked by the security policy fails the test |
