# Deploy to Azure Container Apps

The store runs as one container app, with Azure Database for PostgreSQL behind it. GitHub builds and tests every push to `main`, publishes the image to GitHub Container Registry, and puts it on the app.

| Part | Size | Rough cost |
| --- | --- | --- |
| Azure Container Apps | 0.5 CPU, 1 GB, 0 to 1 copies | Mostly inside the monthly free grant |
| Azure Database for PostgreSQL Flexible Server | Burstable B1ms, 32 GB | Free for 12 months on a new account, then about $15 a month |
| Azure Communication Services Email | Azure managed domain, SMTP | About $0.25 per 1,000 emails |
| GitHub Container Registry | Public image | Free |

Check current prices before you start.

## First time

You need the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli). The app needs an SMTP account to start: step 4 creates one in Azure, or fill in another (Brevo, Mailgun, Resend) yourself.

1. Push to `main`. The **Deploy to Azure** workflow runs the tests and publishes `ghcr.io/<owner>/bullseye`. Its deploy job is skipped for now.
2. On GitHub, open the package (your profile > Packages > bullseye > Package settings) and make it public. Or fill in `GhcrUser` and `GhcrToken` in step 3.
3. Copy the settings and fill them in:

   ```powershell
   Copy-Item deploy/azure/settings.example.psd1 deploy/azure/settings.psd1
   ```

4. Sign in and set up email. This creates Azure Communication Services Email with a free `azurecomm.net` sender domain, and writes the SMTP settings into `settings.psd1`. Skip it if you filled in another SMTP service.

   ```powershell
   az login
   ```

   ```powershell
   ./deploy/azure/setup-email.ps1
   ```

   Then create everything else. The database takes 5 to 10 minutes.

   ```powershell
   ./deploy/azure/setup.ps1
   ```

5. Open the address it prints. The first start creates the tables and loads the sample catalog, which takes a minute.
6. Sign in as the admin and turn on two-step sign-in. Then clear `AdminPassword` in `settings.psd1` and run `setup.ps1` again.
7. Let GitHub deploy:

   ```powershell
   ./deploy/azure/connect-github.ps1
   ```

   Add the repository variables it prints, under **Settings > Secrets and variables > Actions > Variables**. Create the environment `production` under **Settings > Environments**, limited to the `main` branch. On a public repository you can also add yourself as a required reviewer there.

8. Run **Deploy to Azure** from the Actions tab, or push to `main`.

## Your own domain

The default address, `bullseye.<random>.<region>.azurecontainerapps.io`, can't be changed. A domain you own, such as `bullseye-demo.com`, gets a free certificate from Azure. A root domain can't use a CNAME record, so it points at the environment's IP address instead.

1. Get the values for the DNS records:

   ```powershell
   az containerapp env show -g bullseye-demo -n bullseye-env --query properties.staticIp -o tsv
   ```

   ```powershell
   az containerapp show -g bullseye-demo -n bullseye --query "{target:properties.configuration.ingress.fqdn, verification:properties.customDomainVerificationId}"
   ```

2. Where the domain's DNS is managed, add these records. Use a TTL of 5 minutes while you set it up.

   | Type | Name | Value |
   | --- | --- | --- |
   | A | `@` | the IP address from step 1 |
   | TXT | `asuid` | the `verification` from step 1 |
   | CNAME | `www` | the `target` from step 1 (optional) |
   | TXT | `asuid.www` | the `verification` from step 1 (optional) |

   With Cloudflare, set the A and CNAME records to "DNS only", or Azure can't issue the certificate.

3. Once they resolve (`nslookup bullseye-demo.com`), add the domain and its certificate. The certificate takes a few minutes. A root domain is checked over HTTP, a subdomain through its CNAME.

   ```powershell
   az containerapp hostname add -g bullseye-demo -n bullseye --hostname bullseye-demo.com
   ```

   ```powershell
   az containerapp hostname bind -g bullseye-demo -n bullseye --hostname bullseye-demo.com --environment bullseye-env --validation-method HTTP
   ```

   For `www`, run both again with `--hostname www.bullseye-demo.com` and `--validation-method CNAME`.

4. Set `CustomDomain = 'bullseye-demo.com'` in `settings.psd1` and run `setup.ps1`. The app then accepts that name and uses it in email links. The old address keeps working.

## Later

| To | Do |
| --- | --- |
| Deploy a change | Push to `main` |
| Change a setting or password | Edit `settings.psd1` and run `setup.ps1`. It keeps the deployed image |
| Renew the SMTP password (the client secret lasts 2 years) | Run `setup-email.ps1 -NewSecret`, then `setup.ps1` |
| Roll back | Actions > Deploy to Azure > Run workflow, with an older image digest from the package page |
| Read the logs | `az containerapp logs show -g bullseye-demo -n bullseye --follow` |
| Remove everything | `az group delete -n bullseye-demo` |

## Notes

- The app uses the database's admin account. For a real store, create one account that migrates and one that can only read and write rows (item 3 in the [audit](../../docs/AUDIT.md)).
- `0.0.0.0` in the database firewall lets in Azure services only, but those of every Azure customer, so the password is the protection. A private network would close that, at extra cost.
- An Azure managed email domain sends at most 5 emails a minute and 10 an hour. That covers account emails for a demo. A verified custom domain gets higher limits.
- With `MinReplicas = 0` the app stops when nobody visits, and the first visitor waits a few seconds. The demo's orders move on as soon as it runs again.
