# Restaurant.Web

## About this solution

Restaurant.Web is a multi-tenant, multi-branch restaurant operations platform. It covers catalog and recipes, inventory and goods receipt, orders and checks, cash and end of day, reporting, tenant onboarding, and branch-level security (PIN and session lock).

The architecture is a modular monolith on the ABP Framework (.NET 10): seven business modules, one physical schema, and one migration set. Two hosts run the same modules:

- Cloud (`apps/Restaurant.Web`): REST API, the React SPA under `/app`, and Razor pages only for `/Account/*`.
- Branch box (`apps/Restaurant.BranchBox`): a second host that runs on the branch LAN and keeps operating when the cloud is unreachable.

The box is not a separate application. Order, tax, campaign, and stock rules stay in one codebase so the cloud and the branch cannot compute different money amounts.

The React UI lives in a separate repository (`restaurant-web-ui`) and is served same-origin under `/app`. See [Building the React UI (`/app`)](#building-the-react-ui-app) for the local checkout layout.

Architecture and module ownership: [`docs/architecture.md`](docs/architecture.md). Domain language and business rules: [`docs/domain.md`](docs/domain.md).

## Database Migration and Seeding

The application uses **`WebMigrationsDbContext`** as the single source of truth for EF Core migrations. This context is free of runtime-only service dependencies (e.g. OU query filters) and is therefore safe to use at design-time and during the `--migrate-database` startup run.

### First-time / update setup

```bash
# 1. Migrate the database schema AND seed initial data (including OpenIddict clients)
dotnet run --project apps/Restaurant.Web -- --migrate-database

# 2. Start the application
dotnet run --project apps/Restaurant.Web
```

Running `--migrate-database` will:
1. Apply all pending EF Core migrations via `WebMigrationsDbContext`.
2. Run all `IDataSeedContributor` implementations, including `OpenIddictDataSeedContributor`, which creates the `Restaurant_Swagger` OpenIddict client.

### Enabling tenant onboarding (REST-266)

The onboarding wizard is gated behind `App:Onboarding:EnforcementEnabled`, which ships **disabled**.
The order below is not optional: enabling enforcement before the backfill has run locks every
existing tenant into a wizard they have no reason to see.

```bash
# 1. Backfill: exempts every tenant that existed before the feature.
#    Runs as part of --migrate-database; it is NOT a data seed contributor, so it never
#    touches tenants created afterwards.
dotnet run --project apps/Restaurant.Web -- --migrate-database

# 2. Verify: sign in as an existing tenant and confirm you are NOT redirected to /onboarding.

# 3. Only then, enable enforcement:
#    App:Onboarding:EnforcementEnabled = true

# 4. Create a test tenant and walk the invite link end to end.
```

How a tenant is classified:

| `Shared.Onboarding.Status` | Meaning | Backfill behaviour |
| --- | --- | --- |
| not written | Tenant predates the feature | Set to `Completed` (exempted) |
| `NotStarted` | Invite issued, wizard not started | Left alone |
| `InProgress` | Wizard under way | Left alone |
| `Completed` | Wizard finished | Left alone |

The backfill is idempotent and can be run again safely.

### Adding a new migration

```bash
dotnet ef migrations add <MigrationName> \
  --project persistence/Restaurant.Persistence \
  --startup-project apps/Restaurant.Web
```

## API Authentication (JWT Bearer)

The application uses OpenIddict for token issuance. Obtain a JWT access token via the password grant and then pass it as a Bearer header on every API request.

> **Prerequisite:** run `--migrate-database` at least once so that the `Restaurant_Swagger` OpenIddict client is seeded into the database.

### 1. Obtain a token

```bash
curl -k -X POST https://localhost:44361/connect/token \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "grant_type=password" \
  -d "client_id=Restaurant_Swagger" \
  -d "username=admin" \
  -d "password=1q2w3E*" \
  -d "scope=openid profile email roles"
```

Example response:

```json
{
  "access_token": "<JWT>",
  "token_type": "Bearer",
  "expires_in": 3600
}
```

### 2. Call a protected endpoint

```bash
curl -X GET https://localhost:44361/api/app/... \
  -H "Authorization: Bearer <JWT>"
```

### 3. Swagger UI

Open `/swagger` in the browser, click **Authorize**, paste the `access_token` value, and all subsequent requests will include the Bearer header automatically.

### Pre-requirements

* [.NET10.0+ SDK](https://dotnet.microsoft.com/download/dotnet)
* [Node v18 or 20](https://nodejs.org/en)

## Before running the application

### Generating a Signing Certificate

In the production environment, you need to use a production signing certificate. ABP Framework sets up signing and encryption certificates in your application and expects an `openiddict.pfx` file in your application.

This certificate is already generated when you created the solution, so most of the time you don't need to generate it yourself. However, if you need to generate a certificate, you can use the following command:

```bash
dotnet dev-certs https -v -ep openiddict.pfx -p c4d814b3-6ad4-45e9-8c3f-a9db73b23b52
```

> `c4d814b3-6ad4-45e9-8c3f-a9db73b23b52` is the password of the certificate, you can change it to any password you want.

It is recommended to use **two** RSA certificates, distinct from the certificate(s) used for HTTPS: one for encryption, one for signing.

For more information, please refer to: [OpenIddict Certificate Configuration](https://documentation.openiddict.com/configuration/encryption-and-signing-credentials.html#registering-a-certificate-recommended-for-production-ready-scenarios)

> Also, see the [Configuring OpenIddict](https://abp.io/docs/latest/Deployment/Configuring-OpenIddict#production-environment) documentation for more information.

### Install Client-Side libraries

Run the following command in your solution directory. This step is automatically done when you create a new solution, if you didn't especially disabled it. However, you should run it yourself if you have first cloned this solution from your source control, or added a new client-side package dependency to your solution.

```bash
abp install-libs
```

> This command installs all NPM packages for MVC/Razor Pages and Blazor Server UIs and this command is already run by the ABP CLI, so most of the time you don't need to run this command manually.

### Building the React UI (`/app`)

The React application (`restaurant-web-ui`) lives in a **separate git repository** and is served same-origin under `/app` by this application (see FED-155/FED-158). It is not part of this solution's build — you need a sibling checkout:

```
some-folder/
├── restaurant-web/       (this repo)
└── restaurant-web-ui/    (React repo)
```

For local development against a running backend, run the UI's own dev server (`npm run dev` in `restaurant-web-ui`) — see that repo's README for its dev proxy setup.

To produce a working `/app` inside **this** application (e.g. to test the same-origin build locally, or as part of `build-images-locally.ps1` below), the order matters:

```bash
# 1. Build the React app
cd ../restaurant-web-ui
npm ci
npm run build

# 2. Copy the output into wwwroot/app
rm -rf ../restaurant-web/apps/Restaurant.Web/wwwroot/app
cp -r dist ../restaurant-web/apps/Restaurant.Web/wwwroot/app

# 3. Build/publish the backend AFTER copying — not before
cd ../restaurant-web/apps/Restaurant.Web
dotnet build   # or dotnet publish -c Release
```

> **Why the order matters:** this project serves static assets via `MapAbpStaticAssets()` (ASP.NET Core's `MapStaticAssets()`), which resolves files from a static-web-assets manifest generated **at build time** — not by scanning the filesystem at request time. If you copy the UI's `dist/` into `wwwroot/app` *after* the last `dotnet build`/`publish`, the new files are invisible to that manifest: requests for `/app/assets/*.js` return `200 OK` with the SPA fallback's `text/html` instead of the actual script (not a 404 — this silently breaks the app and is easy to miss). Always build/publish the backend *after* the UI files are in place.

`wwwroot/app/` is build output and is gitignored — never commit it.

#### Dev certificate (`/app` and tenant subdomains)

Once `restaurant-web-ui`'s own dev server (`npm run dev`) is used for day-to-day frontend work (see that repo's README), both it and this backend need a **shared, trusted HTTPS certificate** that covers `localhost` and every tenant subdomain (`{slug}.localhost`) you test with — because a same-origin, cookie-based session (see FED-155/160) only works over HTTPS.

`dotnet dev-certs https` only covers `localhost`, and a `*.localhost` wildcard cert **does not work** — Chromium-family browsers reject second-level wildcards for `.localhost` (`ERR_CERT_COMMON_NAME_INVALID`, confirmed live in FED-157/163) even though `mkcert` will generate one without complaint. Instead, generate a certificate listing every tenant subdomain explicitly:

```bash
# requires mkcert (https://github.com/FiloSottile/mkcert) — run `mkcert -install` once first
cd etc/dev-cert
./generate-dev-cert.ps1
```

This produces `localhost-dev.pem` / `localhost-dev-key.pem` in `etc/dev-cert/` (gitignored — the cert is tied to your machine's local `mkcert` CA and is useless to anyone else, unlike the committed `openiddict.pfx`). `appsettings.Development.json` already points Kestrel at these files. If you add a new dev tenant, pass its slug too:

```bash
./generate-dev-cert.ps1 -TenantSlugs @('yildiz-restoran', 'talip', 'talip-2', 'yalcin', 'restoranta', 'your-new-tenant')
```

`restaurant-web-ui`'s `vite.config.ts` reads the same files by default (assuming the sibling-checkout layout above).

### BranchBox package, Windows service updates and rollback (REST-309 / REST-318)

BranchBox packages are signed release artifacts. The private RSA key must exist only in the
release environment; a BranchBox installation receives only its public key.

On normal startup BranchBox checks its schema before ABP starts background workers. A missing or
empty database is migrated automatically as a first installation. If an existing database has
pending migrations, startup fails deliberately: run the signed-package updater so it can stop
writes, back up the database and roll back on failure. For a local development database, the
explicit equivalent is `dotnet run --project apps/Restaurant.BranchBox -- --migrate-database`.

**Field installation is three stages** (see `KUTU-REHBERI.md` §7): GitHub Actions builds one generic
install package per version, the host downloads a box-specific zip from the cloud, and the box
installs it with a double-click. No stage takes branch data on the command line or in a file
someone fills by hand.

1. **Release (GitHub, spec 0019):** create tag `v<version>` in both repositories, then run
   Actions > `branchbox-release` > Run workflow on that tag with the same version. The workflow builds
   from clean code, signs with the production key held in the `branchbox-release` environment secret,
   and attaches `BranchBox-Installer-<version>.zip` and its `.sha256` to the tag's GitHub Release.
   No machine holds the production private key.
2. **Cloud (host screen):** download the zip from the Release, upload it with Releases > Upload New
   Release, then download the box's own zip with Branch boxes > box > Download Installer Package. The
   cloud verifies with the public keys committed in `etc/branchbox/keys/`; no key is placed by hand.
3. **Box:** extract the zip and double-click `INSTALL.cmd`. `UNINSTALL.cmd` uninstalls after
   confirmation.

The same installer package also carries fleet updates: uploading it registers the release for both
new installs and rollout. Update limits (`-MinimumCurrentVersion`, `-MaximumCurrentVersion`,
`-RollbackSchemaVersions`) are `build-installer.ps1` inputs; add them to the workflow's build step
when a release needs them. The signed release package is never built by hand. For development only, the script runs locally
with a development key (created on first run under `%LOCALAPPDATA%\Restaurant\BranchBox\release-keys`);
production clouds reject those packages. A development cloud accepts them when
`BranchBox:Releases:ExtraSigningKeysPath` points at a folder holding the development public key.

```powershell
./etc/branchbox/build-installer.ps1 -Version 1.8.0
```

Production key setup and key rotation are in `etc/branchbox/REST-331-fleet-rollout-runbook.md` §3.1–3.2.

Run the initial installation from an elevated PowerShell prompt (Windows PowerShell 5.1 is enough)
by an account that is also `sysadmin` on the local SQL Server. Fill the box configuration from
`etc/branchbox/branchbox-appsettings.template.json`; the installer refuses placeholders and empty
IDs (rules shared with `INSTALL.cmd` in `etc/branchbox/installer/common.ps1`, which must stay next to the
script). Before the first `apply` it runs `Updater provision-database` (creates the database, Windows
logins for LocalService/LocalSystem as `db_owner`, `dbcreator` for the agent, and SQL Server
write access to `backups/`) and opens the LAN port in the firewall for Domain/Private profiles.
A box without any LAN certificate generates a self-signed bootstrap pair under
`identity/lan-cert/bootstrap/` so the TLS health check can pass; a managed or configured
certificate replaces it without a restart. `HealthUrl` is passed to the updater explicitly; use
the address actually exposed by that installation. Re-running the script is idempotent. By
default uninstall removes only the Windows services and the firewall rule and preserves every file.

```powershell
./etc/branchbox/install-service.ps1 `
  -DistributionPath ./artifacts/branchbox `
  -InstallRoot C:\ProgramData\Restaurant\BranchBox `
  -PackagePath ./artifacts/branchbox/Restaurant.BranchBox-1.5.0-win-x64.zip `
  -ConfigurationPath C:\secure\branchbox-appsettings.json `
  -SigningKeyPath C:\secure\production-2026.pem `
  -EnrollmentTokenPath C:\secure\enrollment-token.txt `
  -HealthUrl https://127.0.0.1:8443/health

./etc/branchbox/uninstall-service.ps1

# Remove only replaceable application artifacts. data, config, identity, backups and logs remain.
./etc/branchbox/uninstall-service.ps1 `
  -InstallRoot C:\ProgramData\Restaurant\BranchBox `
  -RemoveApplicationFiles
```

The updater reads `ConnectionStrings:Default` from the persistent
`config/appsettings.json`; it never accepts or prints the database password as a command-line
argument. The SQL Server service account must have write access to the installation's
`backups/` directory because `BACKUP DATABASE` writes from the SQL Server process. The update
is rejected while any local cash session is open. Its durable progress and last rollback reason
are available in `state/update-state.json`.

After a successful `N → N+1` update, the immediately previous release can be restored without
using the normal downgrade path:

```powershell
C:\ProgramData\Restaurant\BranchBox\tools\updater\Restaurant.BranchBox.Updater.exe rollback `
  --root C:\ProgramData\Restaurant\BranchBox `
  --health-url https://127.0.0.1:8443/health
```

The updater creates `state/update-maintenance.json` before stopping the service. The bootstrapper
will not launch any release while that durable marker exists, including after a reboot. Re-run the
same `apply` or `rollback` command to resume an interrupted operation; do not delete the marker by
hand. `--pause-after-phase Verified|Staged|BackedUp|Migrated|Activated` is a drill-only switch that
writes `state/drill-ready-<Phase>.json` and waits so the updater can be killed or the VM can be
powered off at a deterministic boundary. The repeatable procedure and result form are in
`etc/branchbox/REST-318-rollback-drill.md`.

The layout intentionally keeps `data/`, `identity/`, `config/`, `state/`, `backups/` and `logs/`
outside `releases/<version>/`. Do not put the release private key anywhere under the installation
root.

### BranchBox fleet rollout (REST-331)

Releases are uploaded to the cloud (`api/host/devices/branch-box-releases`), verified there with
the same code as the updater, and rolled out ring by ring (`Canary → Early → General`) with an
automatic halt threshold. Boxes pull their desired state; they never receive pushed commands.
The box service (LocalService) only downloads and verifies the package and leaves an apply
request; the separate `Restaurant BranchBox UpdateAgent` service (LocalSystem, installed by
`install-service.ps1`) re-verifies its own copy and runs the updater inside the tenant's
maintenance window. The feature is off per tenant until `Devices.Rollout.Enabled` is set, and
the cloud verifies packages with the public keys from `etc/branchbox/keys/` (copied to
`branchbox-keys/` in the build output; `BranchBox:Releases:SigningKeysPath`). Updater exit codes are a
contract: `0` healthy, `3` deferred (open cash session), `4` rolled back, `1` failed without a safe
rollback. Operations, recovery and the pilot checklist are in
`etc/branchbox/REST-331-fleet-rollout-runbook.md`.

The LAN certificate is renewed the same way (REST-331 Faz 4): the box generates its own ECDSA key
under `identity/lan-cert/`, sends only a CSR to `api/devices/branch-boxes/certificate`, and the cloud
obtains the certificate via ACME DNS-01 on Cloudflare and publishes an A record to the box's private
LAN address. The box name is opaque (`b-<12 hex>.<zone>`). Cloud configuration:
`BranchBox:Certificates:Zone`, `…:Acme:{DirectoryUrl, ContactEmail, AccountKeyPem}` (defaults to
Let's Encrypt staging) and `…:Cloudflare:{ApiToken, ZoneId}`; per tenant `Devices.Certificates.Enabled`
(off by default). A manually configured `BranchBox:CertificatePath` remains the fallback. See §10
of the runbook; the fleet view is `GET api/host/devices/branch-box-certificates` and tenants read their box name from `GET api/devices/branch-boxes/{id}/certificate`.

BranchBox cloud enrollment is opt-in. Set `BranchBox:CloudAgent:Enabled=true`, provide the
tenant-specific HTTPS `CloudBaseUrl`, and set `BranchBox:BoxId` in the persistent configuration.
The installer copies the one-time token to `identity/enrollment-token.txt` only when neither an
identity nor an installed token exists. A successful enrollment validates the returned tenant
and organization-unit IDs, writes the encrypted credential atomically to
`identity/branchbox-identity.json`, and removes the token. Re-running the installer never
overwrites these files.

If enrollment was accepted by the server but the process stopped before persisting the identity,
the consumed token cannot be recovered because the server stores only the credential hash. The
agent writes `identity/reprovision-required` and stops enrollment retries. Issue a new one-time
token in the cloud, stop the service, remove that marker and the stale token, then rerun the
installer with the new token. Never place a credential in `appsettings.json`.

## Deploying the application

Deploying an ABP application follows the same process as deploying any .NET or ASP.NET Core application. However, there are important considerations to keep in mind. For detailed guidance, refer to ABP's [deployment documentation](https://abp.io/docs/latest/Deployment/Index).

### How to deploy on Docker

The application provides the related `Dockerfiles` and `docker-compose` file with scripts. You can build the docker images and run them using docker-compose. The necessary database, DbMigrator, and the application will be running on docker with health checks in an isolated docker network.

#### Creating the Docker images

Navigate to [etc/build](./etc/build) folder and run the `build-images-locally.ps1` script. You can examine the script to set **image tag** for your images. It is `latest` by default.

This script also builds the React UI first and copies it into `wwwroot/app` (in the correct order — see [Building the React UI](#building-the-react-ui-app) above) before publishing and building the image, so the resulting image serves `/app` out of the box. It expects `restaurant-web-ui` as a sibling checkout by default; pass `-UiRepoPath <path>` to point elsewhere. `wwwroot/app/version.json` records which UI and backend commits went into the image.

#### Running the Docker images using Docker-Compose

Navigate to [etc/docker](./etc/docker) folder and run the `run-docker.ps1` script. The script will generate developer certificates (if it doesn't exist already) with `dotnet dev-certs` command to use HTTPS. Then, the script runs the provided docker-compose file on detached mode.

> Not: Developer certificate is only valid for **localhost** domain. If you want to deploy to a real DNS in a production environment, use LetsEncrypt or similar tools.

#### Stopping the Docker containers

Navigate to [etc/docker](./etc/docker) folder and run the `stop-docker.ps1` script. The script stops and removes the running containers.

### Additional resources

* [Architecture](docs/architecture.md) — hosts, modules, and dependency rules
* [Domain](docs/domain.md) — tenant, branch, box, and business rules
* [Branch box runbooks](etc/branchbox/) — installation, updates, fleet rollout, and certificates
* [ABP deployment documentation](https://abp.io/docs/latest/Deployment/Index)
