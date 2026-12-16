using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CppPilot.Cloud;

public sealed class SiteOptions
{
    public string Language { get; private set; } = "en";
    public string RequestQuery { get; private set; } = string.Empty;
    public SiteOptions ForLanguage(string language, string query = "")
    {
        var copy = (SiteOptions)MemberwiseClone();
        copy.Language = SitePages.Languages.Any(item => item.Code == language) ? language : "en";
        copy.RequestQuery = query;
        return copy;
    }
    // The legal seller shown in the terms and the privacy policy. Empty values are shown as
    // "to be completed" so that a missing one cannot go unnoticed.
    public string SellerName { get; set; } = string.Empty;
    public string SellerAddress { get; set; } = string.Empty;
    public string ContactEmail { get; set; } = string.Empty;
    public string MarketplaceUrl { get; set; } = "https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot";
    public string ProPrice { get; set; } = "10 EUR per month, VAT included";
    public int RefundDays { get; set; } = 14;
    public string UpdatedOn { get; set; } = "2026-12-04";

    // The address search engines should index; the same pages served from another host point to it.
    public string Url { get; set; } = "https://cpppilot.com";

    // The token of the site in Cloudflare Web Analytics, which counts visits without cookies. Empty: no analytics.
    public string WebAnalyticsToken { get; set; } = "aab89cf4d0fb478b876f672b1a429148";
}

// The public website: what CppPilot does, the CppPilot Cloud plans, and the policies Paddle
// requires before it sells a product.
public static partial class SitePages
{
    // The pages listed in the sitemap.
    private static readonly string[] Paths = ["/", "/docs", "/features", "/get-started", "/errors", "/guides", "/pricing", "/terms", "/refunds", "/privacy"];

    // The last day the content of the public pages changed, given to search engines in the sitemap.
    // Update it with the pages, never automatically: a date that changes without the content is ignored.
    private const string ContentUpdated = "2026-11-12";
    private const string ReferenceUpdated = "2026-12-04";

    // While the domain is new, search engines index the home page in every language, the other English
    // pages, and of the error guides only those whose video is on YouTube, so they judge fewer pages,
    // the strongest ones. The other pages stay open to visitors with noindex, outside the sitemap and
    // the language alternates.
    public static bool IsIndexed(string path, string language)
    {
        path = EnglishPath(path);
        return path == "/"
            || language == "en" && (!path.StartsWith("/errors/", StringComparison.Ordinal)
                || PageVideoOf(path) is { } video && YouTubeUrl(video.Name) != null);
    }

    // The languages of a page that search engines index, for its language alternates.
    private static WebsiteLanguage[] IndexedLanguages(string path) =>
        Languages.Where(language => IsIndexed(path, language.Code)).ToArray();

    // Pages rewritten after ReferenceUpdated, with the day of their last change.
    private static readonly Dictionary<string, string> PageUpdated = new(StringComparer.Ordinal)
    {
        ["/errors/c4996"] = "2026-12-16",
    };

    // A page whose video got its YouTube link changed on that day.
    private static string ContentDate(string path)
    {
        var date = path is "/docs" or "/errors" or "/features" or "/guides"
            || path.StartsWith("/errors/", StringComparison.Ordinal)
            || path.StartsWith("/features/", StringComparison.Ordinal)
            || path.StartsWith("/guides/", StringComparison.Ordinal) ? ReferenceUpdated
            : path is "/" ? "2026-11-13" : path is "/get-started" ? "2026-12-06" : ContentUpdated;
        if (PageUpdated.TryGetValue(path, out var updated) && string.CompareOrdinal(updated, date) > 0)
        {
            date = updated;
        }
        return PageVideoOf(path) is { } video && YouTubeLinked(video.Name) is { } linked && string.CompareOrdinal(linked, date) > 0
            ? linked
            : date;
    }

    // The image shown when a page is shared on social networks or in chats.
    private const string PreviewImage = "/images/build-errors.png";

    // The questions of the home page, also given to search engines as an FAQ. The answers are HTML.
    private static readonly (string Question, string Answer)[] Questions =
    [
        ("Do I need both Codex and Claude?", "No. Choose either Codex or Claude Code with your own account. If you have neither, "
            + "CppPilot Cloud provides AI access through an email sign-in, without a separate Codex or Claude account. "
            + "See <a href=\"/get-started\">how to set up each option</a>."),
        ("Is CppPilot free?", "The extension is free. With your own Codex or Claude account, no CppPilot subscription is required; "
            + "your provider's terms and usage limits apply. If you have neither account, CppPilot Cloud offers Free and Pro plans with "
            + "different AI allowances. See the "
            + "<a href=\"/pricing\">plans</a>."),
        ("Which versions of Visual Studio are supported?", "Visual Studio 2022 and later, including Visual Studio 2026, with the MSVC C++ build "
            + "tools. A separate package is available for Visual Studio 2019. Git is needed for the review features."),
        ("Does CppPilot change my code without asking?", "No. Explanations, reviews, and analyses never change a file. A fix starts only when "
            + "you choose it, and every command, file change, build, breakpoint, or debugger step the AI asks for appears in Visual Studio "
            + "for your approval."),
        ("Which AI model answers?", "With your own account, the Codex or Claude model you choose in CppPilot. With CppPilot Cloud, an OpenAI "
            + "model configured by the service: the free plan uses light reasoning, and Pro uses a higher reasoning effort."),
        ("What happens to my code?", "The extension has no telemetry. With your own account, the code and context an action "
            + "needs are sent by the Codex or Claude CLI to OpenAI or Anthropic, without passing through CppPilot Cloud. With Cloud, "
            + "requests are relayed by our service to OpenAI without their content "
            + "being stored or logged. See the <a href=\"/privacy\">privacy policy</a>."),
        ("Is the AI chat included in CppPilot Cloud?", "Yes, in the free and Pro plans. Each chat message uses part of the plan's AI "
            + "allowance, like the other actions."),
    ];

