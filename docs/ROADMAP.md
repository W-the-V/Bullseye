# Roadmap

Sizes are rough: S is a day or two, M is up to a week, L is more than a week.

## Next

| Feature | Size | Why |
| --- | --- | --- |
| Separate choices for hand and draw weight, and filters for them | M | Today they are one list: "Left hand, 24 lb" |
| Save for later in the cart | S | Common elsewhere |
| Express delivery | S | One more line at checkout |
| Gift cards sent to someone by email | S | Today the buyer passes on the code |
| Questions and answers on products | M | Shoppers ask before they buy |
| Zoom on product pictures | S | Matters more once there are real photos |
| Two setups side by side on the range | M | The bow builder compares numbers today. Seeing both arrows fly would show it better |
| Two-step sign-in for demo accounts | S | It is built, but a demo account has no password to protect |

## For the people running the shop

| Feature | Size |
| --- | --- |
| Create and edit categories | S |
| Edit discount codes and packages, not only turn them on and off | S |
| Notes on orders, partial refunds, packing slips | M |
| Change several orders or products at once | M |
| Import products from a CSV file | M |
| Disable a customer's account | S |
| Opening hours of the workshop | S |

## Only if it becomes a real store

| Work | Size | How |
| --- | --- | --- |
| Real payments | L | Stripe Checkout, so card numbers never touch this app. Mark orders paid only from Stripe's signed webhook, release stock after 30 minutes. `form-action` in `SecurityHeaders.cs` must allow Stripe |
| Turn off the demo | S | Leave `Demo:Enabled` and `Database:SeedCatalog` off, and remove the page that adds funds |
| Sales tax and shipping rates | M | A tax service with the delivery address, and rates by weight |
| Age check for broadheads and bows | S | Rules differ by state. Get legal advice first |
| Redis for rate limits | S | When the app runs on more than one server |

## An idea: search by meaning

"Quiet bow for small hands under 300" finds the right products by comparing meaning, over descriptions and about 2,000 reviews. PostgreSQL can do this with `pgvector`, and a small language model can run inside the app.

## Built from the earlier version of this list

The 3D bow builder, options with their own stock, wish list, "email me when it is back", saved addresses, buy again, order tracking, verified purchase, filter by rating, most helpful reviews, comparing, discount codes, recently viewed, bought together, returns, photos, gift cards, guest checkout, arrow finder, packages, score tracker, workshop appointments, two-step sign-in, account deletion and export, reporting reviews, stored emails, breached-password check, telemetry, activity log, full-text search and the test workflow.
