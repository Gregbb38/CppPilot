using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace CppPilot.Cloud;

public sealed class SiteOptions
{
    // The legal seller shown in the terms and the privacy policy. Empty values are shown as
    // "to be completed" so that a missing one cannot go unnoticed.
    public string SellerName { get; set; } = string.Empty;
    public string SellerAddress { get; set; } = string.Empty;
    public string ContactEmail { get; set; } = string.Empty;
    public string MarketplaceUrl { get; set; } = "https://marketplace.visualstudio.com/items?itemName=CppPilot.CppPilot";
    public string SourceUrl { get; set; } = "https://github.com/Gregbb38/CppPilot";
    public string ProPrice { get; set; } = "10 EUR per month, VAT included";
    public int RefundDays { get; set; } = 14;
    public string UpdatedOn { get; set; } = "2026-10-24";

    // The address search engines should index; the same pages served from another host point to it.
    public string Url { get; set; } = "https://cpppilot.com";
}

// The public website: what CppPilot does, the CppPilot Cloud plans, and the policies Paddle
// requires before it sells a product.
public static class SitePages
{
    // The pages listed in the sitemap.
    private static readonly string[] Paths = ["/", "/pricing", "/terms", "/refunds", "/privacy"];

    public static IResult Home(SiteOptions site) => Page("CppPilot: AI assistant for C++ in Visual Studio",
        "Free Visual Studio extension that uses AI to fix MSVC build and linker errors, review Git changes, and explain C++ crashes, "
        + "with Codex, Claude, or CppPilot Cloud.", "/", site, $$"""
        <section class="hero">
          <h1>AI for C++ developers, inside Visual Studio</h1>
          <p class="lead">CppPilot fixes MSVC build errors, reviews your Git changes before you commit, explains native crashes,
          and checks your project settings, without leaving Visual Studio.</p>
          <p><a class="button" href="{{Encode(site.MarketplaceUrl)}}">Get CppPilot on the Visual Studio Marketplace</a>
          <a class="button secondary" href="/pricing">See CppPilot Cloud plans</a></p>
        </section>

        <h2>What CppPilot does</h2>
        <div class="grid">
          <div class="card"><h3>Fix build errors</h3><p>Open any compiler, linker, or MSBuild error, such as C2065, LNK2019, or MSB8020, from the Error List or the Build output.
          Fix one diagnostic at a time or all of them; CppPilot rebuilds the project and follows each error until it is resolved.</p></div>
          <div class="card"><h3>Review before you commit</h3><p>Start a review from the Git Changes window. Findings come with clickable file and
          line references, a priority, and an optional focused correction. Review the current file, its changes, or a whole branch.</p></div>
          <div class="card"><h3>Understand native crashes</h3><p>When the debugger breaks on an exception or an assertion, CppPilot reads the call
          stack, arguments, and locals and explains the likely root cause. It also analyzes crash dumps with their symbols.</p></div>
          <div class="card"><h3>Check your build settings</h3><p>Right-click a solution or a project to find inconsistent, slow, or outdated
          settings, with the property sheet or line to change.</p></div>
          <div class="card"><h3>Explain and explore code</h3><p>The AI reads code as it is in the editor, including unsaved changes, and opens the
          files it refers to at the right line. A persistent chat is available with your own Codex or Claude account.</p></div>
          <div class="card"><h3>You stay in control</h3><p>Every command or file change the AI asks for appears as a Visual Studio notification:
          allow it once, for the operation, for the repository, or deny it. Every operation can be cancelled.</p></div>
        </div>

        <h2>Two ways to use it</h2>
        <div class="grid two">
          <div class="card"><h3>With your own AI account: free</h3><p>CppPilot uses the OpenAI Codex CLI or the Claude Code CLI installed on your
          computer, with your own ChatGPT or Claude subscription. CppPilot itself is free and open source, has no telemetry, and sends
          nothing to its publisher.</p></div>
          <div class="card highlight"><h3>With CppPilot Cloud: no AI account needed</h3><p>Sign in with your email address and the AI is included.
          CppPilot downloads the official Codex CLI from OpenAI's releases, verifies it, and sends its requests through CppPilot Cloud.
          Start free; upgrade to Pro for regular use.</p><p><a href="/pricing">Plans and prices</a></p></div>
        </div>

        <h2>How CppPilot Cloud works</h2>
        <ol>
          <li>In Visual Studio, open <strong>CppPilot Home</strong> and choose <strong>Use CppPilot Cloud</strong>, offered when CppPilot finds
          no AI command-line tool, or <strong>AI CLI Settings &gt; CppPilot Cloud</strong>.</li>
          <li>Confirm the link sent to your email address. Each Visual Studio installation gets its own sign-in, which you can revoke from your
          <a href="/account">account</a>.</li>
          <li>Use CppPilot as usual. Your plan's monthly AI allowance and its use appear in CppPilot Home.</li>
        </ol>

        <h2>Questions</h2>
        <h3>Which AI model answers?</h3>
        <p>OpenAI models, chosen by the plan: a fast economical model on the free plan, and a stronger model on Pro.</p>
        <h3>What happens to my code?</h3>
        <p>The code and context an action needs are sent to OpenAI through CppPilot Cloud to produce the answer. CppPilot Cloud does not store
        or log them; it records only your account and how much AI each request used. See the <a href="/privacy">privacy policy</a>.</p>
        <h3>Is the AI chat included?</h3>
        <p>Not in the free and Pro plans: they cover build fixes, reviews, crash analysis, and project checks. The chat remains available
        with your own Codex or Claude account.</p>
        <h3>What are the requirements?</h3>
        <p>Windows with Visual Studio 2022 or later (a package also exists for Visual Studio 2019) and the MSVC C++ build tools. Git for the review features.</p>
        <p class="muted">CppPilot is an independent open-source project (<a href="{{Encode(site.SourceUrl)}}">source code</a>, MIT License). It is not
        an official Microsoft, OpenAI, or Anthropic product.</p>
        """, SoftwareApplication(site));