    public static IResult Home(SiteOptions site) => Page("CppPilot: C++ and MSVC guides for Visual Studio",
        "Understand MSVC build errors, configure C++ projects, and investigate crashes in Visual Studio with practical guides, worked examples, and CppPilot.", "/", site, $$"""
        <section class="hero">
          <p class="error-eyebrow">C++ / MSVC / Visual Studio</p>
          <h1>C++ in Visual Studio,<br>one problem at a time.</h1>
          <p class="lead">Understand build errors, inspect project settings, and investigate native crashes.
          Find a diagnostic or follow a practical guide, with focused examples and official references.</p>
          {{SearchForm()}}
          <p><a href="/docs">Browse documentation &rarr;</a> <span class="home-link-separator" aria-hidden="true">/</span>
          <a href="/get-started">Set up the CppPilot extension</a></p>
        </section>
        {{HomeDocumentation()}}

        <section aria-labelledby="ai-options">
          <p class="error-eyebrow">The CppPilot extension</p>
          <h2 id="ai-options">Choose how to connect the AI</h2>
          <p>You only need one of these options. A CppPilot Cloud account is optional if you already use Codex or Claude.</p>
          <div class="grid">
            <div class="card"><h3>Your Codex account</h3>
              <p>CppPilot runs the Codex CLI installed on your computer, using your existing sign-in and provider plan.
              Select Codex in <strong>AI CLI Settings</strong>.</p>
              <p>No CppPilot subscription is required. AI chat is available with this option.</p></div>
            <div class="card"><h3>Your Claude account</h3>
              <p>CppPilot runs the Claude Code CLI installed on your computer, using your existing sign-in and provider plan.
              Select Claude in <strong>AI CLI Settings</strong>.</p>
              <p>No CppPilot subscription is required. AI chat is available with this option.</p></div>
            <div class="card"><h3>Neither? CppPilot Cloud</h3>
              <p>Sign in with your email address. We provide AI access through CppPilot Cloud, so you do not need a separate
              Codex or Claude account. CppPilot sets up the required Codex CLI.</p>
              <p>Free and Pro plans include an AI allowance for build fixes, reviews, crash analysis, project checks, and AI chat.
              <a href="/pricing">Cloud plans and limits</a>.</p></div>
          </div>
          <p><a href="/get-started">Setup instructions for each option</a></p>
        </section>

        <h2>What you can do in Visual Studio</h2>
        <section class="feature">
          <div>
            <h2>Understand and fix build errors</h2>
            <p>Open any compiler, linker, or MSBuild error, such as C2065, LNK2019, LNK2038, or MSB8020, from the Error List or the Build
            output. CppPilot asks the selected AI to explain the likely cause. Choose a fix for one error or a batch of errors;
            CppPilot rebuilds the relevant project to check which diagnostics remain.</p>
            <p><strong>Check Last Build Warnings</strong> uses the same workflow, with instructions to address the cause rather than disable the warning.</p>
            <p>See the <a href="/errors">guides to common MSVC errors</a>, such as <a href="/errors/lnk2019">LNK2019</a> and
            <a href="/errors/c1083">C1083</a>.</p>
            <p><a href="/features/fix-build-errors">More about build error fixes</a></p>
          </div>
          {{Screenshot("build-errors", "CppPilot in Visual Studio listing two C2065 build errors, each with Fix and Open location, and the AI's explanation of their cause", true)}}
        </section>

        <section class="feature">
          <div>
            <h2>Review your changes before you commit</h2>
            <p>Start <strong>Review with CppPilot</strong> from the Git Changes window. Each finding comes with a priority, a clickable file
            and line, and an explanation; <strong>Fix review findings</strong> sends the ones you keep back to the AI for a focused correction.
            Review the current file, its changes, or a whole branch against its parent.</p>
            <p><a href="/features/code-review">More about reviews</a></p>
          </div>
          {{Screenshot("review", "A CppPilot review finding: a high-priority out-of-bounds read in a loop, with its location and the fix", false)}}
        </section>

        <section class="feature">
          <div>
            <h2>Understand native crashes and dumps</h2>
            <p>When the debugger breaks on an exception, an assertion, or a debug break, CppPilot reads the call stack, arguments, and local
            variables and explains the likely root cause. Choose <strong>Analyze Crash Dump...</strong> to do the same on a <code>.dmp</code>
            file with its symbols.</p>
            <p><a href="/features/crash-analysis">More about crash analysis</a></p>
          </div>
          {{Screenshot("crash-analysis", "CppPilot crash analysis of a dump: a null-pointer dereference in ComputeTotal, with the evidence and a minimal fix", false)}}
        </section>

        <section class="feature">
          <div>
            <h2>Check your build settings</h2>
            <p>Right-click a solution or a project to find inconsistent, slow, or outdated settings: mismatched runtime libraries (LNK2038),
            shared intermediate directories, include directories that drop inherited values, no parallel compilation, old toolsets. Each
            finding points to the property or line to change, as Visual Studio evaluates it, property sheets included.</p>
            <p><a href="/features/project-analysis">More about project analysis</a></p>
          </div>
          {{Screenshot("project-analysis", "CppPilot project analysis: runtime library conflicts and shared intermediate directories between projects", false)}}
        </section>

        <h2>Editor and debugger integration</h2>
        <div class="grid four">
          <div class="card"><h3>Debug with Codex or Claude</h3><p>With your own Codex or Claude account, while your program is paused, the AI can
          read variables and expressions, list the threads and the loaded modules with their symbols, and, after your approval, set
          breakpoints and step through the code.</p><p><a href="/features/debugging">More about AI debugging</a></p></div>
          <div class="card"><h3>Your code as you see it</h3><p>The AI reads your code as it is in the editor, unsaved changes included, knows
          your project's include paths and settings, and opens the files it talks about at the right line.</p></div>
          <div class="card"><h3>A chat in your IDE</h3><p>Explain a selection, continue any result in a conversation, drag files from Solution
          Explorer, and answer the AI's questions while it works. Available with your own Codex or Claude account.</p></div>
          <div class="card"><h3>Review requested actions</h3><p>Every command or file change the AI asks for appears in Visual Studio: allow it once,
          for the operation, for the repository, or deny it. Every operation can be cancelled.</p></div>
        </div>

        <h2>Where your code goes</h2>
        <p>With your own account, the selected CLI sends the code and context needed for an action to OpenAI or Anthropic.
        With CppPilot Cloud, requests pass through our service to OpenAI; their content is not stored or logged by CppPilot Cloud.
        The extension has no telemetry. See the <a href="/privacy">privacy policy</a>.</p>

        <h2>Questions</h2>
        {{string.Concat(Questions.Select(item => "<details><summary>" + Encode(item.Question) + "</summary><p>" + item.Answer + "</p></details>"))}}

        <p class="muted">CppPilot is an independent project. It is not an official Microsoft, OpenAI, or Anthropic product.</p>
        """, SoftwareApplication(site) + SiteIdentity(site) + Faq());

