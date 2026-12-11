# Day 5 -- Task 2: Container Image with the .NET 10 SDK (No Dockerfile)

## 1. What was the goal?

Package the API as a **container image** using only the .NET SDK:

```
dotnet publish --os linux --arch x64 /t:PublishContainer
```

No Dockerfile, no `FROM`, no multi-stage build. Configure it in `QuotesApi.csproj`
(name, tag, base image), run it with `docker run -p 8080:8080`, call `/health`,
and **confirm it's the real app**.

Why: this image is what **Azure Container Apps** will run later.

Deliverable: csproj container properties + `docker run` output + `curl` to a health
endpoint + GitHub link.

Code lives in `day-5/piece2` (copy of `day-5/piece1`). CI now points there.

## 2. Result

| Item | Result |
|---|---|
| Image | `quotes-api:0.1.0`, 92.5 MB compressed, 317 MB on disk |
| Base image | `aspnet:10.0-noble-chiseled-extra` (**not** Alpine, see section 6) |
| Runs as | User `1654` (the non-root `app` user) |
| Port | 8080 |
| `/health` | 200 `Healthy` (app + database) |
| `/health/live` | 200 `Healthy` (process only) |
| `/api/quotes?page=1&size=10` | 200 `[]` (full path to SQL Server works) |
| Tests | 190 pass (3 new health tests) |
| CI | New step builds the container image on every push |

Evidence: `day-5/piece2/evidence/container.md`.

## 3. What I changed

### 3.1 Health checks (`Program.cs`)

```csharp
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database");

app.MapHealthChecks("/health");                     // all checks, DB included
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false                          // runs no checks
});
```

-   `AddDbContextCheck` comes from the package
    `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`. I pinned
    **10.0.15** to match the EF Core packages. 11.x is for .NET 11, and 10.0.16
    would have mixed EF Core patch versions.
-   The DB check only **opens a connection**. It doesn't query any tables.
-   Responses: 200 `Healthy` or **503** `Unhealthy`, with `Cache-Control: no-store`
    so no proxy caches a stale answer.
-   No token needed: platforms call health endpoints without credentials.

**Why two endpoints?**

| Endpoint | Question it answers | Used by |
|---|---|---|
| `/health/live` (liveness) | "Is the process alive?" | Platform: **restarts** the container if it fails |
| `/health` (readiness-style) | "Can I do real work, with the DB connected?" | Platform: **stops sending traffic** if it fails; humans with curl |

If liveness checked the database, a short DB outage would make the platform
**restart healthy containers**, which makes the outage worse.

New test: delete the database after startup; `/health` must be 503 and
`/health/live` must still be 200.

### 3.2 Container properties (`QuotesApi.csproj`)

```xml
<PropertyGroup>
  <ContainerRepository>quotes-api</ContainerRepository>
  <ContainerImageTag>0.1.0</ContainerImageTag>
  <ContainerBaseImage>mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra</ContainerBaseImage>
</PropertyGroup>
```

-   **`ContainerRepository`**, not `ContainerImageName`: the old name is
    deprecated since .NET 8.
-   XML comments can't contain `--`, so command-line flags can't go in a csproj
    comment as written.

### 3.3 CI

