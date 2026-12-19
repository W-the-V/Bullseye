# CI/CD plan: GitHub Actions

Every pull request gets built and tested. Every merge to `main` produces one tested image that goes to staging by itself, and to production after a person approves it.

Phase 1 is in the repository as `.github/workflows/ci.yml`, and the first step of phase 2 as `.github/dependabot.yml`. Neither has run on GitHub yet.

For the Azure demo, a simpler version of phases 3 and 4 is built: `.github/workflows/deploy-azure.yml` tests, publishes one image and deploys it to Azure Container Apps on every push to `main`, without a staging copy. Setting it up is in [deploy/azure](../deploy/azure/README.md). The rest of this document is the plan for a server of your own with staging and production.

```
pull request ──> build, unit, integration and browser tests, image scan ──> merge allowed
merge to main ─> same checks ─> push image to GHCR ─> staging ─> smoke test
                                                                    │
                                              approval ─> production ─> smoke test ─> roll back on failure
```

## Decide first

| Decision | Recommendation | Why |
| --- | --- | --- |
| Where it runs | One small Linux server with Docker Compose | Closest to what already works locally, and cheap. Azure Container Apps or AWS ECS are better once you need more than one server. Only phase 4 changes. |
| Database | Managed PostgreSQL | Backups and patching are the hardest part to run yourself. |
| TLS | Caddy in front of the app | Gets and renews certificates by itself. |
| Registry | GitHub Container Registry (GHCR) | Uses the workflow's own token, so there is no extra secret. |
| GitHub plan | Check before phase 3 | On **private** repositories, required approvals on environments and CodeQL need paid plans. Without them, start production deploys by hand (`workflow_dispatch`), which is also a form of approval. |

## Phase 1: Test every pull request

The file is written. What is left is to push it and turn on the branch protection below.

`.github/workflows/ci.yml`:

```yaml
name: CI

on:
  pull_request:
  push:
    branches: [main]
  workflow_call:

permissions:
  contents: read

concurrency:
  group: ci-${{ github.workflow }}-${{ github.ref }}
  cancel-in-progress: ${{ github.event_name == 'pull_request' }}

jobs:
  test:
    runs-on: ubuntu-latest
    timeout-minutes: 15
    steps:
      - uses: actions/checkout@v7
        with:
          persist-credentials: false
      - uses: actions/setup-dotnet@v6
        with:
          dotnet-version: 10.0.x
      - run: dotnet restore
      - run: dotnet build --no-restore -c Release
      - name: Unit tests
        run: dotnet test tests/Bullseye.UnitTests --no-build -c Release --logger trx --collect "XPlat Code Coverage" --results-directory TestResults
      - name: Integration tests
        # Testcontainers starts PostgreSQL itself. Docker is already on the runner.
        run: dotnet test tests/Bullseye.IntegrationTests --no-build -c Release --logger trx --collect "XPlat Code Coverage" --results-directory TestResults
      - name: Browser tests
        # Chrome is already on the runner.
        run: dotnet test tests/Bullseye.BrowserTests --no-build -c Release --logger trx --results-directory TestResults
      - name: Check that migrations match the model
        env:
          ConnectionStrings__Default: Host=localhost;Database=unused
        run: |
          dotnet tool restore
          dotnet ef migrations has-pending-model-changes --project src/Bullseye.Web --no-build --configuration Release
      - uses: actions/upload-artifact@v7
        if: always()
        with:
          name: test-results
          path: TestResults

  image:
    runs-on: ubuntu-latest
    timeout-minutes: 15
    steps:
      - uses: actions/checkout@v7
        with:
          persist-credentials: false
      - uses: docker/setup-buildx-action@v4
      - uses: docker/build-push-action@v7
        with:
          load: true
          tags: bullseye-web:ci
          cache-from: type=gha
          cache-to: type=gha,mode=max
      - name: Scan the image
        uses: aquasecurity/trivy-action@v0.36.0
        with:
          image-ref: bullseye-web:ci
          severity: CRITICAL,HIGH
          ignore-unfixed: true
          exit-code: "1"
```