    public static IResult Pricing(SiteOptions site) => Page("Using CppPilot: your own account or Cloud plans",
        "Use CppPilot with your own Codex or Claude account, with no CppPilot subscription. Optional Cloud access: Free plan and Pro at "
        + site.ProPrice + ".", "/pricing", site, $$"""
        <h1>Use your own account or CppPilot Cloud</h1>
        <p class="lead">CppPilot is a free Visual Studio extension. You can use your own Codex or Claude account,
        or choose CppPilot Cloud if you have neither.</p>
        <section aria-labelledby="own-account">
          <h2 id="own-account">With your own Codex or Claude account</h2>
          <p>No CppPilot subscription is required. Connect either the Codex CLI or the Claude Code CLI in
          <strong>AI CLI Settings</strong>, using your existing sign-in. Your AI provider's pricing and usage limits apply.</p>
          <p>This option supports the extension's build fixes, reviews, crash analysis, and project checks, as well as AI chat and
          interactive debugging. See the <a href="/get-started">setup instructions</a>.</p>
        </section>
        <h2>Without a Codex or Claude account: CppPilot Cloud</h2>
        <p>Cloud is optional. Sign in with your email address for AI access provided through our service.
        The plans below apply only to CppPilot Cloud.</p>
        <div class="grid two">
          <div class="card"><h2>Free</h2><p class="price">0 EUR</p>
            <ul>
              <li>Build error explanations and fixes, Git reviews, crash analysis, and project checks</li>
              <li>OpenAI model with light reasoning</li>
              <li>A small monthly AI allowance</li>
              <li>No payment details needed</li>
            </ul></div>
          <div class="card"><h2>Pro</h2><p class="price">{{Encode(site.ProPrice)}}</p>
            <ul>
              <li>Everything in Free</li>
              <li>Higher reasoning effort than Free</li>
              <li>A larger monthly AI allowance, with a rolling seven-day limit</li>
              <li>Cancel at any time from your account</li>
            </ul></div>
        </div>
        <p>Both plans include the AI chat; each message uses part of the allowance, like the other actions.</p>
        <p>Each action uses part of the allowance, depending on how much code the AI reads and writes. CppPilot Home shows the share used.
        The monthly allowance resets on the first day of the month (UTC). Pro also has a rolling seven-day limit, which frees up
        progressively as earlier usage leaves that window. Actions pause when either applicable limit is reached.</p>
        <p>Subscriptions are sold by our reseller Paddle, which handles payment, invoices, and sales tax. Prices include VAT where it applies.
        See the <a href="/terms">terms of sale</a> and the <a href="/refunds">refund policy</a>.</p>
        <h2>Connect CppPilot Cloud</h2>
        <p>Install the extension from the <a href="{{Encode(site.MarketplaceUrl)}}">Visual Studio Marketplace</a>, then open
        <strong>AI CLI Settings &gt; CppPilot Cloud</strong> and sign in with your email address.
        CppPilot downloads and verifies the official Codex CLI and relays its requests to OpenAI through CppPilot Cloud.</p>
        <p>Your plan and usage are shown in CppPilot Home. Manage your subscription from
        <strong>CppPilot Home &gt; CppPilot Cloud &gt; Account and plan</strong> or your <a href="/account">account</a>.
        You can turn Cloud off in settings to use your own Codex or Claude account.</p>
        """);

