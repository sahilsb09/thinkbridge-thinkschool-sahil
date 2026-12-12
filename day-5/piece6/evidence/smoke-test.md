# Day 5 Task 7: smoke test of the deployed QuotesApi

| | |
|---|---|
| **Live URL** | https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io |
| **Hosting** | Azure Container Apps (Central India) + Azure SQL, deployed with `azd up` from `day-5/piece6` |
| **Date** | 2026-12-12 (all times IST, UTC+5:30) |
| **Tools** | `curl.exe` (raw calls), PowerShell script [`smoke-test.ps1`](../smoke-test/smoke-test.ps1), Postman collection [`QuotesApi-smoke.postman_collection.json`](../smoke-test/QuotesApi-smoke.postman_collection.json) |
| **Result** | Script: **30 of 30 checks passed**. Postman: **45 of 45 tests passed**. Full log: [`smoke-run-2.log`](smoke-run-2.log) |

"Passed" means the API returned the status code I expected. Several expected codes
(403, 401, the empty `[]`) are themselves the problems; see [What is fragile](#what-is-fragile).

## 1. Is it live? (curl, 08:02 IST)

```text
> curl.exe -i "$u/health"
HTTP/1.1 200 OK
x-trace-id: c94b87cb07d8f36a3b13cfb9ec9ebc5c
Healthy
time_total: 0.072655s

> curl.exe -i "$u/api/quotes?page=1&size=10"
HTTP/1.1 200 OK
x-trace-id: 28df9b834a4b43e7bc11305ececb39c7
[]
time_total: 0.073674s

> curl.exe -i -X POST "$u/api/quotes"            (no token)
HTTP/1.1 401 Unauthorized
www-authenticate: Bearer
x-trace-id: f054a8c0e22448d76eded4a1f40c6239
time_total: 0.053379s

> curl.exe -i -X POST "$u/api/auth/login"        (unknown user)
HTTP/1.1 401 Unauthorized
x-trace-id: 61295813bacf206d0f85cd1aa3236d7c
time_total: 0.093627s
```

`/health` returns `Healthy` only when the app can reach Azure SQL, so this shows the
container and the database both working. Every response has an `X-Trace-Id`, which
can be looked up in Application Insights (`requests | where operation_Id == "<id>"`).

## 2. Did auth work?

**Before this task: no.** Production had no users. The user seeder ran only in
Development, and there is no registration endpoint, so the first smoke test (2026-12-11)
could only check that bad credentials are rejected.

**Change made:** the seeder now also runs outside Development when a
`SeedUser:Password` secret is set (`azd env set SEED_USER_PASSWORD`, then a Container App
secret through Bicep). Two new integration tests cover it, so there are now 197 tests, all passing.
After `azd up`, the first live login (curl, 08:25 IST):

```text
> curl.exe -i -X POST "$u/api/auth/login" --data-binary "@login.json"
HTTP/1.1 200 OK
x-trace-id: b1e73ea915c1ac27f1d050b46f1f8505
{"access_token":"eyJhbGc...   (cut)
```

**After: yes. Login, token use, refresh rotation, reuse detection and logout all work live.**
Script run at 08:27 IST:

| Step | Request | Expected | Got | ms | Trace ID | What it shows |
|---|---|---|---|---|---|---|
| 20 | `POST /api/auth/login` wrong password | 401 | 401 | 456 | `2f9cb4ca…` | Bad password rejected |
| 21 | `POST /api/auth/login` | 200 | 200 | 604 | `ecbe59f5…` | **Real login works live** |
| 22 | `POST /api/quotes` with token | 403 | **403** | 84 | `041ae035…` | Token accepted, but **creating a quote is refused** (finding 1) |
| 23 | `DELETE /api/quotes/999999` with token | 404 | 404 | 48 | `bd668ae4…` | Token passed auth and the handler ran |
| 24 | `POST /api/auth/refresh` | 200 | 200 | 62 | `3913754f…` | Refresh token rotated |
| 25 | refresh with the **old** token again | 401 | 401 | 74 | `1e5da739…` | Reuse detected |
| 26 | refresh with the **new** token | 401 | 401 | 37 | `b8fcce5b…` | Reuse revoked the whole token family |
| 27–29 | login → logout → refresh | 200, 204, 401 | 200, 204, 401 | 444, 27, 23 | `c2cdaee5…`, `abef01c7…`, `c4c21b78…` | Logout really revokes the token |

## 3. Did queries work?

| Step | Request | Got | ms | Response |
|---|---|---|---|---|
| 3 | `GET /api/quotes?page=1&size=10` | 200 | 47 | `[]`: query works, but the table is empty (finding 1) |
| 4 | `GET /api/quotes?page=0&size=10` | 400 | 74 | ProblemDetails validation error |
| 5 | `GET /api/quotes/999999` | 404 | 23 | empty body |
| 9 | `POST /api/collections` (**no token**) | 201 | 75 | `{"id":3,"name":"Smoke test 20261212-082739","ownerId":1,"items":[]}` |
| 10 | `GET /api/collections/3` | 200 | 131 | same object, read back from Azure SQL |
| 11 | `GET /api/collections/3/quotes` | 200 | 54 | `[]` |
| 12 | `POST /api/collections/3/items` unknown quote | 404 | 30 | `"Quote not found."` |
| 13 | `DELETE /api/collections/3/items/999999` | 404 | 25 | `{"error":"Quote not found in this collection."}` |
| 14 | `POST /api/collections` name `"ab"` | 400 | 19 | `{"error":"Collection name must be between 3 and 80 characters."}` |
| 15 | `GET /api/collections/999999` | 404 | 39 | `"Collection not found."` |

Writes and reads against Azure SQL work: collection 3 was created and read back.

## 4. Postman (08:43 IST)

The same flow as a Postman collection, run with the Collection Runner. Every request
checks its status code and the `X-Trace-Id` header.

**45 tests, 45 passed, 0 failed, 0 errors. Duration 5.2 s, average response time 83 ms.**

![Postman run](postman-run.png)

## What is fragile

All of these were seen on the live API, not just read from the code.

| # | Finding | Live evidence | Why it matters | Possible fix |
|---|---|---|---|---|
| 1 | **A logged-in user can never create a quote** | Step 22: valid login token, `POST /api/quotes` returns **403**. Step 3: quotes table is `[]` | `can-edit-quotes` requires `scope: quotes.write`; `/api/auth/login` tokens carry no scope. Only Entra tokens could write. The integration tests missed it because `TestAuth` adds the scope by hand | Issue `quotes.write` in login tokens (or drop the scope check for internal tokens), and add an integration test that logs in through `/api/auth/login` and then creates a quote |
| 2 | **Collections have no authorization** | Step 9: `POST /api/collections` with **no token** returns 201, with `ownerId: 1` taken from the request body | Anyone can create collections for any user, or remove items from anyone's | `RequireAuthorization()` on the group; take the owner from the token, not the body |
| 3 | **Cold start up to 59 s** | 2026-12-11 first call: 59,110 ms. Today warm: 171 ms | The app scales to zero; many clients time out at 30 s, so the first user after idle gets an error | `minReplicas: 1` (costs money) or a keep-warm ping |
| 4 | **Login is about 10x slower than other calls** | Steps 20, 21, 27: 444–604 ms; most other calls 10–130 ms | BCrypt is deliberately slow, which is correct, but it is CPU work on every login attempt. Many attempts would load the single small replica, and the API has no rate limiting | Rate-limit `/api/auth/login` (`AddRateLimiter` + `RequireRateLimiting`) |
| 5 | **Error responses are inconsistent** | 404 bodies: empty (5), plain string (12, 15), `{ "error" }` (13); 400: ProblemDetails (4) vs `{ "error" }` (14); 401: `www-authenticate: Bearer` on `/api/quotes` but not on login | A client must handle four error shapes, and a 401 gives no reason | ProblemDetails for every error |
| 6 | **Test data stays in production** | Collections 1–3 were created by smoke runs; there is no delete-collection endpoint | Each run leaves rows behind | A delete endpoint, or run the smoke test against a staging slot |
| 7 | **The seeded smoke-test user is itself a risk** | `test@example.com` now exists in production | Unsetting `SEED_USER_PASSWORD` does **not** delete the user; the account stays with a known password | Delete or disable the user after the test, or give it a rotated password |
| 8 | **My first smoke test had a false pass** | The 2026-12-11 script sent `refreshToken`; the API reads `refresh_token`, so step 17 only tested an empty token and passed anyway | A green check that tested nothing. Fixed in this version | Assert on the response body too, not only the status code |

## Not tested live

| Gap | Why |
|---|---|
| Creating a quote, adding it to a collection, deleting it (happy path) | Blocked by finding 1: no token that can be obtained live has `quotes.write` |
| A real Entra ID token | Needs a token from the Entra app registration with the `quotes.write` scope exposed; only the rejection path (step 7) was checked |
| Behaviour under load or during an Azure SQL outage | A smoke test checks that it works, not how it fails at scale |
