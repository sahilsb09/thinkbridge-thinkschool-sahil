# Day 5 Task 7: Week 1 reflection, written after the live smoke test

Smoke-test results and evidence: [`piece6/evidence/smoke-test.md`](../../piece6/evidence/smoke-test.md)

## What I got wrong in my first attempt

My first reflection described what I learned about .NET and EF Core during the week,
but I wrote it without testing the deployed API properly. My smoke test existed only on my
machine, was never submitted, and had never logged in as a real user. So I was reflecting on
what I thought the system did, not on what it actually does. This time I ran the smoke test
first (curl, a PowerShell script and Postman, all against the live URL) and wrote this
afterwards.

## What I learned from seeing it live

### 1. Passing tests did not mean the main feature worked

All 197 tests pass, but on the live API a logged-in user **cannot create a quote**. With a
valid login token, `POST /api/quotes` returns **403 Forbidden** (step 22). The endpoint
requires a `quotes.write` scope, and the tokens from `/api/auth/login` don't contain one.
That is also why `GET /api/quotes` returns `[]`: nobody has ever been able to write one.

My integration tests never caught this, because they create their own tokens and add the
scope by hand. They tested "a token with the right scope can create a quote", but no real
user can get such a token. **What I learned:** a test that builds its own shortcut through
the auth step can't find bugs in that step. At least one test should go through the
real path, the way a user does: log in through the endpoint, then use that token.

I also learned what 401 and 403 really mean from seeing both in the same session. 401 meant
"I don't know who you are" (no token). 403 meant "I know who you are, but you're not allowed"
(valid token, missing scope). The 403 actually proved my login worked.

### 2. "It's deployed" is not the same as "it can be used"

Until today, production had no users at all. The user seeder only ran in Development, and
there is no registration endpoint, so nobody could ever log in to the deployed app. `/health`
said `Healthy` the whole time. I had to add a seeder that runs when a secret is set, add the
secret through Bicep, write two tests for it and redeploy before I could test auth at all.
**What I learned:** a health check proves the app is running and connected to the database.
It doesn't prove a user can do anything useful.

### 3. A green check can be wrong

My first smoke script sent `refreshToken` in the body, but the API expects `refresh_token`.
The API saw an empty token, returned 401, and my check "refresh with a bad token returns 401"
passed. It was green for the wrong reason. I only found this when I had to send a *real*
refresh token and looked at the exact field names. **What I learned:** checking only the
status code is weak. Where it matters, check the body too, and make sure a test can
actually fail.

### 4. Things I only see in a real environment

- **Cold start.** The first call after the app had been idle took **59 seconds**; warm calls
  took 10–130 ms. Locally the app is always warm, so I had never seen this. Many clients give
  up after 30 seconds, so the first real user after a quiet period would get an error.
- **Login is slow by design.** Login took 444–604 ms, about ten times slower than other
  calls, because BCrypt is deliberately slow. That is correct for passwords, but with no rate
  limiting, many login attempts would load the single small replica.
- **Security gaps are easier to see from outside.** I created a collection with **no token**
  and an `ownerId` I chose myself, and got `201 Created`. Reading the code, I hadn't noticed
  the collection endpoints have no authorization. Calling them as an outsider made it obvious.
- **Inconsistent errors.** In one run I got four different error shapes: an empty body, a
  plain string, `{ "error": ... }` and ProblemDetails. Writing a client for this API would
  be harder than it needs to be.

### 5. Operations mistakes are part of the work

I broke my azd environment by running `azd env set sahil@1234 <password>`. The first
argument is the variable *name*, so azd wrote an invalid line to `.env` and refused to load
anything after that. I fixed it by removing that one line and setting `SEED_USER_PASSWORD`
properly. I also learned to keep tokens and passwords out of evidence: the script now
redacts tokens in its log, and the Postman password lives only in a local "current value".
Removing the secret later will **not** delete the test user, so I have to clean that up
myself.

## Week 1 in one paragraph

This week I built a .NET API with EF Core, JWT and refresh-token auth, and Entra ID support.
I put it in a container, deployed it to Azure Container Apps with Azure SQL, added logging
and tracing to Application Insights, and added Polly resilience. Each piece worked in its own
exercise, and the tests passed. The smoke test is where I saw how the pieces behave together
for a real caller. The most important problems (no users, no way to create a quote, open
collection endpoints) were between the pieces, not inside any one of them.

## What I will do differently in Week 2

1. **Smoke-test before I reflect or call something done**, against the live URL, and save the
   output with trace IDs as evidence.
2. **Keep one end-to-end test that uses the real login path**, not hand-made tokens.
3. **Make tests able to fail**: check bodies and field names, not only status codes.
4. **Fix the top findings**: give login tokens the scope they need (or change the policy),
   add authorization to the collection endpoints, and make all errors ProblemDetails.
5. **Deploy from CI** instead of by hand, so what runs in Azure matches the repo.