    public static IResult Terms(SiteOptions site) => Page("Terms of sale - CppPilot Cloud",
        "Terms of sale of CppPilot Cloud, the AI service for the CppPilot extension for Visual Studio, sold through Paddle.", "/terms", site, $$"""
        <h1>Terms of sale for CppPilot Cloud</h1>
        <p class="muted">Last updated: {{Encode(site.UpdatedOn)}}</p>
        <h2>1. The service</h2>
        <p>CppPilot Cloud is provided by {{Seller(site)}} ("we"). It gives the CppPilot extension for Visual Studio access to AI models
        within the monthly allowance of the chosen plan. The CppPilot extension itself is free.</p>
        <p>These terms of sale concern CppPilot Cloud. Using the extension with your own Codex or Claude account does not require
        a CppPilot Cloud subscription.</p>
        <h2>2. Reseller</h2>
        <p>Our order process is conducted by our online reseller Paddle.com. Paddle.com is the Merchant of Record for all our orders. Paddle
        handles customer service inquiries and returns.</p>
        <h2>3. Account</h2>
        <p>You sign in with an email address you control. You are responsible for the Visual Studio installations you sign in, and can revoke
        any of them from your account. One account is for one person.</p>
        <h2>4. Plans, allowance, and price</h2>
        <p>The free plan and the Pro plan include a monthly AI allowance, described on the <a href="/pricing">pricing page</a>. The allowance
        renews on the first day of each month (UTC) and unused allowance does not carry over. The Pro plan is billed monthly in advance at the
        price shown at checkout, including sales tax where it applies. We may change prices or allowances for future billing periods after
        notifying you by email at least 30 days in advance.</p>
        <h2>5. Cancellation</h2>
        <p>You can cancel the Pro plan at any time from your account or the Paddle customer portal. Cancellation takes effect at the end of the
        current billing period; the account then returns to the free plan. Refunds follow the <a href="/refunds">refund policy</a>.</p>
        <h2>6. Acceptable use</h2>
        <p>You may not use CppPilot Cloud to break the law, to attack or overload the service or the AI provider, to share an account, or to
        generate content that violates the usage policies of OpenAI. We may suspend an account that does.</p>
        <h2>7. AI output</h2>
        <p>AI answers and code changes can be wrong. CppPilot shows each change and command for your approval; you remain responsible for
        reviewing, testing, and using them. You keep all rights to your code.</p>
        <h2>8. Availability and liability</h2>
        <p>We aim to keep the service available but do not guarantee uninterrupted operation, in particular when the AI provider is unavailable.
        To the extent permitted by law, our liability is limited to the amounts you paid for the service in the twelve months before the event.
        Nothing in these terms limits your statutory rights as a consumer.</p>
        <h2>9. Personal data</h2>
        <p>See the <a href="/privacy">privacy policy</a>.</p>
        <h2>10. Contact and law</h2>
        <p>{{Seller(site)}}, {{Field(site.SellerAddress)}}. Contact: {{Contact(site)}}. These terms are governed by French law.</p>
        """);

    public static IResult Refunds(SiteOptions site) => Page("Refund policy - CppPilot Cloud",
        "How to ask for a refund of a CppPilot Cloud Pro subscription.", "/refunds", site, $$"""
        <h1>Refund policy</h1>
        <p class="muted">Last updated: {{Encode(site.UpdatedOn)}}</p>
        <p>This policy concerns paid CppPilot Cloud subscriptions. The extension is free and can also be used with your own
        Codex or Claude account, without a CppPilot subscription.</p>
        <p>If CppPilot Cloud Pro does not suit you, ask for a refund within {{site.RefundDays.ToString(CultureInfo.InvariantCulture)}} days of
        your first payment and you will be refunded in full. After that, a cancelled subscription stays active until the end of the period
        already paid and is not renewed; that period is not refunded.</p>
        <p>Payments are processed by Paddle, our reseller and Merchant of Record. To request a refund, use the Paddle receipt you received by
        email or the Paddle customer portal (your <a href="/account">account</a> &gt; Manage subscription and invoices), or contact us at
        {{Contact(site)}}.</p>
        <p>This policy does not limit your statutory rights.</p>
        """);