Restore already fails on packages with known high or critical vulnerabilities, because `Directory.Build.props` turns NuGet's audit warnings into errors.

Then, in the repository settings, protect `main`: require a pull request, and require the `test` and `image` checks.

**Done when** a pull request with a failing test cannot be merged.

## Phase 2: Keep dependencies and code safe

About two hours.

1. Done: `.github/dependabot.yml` with monthly updates for `nuget`, `docker`, `docker-compose` and `github-actions`, at most 3 open pull requests each. Group minor and patch updates.
2. Turn on secret scanning and push protection, where your plan has them.
3. Turn on CodeQL's default setup for C# and JavaScript, where your plan has it.
4. Pin every action to a full commit SHA, with the version in a comment. A tag can be moved to different code; a SHA cannot. Dependabot keeps SHAs current. The examples here use tags only to stay readable.

Bootstrap, jQuery and the other files in `wwwroot/lib` are copied in, so Dependabot does not see them. Check them by hand each quarter, or move them to a `package.json`.

## Phase 3: Prepare the app and server

One to two days. The app needs small changes before it can be deployed this way.

**In the repository**

1. Add a `--migrate` argument to `Program.cs` that runs `DbInitializer` and exits. Migrations then run once per deploy, before the new version takes traffic, and can use a database user with more rights than the app has.
2. Add `deploy/compose.yml` with the `web` image by digest and Caddy. No database, no Mailpit, no published app port, `Database__MigrateOnStartup` off.
3. Add `deploy/Caddyfile` with your domain, forwarding to `web:8080`.
4. Add `deploy/deploy.sh`, which takes an image digest and does this, stopping at the first error:
   - remember the running digest
   - pull the new image
   - run it once with `--migrate`
   - `docker compose up -d --wait web`
   - if the health check fails, start the remembered digest again and exit with an error

**On each server** (staging and production)

1. Install Docker. Create a `deploy` user that signs in by key only.
2. Put the app's settings in `/opt/bullseye/.env`, readable only by `deploy`: connection string, SMTP login, `Site__PublicBaseUrl`, `AllowedHosts`, `Site__TrustedProxyNetworks__0`. They stay on the server and never pass through GitHub.
3. Sign in to GHCR with a token that can only read packages.
4. Allow ports 80 and 443 from anywhere. Membership of the `docker` group is equal to root, so restrict SSH as far as your setup allows.

**On GitHub**: create the environments `staging` and `production`, limited to the `main` branch. Add yourself as required reviewer on `production`.

| Environment setting | Kind | Value |
| --- | --- | --- |
| `SSH_PRIVATE_KEY` | Secret | Key for the `deploy` user, different per environment |
| `SSH_KNOWN_HOSTS` | Secret | The server's host key line, checked by you once |
| `SSH_TARGET` | Variable | `deploy@staging.example.com` |
| `APP_URL` | Variable | `https://staging.example.com` |

## Phase 4: Build once, deploy twice

About one day. Create `.github/workflows/release.yml`:

```yaml
name: Release

on:
  push:
    branches: [main]

permissions:
  contents: read

concurrency:
  group: release
  cancel-in-progress: false

jobs:
  ci:
    uses: ./.github/workflows/ci.yml

  publish:
    needs: ci
    runs-on: ubuntu-latest
    timeout-minutes: 15
    permissions:
      contents: read
      packages: write
    outputs:
      digest: ${{ steps.build.outputs.digest }}
    steps:
      - uses: actions/checkout@v7
        with:
          persist-credentials: false
      - uses: docker/setup-buildx-action@v4
      - uses: docker/login-action@v4
        with:
          registry: ghcr.io
          username: ${{ github.actor }}
          password: ${{ secrets.GITHUB_TOKEN }}
      - id: meta
        uses: docker/metadata-action@v6
        with:
          images: ghcr.io/${{ github.repository }}
          tags: |
            type=sha
            type=raw,value=main
      - id: build
        uses: docker/build-push-action@v7
        with:
          push: true
          tags: ${{ steps.meta.outputs.tags }}
          labels: ${{ steps.meta.outputs.labels }}
          provenance: mode=max
          sbom: true
          cache-from: type=gha

  staging:
    needs: publish
    uses: ./.github/workflows/deploy.yml
    with:
      environment: staging
      digest: ${{ needs.publish.outputs.digest }}
    secrets: inherit

  production:
    needs: [publish, staging]
    uses: ./.github/workflows/deploy.yml
    with:
      environment: production
      digest: ${{ needs.publish.outputs.digest }}
    secrets: inherit
```

