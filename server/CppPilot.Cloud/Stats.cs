using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace CppPilot.Cloud;

// Where visitors of the website come from and how far they go toward a subscription, as daily
// totals without cookies, addresses, or accounts. Links of the extension carry ?from=vs, links
// of its manifest ?from=listing, links of the Marketplace description ?from=marketplace, and
// links of the YouTube video descriptions ?from=youtube, and links of the GitHub repository
// ?from=github:
// Cloudflare Web Analytics ignores query strings, and a browser opened by Visual Studio sends no
// referrer. The website's links to the Marketplace go through /install, counted by page.
public static class Stats
{
    public const string Funnel = "funnel";

    public const string SignInStarted = "signin-started";
    public const string SignInEmailSent = "signin-email-sent";
    public const string SignInConfirmationOpened = "signin-confirmation-opened";
    public const string SignInConfirmed = "signin-confirmed";
    public const string SignedIn = "signed-in";
    public const string CheckoutLink = "checkout-link";
    public const string CheckoutOpened = "checkout-opened";
    public const string Subscribed = "subscribed";
    public const string Unsubscribed = "unsubscribed";

    // What became of the requests Codex sent through the relay; the name is the outcome.
    public const string Relay = "relay";
    public const string RelayAnswered = "answered";
    public const string RelayProviderError = "provider-error";
    public const string RelayUnreachable = "provider-unreachable";
    public const string RelayKeyRefused = "provider-key-refused";

    private static readonly (string Name, string Label)[] RelayOutcomes =
    {
        (RelayAnswered, "Answered"),
        (RelayKeyRefused, "Failed: the service's OpenAI key was refused"),
        (RelayProviderError, "Failed: error from the AI provider"),
        (RelayUnreachable, "Failed: AI provider not reached"),
        ("invalid_token", "Refused: invalid token"),
        ("cpppilot_chat_not_included", "Refused: chat not in the plan"),
        ("cpppilot_quota_exceeded", "Refused: monthly allowance used up"),
        ("cpppilot_weekly_quota_exceeded", "Refused: weekly allowance used up"),
        ("cpppilot_capacity", "Refused: daily spending cap"),
        ("cpppilot_concurrency", "Refused: too many requests at once"),
        ("cpppilot_unavailable", "Refused: no price for the model"),
        ("invalid_request", "Refused: invalid request")
    };

    // Setup steps the extension reports for signed-in Cloud users; the name is the step.
    public const string Client = "client";

    private static readonly (string Name, string Label)[] ClientEvents =
    {
        ("codex-download-offered", "Codex download offered"),
        ("codex-download-declined", "Codex download declined"),
        ("codex-download-succeeded", "Codex downloaded"),
        ("codex-download-failed", "Codex download failed")
    };

    public static bool IsClientEvent(string name) => ClientEvents.Any(item => item.Name == name);

    // The CppPilot actions Cloud users start in Visual Studio; the extension reports each one
    // once, as "action-" and the name, when Codex starts. Nothing of the code or the prompt.
    public const string Action = "action";
    public const string ActionEventPrefix = "action-";

    private static readonly (string Name, string Label)[] Actions =
    {
        ("explain-errors", "Explain build errors"),
        ("fix-build", "Fix all build errors"),
        ("fix-diagnostic", "Fix one error"),
        ("explain-warnings", "Explain warnings"),
        ("fix-warnings", "Fix warnings"),
        ("analyze-crash", "Analyze a crash"),
        ("fix-crash", "Fix a crash"),
        ("review-changes", "Review changes or a branch"),
        ("review-file", "Review a file"),
        ("review-file-changes", "Review the changes of a file"),
        ("review-ai-changes", "Review the AI's changes"),
        ("fix-review", "Fix review findings"),
        ("analyze-project", "Analyze the project configuration"),
        ("commit-message", "Write a commit message"),
        ("chat", "Chat turn")
    };

    // The action name of a client event, or null when the event is not a known action.
    public static string? ActionOf(string eventName) =>
        eventName.StartsWith(ActionEventPrefix, StringComparison.Ordinal)
        && Actions.Any(item => item.Name == eventName.Substring(ActionEventPrefix.Length))
            ? eventName.Substring(ActionEventPrefix.Length)
            : null;

    // The source of the clicks on the website's links to the Marketplace; the name is the page.
    public const string Install = "install";

    private static readonly (string Source, string Label)[] Sources =
    {
        ("vs", "CppPilot in Visual Studio"),
        ("listing", "Extension links (Extensions dialog, Marketplace sidebar)"),
        ("marketplace", "Marketplace description"),
        ("youtube", "YouTube video descriptions"),
        ("github", "GitHub repository")
    };