    public static IResult Privacy(SiteOptions site) => Page("Privacy policy - CppPilot Cloud",
        "What CppPilot Cloud stores, what it relays to OpenAI without storing it, and how to delete your data.", "/privacy", site, $$"""
        <h1>Privacy policy for CppPilot Cloud</h1>
        <p class="muted">Last updated: {{Encode(site.UpdatedOn)}}</p>
        <p>The controller of the personal data of CppPilot Cloud is {{Seller(site)}}, {{Field(site.SellerAddress)}}. Contact: {{Contact(site)}}.
        This policy covers CppPilot Cloud. When CppPilot uses your own Codex or Claude account instead, it sends nothing to us, as described in
        the extension's privacy notice.</p>
        <h2>What we process</h2>
        <ul>
          <li><strong>Account:</strong> your email address, your plan, and your subscription status.</li>
          <li><strong>Signed-in installations:</strong> the computer name sent at sign-in, the sign-in date, and the date of last use. Access tokens
          are stored only as irreversible fingerprints.</li>
          <li><strong>Usage:</strong> for each month, the number of AI requests, the tokens they used, and their cost; for each day, the cost, to
          apply your monthly and weekly allowances.</li>
          <li><strong>Actions:</strong> the name of each CppPilot action that runs with CppPilot Cloud, such as "fix build errors" or
          "chat turn", with your account and plan, in the service logs and in anonymous daily totals, to see which
          features are used. The name only: never the code, the prompt, or the answer.</li>
          <li><strong>AI requests:</strong> the code, build diagnostics, and context an action needs are relayed to OpenAI to produce the answer.
          CppPilot Cloud does not store or log their content.</li>
          <li><strong>Account page:</strong> a session cookie, valid one hour, to keep you signed in to the page. No advertising or tracking cookies.</li>
          {{(string.IsNullOrWhiteSpace(site.WebAnalyticsToken) ? string.Empty
              : "<li><strong>Website visits:</strong> Cloudflare Web Analytics counts the visits of the public pages, such as the pages "
                + "viewed, the referring site, and the country, without cookies and without identifying you. The account pages are not counted.</li>")}}
          <li><strong>Statistics:</strong> daily totals of the website pages opened from a link of CppPilot or of its Marketplace page, of the
          clicks on the website's links to the Marketplace, of the sign-ins, checkouts, and subscriptions, and of the steps of the Codex download that CppPilot reports for signed-in Cloud users (offered, declined, downloaded, failed). They contain no address, account, or other personal data.</li>
        </ul>
        <h2>Why</h2>
        <p>To provide the service you asked for (performance of the contract): signing you in, answering CppPilot's requests, applying your plan
        and allowance, and managing your subscription. To protect the service against abuse (legitimate interest).</p>
        <h2>Who receives it</h2>
        <ul>
          <li><strong>OpenAI</strong>, which produces the AI answers under its API terms; according to its API data policy, API data is not used to
          train its models by default.</li>
          <li><strong>Paddle</strong>, our reseller, which processes payments, invoices, and taxes as Merchant of Record under its own privacy policy.
          We never see your card details.</li>
          <li><strong>Render</strong>, which hosts the service in the European Union (Frankfurt), and Brevo, which sends the sign-in emails.</li>
          {{(string.IsNullOrWhiteSpace(site.WebAnalyticsToken) ? string.Empty
              : "<li><strong>Cloudflare</strong>, which measures the visits of the public pages.</li>")}}
        </ul>
        <p>Some of these providers may process data outside the European Union, under the safeguards required by the GDPR, such as standard
        contractual clauses.</p>
        <h2>How long</h2>
        <p>Account data and usage are kept while the account exists. Deleting your account removes your email address, installations, and usage
        from our service at once; daily backups that contain them are deleted within 14 days. Paddle keeps invoices as required by tax law.</p>
        <h2>Your rights</h2>
        <p>You can see, correct (change your email address), and delete your data from your <a href="/account">account</a>. You also have the
        rights of access, rectification, erasure, restriction, objection, and portability under the GDPR: write to {{Contact(site)}}. You
        may lodge a complaint with your data protection authority (in France, the CNIL).</p>
        """);

    // Search engines may crawl the site on its own address only, and never the account pages or the API.
    public static IResult Robots(SiteOptions site, string host) => Results.Text(
        string.Equals(host, new Uri(site.Url).Host, StringComparison.OrdinalIgnoreCase)
            ? "User-agent: *\nDisallow: /account\nDisallow: /signin/\nDisallow: /checkout\nDisallow: /v1/\nDisallow: /paddle/\nDisallow: /stats\n"
              + "Disallow: /install\n\nSitemap: " + site.Url + "/sitemap.xml\n"
            : "User-agent: *\nDisallow: /\n",
        "text/plain; charset=utf-8");

