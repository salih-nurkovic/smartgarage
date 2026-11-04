using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartGarage.API.Extensions;
using SmartGarage.Application.Services;

namespace SmartGarage.API.Controllers;

/// <summary>
/// Where Stripe reports what happened to a payment.
/// <para>
/// Stripe has no way to send a JWT, so the request is authenticated by its
/// <c>Stripe-Signature</c> instead (<see cref="StripeSignatureHandler"/>). One that does not
/// verify is answered 401 before the controller runs.
/// </para>
/// </summary>
[ApiController]
[Route("api/webhooks/stripe")]
public sealed class StripeWebhookController : ControllerBase
{
    private const string SignatureHeader = "Stripe-Signature";

    private readonly IPaymentService _payments;

    public StripeWebhookController(IPaymentService payments)
    {
        _payments = payments;
    }

    [Authorize(AuthenticationSchemes = AuthSchemes.StripeSignature)]
    [HttpPost]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        // The signature covers the exact bytes Stripe sent, so the body is read raw rather
        // than bound to a model and re-serialised.
        using var reader = new StreamReader(Request.Body);
        var payload = await reader.ReadToEndAsync(ct);

        await _payments.HandleWebhookAsync(payload, Request.Headers[SignatureHeader].ToString(), ct);
        return Ok();
    }
}
