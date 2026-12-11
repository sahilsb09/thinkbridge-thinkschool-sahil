# Day 5 -- Task 4: Deploy with the Azure Developer CLI (azd) + Bicep

## 1. What was the goal?

Go from code to a **live HTTPS URL** in Azure with one command:

```
azd init   →   azure.yaml + infra/main.bicep + infra/main.parameters.json
azd up     →   build the container, push it to Azure Container Registry,
               deploy to Container Apps, print the live URL
```

Then hit the live URL with the same curls that worked locally.

Deliverable: `azure.yaml` + the `azd up` output + the live URL + a curl to
`/health` returning 200.

Code lives in `day-5/piece4` (copy of `piece3`, without Task 3's `infra/` and
`evidence/`). **No app code changed**: only `azure.yaml` and `infra/`.

## 2. Result

| Item | Result |
|---|---|
| Live URL | `https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io/` |
| `/health` | **200 `Healthy`** (app + Azure SQL) |
| `/health/live` | 200 `Healthy` |
| `/api/quotes?page=1&size=10` | 200 `[]` |
| `azd up` | Provisioning 2 min 39 s + deploying 1 min 3 s (second run) |
| Environment | **Reused Task 3's `thinkschool-env`** (subscription limit, section 7) |

Evidence: `day-5/piece4/evidence/deployment.md`.

## 3. The key terms, simply

| Term | Meaning |
|---|---|
| **azd** (Azure Developer CLI) | A developer workflow tool: code → infrastructure → deployed app. Uses `az`-style auth but its **own login** (`azd auth login`) |
| **`azure.yaml`** | azd's project file: which services exist, where their code is, where they're hosted |
| **azd environment** | A named set of settings (subscription, location, secrets) in `.azure/<name>/.env`. Git-ignored. One app can have `dev`, `test`, `prod` environments |
| **Bicep** | Azure's infrastructure-as-code language. **Declarative**: describe the end state; Azure works out the steps |
| **ARM template** | The JSON format Azure actually deploys. Bicep compiles to it (`az bicep build`) |
| **Module** | A reusable Bicep file called from another (`module x 'file.bicep' = {...}`) |
| **AVM** (Azure Verified Modules) | Microsoft-maintained Bicep modules from a public registry (`br/public:avm/...`) |
| **`existing` resource** | A **reference** to a resource that already exists. Bicep reads it; never creates, changes or deletes it |
| **`@secure()` parameter** | A parameter whose value is never logged or shown in deployment history |
| **ACR** (Azure Container Registry) | A private image registry. Container Apps pull images from here |
| **Managed identity** | An Azure identity for the app itself: here it pulls from ACR without a password |

## 4. What azd does

### 4.1 The commands

| Command | Does |
|---|---|
| `azd init` | Scan the code (or start from a template) → `azure.yaml` |
| `azd infra gen` | Write the infrastructure azd would use to `infra/` (newer azd keeps it in memory by default) |
| `azd env new <name>` | Create an environment (`--location`) |
| `azd env set NAME value` | Store a setting or secret in the environment |
| `azd provision` | Deploy the Bicep (create/update Azure resources) |
| `azd package` | Build the service (here: container image with the .NET SDK) |
| `azd deploy` | Push the image to ACR and update the Container App (new revision) |
| **`azd up`** | **package + provision + deploy** (packaging overlaps with provisioning) |
| `azd show` | The app's endpoints and resources |
| `azd monitor` | Open App Insights / logs in the browser |
| `azd down --purge` | Delete everything azd created (+ purge soft-deleted resources) |
| `azd pipeline config` | Set up CI/CD (GitHub Actions or Azure DevOps) that runs azd |

### 4.2 How values flow

```
azd env set JWT_SIGNING_KEY ...         → .azure/thinkschool-quotes/.env   (git-ignored)
main.parameters.json  "${JWT_SIGNING_KEY}"    → Bicep parameter jwtSigningKey (@secure)
resources.bicep  secrets: [{ name: 'jwt-key', value: jwtSigningKey }]
                 env: [{ name: 'Jwt__SigningKey', secretRef: 'jwt-key' }]
                                              → the app reads Jwt:SigningKey
```

