using System.Net;
using System.Net.Mail;

namespace CppPilot.Cloud;

public sealed class EmailOptions
{
    // "console" writes messages to the service log (development only); "smtp" sends them.
    public string Mode { get; set; } = "console";
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string Username { get; set; } = string.Empty;

    // Read from SMTP_PASSWORD when empty; never committed.
    public string Password { get; set; } = string.Empty;
    public string From { get; set; } = string.Empty;

    // Brevo's API, used to release an address that unsubscribed from sign-in emails when it
    // asks for one again. Read from BREVO_API_KEY when empty; optional.
    public string BrevoApiKey { get; set; } = string.Empty;
    public string BrevoApiUrl { get; set; } = "https://api.brevo.com/v3";
}

public sealed class EmailSender
{
    private readonly EmailOptions options;
    private readonly ILogger logger;
    private readonly BrevoUnsubscribeRelease? release;

    public EmailSender(EmailOptions options, ILogger logger, BrevoUnsubscribeRelease? release = null)
    {
        this.options = options;
        this.logger = logger;
        this.release = release;
    }

    public async Task SendAsync(string to, string subject, string text, CancellationToken cancellationToken)
    {
        if (!string.Equals(options.Mode, "smtp", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Email to {To} (console mode, not sent): {Subject}\n{Text}", to, subject, text);
            return;
        }
        // Every email of the service answers a request of its recipient.
        if (release != null)
        {
            await release.ReleaseAsync(to, cancellationToken);
        }
        using var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(options.Username, options.Password)
        };
        using var message = new MailMessage(options.From, to, subject, text);
        await client.SendMailAsync(message, cancellationToken);
    }
}
