using System.Collections.Concurrent;
using System.Text.Json;
using SmartGarage.Application.Abstractions;

namespace SmartGarage.IntegrationTests.Support;

/// <summary>
/// Stands in for Stripe so the payment flow can be tested without the network. A test decides
/// what Stripe "says" about an intent; the code under test has to find out the same way it does
/// in production - by asking.
/// </summary>
public sealed class FakeStripeGateway : IStripeGateway
{
    public const string ValidSignature = "t=1,v1=fake-signature";

    private readonly ConcurrentDictionary<string, StripeIntent> _intents = new();
    private readonly ConcurrentDictionary<string, long> _amounts = new();
    private readonly ConcurrentDictionary<string, string> _byIdempotencyKey = new();
    private readonly ConcurrentDictionary<string, StripeRefundResult> _refunds = new();
    private readonly ConcurrentDictionary<string, StripeRefundResult> _refundsById = new();
    private int _sequence;

    public string PublishableKey => "pk_test_fake";

    public Task<StripeIntent> CreatePaymentIntentAsync(
        long amountMinor,
        string currency,
        IReadOnlyDictionary<string, string> metadata,
        string idempotencyKey,
        CancellationToken ct)
    {
        // Like Stripe: the same idempotency key always returns the same intent.
        var id = _byIdempotencyKey.GetOrAdd(idempotencyKey, _ =>
        {
            var newId = $"pi_fake_{Interlocked.Increment(ref _sequence)}";
            _amounts[newId] = amountMinor;
            _intents[newId] = new StripeIntent(newId, $"{newId}_secret", "requires_payment_method", 0, null, null);
            return newId;
        });

        return Task.FromResult(_intents[id]);
    }

    private readonly ConcurrentDictionary<string, bool> _unreachable = new();

    public Task<StripeIntent> GetPaymentIntentAsync(string paymentIntentId, CancellationToken ct) =>
        _unreachable.TryRemove(paymentIntentId, out _)
            ? throw new HttpRequestException("Stripe is not reachable.")
            : Task.FromResult(_intents[paymentIntentId]);

    public Task<StripeRefundResult> CreateRefundAsync(
        string paymentIntentId,
        long amountMinor,
        string idempotencyKey,
        CancellationToken ct) =>
        Task.FromResult(_refunds.GetOrAdd(
            idempotencyKey,
            _ =>
            {
                var refund = new StripeRefundResult($"re_fake_{Interlocked.Increment(ref _sequence)}", NextRefundStatus);
                _refundsById[refund.Id] = refund;
                return refund;
            }));

    public Task<StripeRefundResult> GetRefundAsync(string refundId, CancellationToken ct) =>
        Task.FromResult(_refundsById[refundId]);

    /// <summary>What Stripe answers to the next refund request; "pending" holds it unconfirmed.</summary>
    public string NextRefundStatus { get; set; } = "succeeded";

    /// <summary>Stripe settles a refund it had left pending.</summary>
    public void SettleRefund(string refundId, string status) =>
        _refundsById[refundId] = _refundsById[refundId] with { Status = status };

    public static string RefundEventFor(string eventId, string refundId, string paymentIntentId, string status) =>
        JsonSerializer.Serialize(new
        {
            id = eventId,
            type = "refund.updated",
            data = new { @object = new { id = refundId, @object = "refund", payment_intent = paymentIntentId, status } },
        });

    public StripeWebhookEvent ParseWebhook(string payload, string signatureHeader)
    {
        if (signatureHeader != ValidSignature)
        {
            throw new InvalidOperationException("Signature does not match.");
        }

        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        var data = root.GetProperty("data").GetProperty("object");

        // Shaped like StripeGateway's mapping: a refund event names its intent separately.
        return data.GetProperty("object").GetString() == "refund"
            ? new StripeWebhookEvent(
                root.GetProperty("id").GetString()!,
                root.GetProperty("type").GetString()!,
                data.GetProperty("payment_intent").GetString(),
                data.GetProperty("id").GetString(),
                data.GetProperty("status").GetString())
            : new StripeWebhookEvent(
                root.GetProperty("id").GetString()!,
                root.GetProperty("type").GetString()!,
                data.GetProperty("id").GetString(),
                null,
                null);
    }

    /// <summary>The customer completed the payment sheet and the card was charged.</summary>
    public void Succeed(string paymentIntentId) =>
        _intents[paymentIntentId] = _intents[paymentIntentId] with
        {
            Status = "succeeded",
            AmountReceivedMinor = _amounts[paymentIntentId],
            LatestChargeId = $"ch_{paymentIntentId}",
            FailureMessage = null,
        };

    /// <summary>The card was declined; Stripe puts the intent back to waiting for a payment method.</summary>
    public void Decline(string paymentIntentId, string message) =>
        _intents[paymentIntentId] = _intents[paymentIntentId] with
        {
            Status = "requires_payment_method",
            FailureMessage = message,
        };

    /// <summary>The next question about this intent fails, as when the network drops.</summary>
    public void FailNextLookup(string paymentIntentId) => _unreachable[paymentIntentId] = true;

    public static string EventFor(string eventId, string type, string paymentIntentId) =>
        JsonSerializer.Serialize(new
        {
            id = eventId,
            type,
            data = new { @object = new { id = paymentIntentId, @object = "payment_intent" } },
        });
}
