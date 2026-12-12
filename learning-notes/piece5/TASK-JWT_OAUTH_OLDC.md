# Task 5 – JWT, OAuth 2.0 and OpenID Connect (OIDC)

## 1. What was the objective?

Understand the difference between JWT, OAuth 2.0, and OIDC, and identify which token an SPA should send when calling an API protected by Microsoft Entra ID.

## 2. Core concepts

### JWT (JSON Web Token)

- JWT is a token format used to carry claims (information) between parties.
- It consists of a header, payload, and signature.
- It can be issued by our own authentication server or an external identity provider.
- A JWT is not automatically secure. The application must validate it properly.

**Remember:** JWT tells us the token's format, not its purpose.

### OAuth 2.0

- OAuth 2.0 is an authorization framework.
- It allows an application to access a protected resource on behalf of a user.
- It uses access tokens to grant permission to access APIs.
- It is not an authentication protocol by itself.

**Example:** A user allows an application to access their calendar.

### OpenID Connect (OIDC)

- OIDC is an authentication layer built on top of OAuth 2.0.
- It standardizes how an application verifies a user's identity.
- It introduces the ID token, which is a JWT.
- It is supported by providers such as Microsoft Entra ID, Google, and Auth0.

**Remember:** OIDC answers "Who is the user?"

## 3. Difference between the three

| Concept | Main purpose | Important detail |
|---|---|---|
| JWT | Token format | Carries claims |
| OAuth 2.0 | Authorization | Grants API access |
| OIDC | Authentication | Establishes user identity |

## 4. ID token vs Access token vs Refresh token

### ID token
- Tells the SPA who signed in.
- Used by the client to establish the user's authenticated identity.
- Not intended to authorize requests to your Quotes API.

### Access token
- Grants access to a specific API.
- Sent with API requests using the Bearer scheme.
- The API validates it before processing the request.

### Refresh token
- Used to obtain new access tokens when appropriate.
- Not sent to the API for normal requests.
- Must be protected because someone who steals it may obtain new access tokens.

## 5. Task exercise – Correct answer

**Question:**

Your API will be called by a SPA where users sign in via Microsoft Entra ID. Which token does the SPA send on each API request?

**Correct answer:**

An access token obtained from Microsoft Entra ID and validated by your API against Entra's signing keys (JWKS).

### Why is this correct?

The SPA obtains an access token intended specifically for the Quotes API. It sends that token in the Authorization header.

Example:

```http
GET /api/quotes
Authorization: Bearer <access_token>
```

The API validates:

1. Signature – Was the token signed by a trusted issuer?
2. Issuer – Was it issued by the expected Entra tenant?
3. Audience – Was it intended for this API?
4. Expiration – Is the token still valid?
5. Scopes or roles – Does the caller have permission?

**Technical note:** A SPA commonly uses Microsoft Authentication Library (MSAL) with the OAuth 2.0 authorization code flow and PKCE. The access token is obtained through the token endpoint after authorization, rather than simply treating the authorize endpoint as the token issuer.

## 6. Why are the other answers incorrect?

| Option | Reason |
|---|---|
| ID token | Identifies the user to the SPA; it is not the API access token. |
| Access token | Correct: intended for the Quotes API. |
| Custom JWT | Not needed when the API trusts Entra ID directly. |
| Refresh token | Used to obtain new tokens, not for normal API requests. |

## 7. How the authentication flow works

1. User opens the SPA.
2. SPA redirects the user to Microsoft Entra ID to sign in.
3. Entra ID authenticates the user.
4. SPA obtains an ID token and an access token through the OIDC/OAuth flow.
5. SPA sends the access token to the Quotes API.
6. Quotes API validates the token.
7. If valid and authorized, the API returns the requested data.

## 8. What would break this?

1. **Accepting the wrong token:** If the API accepts an ID token instead of an access token, it may authorize requests using a token intended for a different purpose.
2. **Missing validation:** If the API does not verify the signature, issuer, audience, expiration, and permissions, unauthorized requests could be accepted.
3. **Refresh token exposure:** If an attacker steals a refresh token, they may be able to obtain new access tokens.

## 9. What did I learn this session?

I learned the difference between JWT, OAuth 2.0, and OIDC. JWT is a token format, OAuth 2.0 handles delegated authorization, and OIDC handles authentication. For an API protected by Microsoft Entra ID, the SPA should send an access token that the API validates.

## 10. Interview revision questions

**Q1. Is JWT an authentication protocol?**

No. JWT is a token format.

**Q2. What is OAuth 2.0 used for?**

It allows applications to access protected resources with appropriate authorization.

**Q3. What is OIDC?**

An authentication layer built on top of OAuth 2.0.

**Q4. What is the difference between an ID token and an access token?**

An ID token identifies the user to the client. An access token authorizes access to a resource API.

**Q5. Should an API accept an ID token?**

Normally, no. It should accept and validate an access token intended for that API.

**Q6. What is JWKS?**

JSON Web Key Set. It contains public keys that an API can use to verify token signatures.

**Q7. Why do we validate the audience?**

To ensure the token was issued for the API receiving the request.

**Q8. Do we need to create our own JWT when using Microsoft Entra ID?**

Not necessarily. The API can trust and validate access tokens issued by Entra ID.

## 11. Quick memory trick

- JWT = Token format
- OAuth 2.0 = Authorization
- OIDC = Authentication
- ID token = Who is the user?
- Access token = What API can the client access?
- Refresh token = How can the client obtain a new access token?

**Final takeaway:** Never choose a token only because it is a JWT or because it lasts longer. Choose it based on its intended purpose and audience.