using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text.Json;

namespace CppPilot.Cloud;

// Brevo adds an unsubscribe header to every email, sign-in links included, and blocks later
// emails to an address that used it. When that address asks for a sign-in link again, the
// request is a new consent for that email: the block is released, but only when it came from
// the unsubscribe link, never after a bounce, a spam complaint, or a manual block.
public sealed class BrevoUnsubscribeRelease
{
    private const int MaximumPages = 10;
    private readonly HttpClient http;
    private readonly string apiKey;
    private readonly string sender;
    private readonly ILogger<BrevoUnsubscribeRelease> logger;

    public BrevoUnsubscribeRelease(HttpClient http, CloudOptions options, ILogger<BrevoUnsubscribeRelease> logger)
    {
        this.http = http;
        http.BaseAddress = new Uri(options.Email.BrevoApiUrl.TrimEnd('/') + "/");
        apiKey = options.Email.BrevoApiKey;
        sender = MailAddress.TryCreate(options.Email.From, out var from) ? from.Address : string.Empty;
        this.logger = logger;
    }

    // Never stops the email from being sent: Brevo then simply keeps the block.
    public async Task ReleaseAsync(string email, CancellationToken cancellationToken)
    {
        if (apiKey.Length == 0 || sender.Length == 0)
        {
            return;
        }
        try
        {
            if (!await IsUnsubscribedViaEmailAsync(email, cancellationToken))
            {
                return;
            }
            using var request = new HttpRequestMessage(HttpMethod.Delete, "smtp/blockedContacts/" + Uri.EscapeDataString(email));
            request.Headers.Add("api-key", apiKey);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                logger.LogInformation("An address that had used the unsubscribe link asked for a sign-in link again; its block was released.");
            }
            else
            {
                logger.LogWarning("Brevo did not release an unsubscribed address: HTTP {Status}.", (int)response.StatusCode);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException || exception is JsonException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("Brevo could not be asked about blocked addresses: {Error}.", exception.GetType().Name);
        }
    }

    private async Task<bool> IsUnsubscribedViaEmailAsync(string email, CancellationToken cancellationToken)
    {
        for (var page = 0; page < MaximumPages; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                "smtp/blockedContacts?limit=100&offset=" + page * 100 + "&senders=" + Uri.EscapeDataString(sender));
            request.Headers.Add("api-key", apiKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Brevo did not list blocked addresses: HTTP {Status}.", (int)response.StatusCode);
                return false;
            }
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (!document.RootElement.TryGetProperty("contacts", out var contacts) || contacts.ValueKind != JsonValueKind.Array)
            {
                return false;
            }
            foreach (var contact in contacts.EnumerateArray())
            {
                if (contact.TryGetProperty("email", out var address)
                    && string.Equals(address.GetString(), email, StringComparison.OrdinalIgnoreCase))
                {
                    return contact.TryGetProperty("reason", out var reason)
                        && reason.ValueKind == JsonValueKind.Object
                        && reason.TryGetProperty("code", out var code)
                        && code.GetString() == "unsubscribedViaEmail";
                }
            }
            if (contacts.GetArrayLength() < 100)
            {
                return false;
            }
        }
        return false;
    }
}
