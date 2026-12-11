# Day 5 -- Task 3: Azure Container Apps -- Resource Group and Environment

## 1. What was the goal?

Prepare the place where the Task 2 container image will run in Azure:

1.  A **resource group**: `az group create -n thinkschool-rg -l centralindia`
2.  A **Container Apps environment**:
    `az containerapp env create -n thinkschool-env -g thinkschool-rg -l centralindia`
3.  **Read the docs** for `az containerapp create`: `--ingress`, `--target-port`,
    `--scale-rule-*`.

Deliverable: the `az` commands + the JSON of `az containerapp env show`.

No app code changed. `day-5/piece3` is a copy of `piece2` (kept as a full copy,
like every piece), plus:
-   `infra/create-environment.ps1`: the commands, as a script
-   `evidence/environment.md`: the outputs (subscription ID and email masked)

## 2. Result

| Item | Result |
|---|---|
| Resource group | `thinkschool-rg`, Central India, `Succeeded` |
| Environment | `thinkschool-env`, `Succeeded`, `WorkloadProfiles` / `Consumption` |
| Default domain | `wittysky-c3ed2bf4.centralindia.azurecontainerapps.io` |
| Static IP | `20.204.228.22` |
| Logs | Auto-created Log Analytics workspace |
| Apps | None yet (next task) |

## 3. The key terms, simply

| Term | Meaning |
|---|---|
| **Azure Container Apps (ACA)** | Azure runs your containers: no servers, no Kubernetes to manage, autoscaling built in |
| **Resource group** | A folder for related resources. Delete it and everything inside is deleted |
| **Resource provider** | The Azure service behind a resource type (`Microsoft.App`). Must be **registered** once per subscription |
| **Environment** | The shared boundary for apps: one network, one log destination. Like a building; apps are the flats |
| **Container app** | One deployment of one image, with its settings and scale rules |
| **Revision** | An **immutable snapshot** of an app's image + configuration. Changing either creates a new one |
| **Replica** | One running copy (container instance) of a revision |
| **Ingress** | How traffic gets in: `external` (internet) or `internal` (only the environment) |
| **Target port** | The port inside the container that ingress sends traffic to (8080 for my image) |
| **Scale rule** | When to add replicas: HTTP concurrency, CPU, memory, queue length, events |
| **Scale to zero** | 0 replicas when idle: no cost, but the first request waits for a cold start |
| **Workload profile** | The compute type: **Consumption** (serverless) or **Dedicated** (fixed VMs, GPUs) |

## 4. What I ran, and why each step

### 4.1 Prerequisites

```powershell
az extension add --name containerapp --upgrade
az provider register --namespace Microsoft.App
az provider register --namespace Microsoft.OperationalInsights
```

-   **Extension:** `az containerapp` isn't in the core CLI; it's an add-on.
    I got **`1.3.0b6`** (preview): `--allow-preview false` found **no stable
    version compatible with my CLI**. Fine for this task; recorded in the evidence.