    public static IResult Pricing(SiteOptions site) => Page("CppPilot Cloud plans and pricing",
        "CppPilot Cloud includes the AI for CppPilot in Visual Studio, with no Codex or Claude account: start free, or choose Pro at "
        + site.ProPrice + ".", "/pricing", site, $$"""
        <h1>CppPilot Cloud plans</h1>
        <p class="lead">CppPilot is free with your own Codex or Claude account. CppPilot Cloud includes the AI, for developers without one.</p>
        <div class="grid two">
          <div class="card"><h2>Free</h2><p class="price">0 EUR</p>
            <ul>
              <li>Build error explanations and fixes, Git reviews, crash analysis, and project checks</li>
              <li>Economical OpenAI model</li>
              <li>A small monthly AI allowance to try CppPilot Cloud</li>
              <li>No payment details needed</li>
            </ul></div>
          <div class="card highlight"><h2>Pro</h2><p class="price">{{Encode(site.ProPrice)}}</p>
            <ul>
              <li>Everything in Free</li>
              <li>Stronger OpenAI model for complex code</li>
              <li>A monthly AI allowance for regular use on large solutions</li>
              <li>Cancel at any time from your account</li>
            </ul></div>
        </div>
        <p>The AI chat is not included in these plans; it remains available with your own Codex or Claude account.</p>
        <p>Each action uses part of the monthly allowance, depending on how much code the AI reads and writes. CppPilot Home shows the share used.
        When it is used up, actions resume at the start of the next month (UTC), or right away after an upgrade.</p>
        <p>Subscriptions are sold by our reseller Paddle, which handles payment, invoices, and sales tax. Prices include VAT where it applies.
        See the <a href="/terms">terms of sale</a> and the <a href="/refunds">refund policy</a>.</p>
        <p><a class="button" href="{{Encode(site.MarketplaceUrl)}}">Install CppPilot</a>, then upgrade from
        <strong>CppPilot Home &gt; CppPilot Cloud &gt; Account and plan</strong> or from your <a href="/account">account</a>.</p>
        """);

