using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using SmartGarage.Application.Abstractions;

namespace SmartGarage.API.Extensions;

/// <summary>
/// Authenticates a Stripe webhook by its <c>Stripe-Signature</c> header, an HMAC of the exact
/// body computed with the webhook secret. A request whose signature does not verify never
/// reaches the controller; it is answered 401 like any other unauthenticated call.
/// </summary>
public sealed class StripeSignatureHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private const string SignatureHeader = "Stripe-Signature";

    private readonly IStripeGateway _stripe;

    public StripeSignatureHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IStripeGateway stripe)
        : base(options, logger, encoder)
    {
        _stripe = stripe;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var signature = Request.Headers[SignatureHeader].ToString();
        if (string.IsNullOrEmpty(signature))
        {
            return AuthenticateResult.Fail("The request has no Stripe signature.");
        }

        // The controller reads the same bytes again, so the body is buffered and rewound.
        Request.EnableBuffering();
        using var reader = new StreamReader(Request.Body, leaveOpen: true);
        var payload = await reader.ReadToEndAsync(Context.RequestAborted);
        Request.Body.Position = 0;

        try
        {
            _stripe.ParseWebhook(payload, signature);
        }
#pragma warning disable CA1031 // Whatever makes the signature fail, the answer is the same: not authenticated.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Logger.LogWarning(exception, "Rejected a Stripe webhook whose signature did not verify.");
            return AuthenticateResult.Fail("The Stripe signature did not verify.");
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "Stripe")], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        ApiErrorWriter.WriteAsync(
            Context, StatusCodes.Status401Unauthorized, "Potpis zahtjeva nije ispravan.");
}
