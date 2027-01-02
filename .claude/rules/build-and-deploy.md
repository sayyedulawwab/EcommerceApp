---
paths:
  - "**/*.csproj"
  - "Directory.Build.props"
  - "Directory.Packages.props"
  - "dotnet-tools.json"
  - "**/appsettings*.json"
  - "**/Dockerfile"
  - "**/*.Dockerfile"
  - "docker-compose*.yml"
  - "docker-compose.dcproj"
  - "infra.compose.yml"
  - ".env.example"
  - "deploy/**"
  - "azure-pipelines.yml"
  - ".azure-pipelines/**"
  - ".github/workflows/**"
  - "nginx/**"
  - "otel/**"
  - "loki/**"
  - "tempo/**"
  - "prometheus/**"
  - "grafana/**"
---

# Build, packages, configuration and deployment

Supporting folders: `deploy/` (deploy script, the API's compose file for the server, Traefik in `edge/`, one-time server scripts in `host/`, migration bundle Dockerfile), `.azure-pipelines/templates/` (build and deploy-stage templates), `nginx/` (local dev only), `otel/`, `loki/`, `tempo/`, `prometheus/`, `grafana/` (observability stack config), `docker-compose*.yml`, `infra.compose.yml`, `.env.example` (copied to the git-ignored `.env.dev` / `.env.prod`; never commit them).

Build and environment notes:

- `TreatWarningsAsErrors` is on solution-wide, so **NuGet audit warnings are errors too**, locally, in CI and in the Docker build. A package with a known vulnerability, even a transitive one, fails restore. Only NU1900 (vulnerability data couldn't be downloaded) stays a warning. There are no automatic package upgrades, so the audit is the signal. When it fails:
  1. Upgrade the package: change its `PackageVersion` in `Directory.Packages.props`. For a transitive package, add a `PackageVersion` for it; transitive pinning moves every project to that version. Or remove the package that pulls it in.
  2. Only when no fixed version exists yet, or an urgent fix can't wait for the upgrade to be tested, suppress that one advisory in `Directory.Packages.props` with `<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-..." />` and a comment saying why it's safe for now and when to remove it. Never turn the audit off or add NU1901-NU1904 to `WarningsNotAsErrors`.
  - `.github/workflows/package-audit.yml` restores `main` every week, so a new advisory shows up before the next build. It also restores the `series-part-*` tags, but only warns about them: they are snapshots of an article series, so don't upgrade, move or delete them.
- **Pin exact package versions** (no floating `10.0.*`). Keep ASP.NET Core / EF Core packages on the same patch version: `Microsoft.EntityFrameworkCore.Relational` is pinned in Infrastructure for this reason.
- `appsettings.json` holds only environment-agnostic settings (`Logging` levels and the shop's delivery fees, `Shop:DeliveryFees:{Market}`). A server changes a fee with `Shop__DeliveryFees__Bangladesh` or `Shop__DeliveryFees__International` on the API's container; the compose files pass neither, so add it under `environment`. The app refuses to start when a fee is missing, negative or has more than 2 decimals. Connection strings and OTLP endpoints (and the `Jwt` issuer and audience) live in `appsettings.Development.json` (Docker hostnames `database-postgres`, `cache-redis`, `otel-collector`). Anything running outside Development (Production, containers) must supply them as environment variables (`ConnectionStrings__Database`, `ConnectionStrings__Redis`, `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SecretKey`, `Otlp__*Endpoint`); `docker-compose.yml` does this from `.env.*` values, and compose fails fast if `JWT_SECRET_KEY` is unset. **`Jwt:SecretKey` is in no committed file**, and the app refuses to start without one of at least 32 bytes. Locally: `dotnet user-secrets set "Jwt:SecretKey" "$(openssl rand -base64 48)" --project Ecommerce.API` for `dotnet run`, or `JWT_SECRET_KEY` in `.env.dev` for Docker. Running with `dotnet run` on the host needs overrides pointing at `localhost` (and `--no-launch-profile` to control the URL).
- File storage is set by `Storage:Provider` (`Azure` or `S3`) with `Storage:Azure:*` or `Storage:S3:*`. Development points at Azurite (`appsettings.Development.json`), whose account key is Microsoft's public development key, not a secret. The server takes S3 from the optional `STORAGE_PROVIDER` and `S3_*` variables (`deploy/README.md`); without them staging and production run without storage. The deploy files set no `Storage:Azure:*`.
- Online payment is set by `SslCommerz:*` and `Payments:*` (README, "Online payment"), in no committed file. The server takes them from the optional `SSLCOMMERZ_*`, `SHOP_HOST` (the shop's address is `https://` plus it) and `ONLINE_MINIMUM_*` variables (`deploy/README.md`); `docker-compose.yml` passes none of them.
- `SampleData:SeedCatalog` is on in Development only; the server turns it on with the optional `SEED_SAMPLE_CATALOG` variable (`deploy/README.md`).
- Deployed environments get their values, secrets included, from the Azure DevOps variable groups `ecommerce-staging` and `ecommerce-production` (`deploy/README.md`), never from a file in the repo.
- Asp.Versioning 10.2+ adds analyzers (AV0016/AV0029/AV0030) that fail this build; the package is pinned at 10.0.0 until the OpenAPI setup is migrated.
- **Deployment** is described in `deploy/README.md`: GitHub Actions builds and tests pull requests (`main` requires it); after a merge, `azure-pipelines.yml` runs on the Azure DevOps agent on the server, builds the API and migration bundle images there (tagged with the run number, never pushed to a registry), deploys staging automatically and production when started by hand. `deploy/deploy.sh` runs the migrations, then a blue-green switch behind Traefik (`deploy/edge/`) with a health gate, a smoke test and automatic rollback. `deploy/host/` holds the one-time server scripts. Nothing connects to the server from outside. `GET /health` is anonymous and returns only `Healthy` (200), `Degraded` (200: Redis is down or doesn't answer within 2 s; the API serves from the database, slower) or `Unhealthy` (503: PostgreSQL is down); the compose healthcheck uses it, and the deploy smoke test accepts only `Healthy`. The migration bundle is built by `deploy/migrations.Dockerfile` from the `dotnet-ef` version pinned in `dotnet-tools.json` (keep it on the EF Core patch version).