-   Working directory → `day-5/piece2`.
-   New step **Build container image**: runs `PublishContainer`, then
    `docker image inspect` (fails the job if the image doesn't exist).

## 4. How the SDK builds an image without a Dockerfile

`/t:PublishContainer` does, in order:

1.  `dotnet publish` for the chosen OS/architecture (`--os linux --arch x64` = RID
    `linux-x64`).
2.  Downloads the **base image** (`ContainerBaseImage`).
3.  Adds your publish output as a **new layer** in `/app`.
4.  Writes the image **config**: entrypoint (`/app/QuotesApi`), working directory,
    environment variables, labels.
5.  Loads it into the local Docker (or pushes it to a registry, section 9).

What comes **from the base image**, with nothing written by me:

| Setting | Value | Dockerfile equivalent I didn't need |
|---|---|---|
| Port | `ASPNETCORE_HTTP_PORTS=8080` | `EXPOSE 8080` + `ENV` |
| User | `app` (UID **1654**), non-root | `USER app` |
| Runtime | ASP.NET Core 10 | `FROM mcr.microsoft.com/dotnet/aspnet:10.0` |

**Name and tag:** `ContainerRepository:ContainerImageTag` = `quotes-api:0.1.0`.
Without these, the SDK uses the project name (lowercased) and the project's `Version`.

### Other useful SDK container properties

| Property | Example | Purpose |
|---|---|---|
| `ContainerFamily` | `noble-chiseled-extra` | Pick the base image **variant**; the SDK picks the matching .NET version tag |
| `ContainerImageTags` | `0.1.0;latest` | Several tags at once |
| `ContainerRegistry` | `myacr.azurecr.io` | **Push** to a registry instead of local Docker |
| `ContainerPort` | `8080` | Declare a port |
| `ContainerUser` | `app` | Run as a specific user |
| `ContainerEnvironmentVariable` (item) | `Include="TZ" Value="UTC"` | Bake a (non-secret) env var into the image |
| `ContainerLabel` (item) | `org.opencontainers.image.source` | Metadata labels |

## 5. The same image as a Dockerfile (for comparison)

What the SDK replaces, written out as a **multi-stage** Dockerfile:

```dockerfile
# Stage 1: build with the full SDK (big: compilers, NuGet, ...)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY QuotesApi/QuotesApi.csproj QuotesApi/          # csproj first:
RUN dotnet restore QuotesApi/QuotesApi.csproj       #   restore layer is cached until packages change
COPY . .                                            # then the source
RUN dotnet publish QuotesApi/QuotesApi.csproj -c Release -o /app/publish --no-restore

# Stage 2: runtime only (small). Only the publish output is copied over.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS final
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "QuotesApi.dll"]
```

-   **Multi-stage** = build in a big image, ship a small one. The SDK, the
    source code and intermediate files never reach the final image.
-   **Copy csproj → restore → copy source**: layer caching (section 8.3).
    Editing a `.cs` file then reuses the cached restore layer.
-   **Chiseled has no shell**, so `RUN` can't be used in the final stage.
-   **When you still need a Dockerfile:** installing OS packages
    (`apk add icu-libs`), extra files or tools in the image, or unusual build
    steps. The SDK covers the common case only.

## 6. The Alpine problem (and the fix)

The task suggested `aspnet:10.0-alpine` for a smaller image. It built and
started, then crashed on the **first database connection**:

```
System.NotSupportedException: Globalization Invariant Mode is not supported.
   at Microsoft.Data.SqlClient.SqlConnection.TryOpen(...)
```

**Why:**

1.  Alpine images leave out **ICU** (culture data: sorting, casing, formatting
    per language), part of why they're small.
2.  Without ICU, .NET runs in **globalization invariant mode** (one neutral
    culture). The Alpine .NET images turn it on.
3.  **`Microsoft.Data.SqlClient` refuses invariant mode**: it needs culture data
    to handle SQL Server collations correctly.

**Why the tests didn't catch it:** they run on Windows, which has ICU. Only the
real container showed it. That's the point of "confirm it's the real app".

**Options:**

| Option | Size | Works | Dockerfile? |
|---|---|---|---|
| **Ubuntu chiseled-extra** ✅ chosen | 92.5 MB | Yes (has ICU) | No |
| Default Debian `aspnet:10.0` | Bigger | Yes | No |
| Alpine + `apk add icu-libs` | Small | Yes | **Yes**, defeats the task |

**Alpine also needs a different RID:** Alpine uses **musl**, most Linux uses
**glibc**. For Alpine I published with `--os linux-musl`; for Ubuntu, `--os linux`.
A glibc app launcher may not start on musl.

| Image | Content size | Disk |
|---|---|---|
| Alpine | 78.3 MB | 266 MB |
| Chiseled-extra | 92.5 MB | 317 MB |

~14 MB more, mostly ICU. A fair price for an image that works.

## 7. Running it: configuration and secrets

### Fail fast without configuration

```
docker run --rm -p 8080:8080 quotes-api:0.1.0
FTL QuotesApi terminated unexpectedly during startup
System.InvalidOperationException: Connection string 'QuotesDb' is required. ...
```

Correct behaviour. Locally, secrets come from **user secrets**: only on my
machine, only loaded in **Development**. The container runs as **Production**.
The image has **no secrets**, and it must not: anyone who can pull an image can
read every file in it.

### Passing settings in

```powershell
docker run --rm -p 8080:8080 `
  -e "ConnectionStrings__QuotesDb=$cs" `
  -e "Jwt__SigningKey=$jwt" `
  quotes-api:0.1.0
```

-   `-e NAME=value` sets an environment variable in the container.
-   **`__` (double underscore) = `:`** in .NET configuration:
    `ConnectionStrings__QuotesDb` → `ConnectionStrings:QuotesDb`.
-   `$cs` was read from user secrets with `localhost` replaced by
    **`host.docker.internal`**: inside a container, `localhost` is the container
    itself. `host.docker.internal` is Docker Desktop's name for the host PC.
-   `-e` values are visible with `docker inspect`. Fine locally; in Azure, use
    **Container Apps secrets** or **Key Vault** references.

This is the **12-factor "config in the environment"** rule: one image, many
environments, settings injected at run time.

## 8. Docker concepts for interviews

### 8.1 The basics

| Term | Meaning |
|---|---|
| **Image** | A read-only template: filesystem layers + config (entrypoint, env, user, ports). Like a class |
| **Container** | A running (or stopped) instance of an image, with its own writable layer. Like an object |
| **Layer** | One filesystem change set. Images are stacks of layers, shared between images |
| **Registry** | A server that stores images: Docker Hub, `mcr.microsoft.com`, **Azure Container Registry (ACR)** |
| **Repository** | One image name in a registry, e.g. `dotnet/aspnet`, `quotes-api` |
| **Tag** | A label for a version: `0.1.0`, `10.0-alpine`. **Mutable**: can be moved to another image |
| **Digest** | `sha256:...`: the content hash. **Immutable**: always the exact same image |
| **Base image** | The image you build on (`FROM`) |
| **OCI** | Open Container Initiative: the standard image/runtime format; Docker, Podman and Kubernetes all use it |
| **Docker daemon / engine** | The background service that builds and runs containers |

### 8.2 Containers vs virtual machines

| | Container | Virtual machine |
|---|---|---|
| Kernel | **Shares the host's kernel** | Has its own guest OS kernel |
| Start time | Milliseconds to seconds | Minutes |
| Size | MBs | GBs |
| Isolation | Process-level (namespaces, cgroups) | Hardware-level (hypervisor), stronger |

-   **Namespaces** give a container its own view of processes (PID), network,
    filesystem mounts, hostname and users. That's how it's isolated.
-   **cgroups** limit resources: CPU, memory, I/O.
-   **On Windows**, Linux containers run inside a small Linux VM (WSL 2) that
    Docker Desktop manages. That's why `docker version` showed `linux`.

### 8.3 Layers and build cache

-   Each Dockerfile instruction that changes files (`RUN`, `COPY`, `ADD`)
    creates a layer.
-   Docker **reuses cached layers** until an instruction or its inputs change;
    **everything after** a changed layer is rebuilt.
-   So: **put rarely-changing steps first** (restore packages), frequently
    changing ones last (copy source).
-   Layers are **shared**: ten images on the same base store the base once.
-   Deleting a file in a later layer **doesn't shrink** the image: it's still in
    the earlier layer. (This is why secrets must never be copied in, even
    "temporarily".)

### 8.4 Dockerfile instructions

| Instruction | Purpose |
|---|---|
| `FROM` | Base image. Several `FROM`s = multi-stage |
| `WORKDIR` | Set (and create) the working directory |
| `COPY` | Copy files from the build context. **Prefer this** |
| `ADD` | Like COPY, but also extracts tar files and fetches URLs; use only when needed |
| `RUN` | Run a command at **build** time (install packages, compile) |
| `ENV` | Environment variable, at build **and** run time |
| `ARG` | Build-time-only variable (`--build-arg`) |
| `EXPOSE` | **Documents** a port; doesn't publish it (`-p` does) |
| `USER` | Run as this user (non-root!) |
| `ENTRYPOINT` | The main executable |
| `CMD` | Default arguments (or default command); overridden by `docker run ... <args>` |
| `HEALTHCHECK` | Command Docker runs to check health (needs e.g. curl inside, which chiseled doesn't have) |
| `LABEL` | Metadata |

**`ENTRYPOINT` vs `CMD`:** ENTRYPOINT is *what* runs; CMD is the default
*arguments*. `docker run image arg` replaces CMD, not ENTRYPOINT.

**Exec form vs shell form:** `ENTRYPOINT ["dotnet", "app.dll"]` (exec form) runs
the app as **PID 1** and it receives signals. `ENTRYPOINT dotnet app.dll` (shell
form) wraps it in `/bin/sh -c`, so the shell gets the signals and the app may not
shut down gracefully. Always use exec form.

**`.dockerignore`**: like `.gitignore` for the build context. Exclude `bin/`,
`obj/`, `.git/` and secrets: faster builds, smaller context, no leaks.

### 8.5 Base image choices

| Variant | Example | Size | Shell | Notes |
|---|---|---|---|---|
| Debian (default) | `aspnet:10.0` | Largest | Yes | Most compatible |
| Alpine | `aspnet:10.0-alpine` | Smallest | Yes (`sh`) | musl, no ICU by default |
| Ubuntu chiseled | `aspnet:10.0-noble-chiseled` | Small | **No** | Distroless-style, non-root |
| Chiseled extra | `aspnet:10.0-noble-chiseled-extra` | Small | No | + ICU + time zones |

-   **Distroless / chiseled**: only what the app needs to run. No shell, no
    package manager → **smaller attack surface**, fewer vulnerabilities to patch.
-   Trade-off: no `docker exec -it ... sh` for debugging.
-   **Smaller images**: faster pulls, faster scale-out, fewer CVEs.

### 8.6 Running containers: key commands

| Command | Purpose |
|---|---|
| `docker run --rm -p 8080:8080 -e K=V image:tag` | Run; remove when stopped; map port; set env |
| `docker run -d ...` | Run in the background (detached) |
| `docker ps` / `docker ps -a` | Running / all containers |
| `docker logs <c>` / `-f` | Show / follow container output (stdout/stderr) |
| `docker exec -it <c> sh` | Open a shell inside a running container (not on chiseled) |
| `docker stop <c>` | Graceful stop: **SIGTERM**, then **SIGKILL** after 10 s |
| `docker images` | List images |
| `docker image inspect <img>` | Image metadata (user, ports, env, layers) |
| `docker rmi <img>` | Remove an image |
| `docker image prune` | Remove dangling (untagged) images |
| `docker system df` | Disk used by images, containers and volumes |
| `docker build -t name:tag .` | Build from a Dockerfile |
| `docker push` / `pull` | Upload to / download from a registry |

**Port mapping `-p HOST:CONTAINER`**: `-p 8080:8080` maps PC port 8080 to the
container's 8080; `-p 5000:8080` would make it `localhost:5000` on the PC.

**Graceful shutdown**: `docker stop` sends **SIGTERM**. ASP.NET Core treats
it as "shut down": it stops accepting requests and finishes in-flight ones. After
the timeout Docker sends SIGKILL. Platforms do the same when scaling in or
redeploying.

### 8.7 Storage

| Type | What | Use |
|---|---|---|
| Container's writable layer | Files written inside the container | **Lost** when the container is removed |
| **Named volume** | Docker-managed storage (`quotes-sqlserver-data`) | Databases, persistent data |
| **Bind mount** | A host folder mapped in (`-v C:\data:/data`) | Local development |
| tmpfs | In memory | Temporary, sensitive data |

Containers should be **stateless**: keep state in a database or volume, so any
container can be replaced at any time. (Example from this task: ASP.NET's Data
Protection keys are stored inside the container and lost on restart. Harmless
here, but it matters if an app relies on them for cookies or anti-forgery tokens.)

### 8.8 Networking

| Network | Behaviour |
|---|---|
| Default `bridge` | Containers get private IPs; reach them via `-p` port mapping |
| User-defined bridge | Containers can reach each other **by name** (built-in DNS) |
| Compose network | Compose creates one per project; services reach each other by **service name** (`sqlserver:1433`) |
| `host` | Container shares the host's network (Linux only) |

-   Inside a container, **`localhost` = the container itself**.
-   **`host.docker.internal`** = the host machine (Docker Desktop).
-   Between containers in the same compose project, use the **service name**.

### 8.9 Docker Compose

-   A YAML file describing several containers (services), their ports, env,
    volumes and networks. `docker compose up -d` / `down`.
-   Used here for SQL Server and the Aspire dashboard.
-   **`depends_on`** controls **start order only**, not readiness, unless
    combined with `condition: service_healthy` and a healthcheck. (Same lesson
    as the Task 1 "SQL Server not ready" crash.)
-   `docker compose down` keeps named volumes; `down -v` deletes them.

### 8.10 Security checklist

-   **Run as non-root** (`USER`; .NET 8+ images default to `app`, UID 1654).
-   **No secrets in images**: no `ENV PASSWORD=...` and no copied `.env`. Inject
    at run time.
-   **Minimal base images** (chiseled / distroless / Alpine).
-   **Pin versions**: `10.0-noble-chiseled-extra`, not `latest`. For full
    reproducibility, pin the **digest**.
-   **Scan images** for vulnerabilities (Trivy, Docker Scout, Microsoft Defender for
    Containers in ACR).
-   **Rebuild regularly** to pick up base image security patches.
-   Read-only filesystem and dropped capabilities where the platform allows it.

### 8.11 Health probes (Kubernetes / Azure Container Apps)

| Probe | Question | If it fails |
|---|---|---|
| **Startup** | "Has it finished starting?" | Keep waiting; other probes paused until it passes |
| **Liveness** | "Is it alive?" | **Restart** the container |
| **Readiness** | "Can it take traffic?" | **Remove from load balancer** (no restart) |

Mapping for this app: liveness → `/health/live`; readiness → `/health`.

### 8.12 Tags and versioning

-   **Don't deploy `latest`**: it's just a tag that moves. You can't tell what
    runs where, and rollbacks are unclear.
-   Use **semantic versions** (`0.1.0`) and/or the **git commit SHA** as tags.
-   Tags are mutable, digests aren't: `quotes-api@sha256:...` always means the
    same bytes.
-   Re-using a tag (as I did: Alpine → chiseled, both `0.1.0`) leaves the old
    image **dangling** (`<none>`). Clean up with `docker image prune`.

### 8.13 From here to Azure Container Apps

1.  Push the image to **Azure Container Registry (ACR)**:
    `dotnet publish ... /t:PublishContainer -p ContainerRegistry=<name>.azurecr.io`
    (the SDK can push **without Docker installed**).
2.  Container Apps pulls it from ACR (using a managed identity).
3.  Settings and secrets → Container Apps **environment variables / secrets**
    (or Key Vault references), the same `__` naming.
4.  Probes → `/health/live` and `/health`.
5.  Ingress → target port **8080**.
6.  Scales by HTTP traffic and can scale to zero.

## 9. Gotchas from running it

| What I saw | Cause | Fix |
|---|---|---|
| `day-5\piece2` didn't exist after "copying" | `robocopy` hadn't actually run | Run it, check the summary (exit code 1 = files copied) |
| `Globalization Invariant Mode is not supported` | Alpine + SqlClient (section 6) | Chiseled-extra base image |
| `Connection string 'QuotesDb' is required` | No secrets in the container (correct) | `-e ConnectionStrings__QuotesDb=...` |
| App in container can't reach `localhost,1433` | `localhost` is the container itself | `host.docker.internal,1433` |
| Publish output had no "Pushed image" line | The terminal logger hides it | Check with `docker images quotes-api` |
| `/api/quotes` → 400, empty body | `int page, int size` are **required** query parameters in Minimal APIs | `?page=1&size=10` |
| URL cut off at `&` | PowerShell treats `&` as an operator | Put the URL in quotes |
| `curl` behaved oddly | In Windows PowerShell, `curl` = `Invoke-WebRequest` | Use `curl.exe` |
| JSON body mangled with `curl.exe -d` | PowerShell 5.1 quoting of native arguments | Use `Invoke-RestMethod` |
| Every log line printed twice | Serilog + default console logger (`writeToProviders: true`) | Pre-existing; separate cleanup |
| `No XML encryptor configured` warning | Data Protection keys stored unencrypted in the container | Fine here (JWT doesn't use them) |
| User shows as `1654`, not `app` | Chiseled images use the numeric UID | Same thing: non-root |
| Package `11.0.x` offered | .NET 11 is out | Pin `10.0.15` to match EF Core |

## 10. What would break this?

| If someone... | What happens | What catches it |
|---|---|---|
| Switches back to Alpine | Crash on first DB connection | Nobody in tests (Windows has ICU); running the container |
| Uses `--os linux-musl` with chiseled | Launcher built for musl on glibc: may not start | Running the container |
| Bakes a secret into the image (`ContainerEnvironmentVariable`) | Anyone who pulls it can read it | Nobody: code review |
| Adds the DB check to `/health/live` | DB outage → platform restarts healthy containers | `WhenDatabaseIsGone_HealthIsUnhealthyButLiveStaysHealthy` |
| Puts `/health` behind auth | Probes get 401 → container marked unhealthy | Health tests (no token) |
| Removes the `Container*` properties | Image named `quotesapi`, wrong base, wrong tag | CI `docker image inspect quotes-api:0.1.0` fails |
| Breaks the image build | Deploy fails | CI "Build container image" step |
| Deploys `latest` | Unclear what's running; hard rollback | Nobody: use version tags |

## 11. Quick questions to test myself

-   **Image vs container?** Image = read-only template; container = running
    instance with its own writable layer.
-   **What does `/t:PublishContainer` replace?** A multi-stage Dockerfile: base
    image, copy, entrypoint, user, port.
-   **Why did Alpine fail?** No ICU → invariant mode → SqlClient refuses it.
-   **musl vs glibc?** Two C libraries. Alpine uses musl, Debian/Ubuntu glibc.
    The RID (`linux-musl-x64` / `linux-x64`) must match the base image.
-   **Why doesn't the image contain the connection string?** Anyone who can pull
    the image can read it. Config and secrets come from the environment.
-   **What does `__` mean in an env var name?** `:` in .NET configuration.
-   **`localhost` inside a container?** The container itself, not the host.
-   **`EXPOSE` vs `-p`?** EXPOSE documents; `-p` actually publishes the port.
-   **Liveness vs readiness?** Liveness failing = restart; readiness failing =
    no traffic. Never put dependencies (DB) in liveness.
-   **Why non-root?** If the app is compromised, the attacker isn't root in the
    container, which limits the damage.
-   **Why not `latest`?** It moves; you lose track of what's deployed.
-   **Why does deleting a file in a later layer not shrink the image?** Earlier
    layers still contain it.
-   **Why exec-form `ENTRYPOINT`?** The app is PID 1 and gets SIGTERM for
    graceful shutdown.
-   **What's a chiseled image?** Ubuntu stripped to the minimum: no shell, no
    package manager, non-root. `-extra` adds ICU and time zones.
-   **Containers vs VMs?** Containers share the host kernel (namespaces +
    cgroups); VMs have their own kernel.

## 12. Producing the evidence myself (step by step)

### 1. Build the image

```powershell
cd C:\Thinkschool
dotnet publish day-5\piece2\QuotesApi --os linux --arch x64 /t:PublishContainer
docker images quotes-api
```

### 2. Start SQL Server and wait until it's ready

```powershell
docker compose -f day-5\piece2\docker-compose.yml up -d sqlserver
docker logs piece2-sqlserver-1 | Select-String "Recovery is complete"
```

### 3. Read the secrets into variables (no copy/paste of passwords)

```powershell
$secrets = dotnet user-secrets list --project day-5\piece2\QuotesApi
$cs  = (($secrets | Select-String '^ConnectionStrings:QuotesDb = ').Line -split ' = ', 2)[1] -replace 'localhost|127\.0\.0\.1', 'host.docker.internal'
$jwt = (($secrets | Select-String '^Jwt:SigningKey = ').Line -split ' = ', 2)[1]
$cs -replace 'Password=[^;]*', 'Password=***'
```

### 4. Run the container (terminal 1, leave it running)

```powershell
docker run --rm -p 8080:8080 -e "ConnectionStrings__QuotesDb=$cs" -e "Jwt__SigningKey=$jwt" quotes-api:0.1.0
```

Wait for `Now listening on: http://[::]:8080`.

### 5. Call it (terminal 2)

```powershell
curl.exe -i http://localhost:8080/health
curl.exe -i http://localhost:8080/health/live
curl.exe -i "http://localhost:8080/api/quotes?page=1&size=10"
```

Match each `X-Trace-Id` with the log line in terminal 1.

### 6. Clean up

```powershell
# terminal 1: Ctrl+C (container removed because of --rm)
docker compose -f day-5\piece2\docker-compose.yml down
docker image prune        # removes the dangling old Alpine image
```

## 13. Lessons

1.  **"It builds" isn't "it works".** The Alpine image built and started, then
    failed on the first real dependency. Always run the real container.
2.  **Tests run where they run.** Windows tests can't catch Linux-image
    problems. CI on Linux plus a real container run can.
3.  **The image is code, configuration is environment.** No secrets inside;
    fail fast and clearly when they're missing.
4.  **Smallest isn't always best.** The right base image is the smallest one
    that supports your dependencies. Here that was chiseled-extra, +14 MB over
    Alpine.
5.  **Liveness must not depend on the database.** Otherwise the platform
    "fixes" an outage by restarting healthy containers.