Once this exists, remove the `push` trigger from `ci.yml`, or each merge runs the tests twice.

And `.github/workflows/deploy.yml`, shared by both environments:

```yaml
name: Deploy

on:
  workflow_call:
    inputs:
      environment:
        required: true
        type: string
      digest:
        required: true
        type: string
  workflow_dispatch:
    inputs:
      environment:
        required: true
        type: choice
        options: [staging, production]
      digest:
        description: Image digest (sha256:...). Use an older one to roll back.
        required: true
        type: string

permissions:
  contents: read

concurrency:
  group: deploy-${{ inputs.environment }}
  cancel-in-progress: false

jobs:
  deploy:
    runs-on: ubuntu-latest
    timeout-minutes: 15
    environment:
      name: ${{ inputs.environment }}
      url: ${{ vars.APP_URL }}
    steps:
      - uses: actions/checkout@v7
        with:
          persist-credentials: false
      - name: Deploy
        env:
          DIGEST: ${{ inputs.digest }}
          TARGET: ${{ vars.SSH_TARGET }}
          SSH_PRIVATE_KEY: ${{ secrets.SSH_PRIVATE_KEY }}
          SSH_KNOWN_HOSTS: ${{ secrets.SSH_KNOWN_HOSTS }}
        run: |
          [[ "$DIGEST" =~ ^sha256:[0-9a-f]{64}$ ]] || { echo "Not an image digest"; exit 1; }
          install -m 700 -d ~/.ssh
          echo "$SSH_KNOWN_HOSTS" > ~/.ssh/known_hosts
          (umask 077 && echo "$SSH_PRIVATE_KEY" > ~/.ssh/id_deploy)
          scp -i ~/.ssh/id_deploy deploy/* "$TARGET:/opt/bullseye/"
          ssh -i ~/.ssh/id_deploy "$TARGET" "cd /opt/bullseye && bash deploy.sh $DIGEST"
      - name: Smoke test
        env:
          APP_URL: ${{ vars.APP_URL }}
        run: |
          for path in /health/ready / /shop /account/login; do
            curl --fail --silent --show-error --retry 5 --retry-delay 3 --output /dev/null "$APP_URL$path"
          done
```

**Done when** a merged text change reaches staging without anyone touching it, and production after one approval.

## Phase 5: Make it dependable

About one day, then ongoing.

1. **Rehearse a rollback.** Run *Deploy* by hand with the previous digest. Do this before you need it.
2. **Keep migrations backward compatible.** A rollback restores the old code, not the old tables. Add columns in one release and remove the old ones in a later release.
3. **Back up before production migrations**, and test restoring a backup.
4. **Watch it.** Point an uptime check at `/health/ready` and send logs somewhere searchable.
5. **Run a browser test against staging** before production. `Bullseye.BrowserTests` starts its own copy of the app today, so it needs a setting for the address to test.

## Order and effort

| Phase | Effort | Needs |
| --- | --- | --- |
| 1. Test every pull request | An hour: the workflow is written | The code pushed to GitHub |
| 2. Dependencies and code safety | 2 hours | Phase 1 |
| 3. Prepare app and server | 1 to 2 days | A server, a domain, a database, an SMTP provider |
| 4. Build once, deploy twice | 1 day | Phase 3 |
| 5. Make it dependable | 1 day, then ongoing | Phase 4 |
