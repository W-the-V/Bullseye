# Security and code audit

Last done on 12 December 2026, in three rounds: after the first version, after adding Bullseye Bucks, the demo and reviews, and after adding options, offers, returns, guest orders, two-step sign-in and the rest. Each round read the code, sent requests to a running copy, and ran the tests.

**Result:** all bugs found were fixed, except for the limits listed here. For a public demo, look at items 2 and 4. For a real store, do items 1 to 5 first.

## Open

| # | Severity | Issue | What to do |
| --- | --- | --- | --- |
| 1 | High for a real store | **The money is not real.** Anyone can add funds and buy all stock. That is the point of the demo | Real payments, see the [roadmap](ROADMAP.md) |
| 2 | Medium | **Sign-in keys are stored unencrypted** in the `DataProtectionKeys` table. Someone with a copy of the database could forge sign-in cookies, admin included. The app warns about it at startup | `ProtectKeysWithCertificate` in `Program.cs`, or a cloud key service |
| 3 | Medium | **The app uses a database superuser** in the Compose file | For production, one user that migrates and one that can only read and write rows |
| 4 | Medium | **Someone can be flooded with account emails.** The limit is 10 requests a minute per network, not per mailbox | Count per mailbox, without letting a stranger block the owner's own reset email |
| 5 | Medium | **One tax rate and one shipping rate** for every state | A tax service |
| 6 | Medium | **Someone can be locked out on purpose.** Five wrong passwords lock an account for 15 minutes, whoever typed them. A password reset unlocks it | Accept, or lock per device |
| 7 | Low | **A code from the authenticator app works more than once** during its short life | Remember the last one used |
| 8 | Low | **Rate limits are counted in each running copy of the app** | Redis, when there is more than one |
| 9 | Low | **With several copies and a very slow mail server, an email could be sent twice.** A copy claims it for 5 minutes | A longer claim |
| 10 | Low | **The workflow uses tags for actions, not commit SHAs** | Phase 2 of the [CI/CD plan](CI-CD-PLAN.md) |
| 11 | Low | Reviews appear without being checked first, and need no purchase. Buyers' reviews are labeled, and anyone signed in can report one | Accept for a demo |
| 12 | Low | Without JavaScript, a new visitor who adds two products at the same instant can lose one | Create the cart cookie on the first page view |

## Fixed in round three

The important ones. Most have a test in `RegressionTests`.

| Severity | Bug | Fix |
| --- | --- | --- |
| High | The confirmation link signed in whoever opened it, so a mail scanner or a forwarded email was enough | It asks for the password |
| High | The last step of two-step sign-in could lock out an owner with the right password, and turning it on did not ask for a password | Attempts are counted correctly, and the password is needed |
| Medium | A customer who lost their phone and recovery codes was locked out for good | An admin can turn two-step sign-in off, which is recorded |
| Medium | Looking at the security page signed out all other devices | The key is stored without doing that |
| Medium | Refunding an order failed if the account never had a wallet | It is opened first |
| Medium | A discount code "once per customer" worked again as a guest | Also checked by email address |
| Medium | Guest orders could send any number of emails to a stranger | Five orders an hour per address |
| Medium | Deleting an account left parts of addresses, and emails waiting to be sent | All in one transaction, and the export is complete |
| Medium | Admin rights outside the admin area skipped the two-step rule and the activity log | One check for both |
| Low | Forms with unreadable content or NUL characters gave a server error | Refused with a normal page |
| Low | Style sheets and scripts were checked again on every page, because their long-lived names were not used | Names with a fingerprint, kept for a year |
| Low | One order that failed stopped all other demo orders from moving along | Each is handled by itself |
| Low | Two admins creating the same product at once: one got an error page | The normal message |
| Low | Comparing products, default addresses, double bookings and long score lists had smaller mistakes | Fixed |

## Fixed in rounds one and two

33 bugs. The ones worth knowing:

- Wrong passwords sent in parallel were not all counted, so guessing could outrun the lockout.
- A stranger could sign up with your address and have you activate *their* password.
- Two sign-ins at once doubled the cart, or blocked each other.
- The demo was one shared account, where visitors found each other's address.
- Posting a review was always refused, because the form lacked its security token. The tests now check every form they load.
- One undeliverable address delayed everyone's email.

## Checked, with no problem found

- **Overselling.** Six customers racing for the last item produce one order. Five submits of one cart produce one order.
- **Balances, codes and gift cards.** Parallel requests never spend the same money or code twice, and the history adds up to the balance.
- **Access.** Customers get 404 for other people's orders, addresses, scores and reviews. Admin pages refuse visitors and customers. Demo visitors can open only the marked pages, change nothing, and find no real customer there.
- **Forged requests.** Every form needs an antiforgery token. Cookies are `HttpOnly` and `SameSite`.
- **Script injection.** Output is encoded, and the content security policy allows no inline code.
- **Uploads.** Photos are decoded and written again, which drops location data and anything that is not a picture.
- **Redirects and links.** Sign-in only returns to this site. Email links ignore the request's `Host` header.
- **Container.** Runs as a non-root user with a read-only file system and no Linux capabilities.

## Not covered

No load test, no outside penetration test, no scan of the container's operating system packages, and no full accessibility audit. The browser tests use Chrome only. The GitHub workflow has not run yet. The bow builder was tried in Chrome with software graphics only, not on a real phone.

## Fixed on 18 December 2026

| Severity | Bug | Fix |
| --- | --- | --- |
| Medium | Dependabot proposed the .NET 11 runtime image for an app built for .NET 10, which would not start, and PostgreSQL 19 for a data volume of version 17, which would not open | Major updates of .NET, its packages and PostgreSQL are left to a person, who moves them together |
| Low | Two copies of the app starting together on a new database could both load the sample data | They take turns with a PostgreSQL advisory lock |
| Low | With a CDN in front of the host's proxy, every visitor shared one rate limit | `Site:ForwardLimit` |
| Low | The email worker read the database every 2 seconds, which kept a database that pauses when idle awake | Once a minute |