    public static IResult Sitemap(SiteOptions site)
    {
        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\" "
            + "xmlns:video=\"http://www.google.com/schemas/sitemap-video/1.1\" xmlns:xhtml=\"http://www.w3.org/1999/xhtml\">\n");
        foreach (var (path, language) in PublicPaths.SelectMany(path => Languages.Select(language => (LanguagePath(path, language.Code), language.Code)))
            .Where(page => IsIndexed(page.Item1, page.Item2)))
        {
            var englishPath = EnglishPath(path);
            xml.Append("  <url><loc>").Append(Encode(site.Url + path)).Append("</loc><lastmod>").Append(ContentDate(englishPath)).Append("</lastmod>")
                .Append(VideoSitemap(site, path, language));
            var alternates = IndexedLanguages(englishPath);
            if (alternates.Length > 1)
            {
                foreach (var alternate in alternates)
                {
                    xml.Append("<xhtml:link rel=\"alternate\" hreflang=\"").Append(alternate.Code)
                        .Append("\" href=\"").Append(Encode(site.Url + LanguagePath(englishPath, alternate.Code))).Append("\" />");
                }
                xml.Append("<xhtml:link rel=\"alternate\" hreflang=\"x-default\" href=\"").Append(Encode(site.Url + englishPath)).Append("\" />");
            }
            xml.Append("</url>\n");
        }
        return Results.Text(xml.Append("</urlset>\n").ToString(), "application/xml; charset=utf-8");
    }

    // Every page of the public website, in English; the sitemap lists those search engines index.
    public static IEnumerable<string> PublicPaths =>
        Paths.Concat(Guides.Select(guide => guide.Path)).Concat(HowTos.Select(topic => topic.Path)).Concat(Features.Select(topic => topic.Path));

    // Whether the path is a page of the public website, as /install names the page a click came from.
    public static bool IsPublicPage(string? path) => path != null && PublicPaths.Contains(EnglishPath(path), StringComparer.Ordinal);

    public static IResult Favicon() =>
        Results.Stream(typeof(SitePages).Assembly.GetManifestResourceStream("favicon.png")!, "image/png");

    // The screenshots of the home page: only the embedded ones, by name.
    public static IResult Image(string name) =>
        typeof(SitePages).Assembly.GetManifestResourceStream("images/" + name) is { } image && name.EndsWith(".png", StringComparison.Ordinal)
            ? Results.Stream(image, "image/png")
            : Results.NotFound();

    // The videos of the error guides, their posters and subtitles: only the embedded ones, by name.
    // Range requests let the player seek without downloading the whole file.
    public static IResult Video(string name)
    {
        var type = Path.GetExtension(name) switch { ".mp4" => "video/mp4", ".jpg" => "image/jpeg", ".vtt" => "text/vtt; charset=utf-8", _ => null };
        return type != null && typeof(SitePages).Assembly.GetManifestResourceStream("videos/" + name) is { } video
            ? Results.Stream(video, type, enableRangeProcessing: true)
            : Results.NotFound();
    }

    // Each screenshot opens full size; the first one loads with the page, the others when they are scrolled to.
    private static string Screenshot(string name, string description, bool first) =>
        "<a class=\"shot\" href=\"/images/" + name + ".png\"><img src=\"/images/" + name + ".png\" width=\"1590\" height=\"895\" alt=\""
        + Encode(description) + "\"" + (first ? " fetchpriority=\"high\"" : " loading=\"lazy\"") + "></a>";

    // Lets search engines show CppPilot as a free developer tool for Windows.
    private static string SoftwareApplication(SiteOptions site) =>
        "<script type=\"application/ld+json\">" + JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "SoftwareApplication",
            ["name"] = "CppPilot",
            ["description"] = "Connect Codex or Claude to Visual Studio for C++ diagnostics, reviews, and debugging, or use optional CppPilot Cloud access.",
            ["applicationCategory"] = "DeveloperApplication",
            ["operatingSystem"] = "Windows",
            ["url"] = site.Url + "/",
            ["downloadUrl"] = site.MarketplaceUrl,
            ["offers"] = new Dictionary<string, string> { ["@type"] = "Offer", ["price"] = "0", ["priceCurrency"] = "EUR" },
            ["screenshot"] = site.Url + PreviewImage,
            ["featureList"] = "MSVC build error fixes, Git change reviews, native crash and dump analysis, project settings checks, AI debugging",
        }) + "</script>";

    // Machine-readable copy of the visible questions; no particular search appearance is assumed.
    private static string Faq() =>
        "<script type=\"application/ld+json\">" + JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "FAQPage",
            ["mainEntity"] = Questions.Select(item => new Dictionary<string, object>
            {
                ["@type"] = "Question",
                ["name"] = item.Question,
                ["acceptedAnswer"] = new Dictionary<string, string>
                {
                    ["@type"] = "Answer",
                    ["text"] = WebUtility.HtmlDecode(Regex.Replace(item.Answer, "<[^>]+>", string.Empty)),
                },
            }).ToArray(),
        }) + "</script>";

    private static string Seller(SiteOptions site) => Field(site.SellerName);

    private static string Contact(SiteOptions site) => string.IsNullOrWhiteSpace(site.ContactEmail)
        ? Missing("contact email")
        : "<a href=\"mailto:" + Encode(site.ContactEmail) + "\">" + Encode(site.ContactEmail) + "</a>";

    private static string Field(string value) => string.IsNullOrWhiteSpace(value) ? Missing("to be completed")
        : "<span data-site-value=\"true\">" + Encode(value) + "</span>";

    private static string Missing(string what) => "<mark>[" + Encode(what) + "]</mark>";

    // Search engines cut titles beyond about 70 characters: past that length a translated title
    // leaves out the brand suffix and keeps what the page is about.
    public static string FitTitle(string title)
    {
        if (title.Length <= 70) return title;
        foreach (var suffix in new[] { " | CppPilot", " - CppPilot", " – CppPilot" })
            if (title.EndsWith(suffix, StringComparison.Ordinal)) return title[..^suffix.Length];
        return title;
    }

    private static IResult Page(string title, string description, string path, SiteOptions site, string body, string head = "", bool indexable = true)
    {
        var searchTitle = title.Contains("CppPilot", StringComparison.OrdinalIgnoreCase) ? title : title + " | CppPilot";
        var localPath = LanguagePath(path, site.Language);
        indexable = indexable && IsIndexed(path, site.Language);
        var alternates = IndexedLanguages(path);
        var isArticle = Guides.Any(guide => guide.Path == path) || HowTos.Any(topic => topic.Path == path);
        var isReferencePage = path is "/docs" or "/search" or "/errors" or "/guides" or "/features" or "/get-started"
            || path.StartsWith("/errors/", StringComparison.Ordinal) || path.StartsWith("/guides/", StringComparison.Ordinal)
            || path.StartsWith("/features/", StringComparison.Ordinal);
        string Link(string href, string text) =>
            "<a href=\"" + href + "\"" + (href == path ? " aria-current=\"page\"" : string.Empty) + ">" + text + "</a>";
        string Meta(string property, string content) =>
            "<meta property=\"" + property + "\" content=\"" + Encode(content) + "\">";

        var html =
            "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">"
            + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
            + "<title>" + Encode(searchTitle) + "</title>"
            + "<meta name=\"description\" content=\"" + Encode(description) + "\">"
            + (indexable ? string.Empty : "<meta name=\"robots\" content=\"noindex,follow\">")
            + "<link rel=\"canonical\" href=\"" + Encode(site.Url + path) + "\">"
            + (indexable && alternates.Length > 1 ? string.Concat(alternates.Select(language => "<link rel=\"alternate\" hreflang=\"" + language.Code
                + "\" href=\"" + Encode(site.Url + LanguagePath(path, language.Code)) + "\">"))
                + "<link rel=\"alternate\" hreflang=\"x-default\" href=\"" + Encode(site.Url + path) + "\">" : string.Empty)
            + "<link rel=\"icon\" type=\"image/png\" sizes=\"96x96\" href=\"/favicon.png\">"
            + Meta("og:type", isArticle ? "article" : "website") + Meta("og:site_name", "CppPilot") + Meta("og:title", searchTitle)
            + Meta("og:locale", "en_US")
            + Meta("og:description", description) + Meta("og:url", site.Url + path) + Meta("og:image", site.Url + PreviewImage)
            + Meta("og:image:width", "1590") + Meta("og:image:height", "895")
            + Meta("og:image:alt", "CppPilot build diagnostics in Visual Studio")
            + "<meta name=\"twitter:card\" content=\"summary_large_image\">"
            + "<meta name=\"twitter:title\" content=\"" + Encode(searchTitle) + "\">"
            + "<meta name=\"twitter:description\" content=\"" + Encode(description) + "\">"
            + "<meta name=\"twitter:image\" content=\"" + Encode(site.Url + PreviewImage) + "\">"
            + "<meta name=\"twitter:image:alt\" content=\"CppPilot build diagnostics in Visual Studio\">"
            + head + BreadcrumbData(site, path, title) + "<style>"
            + ":root{color-scheme:light dark;--bg:#f6f6f8;--card:#fff;--text:#1d1d22;--muted:#5d5d68;--accent:#6e56cf;--line:rgba(128,128,128,.25)}"
            + "@media (prefers-color-scheme:dark){:root{--bg:#1b1b1f;--card:#26262b;--text:#ececf1;--muted:#a0a0ab;--accent:#9d8cf0}}"
            + "*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:16px/1.6 system-ui,sans-serif}"
            + "header,main,footer{max-width:1120px;margin:0 auto;padding:0 20px}"
            + "header{display:flex;flex-wrap:wrap;gap:8px 20px;align-items:center;padding-top:18px;padding-bottom:18px}"
            + "header .brand{font-weight:700;font-size:19px;color:var(--text);text-decoration:none;margin-right:auto}"
            + "header nav{display:flex;flex-wrap:wrap;gap:6px 16px}nav a{color:var(--muted);text-decoration:none}nav a[aria-current]{color:var(--text);font-weight:600}"
            + "header .language-switch{gap:10px;border-left:1px solid var(--line);padding-left:16px;font-size:12px}.language-switch a[aria-current]{text-decoration:underline;text-underline-offset:4px}"
            + "main{padding-bottom:40px}h1{font-size:32px;line-height:1.2;margin:28px 0 12px}h2{font-size:22px;margin:36px 0 12px}h3{font-size:17px;margin:18px 0 6px}"
            + ".lead{font-size:19px;color:var(--muted)}.muted{color:var(--muted);font-size:14px}a{color:var(--accent)}"
            + ".article-byline{font-size:12px;color:var(--muted);margin:16px 0 0}.article-byline>span{padding:0 6px}"
            + ".feature{display:grid;grid-template-columns:minmax(0,5fr) minmax(0,7fr);gap:32px;align-items:center}"
            + ".hero{padding:24px 0 8px;max-width:850px}.hero .lead{margin:0}"
            + ".feature{margin:48px 0}.feature:nth-of-type(odd)>div{order:2}"
            + ".feature h2{margin-top:0}@media (max-width:820px){.feature{grid-template-columns:1fr}.feature:nth-of-type(odd)>div{order:0}}"
            + ".shot{display:block;border-radius:10px;overflow:hidden;border:1px solid var(--line);box-shadow:0 12px 32px rgba(0,0,0,.18)}"
            + ".shot img{display:block;width:100%;height:auto}"
            + ".badges{display:flex;flex-wrap:wrap;gap:8px;list-style:none;padding:0;margin:16px 0 0}"
            + ".badges li{border:1px solid var(--line);border-radius:999px;padding:3px 12px;font-size:14px;color:var(--muted)}"
            + ".new{display:inline-block;margin:0 0 6px;padding:1px 10px;border-radius:999px;background:var(--accent);color:#fff;font-size:13px;font-weight:600}"
            + "details{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:12px 18px;margin:10px 0}"
            + "summary{cursor:pointer;font-weight:600}details p{margin:10px 0 2px}"
            + "pre{background:var(--card);border:1px solid var(--line);border-radius:8px;padding:12px 16px;overflow-x:auto;font-size:14px;white-space:pre-wrap}"
            + "code{font-family:Consolas,ui-monospace,monospace;font-size:.92em}.causes li,.steps li{margin:10px 0}"
            + (isReferencePage ? ErrorGuideStyles + TopicStyles : string.Empty)
            + DocumentationStyles
            + "a.guide{color:var(--text);text-decoration:none}a.guide:hover{border-color:var(--accent)}a.guide h3{margin:0 0 4px;font-size:20px;color:var(--accent)}"
            + "a.guide p{margin:0;color:var(--muted)}.steps h2{font-size:19px;margin:24px 0 6px}"
            + ".button{display:inline-block;margin:8px 10px 0 0;padding:11px 18px;border-radius:8px;background:var(--accent);color:#fff;text-decoration:none;font-weight:600}"
            + ".button.secondary{background:transparent;color:var(--accent);border:1px solid var(--accent)}"
            + ".grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(260px,1fr));gap:16px}.grid.two{grid-template-columns:repeat(auto-fit,minmax(300px,1fr))}.grid.four{grid-template-columns:repeat(auto-fit,minmax(220px,1fr))}"
            + ".card{background:var(--card);border:1px solid var(--line);border-radius:12px;padding:18px 20px}.card h3,.card h2{margin-top:0}"
            + ".card.highlight{border-color:var(--accent)}.price{font-size:24px;font-weight:700;margin:0 0 8px}"
            + "mark{background:#ffd966;color:#1d1d22;padding:0 4px;border-radius:3px}"
            + "footer{border-top:1px solid var(--line);padding-top:16px;padding-bottom:32px;color:var(--muted);font-size:14px}"
            + "footer a{color:var(--muted);margin-right:14px}"
            + "</style></head><body" + (isReferencePage ? " class=\"reference-page\"" : path == "/" ? " class=\"home-page\"" : string.Empty)
            + "><header><a class=\"brand\" href=\"/\">CppPilot</a><nav>"
            + Link("/docs", "Documentation") + Link("/errors", "Error guides") + Link("/guides", "How-to guides") + Link("/search", "Search")
            + Link("/features", "CppPilot") + Link("/get-started", "Get started")
            + "</nav>" + LanguageLinks(site, path) + "</header><main>" + InstallLinks(body, localPath, site) + "</main><footer>"
            + Link("/terms", "Terms of sale") + Link("/refunds", "Refunds") + Link("/privacy", "Privacy")
            + Link("/pricing", "Cloud plans") + Link("/account", "Account")
            + (string.IsNullOrWhiteSpace(site.ContactEmail) ? string.Empty
                : "<a href=\"mailto:" + Encode(site.ContactEmail) + "\">Contact</a>")
            + "<a href=\"" + GitHubRepository + "\" rel=\"noopener\">GitHub</a><a href=\"" + YouTubeChannel + "\" rel=\"noopener\">YouTube</a>"
            + "<p>The extension is free with your own Codex or Claude account. <a href=\"/pricing\">CppPilot Cloud</a> is optional.</p>"
            + "<p>CppPilot is not affiliated with Microsoft, OpenAI, or Anthropic. CppPilot Cloud payments are processed by Paddle.</p>"
            + "</footer>" + WebAnalytics(site)
            + "<script>document.querySelectorAll('[data-language-link]').forEach(function(a){a.addEventListener('click',function(){a.hash=location.hash;});});</script></body></html>";
        return Results.Content(site.Language != "en" ? WebsiteTranslations.Page(html, site, path) : html, "text/html; charset=utf-8");
    }

    // The links to the Marketplace go through /install, which counts the click with the page it came from
    // (see Stats) and redirects to the Marketplace. Search engines do not follow them.
    private static string InstallLinks(string body, string path, SiteOptions site) => body.Replace(
        "href=\"" + Encode(site.MarketplaceUrl) + "\"",
        "href=\"/install?page=" + Uri.EscapeDataString(path) + "\" rel=\"nofollow\"",
        StringComparison.Ordinal);

    // Cloudflare's beacon, on the public pages only: the account pages are rendered elsewhere.
    private static string WebAnalytics(SiteOptions site) => string.IsNullOrWhiteSpace(site.WebAnalyticsToken)
        ? string.Empty
        : "<script type=\"module\" src=\"https://static.cloudflareinsights.com/beacon.min.js\" data-cf-beacon=\""
          + Encode(JsonSerializer.Serialize(new Dictionary<string, string> { ["token"] = site.WebAnalyticsToken.Trim() })) + "\"></script>";

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
