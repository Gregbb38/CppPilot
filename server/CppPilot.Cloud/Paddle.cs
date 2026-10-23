using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CppPilot.Cloud;

public sealed class PaddleOptions
{
    // "sandbox" while testing, "live" in production.
    public string Environment { get; set; } = "sandbox";

    // Client-side token for Paddle.js (test_... in sandbox, live_... in production).
    public string ClientToken { get; set; } = string.Empty;

    // The Paddle price of the pro subscription (pri_...).
    public string ProPriceId { get; set; } = string.Empty;

    // Secrets read from PADDLE_API_KEY and PADDLE_WEBHOOK_SECRET when empty; never committed.
    public string ApiKey { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;

    public bool IsLive => string.Equals(Environment, "live", StringComparison.OrdinalIgnoreCase);
    public string ApiBaseUrl => IsLive ? "https://api.paddle.com/" : "https://sandbox-api.paddle.com/";
    public bool CheckoutConfigured => ClientToken.Length > 0 && ProPriceId.Length > 0;
}

public sealed record PaddleSubscriptionEvent(
    string? AccountId,
    string SubscriptionId,
    string CustomerId,
    string Status,
    DateTimeOffset OccurredAt,
    DateTimeOffset? EndsAt = null);

public static class PaddleWebhook
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(5);

    // Paddle-Signature: ts=<unix seconds>;h1=<hex HMAC-SHA256 of "ts:raw body"> (several h1
    // while a secret is rotated). The timestamp must be recent so that an event cannot be replayed.
    public static bool IsValid(string? header, string rawBody, string secret, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(header) || string.IsNullOrEmpty(secret))
        {
            return false;
        }
        string? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in header.Split(';'))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }
            var name = part.Substring(0, separator).Trim();
            var value = part.Substring(separator + 1).Trim();
            if (name == "ts")
            {
                timestamp = value;
            }
            else if (name == "h1")
            {
                signatures.Add(value);
            }
        }
        if (timestamp == null
            || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || (now - DateTimeOffset.FromUnixTimeSeconds(seconds)).Duration() > Tolerance)
        {
            return false;
        }
        var expected = Encoding.ASCII.GetBytes(Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(timestamp + ":" + rawBody))).ToLowerInvariant());
        return signatures.Any(signature => CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(signature.ToLowerInvariant()), expected));
    }

    // Only subscription events change a plan; the others are acknowledged and ignored.
    public static PaddleSubscriptionEvent? ReadSubscriptionEvent(string rawBody)
    {
        using var document = JsonDocument.Parse(rawBody);
        var root = document.RootElement;
        if (!root.TryGetProperty("event_type", out var type)
            || type.GetString()?.StartsWith("subscription.", StringComparison.Ordinal) != true
            || !root.TryGetProperty("data", out var data))
        {
            return null;
        }
        string? accountId = null;
        if (data.TryGetProperty("custom_data", out var custom) && custom.ValueKind == JsonValueKind.Object
            && custom.TryGetProperty("account_id", out var id) && id.ValueKind == JsonValueKind.String)
        {
            accountId = id.GetString();
        }
        // A cancellation scheduled for the end of the billing period keeps the subscription
        // active until then.
        DateTimeOffset? endsAt = null;
        if (data.TryGetProperty("scheduled_change", out var change) && change.ValueKind == JsonValueKind.Object
            && change.TryGetProperty("action", out var action) && action.GetString() == "cancel"
            && change.TryGetProperty("effective_at", out var effective) && effective.ValueKind == JsonValueKind.String)
        {
            endsAt = effective.GetDateTimeOffset();
        }
        return new PaddleSubscriptionEvent(
            accountId,
            data.GetProperty("id").GetString() ?? string.Empty,
            data.GetProperty("customer_id").GetString() ?? string.Empty,
            data.GetProperty("status").GetString() ?? string.Empty,
            root.GetProperty("occurred_at").GetDateTimeOffset(),
            endsAt);
    }

    // A late payment keeps the plan while Paddle retries it; a scheduled cancellation keeps it
    // until Paddle reports the subscription as canceled.
    public static string PlanFor(string status) => status switch
    {
        "active" or "trialing" or "past_due" => "pro",
        _ => "free"
    };
}

public sealed class PaddleClient
{
    private readonly HttpClient http;
    private readonly ILogger<PaddleClient> logger;

    public PaddleClient(HttpClient http, PaddleOptions options, ILogger<PaddleClient> logger)
    {
        this.http = http;
        this.logger = logger;
        http.BaseAddress = new Uri(options.ApiBaseUrl);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
    }

    // Deleting an account ends its subscription at once, so that it is not charged again.
    public async Task<bool> CancelSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new { effective_from = "immediately" });
        using var response = await http.PostAsync(
            "subscriptions/" + Uri.EscapeDataString(subscriptionId) + "/cancel",
            new StringContent(body, Encoding.UTF8, "application/json"),
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            await LogFailureAsync("cancel a subscription", response, cancellationToken);
        }
        return response.IsSuccessStatusCode;
    }

    // A one-time link to the customer portal, where the customer updates the payment method or
    // cancels. Paddle's links expire: they are never stored.
    public async Task<string?> CreatePortalLinkAsync(string customerId, string subscriptionId, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new { subscription_ids = new[] { subscriptionId } });
        using var response = await http.PostAsync(
            "customers/" + Uri.EscapeDataString(customerId) + "/portal-sessions",
            new StringContent(body, Encoding.UTF8, "application/json"),
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            await LogFailureAsync("create a customer portal session", response, cancellationToken);
            return null;
        }
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return document.RootElement.GetProperty("data").GetProperty("urls")
            .GetProperty("general").GetProperty("overview").GetString();
    }

    // Paddle's error code says why, for example forbidden when the API key lacks a permission.
    private async Task LogFailureAsync(string action, HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string? code = null;
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            code = document.RootElement.GetProperty("error").GetProperty("code").GetString();
        }
        catch (Exception exception) when (exception is JsonException || exception is KeyNotFoundException
            || exception is InvalidOperationException)
        {
        }
        logger.LogError("Paddle could not {Action}: HTTP {Status}, error {Code}.", action, (int)response.StatusCode, code ?? "unknown");
    }
}
