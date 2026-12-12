# Day 5 Task 4: Deploy with the Azure Developer CLI (azd)

Live URL: **https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io/**

Subscription and principal IDs are masked (`<subscription-id>`, `<principal-id>`).

## 1. `azure.yaml`

```yaml
# yaml-language-server: $schema=https://raw.githubusercontent.com/Azure/azure-dev/main/schemas/v1.0/azure.yaml.json

name: thinkschool-quotes
metadata:
    template: azd-init@1.40.2
services:
    quotes-api:
        project: QuotesApi
        host: containerapp
        language: dotnet
resources:
    quotes-api:
        type: host.containerapp
        port: 8080
```

-   `project: QuotesApi`: the .NET project to build (relative to `day-5/piece4`).
-   `host: containerapp`: deploy to Azure Container Apps.
-   `language: dotnet`: azd builds the image with the .NET SDK (no Dockerfile),
    using the `Container*` properties from Task 2 (Ubuntu chiseled-extra base).

Generated with `azd init` (Scan current directory) + `azd infra gen` (writes the
Bicep to `infra/`). Edited: project name, plus the Bicep changes in section 3.

## 2. `azd up` output

```
azd up

Provisioning and deploying (azd up)
Packaging overlaps with provisioning for faster execution.

  (!) Warning: Role assignment permissions at the target scopes were not verified
      The deployment-subscription check does not cover every target scope.
      Principal ID: <principal-id>
      Environment subscription: <subscription-id>
      Required permission: Microsoft.Authorization/roleAssignments/write

      Suggestion: Verify that your account has 'Microsoft.Authorization/roleAssignments/write' at the scopes of the role assignments.

  (!) Warning: Resource "sql-jjxtbxlsys4ei/AllowAllWindowsAzureIps" (Microsoft.Sql/servers/firewallRules) contains the reserved word "WINDOWS"
      Azure does not allow reserved words in resource names. The deployment will fail.
      • Reserved resource name errors

  2 warnings found.
? Proceed with deployment anyway? Yes

  You can view detailed progress in the Azure Portal:
  https://portal.azure.com/#view/HubsExtension/DeploymentDetailsBlade/~/overview/id/%2Fsubscriptions%2F<subscription-id>%2Fproviders%2FMicrosoft.Resources%2Fdeployments%2Fthinkschool-quotes-1796981063

  (✓) Done: Azure SQL Server: sql-jjxtbxlsys4ei (9.552s)
  (✓) Done: Log Analytics workspace: log-jjxtbxlsys4ei (21.859s)
  (✓) Done: Container Registry: crjjxtbxlsys4ei (11.742s)
  (✓) Done: Application Insights: appi-jjxtbxlsys4ei (1.053s)
  (✓) Done: Portal dashboard: dash-jjxtbxlsys4ei (2.862s)
  (✓) Done: Container App: quotes-api (16.684s)

  Service     Status        Duration
  ──────────  ────────────  ──────────
  ● quotes-api  Done          1m3s
  - Endpoint: https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io/


SUCCESS: Your application was provisioned and deployed to Azure in 3 minutes 16 seconds.
  Provisioning: 2 minutes 39 seconds
  Deploying:    1 minute 3 seconds
```

About the two warnings (azd's preflight checks):

| Warning | Verdict |
|---|---|
| Role assignment permissions not verified | azd couldn't confirm `roleAssignments/write` for every scope (the deployment reaches into a second resource group). The AcrPull assignment succeeded: the app pulled its image |
| `AllowAllWindowsAzureIps` contains "WINDOWS" | False positive. It's Azure SQL's documented name for the "Allow Azure services" rule (range 0.0.0.0–0.0.0.0). The deployment succeeded |

### First attempt: failed, and why

```
MaxNumberOfRegionalEnvironmentsInSubExceeded: The subscription '<subscription-id>' cannot have
more than 1 Container App Environments in Central India.
```

The generated Bicep creates its own Container Apps environment, but this
subscription allows one per region, and Task 3's `thinkschool-env` already uses
it. Fix: the Bicep references Task 3's environment as an `existing` resource
(read-only reference, never modified or deleted by azd) instead of creating one.
The URL shows it: the app's domain is Task 3's `defaultDomain`
(`wittysky-c3ed2bf4.centralindia.azurecontainerapps.io`).

## 3. What azd's generated Bicep was missing

The generated infrastructure had no database and no secrets, so the app would
crash on startup (it requires `ConnectionStrings:QuotesDb` and `Jwt:SigningKey`,
and runs EF Core migrations before listening). Added in `infra/`:

| Change | Why |
|---|---|
| Azure SQL server + `QuotesDb` (serverless, **free offer**, auto-pause when the allowance is used up) | The app needs a database; `/health` checks it |
| Firewall rule "Allow Azure services" | Lets the Container App reach SQL (broad; production: private endpoint) |
| `@secure()` parameters `sqlAdminPassword`, `jwtSigningKey` ← `azd env set` | Secrets never in git (`.azure/` is git-ignored) |
| Container App secrets `db-conn`, `jwt-key` + env vars `ConnectionStrings__QuotesDb`, `Jwt__SigningKey` via `secretRef` | Same `__` pattern as `docker run -e` in Task 2, stored encrypted |
| Probes: startup + liveness `/health/live`, readiness `/health` | Restart a dead process; stop traffic when the DB is unreachable; give migrations time to run |
| Min replicas 1 → **0**, max 10 → 3, HTTP scale rule (50 concurrent requests) | No idle cost, and no probes keeping the free database awake |
| Reuse `thinkschool-env` (`existing`) | 1 environment per region limit |

Resources created (resource group `rg-thinkschool-quotes`): Container Registry,
Azure SQL server + database, Log Analytics, Application Insights, dashboard,
user-assigned managed identity (pulls from the registry, no password), and the
Container App `quotes-api` inside `thinkschool-env` (resource group `thinkschool-rg`).

## 4. curl against the live URL

```
curl.exe -i https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io/health
HTTP/1.1 200 OK
content-type: text/plain
date: Fri, 11 Dec 2026 09:30:30 GMT
server: Kestrel
cache-control: no-store, no-cache
expires: Thu, 01 Jan 1970 00:00:00 GMT
pragma: no-cache
x-trace-id: 74988a734ae402371ef8fdfd4954972a
transfer-encoding: chunked

Healthy
```

```
curl.exe -i https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io/health/live
HTTP/1.1 200 OK
content-type: text/plain
x-trace-id: 9d46fe320f4b2bac51ee227da9808e05

Healthy
```

```
curl.exe -i "https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io/api/quotes?page=1&size=10"
HTTP/1.1 200 OK
content-type: application/json; charset=utf-8
x-trace-id: 5c05f89fe46bbccb12c63713b9a8d8db

[]
```

| Call | Result | Proves |
|---|---|---|
| `/health` | 200 `Healthy` | Running in Azure and connected to Azure SQL (migrations applied) |
| `/health/live` | 200 `Healthy` | Process alive |
| `/api/quotes?page=1&size=10` | 200 `[]` | HTTPS ingress → endpoint → EF Core → Azure SQL (new database, no seed data) |

`x-trace-id` is added by the app's own correlation middleware (Day 4): it's the
real app. Header names are lower case because the Container Apps ingress uses HTTP/2.
