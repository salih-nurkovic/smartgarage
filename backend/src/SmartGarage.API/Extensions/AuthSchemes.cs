namespace SmartGarage.API.Extensions;

/// <summary>
/// The authentication schemes besides the ordinary bearer token. Each one lets an endpoint
/// that cannot carry a normal JWT still require proof of who is calling, instead of being
/// left anonymous.
/// </summary>
public static class AuthSchemes
{
    /// <summary>
    /// The access token of the session being renewed. Signature, issuer and audience are
    /// checked as usual; only its lifetime is not, because renewing an expired token is the
    /// whole point of the refresh endpoint.
    /// </summary>
    public const string RefreshSession = "RefreshSession";

    /// <summary>Stripe's HMAC signature over the webhook body; Stripe cannot send a JWT.</summary>
    public const string StripeSignature = "StripeSignature";
}

/// <summary>Rate limits; the numbers come from <c>.env</c>.</summary>
public static class RateLimitPolicies
{
    /// <summary>The endpoints a signed-out caller can reach: sign-in, registration and password reset.</summary>
    public const string Anonymous = "anonymous";
}
