# Deploy to Azure Container Apps

The store runs as one container app, with Azure Database for PostgreSQL behind it. GitHub builds and tests every push to `main`, publishes the image to GitHub Container Registry, and puts it on the app.

| Part | Size | Rough cost |
| --- | --- | --- |
| Azure Container Apps | 0.5 CPU, 1 GB, 0 to 1 copies | Mostly inside the monthly free grant |
| Azure Database for PostgreSQL Flexible Server | Burstable B1ms, 32 GB | Free for 12 months on a new account, then about $15 a month |
| GitHub Container Registry | Public image | Free |

Check current prices before you start.

## First time

You need the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) and an SMTP account (Brevo, Mailgun, Resend or Azure Communication Services).

1. Push to `main`. The **Deploy to Azure** workflow runs the tests and publishes `ghcr.io/<owner>/bullseye`. Its deploy job is skipped for now.
2. On GitHub, open the package (your profile > Packages > bullseye > Package settings) and make it public. Or fill in `GhcrUser` and `GhcrToken` in step 3.
3. Copy the settings and fill them in:

   ```powershell
   Copy-Item deploy/azure/settings.example.psd1 deploy/azure/settings.psd1
   ```

4. Sign in and create everything. The database takes 5 to 10 minutes.

   ```powershell
   az login
   ```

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

## Later

| To | Do |
| --- | --- |
| Deploy a change | Push to `main` |
| Change a setting or password | Edit `settings.psd1` and run `setup.ps1`. It keeps the deployed image |
| Roll back | Actions > Deploy to Azure > Run workflow, with an older image digest from the package page |
| Read the logs | `az containerapp logs show -g bullseye-demo -n bullseye --follow` |
| Remove everything | `az group delete -n bullseye-demo` |

## Notes

- The app uses the database's admin account. For a real store, create one account that migrates and one that can only read and write rows (item 3 in the [audit](../../docs/AUDIT.md)).
- `0.0.0.0` in the database firewall lets in Azure services only, but those of every Azure customer, so the password is the protection. A private network would close that, at extra cost.
- With `MinReplicas = 0` the app stops when nobody visits, and the first visitor waits a few seconds. The demo's orders move on as soon as it runs again.