    private static readonly (string Name, string Label)[] Steps =
    {
        (SignInStarted, "Sign-ins started from Visual Studio"),
        (SignInEmailSent, "Sign-in emails sent"),
        (SignInConfirmationOpened, "Sign-in confirmation page views"),
        (SignInConfirmed, "Sign-ins confirmed in the browser"),
        (SignedIn, "Sign-ins completed"),
        (CheckoutLink, "Checkout links given"),
        (CheckoutOpened, "Checkout pages opened"),
        (Subscribed, "Subscriptions started"),
        (Unsubscribed, "Subscriptions ended")
    };

    private static readonly HashSet<string> CountedPages = new(StringComparer.Ordinal)
    {
        "/", "/docs", "/features", "/get-started", "/pricing", "/errors", "/guides", "/terms", "/refunds", "/privacy", "/account"
    };

    // The pages counted together under "<prefix>*".
    private static readonly string[] CountedSections = { "/errors/", "/guides/", "/features/" };

    private static readonly string[] Robots = { "bot", "crawl", "spider", "slurp", "preview", "fetch", "monitor", "curl", "wget", "python" };

    // The source of a page visit, or null when it comes from elsewhere or is not counted.
    public static string? VisitSource(string? from, string? userAgent)
    {
        var source = Sources.FirstOrDefault(known => string.Equals(known.Source, from, StringComparison.Ordinal)).Source;
        return source == null || IsRobot(userAgent) ? null : source;
    }

    // The page an install click came from, or null when it is not a page of the website or comes from a robot.
    public static string? InstallPage(string? page, string? userAgent) =>
        SitePages.IsPublicPage(page) && !IsRobot(userAgent) ? page : null;

    // A redirect request alone is not evidence of a click: crawlers and link checkers
    // follow it too. Require the browser's user-activation signal and reject prefetches.
    // Clients without Fetch Metadata still reach the Marketplace, but are not counted.
    public static bool IsInstallNavigation(HttpRequest request) =>
        HttpMethods.IsGet(request.Method)
        && request.Headers["Sec-Fetch-User"] == "?1"
        && request.Headers["Sec-Fetch-Mode"] == "navigate"
        && request.Headers["Sec-Fetch-Dest"] == "document"
        && !request.Headers.ContainsKey("Purpose")
        && !request.Headers.ContainsKey("Sec-Purpose");

    private static bool IsRobot(string? userAgent) =>
        string.IsNullOrWhiteSpace(userAgent) || Robots.Any(robot => userAgent.Contains(robot, StringComparison.OrdinalIgnoreCase));

    // The counted name of a path: each error guide, how-to guide, or feature page is counted with the others of its kind.
    public static string? PageName(string path)
    {
        path = SitePages.EnglishPath(path);
        var page = path.Length > 1 ? path.TrimEnd('/') : path;
        if (CountedPages.Contains(page))
        {
            return page;
        }
        var section = CountedSections.FirstOrDefault(prefix => page.StartsWith(prefix, StringComparison.Ordinal) && page.Length > prefix.Length);
        return section == null ? null : section + "*";
    }

