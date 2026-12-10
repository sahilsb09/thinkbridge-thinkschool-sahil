# Day 3 -- Task 3: Secure the Quotes API End-to-End

## 1. What was the goal?

The goal was to secure the Quotes API end-to-end by combining
authentication, authorization, refresh-token security, integration
testing, and continuous integration (CI).

The completed task included:

-   Self-issued JWT authentication for internal callers.
-   Microsoft Entra JWT authentication for SPA users.
-   Refresh-token rotation with reuse detection.
-   Authorization policies on mutating endpoints.
-   Integration tests for authentication and authorization outcomes.
-   GitHub Actions to run the authentication integration tests.

## 2. Authentication vs. authorization

These concepts solve different problems:

-   **Authentication:** Who is making the request? It validates the
    caller's identity, usually from a token.
-   **Authorization:** Is this authenticated caller allowed to perform
    this operation?

Typical HTTP responses:

  -----------------------------------------------------------------------
  Status                              Meaning
  ----------------------------------- -----------------------------------
  `200 OK`                            The request was authenticated and
                                      authorized, and the operation
                                      succeeded.

  `401 Unauthorized`                  The request has no valid
                                      authentication credentials, or its
                                      token is invalid/expired/revoked.

  `403 Forbidden`                     The caller is authenticated, but
                                      does not have the required
                                      permission.
  -----------------------------------------------------------------------

A useful way to remember this:

-   `401` = identity could not be established.
-   `403` = identity is known, but permission is insufficient.

## 3. Dual JWT authentication

The API supports two token issuers:

1.  **Internal JWT:** issued by the application for trusted internal
    callers.
2.  **Entra JWT:** issued by Microsoft Entra ID for SPA users.

The API must validate a token against the correct issuer, signing key,
audience, and other configured validation requirements. A token should
not be accepted merely because it is well-formed.

### Why use two schemes?

Different callers may authenticate through different identity systems.
Supporting both lets the API serve internal application-to-application
traffic and users signing in through Entra.

### Smart scheme selection

A policy scheme named `Smart` selects the authentication handler for a
request. The request's bearer token is routed to the appropriate JWT
scheme based on the configured selection logic.

Important distinction:

-   Scheme selection decides **which validator should inspect the
    token**.
-   JWT validation decides **whether the token is trustworthy and
    valid**.
-   Authorization policies decide **what the authenticated caller may
    do**.

Do not treat selecting a scheme as proof that a token is valid.

## 4. JWT validation concepts

When validating a JWT, the API should verify relevant properties such
as:

-   Signature: the token was signed by a trusted issuer.
-   Issuer (`iss`): the token came from the expected authority.
-   Audience (`aud`): the token was issued for this API.
-   Expiration (`exp`): the token has not expired.
-   Not-before (`nbf`): the token is not being used before it becomes
    valid.

A decoded JWT payload is not proof of authenticity. The signature and
validation rules matter.

Never paste access tokens, refresh tokens, signing keys, client secrets,
or passwords into chat, source control, or logs.

## 5. Claims, policies, and protected endpoints

A **claim** is a piece of information about the authenticated principal,
such as a user identifier, tenant identifier, role, or permission/scope.

An **authorization policy** describes the requirements a caller must
satisfy before an endpoint can execute.

For example, a policy can require a permission claim before allowing a
quote to be created or modified.

The API should apply authorization to every mutating endpoint, not only
the obvious create endpoint. Review operations such as:

-   Create
-   Update
-   Delete
-   Any other operation that changes persisted data

Read-only endpoints may have different access rules, depending on the
task's requirements.

### Ownership authorization

A permission check alone may not be enough. A caller may have a general
permission but still must not modify another user's quote.

An ownership requirement/handler can compare the authenticated user's
identity with the owner of the requested resource.

Think of authorization as potentially having multiple layers:

1.  Is the caller authenticated?
2.  Does the caller have the required permission?
3.  Does the caller own this resource, or otherwise have access to it?

The endpoint should deny access if a required layer fails.

## 6. Refresh-token rotation and reuse detection

Access tokens are usually short-lived. A refresh token allows a client
to obtain a new access token without asking the user to sign in again
immediately.

**Refresh-token rotation** means that when a refresh token is
successfully used:

1.  The server validates the presented refresh token.
2.  The server invalidates or consumes that token.
3.  The server issues a new refresh token (and the corresponding
    access-token response).
4.  The new refresh token becomes the one the client should use next.

### Why rotate?

If a refresh token is stolen, repeatedly accepting it would let an
attacker continue obtaining access tokens. Rotation makes each refresh
token single-use.

### Reuse detection

If an already-used refresh token appears again, that may indicate token
theft or replay. The server should detect reuse and revoke the
associated token chain/session according to the implementation's
security rules.

The important security property is that a previously consumed refresh
token must not silently create another valid session.

### Things to test