-   **Providers:** a new subscription has to register each service before using
    it. Registration happens in the background:
    `az provider show -n Microsoft.App --query registrationState -o tsv` went
    from `Registering` to `Registered` in about a minute.
    `Microsoft.OperationalInsights` was already registered (Day 4's App Insights).

### 4.2 Resource group

```powershell
az group create -n thinkschool-rg -l centralindia
```

-   Free and instant. `provisioningState: Succeeded`.
-   The location is where the group's metadata lives and the default region
    for its resources. Central India is close to me = lower latency.
-   **Cleanup at the end:** `az group delete -n thinkschool-rg` removes the
    environment and the workspace with it.

### 4.3 Environment

```powershell
az containerapp env create -n thinkschool-env -g thinkschool-rg -l centralindia
```

Took several minutes. One command created:

1.  **Log Analytics workspace** (no workspace given → auto-created, in the same
    resource group). Container console output (my Serilog lines) lands here.
2.  **Networking**: an Azure-managed virtual network, a static public IP and a
    default domain.
3.  **Hosting platform**: managed Kubernetes with **KEDA** (autoscaling),
    **Envoy** (ingress) and optional **Dapr**. All hidden from me.
4.  The **Consumption** workload profile.

### 4.4 Reading the JSON (`az containerapp env show`)

| Field | My value | What I learned |
|---|---|---|
| `defaultDomain` | `wittysky-c3ed2bf4…azurecontainerapps.io` | My API will be `https://<app>.<defaultDomain>` |
| `staticIp` | `20.204.228.22` | One public IP for the environment; Envoy routes by hostname |
| `appLogsConfiguration` | `log-analytics`, `customerId` = workspace ID | `sharedKey: null`: Azure doesn't echo secrets back |
| `kedaConfiguration` | `2.20.2` | The engine behind scale rules |
| `daprConfiguration` | `1.16.4-msft.15` | Optional microservice sidecar |
| `peerAuthentication.mtls` | `false` | App-to-app traffic isn't mTLS by default; can be turned on |
| `appInsightsConfiguration`, `openTelemetryConfiguration` | `null` | Platform-level telemetry is off. Not needed: my app exports its own (Day 4) |
| `vnetConfiguration` | `null` | Azure-managed network. **Own VNet = creation-time only** |
| `zoneRedundant` | `false` | One availability zone. **Creation-time only** too |
| `customDomainVerificationId` | A hash | Goes in a DNS TXT record to prove I own a custom domain |

**Masking:** the subscription ID appears in `id` **and** in
`eventStreamEndpoint`. Easy to miss the second one. Not a password, but no
reason to publish it.

## 5. `az containerapp create`: the flags (read, not run yet)

| Flag | For my app | Meaning |
|---|---|---|
| `--environment` | `thinkschool-env` | Which environment it joins |
| `--image` | `<acr>.azurecr.io/quotes-api:0.1.0` | Must be in a **registry**, not local Docker |
| `--registry-server` + `--registry-identity system` | | Pull the image with the app's **managed identity**: no password |
| `--ingress external` | | Public HTTPS URL. `internal` = environment only |
| `--target-port 8080` | | Must match what the container listens on (Task 2: `8080/tcp`) |
| `--cpu 0.5 --memory 1.0Gi` | | Per replica. CPU 0.25–2.0, memory 0.5–4.0Gi, in fixed 1:2 pairs on Consumption |
| `--min-replicas 0 --max-replicas 3` | | Scale to zero; cap cost |
| `--scale-rule-name/-type http/-http-concurrency 50` | | Add a replica per ~50 concurrent requests. Type defaults to `http` |
| `--secrets name=value` | `db-conn`, `jwt-key` | Stored encrypted in the app's config, not shown by `show` |
| `--env-vars X=secretref:name` | `ConnectionStrings__QuotesDb=secretref:db-conn` | Env var whose value comes from a secret. Same `__` rule as `docker run -e` |
| `--revisions-mode single\|multiple` | `single` | One active revision, or several for traffic splitting |
| `--query properties.configuration.ingress.fqdn` | | Prints just the app's URL after creation |

Other things the help showed:
-   **Queue-based scaling:** `--scale-rule-type azure-queue` +
    `--scale-rule-metadata queueLength=5 ...` + `--scale-rule-auth` (or
    `--scale-rule-identity`, preview).
-   **Build from source:** `--source .` / `--repo <github-url>`. Not needed: the
    SDK builds my image.
-   **Health probes aren't flags.** They need a YAML file (`--yaml`) or the portal.

## 6. Azure Container Apps concepts for interviews

### 6.1 The hierarchy

```
Subscription
└── Resource group (thinkschool-rg)
    ├── Log Analytics workspace
    └── Container Apps environment (thinkschool-env)   ← network + logs boundary
        └── Container app (quotes-api)                 ← one image + config + scale rules
            ├── Revision quotes-api--v1  (immutable)   ← traffic weight %
            │   ├── Replica 1                          ← running container(s)
            │   └── Replica 2
            └── Revision quotes-api--v2
```

-   A replica can hold **several containers**: the app plus **sidecars**
    (e.g. Dapr, a log shipper), sharing network and storage.
-   **Init containers** run to completion before the app starts (e.g. migrations).

### 6.2 Revisions and deployment strategies

-   Changing **revision-scope** settings (image, env vars, CPU/memory, scale
    rules) creates a **new revision**.
-   Changing **application-scope** settings (secrets, ingress, registries)
    doesn't. Note: after changing a secret, restart or create a revision so
    replicas pick up the new value.
-   **Single mode:** the new revision gets 100% of traffic once it's healthy, then
    the old one is deactivated. Zero-downtime rolling update.
-   **Multiple mode:** several active revisions with **traffic weights**:
    -   **Blue-green:** deploy v2 at 0%, test it on its own revision URL or a
        **label** URL, then switch 100%.
    -   **Canary:** 90/10 → 50/50 → 0/100 while watching errors.
    -   **Rollback:** move traffic back to the old revision. No rebuild.
    -   `az containerapp ingress traffic set --revision-weight <rev1>=90 <rev2>=10`

### 6.3 Scaling (KEDA)

| Rule type | Scales on |
|---|---|
| HTTP | Concurrent HTTP requests per replica |
| TCP | Concurrent TCP connections |
| CPU / Memory | Utilisation % (can't scale to zero) |
| Custom (KEDA scalers) | Queue length (Service Bus, Storage queue), Kafka lag, cron... |

-   **Scale to zero** works with HTTP and event rules, not CPU/memory.
-   **Cold start:** the first request after zero waits for a replica to start
    (image pull + app startup + my DB migrations). Use `--min-replicas 1` for
    latency-sensitive APIs. (Same lesson as Task 1's 0.22 s cold trace.)
-   Max replicas = **cost ceiling** and protection for downstream systems
    (database connection limits).

### 6.4 Networking

-   **External ingress:** public HTTPS on `<app>.<defaultDomain>`, with a free
    managed TLS certificate. HTTP → HTTPS redirect available.
-   **Internal ingress:** only apps in the same environment can call it:
    `https://<app>.internal.<defaultDomain>`.
-   Apps in an environment can call each other **by app name**.
-   **Own VNet** (chosen at creation): needed to reach private resources (a
    private SQL endpoint, on-premises) or to make the whole environment internal.
-   **Custom domains:** add a CNAME + the TXT verification ID, then bind a
    certificate (managed or your own).

### 6.5 Secrets, identity and configuration

| Approach | How | When |
|---|---|---|
| Container Apps **secret** | `--secrets name=value`, used via `secretref:` | Simple; value stored in ACA |
| **Key Vault reference** | Secret points at a Key Vault secret URL, read with a managed identity | Production: one source of truth, rotation, audit |
| Plain env var | `--env-vars NAME=value` | Non-secret settings only |

-   **Managed identity** (system- or user-assigned): the app's own Azure
    identity. Used to pull from ACR, read Key Vault, reach Azure SQL. No
    passwords anywhere. My Day 4 `DefaultAzureCredential` picks it up
    automatically.
-   Same 12-factor rule as Task 2: **one image, config from the environment**.

### 6.6 Health probes

| Probe | My endpoint | On failure |
|---|---|---|
| Startup | `/health/live` | Keep waiting (other probes paused) |
| Liveness | `/health/live` | **Restart** the replica |
| Readiness | `/health` | **Stop sending traffic** to it |

Configured in YAML or the portal, not with `create` flags. Never put the
database in liveness (Task 2).

### 6.7 Observability

-   **Console logs** → Log Analytics table `ContainerAppConsoleLogs_CL`
    (whatever the container writes to stdout/stderr: my Serilog lines).
-   **System logs** → `ContainerAppSystemLogs_CL` (image pulls, probe failures,
    restarts, scaling events). The first place to look when an app won't start.
-   **Live:** `az containerapp logs show -n <app> -g <rg> --follow`.
-   **Metrics:** requests, replicas, CPU, memory in Azure Monitor.
-   App-level traces and logs still go to **App Insights** through my Day 4
    OpenTelemetry setup, with the same KQL.

### 6.8 Jobs

**Container Apps Jobs** run a container to **completion** instead of serving
traffic: manual, scheduled (cron), or event-driven (queue messages). Good for
migrations, batch processing and nightly reports.

### 6.9 Pricing (Consumption)

-   Billed per **vCPU-second** and **GiB-second** while replicas run, plus per
    request.
-   **Monthly free grant per subscription:** 180,000 vCPU-seconds, 360,000
    GiB-seconds, 2 million requests.
-   **Environment with no apps / apps scaled to zero: nothing** for compute.
-   Log Analytics bills by data ingested (first 5 GB/month free).
-   Dedicated workload profiles: billed per node, whether busy or not.

### 6.10 Choosing a service

| Service | Best for | Not for |
|---|---|---|
| **Container Apps** | Containerised APIs, microservices, event-driven workers; scale to zero | Full Kubernetes API control |
| **App Service** | Classic web apps and APIs; simplest hosting, deployment slots | Scale to zero, event scaling |
| **AKS** | Full Kubernetes: custom operators, service mesh, total control | Teams that don't want to run Kubernetes |
| **Functions** | Small event-triggered functions | Long-running APIs with their own hosting model |
| **Container Instances** | One-off containers, no orchestration | Autoscaling, ingress, revisions |

ACA sits between App Service (simple) and AKS (full control): Kubernetes power
without managing Kubernetes.

## 7. Gotchas from doing it

| What I saw | Cause | Fix / lesson |
|---|---|---|
| `containerapp 1.3.0b6` (preview) installed | CLI allows preview extensions | `--allow-preview false` found no stable version for my CLI: kept the preview, noted it in the evidence |
| `Registering is still on-going` | Provider registration is asynchronous | Repeat `az provider show ... registrationState` until `Registered` |
| `register` for OperationalInsights printed nothing | Already registered (Day 4) | Nothing to do |
| `env create` took minutes | It builds network + platform + workspace | Don't press Ctrl+C |
| `The '<' operator is reserved for future use` | Ran the example `create` with `<placeholders>`; PowerShell reads `<` as redirection | Nothing was created (parse error before `az` ran). Placeholders mean "put your value here" |
| Subscription ID still visible after masking `id` | It's also inside `eventStreamEndpoint` | Search the whole JSON before publishing |
| `--help` output wrapped strangely | Narrow column layout in the terminal | Read the online docs page instead |

## 8. What would break this?

| If someone... | What happens |
|---|---|
| Deletes `thinkschool-rg` | Environment, workspace and every app gone |
| Creates the environment before `Microsoft.App` is registered | Error: subscription not registered for the namespace |
| Needs a private database later | Needs an own-VNet environment: **recreate** it (VNet is creation-time only) |
| Needs zone redundancy later | Same: creation-time only |
| Uses `--target-port 80` for my image | Ingress can't reach the app (it listens on 8080): requests fail, probes fail |
| Uses `--image quotes-api:0.1.0` (no registry) | ACA can't pull from my PC's Docker |
| Puts the connection string in `--env-vars` directly | Visible in plain text in the app's configuration |
| Leaves resources running after Day 5 | Log Analytics keeps a small cost; apps may cost if not scaled to zero |

## 9. Quick questions to test myself

-   **Environment vs app?** Environment = shared network + logs boundary; app =
    one image + config + scale rules inside it.
-   **What's a revision, and when is one created?** An immutable snapshot;
    created when revision-scope settings (image, env vars, resources, scale)
    change.
-   **Single vs multiple revision mode?** Single = rolling replace;
    multiple = several active revisions with traffic weights (blue-green, canary).
-   **Why `--target-port 8080`?** The .NET image listens on 8080; ingress must
    forward there.
-   **`external` vs `internal` ingress?** Internet vs only inside the environment.
-   **`--secrets` vs `--env-vars`?** Secrets are stored encrypted and referenced
    with `secretref:`; plain env vars are visible.
-   **What does scale to zero cost me?** Nothing while idle, plus a cold start on
    the next request.
-   **Which settings must be decided when the environment is created?** Own VNet
    and zone redundancy.
-   **Where do container logs go?** Log Analytics:
    `ContainerAppConsoleLogs_CL` (app output), `ContainerAppSystemLogs_CL`
    (platform events).
-   **Why register a provider?** Subscriptions must opt in to each service's
    resource types once.
-   **ACA vs App Service vs AKS?** ACA = serverless containers with
    Kubernetes-style features; App Service = simplest web hosting; AKS = full
    Kubernetes control.
-   **How does the app pull from a private registry without a password?**
    `--registry-identity system`: the app's managed identity gets `AcrPull`.

## 10. What's next (the next task)

To actually run `quotes-api` in `thinkschool-env`:

1.  **Push the image to a registry:** Azure Container Registry, e.g.
    `dotnet publish ... /t:PublishContainer -p ContainerRegistry=<acr>.azurecr.io`.
2.  **A database Azure can reach:** Azure SQL (my local SQL Server isn't
    reachable from Azure).
3.  **Secrets:** connection string and JWT key as ACA secrets or Key Vault
    references.
4.  `az containerapp create` with the flags from section 5, then probes in YAML.
5.  Call `https://quotes-api.<defaultDomain>/health`.

## 11. Cleanup

```powershell
az group delete -n thinkschool-rg
```

Deletes the environment and the workspace. Only once Day 5 no longer needs them.
