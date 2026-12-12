# Day 5 Task 2: Container image with .NET 10 SDK (no Dockerfile)

## 1. Container properties in `QuotesApi.csproj`

```xml
<PropertyGroup>
  <ContainerRepository>quotes-api</ContainerRepository>
  <ContainerImageTag>0.1.0</ContainerImageTag>
  <ContainerBaseImage>mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra</ContainerBaseImage>
</PropertyGroup>
```

Two deliberate differences from the task text:

| Task text | Used | Why |
|---|---|---|
| `ContainerImageName` | `ContainerRepository` | `ContainerImageName` is the pre-.NET 8 name, now deprecated (build warning). Same effect |
| `aspnet:10.0-alpine` | `aspnet:10.0-noble-chiseled-extra` | Alpine crashed on the first database connection (section 3). Ubuntu chiseled-extra is small, has no shell, runs non-root and includes ICU |

## 2. Build

```powershell
dotnet publish day-5\piece2\QuotesApi --os linux --arch x64 /t:PublishContainer
docker images quotes-api
```

```
IMAGE              ID             DISK USAGE   CONTENT SIZE
quotes-api:0.1.0   bb955cfb8ec6        317MB         92.5MB
```

```
docker image inspect quotes-api:0.1.0 --format '...'
Built quotes-api:0.1.0: 92543344 bytes, user 1654, ports {"8080/tcp":{}}
```

-   **User 1654** is the base image's non-root `app` user. No Dockerfile `USER` line needed.
-   **Port 8080** comes from the base image. No `EXPOSE` needed.

| Base image | Content size | Disk usage | Works with SQL Server |
|---|---|---|---|
| `10.0-alpine` | 78.3 MB | 266 MB | No |
| `10.0-noble-chiseled-extra` | 92.5 MB | 317 MB | Yes |

## 3. What happened with Alpine

The Alpine image built (published with `--os linux-musl`) and started, but crashed on the
first database connection (startup migrations):

```
[05:44:31 FTL]  : QuotesApi terminated unexpectedly during startup
System.NotSupportedException: Globalization Invariant Mode is not supported.
   at Microsoft.Data.SqlClient.SqlConnection.TryOpen(...)
   ...
   at QuotesApi.Extensions.InfrastructureExtensions.ApplyMigrationsAsync(...) in ...\InfrastructureExtensions.cs:line 68
```

Alpine images leave out ICU (culture data) and run .NET in globalization
invariant mode; `Microsoft.Data.SqlClient` refuses to open a connection in that
mode. The tests did not catch it: they run on Windows, which has ICU. Only
running the real container did.

## 4. Run without configuration: fails fast, by design

```
docker run --rm -p 8080:8080 quotes-api:0.1.0
[05:40:00 FTL] QuotesApi terminated unexpectedly during startup
System.InvalidOperationException: Connection string 'QuotesDb' is required. Locally, set it with 'dotnet user-secrets set ConnectionStrings:QuotesDb "<connection string>"'.
```

The image contains no secrets. They come from the environment at run time (locally
`-e`; in Azure Container Apps, secrets/environment variables).

## 5. Run with configuration

```powershell
docker compose -f day-5\piece2\docker-compose.yml up -d sqlserver
docker run --rm -p 8080:8080 -e "ConnectionStrings__QuotesDb=$cs" -e "Jwt__SigningKey=$jwt" quotes-api:0.1.0
```

`$cs` is the local SQL Server connection string with `localhost` replaced by
`host.docker.internal` (inside a container, `localhost` is the container itself).

```
[05:49:47 INF]  Microsoft.Hosting.Lifetime: Now listening on: http://[::]:8080
[05:49:47 INF]  Microsoft.Hosting.Lifetime: Application started. Press Ctrl+C to shut down.
[05:49:47 INF]  Microsoft.Hosting.Lifetime: Hosting environment: Production
[05:49:47 INF]  Microsoft.Hosting.Lifetime: Content root path: /app
```

## 6. curl: health and a real endpoint

```
curl.exe -i http://localhost:8080/health
HTTP/1.1 200 OK
Content-Type: text/plain
Server: Kestrel
Cache-Control: no-store, no-cache
X-Trace-Id: 7f41e21069b0e49fefb95dd6785c27fc

Healthy
```

```
curl.exe -i http://localhost:8080/health/live
HTTP/1.1 200 OK
Content-Type: text/plain
X-Trace-Id: be8c70637f9b72aa395e15981544754d

Healthy
```

```
curl.exe -i "http://localhost:8080/api/quotes?page=1&size=10"
HTTP/1.1 200 OK

[]
```

| Endpoint | Checks | Result |
|---|---|---|
| `/health` | App + database connection | 200 `Healthy` |
| `/health/live` | Process only (for liveness probes) | 200 `Healthy` |
| `/api/quotes?page=1&size=10` | Full path: endpoint → EF Core → SQL Server | 200 `[]` (new Production database, no seed data) |

## 7. Why this is the real app

-   **`X-Trace-Id`** header: added by this app's own correlation middleware (Day 4).
-   The container's log shows the same trace IDs for the same requests:

```
[05:51:37 INF] be8c70637f9b72aa395e15981544754d Serilog.AspNetCore.RequestLoggingMiddleware: HTTP GET /health/live responded 200 in 5.9979 ms
```

-   `/health` returns `Healthy` only if the app can connect to its database.
-   Startup applied the EF Core migrations to the empty database before listening.

## 8. Checks

-   190 tests pass (3 new: `/health` healthy, `/health/live` healthy, and with
    the database deleted `/health` is 503 `Unhealthy` while `/health/live` stays 200).
-   CI builds the container image on every push (`Build container image` step).