-   A valid refresh token can be exchanged.
-   The old refresh token cannot be used again.
-   Reuse is detected.
-   A revoked refresh-token chain cannot be used to obtain a new access
    token.

## 7. Integration testing

Unit tests often test a small class in isolation. Integration tests
exercise multiple real application components together, such as routing,
middleware, authentication, authorization, endpoint behavior, and
persistence.

The Day 3 tests used a test host with an in-memory database so the API
could be exercised without depending on a developer's local database.

### Required security scenarios

  ------------------------------------------------------------------------
  Scenario                           Expected result What it proves
  --------------------- ---------------------------- ---------------------
  Anonymous request to                         `401` Authentication is
  a protected endpoint                               required.

  Authenticated caller                         `403` Authentication alone
  without the required                               does not grant
  policy                                             permission.

  Authenticated caller                         `200` A permitted caller
  with the correct                                   can perform the
  policy                                             operation.

  Expired JWT                                  `401` Expired credentials
                                                     are rejected.

  Revoked refresh-token                        `401` A revoked refresh
  chain                                              session cannot be
                                                     used.
  ------------------------------------------------------------------------

The local test run completed with **19 passed, 0 failed**.

### Why test both 401 and 403?

If a test only checks that unauthorized requests are rejected, it may
miss a serious authorization bug. The API must distinguish an
unauthenticated caller from an authenticated caller who lacks
permission.

A useful test matrix includes:

-   No identity.
-   Valid identity, insufficient permission.
-   Valid identity, sufficient permission.
-   Invalid or expired credentials.
-   Revoked refresh credentials.

## 8. Common debugging lessons

### A. Expired-token test setup

When constructing an expired JWT, make sure its time claims are
internally consistent. For example, the `notBefore` value must not be
later than the expiration time.

Otherwise, the test may fail because the token has an invalid time
window rather than because the API correctly rejects an expired token.

### B. Test the real authentication pipeline

A test that bypasses authentication can be useful for a focused
authorization unit test, but it does not prove that JWT validation is
configured correctly.

For end-to-end confidence, use integration tests that exercise the
configured authentication handlers and middleware.

### C. Keep test configuration isolated

Use test-only signing keys, issuer/audience values, and an isolated
database. Do not use production credentials in tests.

### D. Do not commit local secrets or database files

Before staging files, inspect the working tree and stage only the
intended files. Avoid `git add .` when the repository contains unrelated
learning folders, local data, or other untracked files.

### E. Audit every mutating route, not just the obvious ones

Protecting the quote routes was not enough: the Collection routes also
change data and had been left open. Before submitting, list every
`MapPost`, `MapPut`, `MapPatch`, and `MapDelete` and confirm each one
has `RequireAuthorization(...)` and a denial test.

### F. Submit the PR's own CI run

A workflow can run for both `push` and `pull_request` events. When
the submission asks for the PR's run, open the PR's **Checks** tab and
copy that run's URL. Its summary shows the `pull_request` event and the
PR branch.

## 9. GitHub Actions CI

A CI workflow runs the test suite automatically when relevant repository
events occur.

The Day 3 workflow:

1.  Checks out the repository.
2.  Installs the configured .NET SDK.
3.  Restores the test project's dependencies.
4.  Runs the authentication integration tests in Release configuration.

The workflow is stored at:

`.github/workflows/day3-auth-tests.yml`

The workflow is configured for pushes to `master` and pull requests
targeting `master` or `day-3-pr-base`.

### Why CI matters

A test passing on one developer's machine is useful, but CI checks that
the project can also build and run its tests in a clean hosted
environment.

A green CI result is evidence that the configured workflow completed
successfully. It does not prove that every possible security issue is
absent, so code review and careful test coverage still matter.

## 10. Pull request and submission workflow

The implementation had already been pushed directly to `master`. To
create a PR that visibly showed the Day 3 changes, a base branch at the
earlier commit was created, then the Day 3 implementation and workflow
commits were cherry-picked onto a separate submission branch.

Branches used:

-   `day-3-pr-base` -- the earlier baseline.
-   `day-3-auth-submission` -- the Day 3 submission changes.

The PR was created from `day-3-auth-submission` into `day-3-pr-base`.

**Original pull request (merged):**\
https://github.com/sahilsb09/thinkbridge-thinkschool-sahil/pull/1

**Original CI run (push to `master` -- not accepted for submission):**\
https://github.com/sahilsb09/thinkbridge-thinkschool-sahil/actions/runs/48297654143

The required PR review comment was:

`this is solid`

The PR should remain open and unmerged unless the Thinkschool mentor or
submission instructions explicitly request a merge. (PR #1 ended up
merged, so the revision below had to go in a new PR.)

### Revision after mentor review

Mentor feedback on the first submission:

-   The three Collection write routes had **no authorization policy**:
    `POST /api/collections`, `POST /api/collections/{id}/items`, and
    `DELETE /api/collections/{id}/items/{quoteId}`. Anyone, including
    anonymous callers, could change collections.
