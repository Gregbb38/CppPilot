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
}

public sealed class EmailSender
{
    private readonly EmailOptions options;
    private readonly ILogger logger;

    public EmailSender(EmailOptions options, ILogger logger)
    {
        this.options = options;
        this.logger = logger;
    }

    public async Task SendAsync(string to, string subject, string text, CancellationToken cancellationToken)
    {
        if (!string.Equals(options.Mode, "smtp", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Email to {To} (console mode, not sent): {Subject}\n{Text}", to, subject, text);
            return;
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