    public static IResult Terms(SiteOptions site) => Page("Terms of sale - CppPilot Cloud",
        "Terms of sale of CppPilot Cloud, the AI service for the CppPilot extension for Visual Studio, sold through Paddle.", "/terms", site, $$"""
        <h1>Terms of sale for CppPilot Cloud</h1>
        <p class="muted">Last updated: {{Encode(site.UpdatedOn)}}</p>
        <h2>1. The service</h2>
        <p>CppPilot Cloud is provided by {{Seller(site)}} ("we"). It gives the CppPilot extension for Visual Studio access to AI models
        within the monthly allowance of the chosen plan. The CppPilot extension itself is free, open-source software under the MIT License.</p>
        <h2>2. Reseller</h2>
        <p>Our order process is conducted by our online reseller Paddle.com. Paddle.com is the Merchant of Record for all our orders. Paddle
        provides all customer service inquiries and handles returns.</p>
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
          <li><strong>AI requests:</strong> the code, build diagnostics, and context an action needs are relayed to OpenAI to produce the answer.
          CppPilot Cloud does not store or log their content.</li>
          <li><strong>Account page:</strong> a session cookie, valid one hour, to keep you signed in to the page. No advertising or tracking cookies.</li>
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
            ? "User-agent: *\nDisallow: /account\nDisallow: /signin/\nDisallow: /checkout\nDisallow: /v1/\nDisallow: /paddle/\n\n"
              + "Sitemap: " + site.Url + "/sitemap.xml\n"
            : "User-agent: *\nDisallow: /\n",
        "text/plain; charset=utf-8");

    public static IResult Sitemap(SiteOptions site)
    {
        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        foreach (var path in Paths)
        {
            xml.Append("  <url><loc>").Append(Encode(site.Url + path)).Append("</loc></url>\n");
        }
        return Results.Text(xml.Append("</urlset>\n").ToString(), "application/xml; charset=utf-8");
    }

    public static IResult Favicon() =>
        Results.Stream(typeof(SitePages).Assembly.GetManifestResourceStream("favicon.png")!, "image/png");

    // Lets search engines show CppPilot as a free developer tool for Windows.
    private static string SoftwareApplication(SiteOptions site) =>
        "<script type=\"application/ld+json\">" + JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "SoftwareApplication",
            ["name"] = "CppPilot",
            ["description"] = "AI assistant for C++ in Visual Studio: fixes MSVC build errors, reviews Git changes, and explains native crashes.",
            ["applicationCategory"] = "DeveloperApplication",
            ["operatingSystem"] = "Windows",
            ["url"] = site.Url + "/",
            ["downloadUrl"] = site.MarketplaceUrl,
            ["license"] = "https://opensource.org/licenses/MIT",
            ["offers"] = new Dictionary<string, string> { ["@type"] = "Offer", ["price"] = "0", ["priceCurrency"] = "EUR" },
        }) + "</script>";

    private static string Seller(SiteOptions site) => Field(site.SellerName);

    private static string Contact(SiteOptions site) => string.IsNullOrWhiteSpace(site.ContactEmail)
        ? Missing("contact email")
        : "<a href=\"mailto:" + Encode(site.ContactEmail) + "\">" + Encode(site.ContactEmail) + "</a>";

    private static string Field(string value) => string.IsNullOrWhiteSpace(value) ? Missing("to be completed") : Encode(value);

    private static string Missing(string what) => "<mark>[" + Encode(what) + "]</mark>";

    private static IResult Page(string title, string description, string path, SiteOptions site, string body, string head = "")
    {
        string Link(string href, string text) =>
            "<a href=\"" + href + "\"" + (href == path ? " aria-current=\"page\"" : string.Empty) + ">" + text + "</a>";
        string Meta(string property, string content) =>
            "<meta property=\"" + property + "\" content=\"" + Encode(content) + "\">";

        return Results.Content(
            "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">"
            + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
            + "<title>" + Encode(title) + "</title>"
            + "<meta name=\"description\" content=\"" + Encode(description) + "\">"
            + "<link rel=\"canonical\" href=\"" + Encode(site.Url + path) + "\">"
            + "<link rel=\"icon\" type=\"image/png\" sizes=\"96x96\" href=\"/favicon.png\">"
            + Meta("og:type", "website") + Meta("og:site_name", "CppPilot") + Meta("og:title", title)
            + Meta("og:description", description) + Meta("og:url", site.Url + path) + head + "<style>"
            + ":root{color-scheme:light dark;--bg:#f6f6f8;--card:#fff;--text:#1d1d22;--muted:#5d5d68;--accent:#6e56cf;--line:rgba(128,128,128,.25)}"
            + "@media (prefers-color-scheme:dark){:root{--bg:#1b1b1f;--card:#26262b;--text:#ececf1;--muted:#a0a0ab;--accent:#9d8cf0}}"
            + "*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:16px/1.6 system-ui,sans-serif}"
            + "header,main,footer{max-width:960px;margin:0 auto;padding:0 20px}"
            + "header{display:flex;flex-wrap:wrap;gap:8px 20px;align-items:center;padding-top:18px;padding-bottom:18px}"
            + "header .brand{font-weight:700;font-size:19px;color:var(--text);text-decoration:none;margin-right:auto}"
            + "header nav{display:flex;flex-wrap:wrap;gap:6px 16px}nav a{color:var(--muted);text-decoration:none}nav a[aria-current]{color:var(--text);font-weight:600}"
            + "main{padding-bottom:40px}h1{font-size:32px;line-height:1.2;margin:28px 0 12px}h2{font-size:22px;margin:36px 0 12px}h3{font-size:17px;margin:18px 0 6px}"
            + ".lead{font-size:19px;color:var(--muted)}.muted{color:var(--muted);font-size:14px}a{color:var(--accent)}"
            + ".hero{padding:20px 0 8px}.button{display:inline-block;margin:8px 10px 0 0;padding:11px 18px;border-radius:8px;background:var(--accent);color:#fff;text-decoration:none;font-weight:600}"
            + ".button.secondary{background:transparent;color:var(--accent);border:1px solid var(--accent)}"
            + ".grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(260px,1fr));gap:16px}.grid.two{grid-template-columns:repeat(auto-fit,minmax(300px,1fr))}"
            + ".card{background:var(--card);border:1px solid var(--line);border-radius:12px;padding:18px 20px}.card h3,.card h2{margin-top:0}"
            + ".card.highlight{border-color:var(--accent)}.price{font-size:24px;font-weight:700;margin:0 0 8px}"
            + "mark{background:#ffd966;color:#1d1d22;padding:0 4px;border-radius:3px}"
            + "footer{border-top:1px solid var(--line);padding-top:16px;padding-bottom:32px;color:var(--muted);font-size:14px}"
            + "footer a{color:var(--muted);margin-right:14px}"
            + "</style></head><body><header><a class=\"brand\" href=\"/\">CppPilot</a><nav>"
            + Link("/", "Home") + Link("/pricing", "Pricing") + Link("/account", "Account")
            + "</nav></header><main>" + body + "</main><footer>"
            + Link("/terms", "Terms of sale") + Link("/refunds", "Refunds") + Link("/privacy", "Privacy")
            + "<a href=\"" + Encode(site.SourceUrl) + "\">Source code</a>"
            + "<p>CppPilot is not affiliated with Microsoft, OpenAI, or Anthropic. Payments are processed by Paddle.</p>"
            + "</footer></body></html>",
            "text/html; charset=utf-8");
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