-   The submitted CI URL was a **push** run on `master`, not the run
    produced for the PR.

What was changed:

-   Added a `can-edit-collections` policy that requires the
    `scope=collections.write` claim, and applied it to all three
    Collection write routes. The read route (`GET /api/collections/{id}`)
    stays open.
-   Moved policy registration into one shared method,
    `AddQuotesAuthorization()` in `Authorization/AuthorizationPolicies.cs`.
    `Program.cs` and the test hosts both call it, so the tests exercise
    the real policy definitions instead of a copy.
-   Added `CollectionAuthorizationTests`. Each write route is tested
    against:
    -   anonymous caller -> `401`
    -   authenticated, no scope -> `403`
    -   authenticated with `quotes.write` only (another policy's
        scope) -> `403`
    -   authenticated with `collections.write` -> `201` / `200` / `204`

    The denial tests also assert that nothing was written, and the test
    data is seeded first, so the denial comes from the policy rather than
    from a missing collection.
-   Local test run: **31 passed, 0 failed** (19 original + 12 new).

Because PR #1 was already merged, a new branch was created from
`day-3-pr-base`:

-   `day-3-collection-policies` -- the revision, one commit (`32dc5e9`).

**Revision pull request:**\
https://github.com/sahilsb09/thinkbridge-thinkschool-sahil/pull/11

**Revision CI run (`pull_request` event, green -- this is the one to
submit):**\
https://github.com/sahilsb09/thinkbridge-thinkschool-sahil/actions/runs/48594128237

The CI log shows a `NU1903` warning: the package
`Microsoft.Bcl.Cryptography` 10.0.2 has a known high-severity
vulnerability. It is a warning, not a failure. Updating that package is
a follow-up, kept out of this PR.

## 11. Useful commands to remember

Run commands from the repository root (`C:\Thinkschool`) unless stated
otherwise.

### Run the integration tests

``` powershell
dotnet test .\day-3\piece3\QuotesApi.Tests\QuotesApi.Tests.csproj
```

### Check the current branch and working tree

``` powershell
git status
git branch --show-current
```

### Review changes before staging

``` powershell
git diff
git diff -- .github/workflows/day3-auth-tests.yml
```

### Stage only a specific file

``` powershell
git add .github/workflows/day3-auth-tests.yml
```

### Commit and push

``` powershell
git commit -m "Describe the change"
git push
```

Avoid staging unrelated files. Inspect `git status` before committing.

## 12. Interview/revision questions

Try answering these without looking at the notes:

1.  What is the difference between authentication and authorization?
2.  What is the difference between HTTP `401` and `403`?
3.  Why does an API need to validate JWT issuer, audience, signature,
    and expiry?
4.  Why support both an internal JWT scheme and an Entra JWT scheme?
5.  What is a policy scheme, and what does the `Smart` scheme do?
6.  What is a claim? How is a claim used by an authorization policy?
7.  Why should every mutating endpoint have an explicit authorization
    rule?
8.  Why might a permission check not be enough to protect a resource?
9.  What is refresh-token rotation?
10. How does refresh-token reuse detection help identify replay or
    theft?
11. Why use an in-memory database in integration tests?
12. Why should tests cover both `401` and `403`?
13. What does the GitHub Actions workflow verify?
14. Why should secrets and local database files stay out of Git?
15. Why was the submission PR opened against `day-3-pr-base` instead of
    `master`?

## 13. Explain the work in your own words

Use this as a starting point, not as a script to memorize:

> I secured the Quotes API with two JWT authentication paths: an
> internal token scheme and Microsoft Entra authentication for SPA
> users. A smart policy scheme routes bearer tokens to the appropriate
> validator. After authentication, authorization policies check the
> caller's permissions, and ownership checks protect individual quote
> resources. I also implemented refresh-token rotation with reuse
> detection to reduce the risk of replayed refresh tokens. I added
> integration tests for anonymous access, insufficient permissions,
> successful access, expired tokens, and revoked refresh-token chains.
> Finally, I configured GitHub Actions to run the authentication tests
> automatically.

Before an interview, be ready to explain the actual code path for one
request: how the bearer token is selected and validated, how claims are
created, how the policy is evaluated, and what response is returned when
access is denied.

------------------------------------------------------------------------

## Completion summary

-   Dual JWT authentication: implemented.
-   Refresh-token rotation and reuse detection: implemented.
-   Authorization policies and ownership checks: implemented, including
    `can-edit-collections` on all three Collection write routes.
-   Integration tests: **31 passed, 0 failed locally**.
-   GitHub Actions: green `pull_request` run on PR #11
    (run 48594128237).
-   Pull request: revision PR #11 (`day-3-collection-policies` ->
    `day-3-pr-base`) open for review. Original PR #1 is merged.