And back: Bicep **outputs** (`AZURE_CONTAINER_REGISTRY_ENDPOINT`, ...) are saved
into the azd environment, and the deploy step uses them (where to push).

### 4.3 How the image is built

-   `language: dotnet` + `host: containerapp` + no Dockerfile → azd uses the
    **.NET SDK container build**, the Task 2 way.
-   My csproj's `ContainerBaseImage` (**chiseled-extra**) is respected; azd sets
    its own registry, repository and tag for the push.
-   azd authenticates to ACR itself; the app pulls with its managed identity.

## 5. What `azd init` generated

`azure.yaml`:

```yaml
name: thinkschool-quotes        # I renamed it from "piece4" (the folder name)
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

`infra/`:

| File | Content |
|---|---|
| `main.bicep` | `targetScope = 'subscription'`; creates `rg-<env-name>`; calls `resources.bicep` |
| `main.parameters.json` | `${AZURE_ENV_NAME}`, `${AZURE_LOCATION}`, ... from the azd environment |
| `resources.bicep` | AVM modules: monitoring (Log Analytics + App Insights + dashboard), ACR (+ **AcrPull** role for the app's identity), Container Apps environment, user-assigned identity, the Container App |
| `modules/fetch-container-image.bicep` | On re-provision, keeps the currently deployed image, so infrastructure changes don't roll back the app |
| `abbreviations.json` | Naming prefixes (`cr`, `sql-`, `log-`, `appi-` ...) |

Generated Container App settings that were already right: target port **8080**,
**`APPLICATIONINSIGHTS_CONNECTION_STRING`** (my Day 4 code already reads it →
telemetry flows with no code change), `AZURE_CLIENT_ID` (for
`DefaultAzureCredential`), image pull via managed identity.

## 6. What I added to the Bicep (and why)

Generated infrastructure = the app only. My app **won't start without a
database** and returns `Healthy` only if the database is reachable.

| Addition | Why |
|---|---|
| **Azure SQL server** (TLS 1.2+) + **`QuotesDb`** | The app's database in Azure (local SQL Server isn't reachable from Azure) |
| Serverless `GP_S_Gen5`, **`useFreeLimit: true`**, **`freeLimitExhaustionBehavior: 'AutoPause'`**, 32 GB | Free monthly allowance; pauses instead of billing when used up |
| Firewall rule `AllowAllWindowsAzureIps` (0.0.0.0) | Container App → SQL. Broad (any Azure client may try; password still needed). Production: private endpoint + own VNet |
| `@secure()` params `sqlAdminPassword`, `jwtSigningKey` | From `azd env set`, never in git |
| Secrets `db-conn`, `jwt-key` + `secretRef` env vars | Encrypted in the app's config; same `__` names as `docker run -e` |
| Connection string `Connection Timeout=60` | A paused serverless database can take ~1 minute to resume |
| **Probes**: startup (10 s + 10 × 15 s) and liveness → `/health/live`; readiness → `/health` | Kestrel listens only after migrations; liveness never touches the DB (Task 2) |
| **Min replicas 0**, max 3, HTTP rule 50 concurrent | Idle = free; no probes hitting the DB, so the free database can pause |
| Reuse `thinkschool-env` with **`existing`** | Section 7 |

Generating the secrets without ever seeing them:

```powershell
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$jwtBytes = New-Object byte[] 32; $rng.GetBytes($jwtBytes)
azd env set JWT_SIGNING_KEY ([Convert]::ToBase64String($jwtBytes))
$pwBytes = New-Object byte[] 24; $rng.GetBytes($pwBytes)
azd env set AZURE_SQL_ADMIN_PASSWORD ([Convert]::ToBase64String($pwBytes) + 'Aa1!')
```

-   `RandomNumberGenerator` = cryptographically secure (unlike `Get-Random`).
-   `Aa1!` guarantees Azure SQL's complexity rule; Base64 never contains `;`
    (which would break a connection string).

**Deliberately not added:** EF Core `EnableRetryOnFailure()`. It's the usual
fix for Azure SQL's transient errors, but `RefreshTokenService` uses
`BeginTransactionAsync`, and a retrying execution strategy **throws** with
user-initiated transactions unless that code is wrapped in
`CreateExecutionStrategy().ExecuteAsync(...)`. App change + tests: a follow-up.

## 7. The first `azd up` failed: one environment per region

```
MaxNumberOfRegionalEnvironmentsInSubExceeded: The subscription ... cannot have
more than 1 Container App Environments in Central India.
```

-   azd's Bicep creates its own environment; Task 3's `thinkschool-env` already
    used the subscription's one slot in Central India.
-   Caught in **preflight validation**: Azure rejected the environment before
    creating it. Everything before it (ACR, SQL server, monitoring) was created.
-   Options: delete Task 3's environment, use another region, ask for more quota,
    or **reuse it**. I reused it, so Task 3's evidence stays valid:

```bicep
resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2024-03-01' existing = {
  name: containerAppsEnvironmentName                          // 'thinkschool-env'
  scope: resourceGroup(containerAppsEnvironmentResourceGroup) // 'thinkschool-rg'
}
...
environmentResourceId: containerAppsEnvironment.id
```

-   A Container App can use an environment in **another resource group** (same
    subscription and region).
-   The live URL ends in Task 3's `defaultDomain`. That proves it.
-   `azd down` deletes only `rg-thinkschool-quotes`; the environment stays.
-   Side effect: the app's **console logs** go to the environment's Log
    Analytics workspace (Task 3's); App Insights telemetry still goes to azd's
    App Insights via the connection string.
-   Re-running `azd up` after the fix was safe: Bicep deployments are
    **idempotent**, so existing resources were left as they were and only the
    missing ones were created.

## 8. Bicep concepts for interviews

### 8.1 Basics

```bicep
targetScope = 'subscription'            // or resourceGroup (default), managementGroup, tenant