    // HTTP Basic authentication with any user name: the password is the configured one. With no
    // password configured, the page does not exist.
    public static bool IsAuthorized(string? header, string password)
    {
        if (string.IsNullOrEmpty(password) || header == null || !header.StartsWith("Basic ", StringComparison.Ordinal))
        {
            return false;
        }
        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Substring(6).Trim()));
        }
        catch (FormatException)
        {
            return false;
        }
        var separator = decoded.IndexOf(':');
        if (separator < 0)
        {
            return false;
        }
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(decoded.Substring(separator + 1))),
            SHA256.HashData(Encoding.UTF8.GetBytes(password)));
    }

    public static IResult Page(IReadOnlyList<EventCount> counts, DateTimeOffset now, IReadOnlyList<PlanUsage>? usage = null)
    {
        var today = AccountStore.CurrentDay(now);
        var periods = new[] { (Days: 1, Label: "Today"), (Days: 7, Label: "7 days"), (Days: 30, Label: "30 days"), (Days: 90, Label: "90 days") };
        var firstDays = periods.Select(period => AccountStore.CurrentDay(now.AddDays(1 - period.Days))).ToArray();

        string Cells(Func<EventCount, bool> match) => string.Concat(firstDays.Select(first =>
            "<td>" + counts.Where(count => string.CompareOrdinal(count.Day, first) >= 0 && match(count)).Sum(count => count.Count)
                .ToString(CultureInfo.InvariantCulture) + "</td>"));

        var header = "<tr><th></th>" + string.Concat(periods.Select(period => "<th>" + period.Label + "</th>")) + "</tr>";
        var body = new StringBuilder();
        body.Append("<p class=\"muted\">UTC days, today is ").Append(today)
            .Append(". Visits count the pages opened from a tagged link, robots excluded.</p>");

        body.Append("<h2>Toward a subscription</h2><table>").Append(header);
        foreach (var (name, label) in Steps)
        {
            body.Append("<tr><td>").Append(Encode(label)).Append("</td>")
                .Append(Cells(count => count.Source == Funnel && count.Name == name)).Append("</tr>");
        }
        body.Append("</table><p class=\"muted\">Sign-in counts are events, not unique accounts. Email resends and repeated page views count again. "
            + "Confirmation page views may include mail scanners; only an explicit confirmation approves a sign-in. "
            + "Completed sign-ins are confirmations retrieved by Visual Studio. "
            + "Email, confirmation view, and browser confirmation counts are available only since these steps were added.</p>");

        if (usage != null)
        {
            body.Append("<h2>Accounts and usage this month</h2><table><tr><th>Plan</th><th>Accounts</th><th>Active this month</th><th>Requests</th><th>Cost (USD)</th></tr>");
            foreach (var plan in usage)
            {
                body.Append("<tr><td>").Append(Encode(plan.Plan)).Append("</td><td>")
                    .Append(plan.Accounts.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
                    .Append(plan.ActiveAccounts.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
                    .Append(plan.Requests.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
                    .Append(plan.CostUsd.ToString("0.0000", CultureInfo.InvariantCulture)).Append("</td></tr>");
            }
            body.Append("</table><p class=\"muted\">Active accounts sent at least one answered request this UTC month. "
                + "Accounts are counted under their current plan.</p>");
        }

        body.Append("<h2>Codex download in Visual Studio</h2><table>").Append(header);
        foreach (var (name, label) in ClientEvents)
        {
            body.Append("<tr><td>").Append(Encode(label)).Append("</td>")
                .Append(Cells(count => count.Source == Client && count.Name == name)).Append("</tr>");
        }
        body.Append("</table><p class=\"muted\">Reported by versions of CppPilot released after 1.13.4, only for signed-in Cloud users without a complete Codex. "
            + "Offered minus declined, downloaded and failed are setups closed or cancelled during the download.</p>");

        body.Append("<h2>Cloud actions in Visual Studio</h2><table>").Append(header);
        foreach (var (name, label) in Actions)
        {
            body.Append("<tr><td>").Append(Encode(label)).Append("</td>")
                .Append(Cells(count => count.Source == Action && count.Name == name)).Append("</tr>");
        }
        body.Append("</table><p class=\"muted\">Reported by versions of CppPilot released after 1.13.6, once per action when Codex starts with CppPilot Cloud. "
            + "Users of their own Codex or Claude account send nothing.</p>");

        body.Append("<h2>Requests from Codex</h2><table>").Append(header);
        foreach (var (name, label) in RelayOutcomes)
        {
            body.Append("<tr><td>").Append(Encode(label)).Append("</td>")
                .Append(Cells(count => count.Source == Relay && count.Name == name)).Append("</tr>");
        }
        body.Append("</table><p class=\"muted\">One Codex action sends several requests. Counted since this table was added.</p>");

        body.Append("<p class=\"muted\">Install clicks count user-activated browser navigations to the Marketplace, not installations or unique visitors. "
            + "Browsers without the activation signal are excluded. Earlier counts used a less strict filter and may include automated requests. "
            + "Visit tables count only tagged links, so they do not include all website visits.</p>");

        foreach (var (source, label) in Sources.Append((Install, "Install clicks on the website, by page")))
        {
            var pages = counts.Where(count => count.Source == source).Select(count => count.Name).Distinct()
                .OrderBy(name => name, StringComparer.Ordinal).ToList();
            body.Append("<h2>").Append(source == Install ? string.Empty : "Visits from ").Append(Encode(label)).Append("</h2><table>").Append(header)
                .Append("<tr><td><strong>All pages</strong></td>").Append(Cells(count => count.Source == source)).Append("</tr>");
            foreach (var page in pages)
            {
                body.Append("<tr><td>").Append(Encode(page)).Append("</td>")
                    .Append(Cells(count => count.Source == source && count.Name == page)).Append("</tr>");
            }
            body.Append("</table>");
        }
        return Pages.Page("CppPilot Cloud statistics", body.ToString());
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
