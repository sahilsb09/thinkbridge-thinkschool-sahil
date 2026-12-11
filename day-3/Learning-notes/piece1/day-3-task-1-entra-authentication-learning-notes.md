# Day 3 -- Task 1: Microsoft Entra ID Authentication

## 1. What did we build?

We integrated **Microsoft Entra ID authentication** into our ASP.NET
Core Quotes API.

We tested a protected API endpoint using an access token issued by
Microsoft Entra ID. The request succeeded and created a quote.

**Successful test result:** `HTTP/1.1 200 OK`

------------------------------------------------------------------------

## 2. Program.cs -- Authentication setup

### Register authentication services

``` csharp
builder.Services.AddJwtAuthentication(builder.Configuration);
```

-   Registers the application's JWT authentication configuration.
-   Our setup supports internal JWT authentication and Microsoft Entra
    ID JWT authentication.
-   The configured smart scheme selects the appropriate authentication
    handler for the incoming token.

### Add authentication and authorization middleware

``` csharp
app.UseAuthentication();
app.UseAuthorization();
```

The order matters:

1.  `UseAuthentication()` identifies the caller by validating the bearer
    token.
2.  `UseAuthorization()` checks whether the authenticated caller is
    allowed to access the endpoint.

**Remember:** - Authentication = Who are you? - Authorization = What are
you allowed to access?

Authentication must run before authorization.

------------------------------------------------------------------------

## 3. How does Entra ID authentication work?

1.  A client obtains an access token from Microsoft Entra ID.
2.  The client sends the token to our API in the HTTP `Authorization`
    header.
3.  The API's authentication handler validates the token.
4.  If the token is valid, ASP.NET Core establishes the user's
    authenticated identity.
5.  Authorization checks whether the endpoint allows that identity.
6.  If access is allowed, the API processes the request.

The token is sent using the **Bearer** authentication scheme:

``` http
Authorization: Bearer <ACCESS_TOKEN>
```

Never share or commit a real access token. Treat it like a password.

------------------------------------------------------------------------

## 4. Important token concepts

  -----------------------------------------------------------------------
  Concept                             Meaning
  ----------------------------------- -----------------------------------
  Issuer (`iss`)                      Identifies who issued the token.
                                      Our API expects the configured
                                      Entra tenant.

  Audience (`aud`)                    Identifies the API for which the
                                      token was issued.

  Signature                           Allows the API to verify that the
                                      token was signed by a trusted
                                      issuer and has not been tampered
                                      with.

  Expiration (`exp`)                  Defines when the token expires.

  Scope (`scp`)                       Describes delegated permissions
                                      granted to the client, when using
                                      delegated access.
  -----------------------------------------------------------------------

**Important:** A token having a valid signature is not enough. The
issuer, audience, expiry, and other configured validation requirements
must also be correct.

------------------------------------------------------------------------

## 5. Generate an Entra access token using Azure CLI

We used this command in **Windows CMD**:

``` cmd
az account get-access-token --tenant <TENANT_ID> --resource <API_RESOURCE_URI> --query accessToken -o tsv
```

What the options mean:

-   `--tenant`: Specifies the Microsoft Entra tenant.
-   `--resource`: Specifies the API resource for which the token is
    requested.
-   `--query accessToken`: Selects only the access-token value.
-   `-o tsv`: Prints the value as plain text.

The command returns an access token. Do not paste the token into source
control, screenshots, or chat messages.

------------------------------------------------------------------------

## 6. Test the protected API using curl

Our protected endpoint:

``` http
POST http://localhost:5115/api/quotes
```

Example CMD command:

``` cmd
curl.exe -i -X POST "http://localhost:5115/api/quotes" -H "Authorization: Bearer <ENTRA_ACCESS_TOKEN>" -H "Content-Type: application/json" --data "{\"author\":\"Sahil\",\"text\":\"Learning Microsoft Entra ID authentication.\"}"
```

Request body:

``` json
{
  "author": "Sahil",
  "text": "Learning Microsoft Entra ID authentication."
}
```

### Actual successful response

``` http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
```

``` json
{
  "id": 7,
  "author": "Sahil",
  "text": "Learning Microsoft Entra ID authentication."
}
```

This confirms that our Entra-authenticated request successfully reached
the protected endpoint and created a quote.

------------------------------------------------------------------------

## 7. What could break authentication?

  -----------------------------------------------------------------------
  Problem                             Expected result / effect
  ----------------------------------- -----------------------------------
  Missing access token                `401 Unauthorized`

  Expired access token                `401 Unauthorized`

  Invalid token signature             `401 Unauthorized`

  Wrong issuer or tenant              `401 Unauthorized`

  Wrong audience                      `401 Unauthorized`

  Incorrect token validation          Authentication may fail, often with
  configuration                       `401`

  Missing required scope or role      Usually `403 Forbidden`, depending
                                      on the authorization policy

  Incorrect middleware order          Authentication or authorization may
                                      not work as intended

  Incorrect endpoint authorization    The endpoint may be unintentionally
  configuration                       unprotected or reject valid callers
  -----------------------------------------------------------------------

### 401 vs 403

-   **401 Unauthorized:** The request is not successfully authenticated.
    For example, the token is missing or invalid.
-   **403 Forbidden:** The caller is authenticated, but does not have
    the permission required by the endpoint.

------------------------------------------------------------------------

## 8. Quick revision

-   `AddJwtAuthentication()` registers the authentication configuration.
-   `UseAuthentication()` authenticates the caller.
-   `UseAuthorization()` checks access permissions.
-   Entra ID issues the access token.
-   The client sends the token as a Bearer token.
-   The API validates the token before allowing access to protected
    endpoints.
-   Issuer tells us who issued the token.
-   Audience tells us which API the token is meant for.
-   Signature validation helps establish that the token is trusted and
    unmodified.
-   A successful `curl` request returned `200 OK` and created a quote.

------------------------------------------------------------------------

## 9. Check your understanding

Try answering these without looking at the notes:

1.  What is the difference between authentication and authorization?
2.  Why must `UseAuthentication()` come before `UseAuthorization()`?
3.  What does the issuer (`iss`) represent?
4.  What does the audience (`aud`) represent?
5.  Why does our API validate the token signature?
6.  What is the difference between HTTP 401 and HTTP 403?
7.  Where does the client send the access token in an HTTP request?
8.  What did our successful `curl` test prove?

### One-minute explanation

"We integrated Microsoft Entra ID authentication into our ASP.NET Core
API. We registered the JWT authentication configuration in `Program.cs`
and added authentication and authorization middleware in the correct
order. We obtained an access token from Entra ID using Azure CLI and
sent it as a Bearer token in a curl request to our protected POST
endpoint. The API validated the token and successfully created a quote,
returning HTTP 200 OK."