@secure()
param sqlAdminPassword string           // parameter: input
param location string = 'centralindia'  // with a default: azd won't prompt

var sqlAdminLogin = 'quotesadmin'       // variable: computed value

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {   // type@apiVersion
  name: 'sql-${resourceToken}'          // string interpolation
  location: location
  properties: { ... }
}

resource db 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer                     // child resource
  name: 'QuotesDb'
}

module resources 'resources.bicep' = { scope: rg, params: { ... } }  // another file

output AZURE_SQL_SERVER_NAME string = sqlServer.name                  // result
```

| Concept | Meaning |
|---|---|
| **Declarative** | Describe *what* should exist; Azure works out create vs update |
| **Idempotent** | Deploying the same template twice gives the same result |
| **Incremental mode** (default) | Resources removed from the template are **not** deleted in Azure |
| **Implicit dependencies** | Referencing `sqlServer.properties...` makes Bicep deploy the server first |
| **`existing`** | Reference a resource without managing it (`scope:` for another resource group) |
| **`uniqueString(...)`** | Deterministic hash → globally unique names that stay stable across deployments |
| **`loadJsonContent`** | Read a JSON file at compile time (`abbreviations.json`) |
| **Outputs** | Values returned after deployment (azd saves them as env values) |
| **`@secure()`** | Not logged, not in deployment history. **Never output a secure value** |
| **What-if** | `az deployment sub what-if` / `azd provision --preview`: show changes without making them |
| **Linter** | `az bicep build` warnings such as `no-unused-params` |
| **Registries** | `br/public:avm/...`: modules downloaded from a Bicep registry |

### 8.2 Bicep vs ARM vs Terraform

| | Bicep | ARM JSON | Terraform |
|---|---|---|---|
| Language | Concise DSL | Verbose JSON | HCL |
| Clouds | Azure only | Azure only | Multi-cloud |
| State | **None**: Azure is the state | None | **State file** to store and protect |
| New Azure features | Day one | Day one | When the provider adds them |
| Relation | Compiles to ARM | What Azure runs | Calls Azure APIs |

### 8.3 Infrastructure as code: why

-   **Repeatable:** same template → same environment (dev = test = prod).
-   **Reviewable:** infrastructure changes go through pull requests.
-   **Versioned:** roll back infrastructure like code.
-   **Documented:** the template *is* the documentation of what exists.
-   Compare: Task 3 = imperative CLI commands (a script of steps); Task 4 =
    declarative Bicep (the desired end state).

## 9. Deployment concepts for interviews

### 9.1 What happens on `azd deploy`

1.  Build the image (SDK container build).
2.  Push to ACR with a unique tag.
3.  Update the Container App's image → **new revision**.
4.  Single revision mode: the new revision gets traffic once its **startup and
    readiness probes pass**; the old one is then deactivated → zero downtime.
5.  If the new revision never becomes healthy, the old one keeps serving.

### 9.2 Secrets: options from simple to best

| Option | Where the secret lives | Notes |
|---|---|---|
| Container App secret (this task) | In ACA's config, encrypted | Value passed at deploy time from azd's env |
| Key Vault reference | Key Vault; ACA reads it with the managed identity | One source of truth, rotation, audit |
| **No secret at all** | (none) | Managed identity → Azure SQL with Entra auth (`Authentication=Active Directory Default`). Best: nothing to leak or rotate |

### 9.3 Passwordless image pull

-   The Bicep gives the app's **user-assigned managed identity** the **AcrPull**
    role on the registry.
-   `registries: [{ server: <acr>, identity: <identity id> }]`: the app pulls
    with that identity. No registry password stored anywhere.

### 9.4 Scale to zero and the serverless database together

| | Effect |
|---|---|
| Replica running | Readiness probe calls `/health` every 30 s → database stays awake |
| Idle ~5 min | Replicas scale to 0 → no probes |
| Idle 60 min | Database auto-pauses → no vCore usage |
| Next request | Replica starts → migrations → database resumes (~1 min) → **slow first request** (maybe one failed start that ACA retries) |

Min replicas **1** would give no cold start, but continuous cost and a database
that never pauses (the free allowance would run out in days).

### 9.5 azd vs other ways to deploy

| Tool | When |
|---|---|
| **azd** | Developer loop: code + infra + deploy in one tool; templates; `azd pipeline config` for CI/CD |
| `az containerapp up` | Quick one-off deploy of one app |
| `az containerapp create/update` | Fine-grained, scripted (Task 3 style) |
| Bicep/Terraform in CI + `az`/GitHub Actions | Production pipelines with approvals and environments |
| Portal | Learning, exploring. Not repeatable |

## 10. Gotchas from doing it

| What I saw | Cause | Fix / lesson |
|---|---|---|
| Task says `brew install azd` | That's macOS | Windows: `winget install microsoft.azd` |
| `azd` not recognized after installing | VS Code terminals keep the PATH from when VS Code started | Refresh `$env:Path` in the terminal, or restart VS Code |
| `azd init` picked `piece7/QuotesApi` | Ran in the repo root (new terminal started in `C:\Thinkschool`) | Delete `azure.yaml`/`next-steps.md`; `cd day-5\piece4`; check `Get-Location` |
| Option named "Scan current directory" | Newer azd's name for "Use code in current directory" | Same thing |
| No `infra/` after `azd init` | Newer azd keeps infrastructure in memory | `azd infra gen` writes it to disk |
| `no-unused-params` warnings | azd's generated `principalId`/`principalType` | Harmless linter warnings |
| `MaxNumberOfRegionalEnvironmentsInSubExceeded` | 1 environment per region in this subscription | Reuse Task 3's with `existing` |
| Warning: `AllowAllWindowsAzureIps` contains "WINDOWS" | azd preflight false positive: it's Azure SQL's documented rule name | Proceed. (In CI there's nobody to answer "Yes": rename the rule if this runs unattended) |
| Warning: role assignment permissions not verified | Preflight can't check every scope | AcrPull assignment worked |
| Subscription ID in error messages and portal links | azd prints it | Mask before publishing |
| `HealthyHTTP/1.1 200 OK` on one line | Health body has no trailing newline | Display only |
| Lower-case response headers | Ingress uses HTTP/2 | Normal |

## 11. What would break this?

| If someone... | What happens |
|---|---|
| Commits `.azure/` | Secrets (SQL password, JWT key) in git history |
| Deletes `thinkschool-rg` | The app loses its environment |
| Removes the `existing` reference and lets azd create an environment | Fails again: 1 environment per region |
| Sets readiness to `/health/live` | Traffic sent to replicas that can't reach the DB |
| Adds the DB check to liveness | DB pause or outage → replicas restarted in a loop |
| Sets min replicas to 1 | Ongoing cost; free DB allowance used up in days, then the DB pauses |
| Removes the firewall rule | App can't reach SQL → startup migration fails → replica never ready |
| Adds `EnableRetryOnFailure` without changing `RefreshTokenService` | Refresh-token rotation throws (manual transaction + retrying strategy) |
| Outputs a `@secure()` value | Secret visible in deployment history |
| Forgets `azd down` | ACR (~$5/month) keeps billing |

## 12. Quick questions to test myself

-   **What does `azd up` do?** Package (build the image) + provision (Bicep) +
    deploy (push to ACR, new Container App revision).
-   **Where do azd secrets live?** `.azure/<env>/.env`: git-ignored, local only.
-   **How does a secret get from azd into the app?** `azd env set` →
    `main.parameters.json ${...}` → `@secure()` param → ACA secret → env var
    `secretRef` → .NET configuration.
-   **Bicep vs Terraform?** Bicep: Azure-only, no state file, compiles to ARM.
    Terraform: multi-cloud, keeps state.
-   **What does `existing` do?** References a resource without managing it.
-   **Why didn't removing a resource from Bicep delete it?** Incremental mode.
-   **Why is the deploy zero-downtime?** New revision gets traffic only after its
    probes pass; the old one serves until then.
-   **How does the app pull from ACR without a password?** Managed identity +
    AcrPull role.
-   **Why min replicas 0 here?** No idle cost and the serverless DB can pause;
    trade-off: cold start.
-   **Why `Connection Timeout=60`?** Paused serverless DB takes up to ~1 min to resume.
-   **Why not `EnableRetryOnFailure` yet?** Conflicts with the manual transaction
    in `RefreshTokenService`.
-   **What's the most secure way for the app to reach Azure SQL?** Managed
    identity with Entra authentication: no password at all.

## 13. Producing the evidence myself (step by step)

```powershell
winget install microsoft.azd                      # then a new terminal / restart VS Code
azd auth login
cd C:\Thinkschool\day-5\piece4
azd init                                          # Scan current directory → Confirm
azd infra gen                                     # write infra/ to disk
az bicep build --file infra/main.bicep --stdout | Out-Null    # compile check
azd env new thinkschool-quotes --location centralindia
# secrets: see section 6
azd up
curl.exe -i https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io/health
```

## 14. Cost and cleanup

| Resource | Cost |
|---|---|
| Container Registry (Basic) | ~$5/month, billed daily even when idle: **the main cost** |
| Container App (Consumption, min 0) | Within the monthly free grant |
| Azure SQL (free offer) | Free; auto-pauses when the allowance runs out |
| Log Analytics / App Insights | First 5 GB/month free |

After the submission is reviewed:

```powershell
azd down --purge          # deletes rg-thinkschool-quotes (app, ACR, SQL, monitoring)
```

Task 3's `thinkschool-env` is **not** touched by `azd down` (it's only
referenced). Delete it at the end of Day 5: `az group delete -n thinkschool-rg`.
