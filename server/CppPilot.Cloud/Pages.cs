using System.Net;
using System.Text.Json;

namespace CppPilot.Cloud;

// The few pages of the service, rendered without a template engine. Every value written into
// HTML is encoded; values written into the checkout script are JSON-encoded.
public static class Pages
{
    public static IResult SignIn(string publicId, string userCode, string? error = null) => Page(
        "Sign in to CppPilot Cloud",
        Code(userCode)
        + "<p>CppPilot Cloud provides optional AI access. You can also use the extension with your own Codex or Claude account, "
        + "without a CppPilot subscription. <a href=\"/get-started\">Setup instructions</a>.</p>"
        + "<p>Enter your email address. We will send you a sign-in link.</p>"
        + "<p>Keep Visual Studio open. Open the emailed link, click <strong>Connect Visual Studio</strong>, then return to Visual Studio.</p>"
        + (error == null ? string.Empty : "<p class=\"error\">" + Encode(error) + "</p>")
        + "<form method=\"post\" action=\"/signin/" + Encode(publicId) + "\">"
        + "<input type=\"email\" name=\"email\" required autocomplete=\"email\" placeholder=\"you@example.com\">"
        + "<button type=\"submit\">Send the link</button></form>");

    public static IResult CheckEmail(string email, string userCode, string publicId, DateTimeOffset expiresAt) => Page(
        "Check your email",
        Code(userCode)
        + "<p>A sign-in link was sent to <strong>" + Encode(email) + "</strong>.</p>"
        + "<ol><li>Keep Visual Studio open.</li><li>Open the link in your email and click <strong>Connect Visual Studio</strong>.</li>"
        + "<li>Return to Visual Studio to finish signing in.</li></ol>"
        + "<p>This sign-in expires at <strong>" + Encode(expiresAt.UtcDateTime.ToString("HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture))
        + "</strong>, 15 minutes after it was started in Visual Studio. Sending another email does not extend it.</p>"
        + "<p class=\"muted\">No email? Check your spam folder and the address above. Wait one minute before requesting another link. "
        + "You can request up to three links per sign-in.</p>"
        + "<form method=\"post\" action=\"/signin/" + Encode(publicId) + "\">"
        + "<input type=\"hidden\" name=\"email\" value=\"" + Encode(email) + "\">"
        + "<button type=\"submit\" id=\"resend\">Resend the link</button></form>"
        + "<script>(()=>{const button=document.getElementById('resend');const ready=Date.now()+60000;"
        + "function update(){const seconds=Math.max(0,Math.ceil((ready-Date.now())/1000));button.disabled=seconds>0;"
        + "button.textContent=seconds?'Resend the link ('+seconds+'s)':'Resend the link';if(!seconds)clearInterval(timer);}"
        + "const timer=setInterval(update,1000);update();})();</script>");

    public static IResult Confirm(string linkToken, string email, string userCode) => Page(
        "Confirm the sign-in",
        Code(userCode)
        + "<p>Sign in to CppPilot Cloud as <strong>" + Encode(email) + "</strong>?</p>"
        + "<form method=\"post\" action=\"/signin/confirm\">"
        + "<input type=\"hidden\" name=\"t\" value=\"" + Encode(linkToken) + "\">"
        + "<p>Keep Visual Studio open. Click below, then return to Visual Studio to finish signing in.</p>"
        + "<button type=\"submit\">Connect Visual Studio</button></form>");

    public static IResult SignedIn(string email, string receipt) => Page(
        "Email address confirmed",
        "<p>Your email address <strong>" + Encode(email)
        + "</strong> is confirmed. Return to Visual Studio to finish signing in to CppPilot Cloud.</p>"
        + "<p id=\"signin-status\" class=\"notice\" role=\"status\" aria-live=\"polite\">Waiting for Visual Studio...</p>"
        + "<p id=\"signin-help\">Keep Visual Studio open while it retrieves the confirmation.</p>"
        + "<noscript><p>Automatic status updates require JavaScript. Check the connection in Visual Studio. "
        + "If it has expired, start the sign-in again there.</p></noscript>"
        + "<script>(()=>{const status=document.getElementById('signin-status');const help=document.getElementById('signin-help');"
        + "const url=" + JsonSerializer.Serialize("/signin/status?t=" + Uri.EscapeDataString(receipt)) + ";"
        + "async function update(){let finished=false;try{const response=await fetch(url,{cache:'no-store',signal:AbortSignal.timeout(10000)});"
        + "if(!response.ok)throw new Error('status');const value=await response.json();"
        + "if(value.status==='completed'){status.textContent='Visual Studio is connected';help.textContent='You can close this page and return to Visual Studio.';finished=true;}"
        + "else if(value.status==='expired'){status.textContent='Sign-in expired';help.textContent='Start the sign-in again from Visual Studio, then open and confirm the new email link.';finished=true;}"
        + "else{status.textContent='Waiting for Visual Studio...';help.textContent='Keep Visual Studio open while it retrieves the confirmation.';}"
        + "}catch{status.textContent='Unable to check the connection. Retrying...';help.textContent='Check your connection and keep Visual Studio open. You can also check the sign-in directly in Visual Studio.';}"
        + "if(!finished)setTimeout(update,3000);}update();})();</script>");

    public static IResult Message(string title, string text, int statusCode = 200) =>
        Page(title, "<p>" + Encode(text) + "</p>", statusCode);

    public static IResult Checkout(PaddleOptions paddle, string email, string accountId, string successUrl)
    {
        var settings = JsonSerializer.Serialize(new
        {
            items = new[] { new { priceId = paddle.ProPriceId, quantity = 1 } },
            customer = new { email },
            customData = new { account_id = accountId },
            settings = new { successUrl }
        });
        var environment = paddle.IsLive ? string.Empty : "Paddle.Environment.set(\"sandbox\");";
        return Page(
            "CppPilot Cloud Pro checkout",
            "<p>This subscription is for CppPilot Cloud. The extension is free with your own Codex or Claude account; "
            + "no CppPilot subscription is required for that option. <a href=\"/pricing\">Usage options and Cloud plans</a>.</p>"
            + "<p>The Paddle checkout opens on this page. Paddle is the reseller and merchant of record for CppPilot Cloud.</p>"
            + "<button type=\"button\" onclick=\"Paddle.Checkout.open(checkout)\">Open the checkout</button>"
            + "<script src=\"https://cdn.paddle.com/paddle/v2/paddle.js\"></script>"
            + "<script>" + environment
            + "Paddle.Initialize({ token: " + JsonSerializer.Serialize(paddle.ClientToken) + " });"
            + "const checkout = " + settings + ";"
            + "Paddle.Checkout.open(checkout);</script>");
    }

    public static IResult AccountSignIn(string? error = null) => Page(
        "Your CppPilot Cloud account",
        "<p>Enter the email address of your account. We will send you a sign-in link.</p>"
        + "<p>This account is only needed for CppPilot Cloud. To use your own Codex or Claude account instead, "
        + "connect it in the extension's AI CLI Settings. <a href=\"/get-started\">Setup instructions</a>.</p>"
        + (error == null ? string.Empty : "<p class=\"error\">" + Encode(error) + "</p>")
        + "<form method=\"post\" action=\"/account/signin\">"
        + "<input type=\"email\" name=\"email\" required autocomplete=\"email\" placeholder=\"you@example.com\">"
        + "<button type=\"submit\">Send the link</button></form>");

    public static IResult LinkSent(string email) => Page(
        "Check your email",
        "<p>If an account uses <strong>" + Encode(email) + "</strong>, a link was sent to it. It expires in 15 minutes.</p>");

    public static IResult ConfirmLink(string title, string text, string action, string token, string button) => Page(
        title,
        "<p>" + Encode(text) + "</p>"
        + "<form method=\"post\" action=\"" + Encode(action) + "\">"
        + "<input type=\"hidden\" name=\"t\" value=\"" + Encode(token) + "\">"
        + "<button type=\"submit\">" + Encode(button) + "</button></form>");

    public static IResult Account(
        Account account,
        MonthlyUsage usage,
        decimal weekCostUsd,
        PlanOptions plan,
        string formToken,
        bool billingAvailable,
        string? notice = null)
    {
        var subscription = account.Plan == "pro"
            ? (account.SubscriptionEndsAt is { } endsAt
                ? "Pro, cancelled: it ends on " + Date(endsAt) + "."
                : "Pro" + (account.SubscriptionStatus == "past_due" ? ", payment overdue." : "."))
            : "Free.";
        var devices = account.Devices.Count == 0
            ? "<p class=\"muted\">No Visual Studio installation is signed in.</p>"
            : "<table><tr><th>Installation</th><th>Signed in</th><th>Last used</th><th></th></tr>"
                + string.Concat(account.Devices.OrderByDescending(device => device.LastUsedAt ?? device.CreatedAt)
                    .Select(device => "<tr><td>" + Encode(device.Name) + "</td><td>" + Date(device.CreatedAt)
                        + "</td><td>" + (device.LastUsedAt is { } used ? Date(used) : "-") + "</td><td>"
                        + Form("/account/devices/" + device.Id + "/revoke", formToken, "Sign out", "link")
                        + "</td></tr>"))
                + "</table>";
        return Page(
            "Your CppPilot Cloud account",
            (notice == null ? string.Empty : "<p class=\"notice\">" + Encode(notice) + "</p>")
            + "<p>Signed in as <strong>" + Encode(account.Email) + "</strong>.</p>"
            + "<p>This page manages CppPilot Cloud. You can also use the extension with your own Codex or Claude account, "
            + "without a CppPilot subscription. <a href=\"/get-started\">Setup instructions</a>.</p>"
            + "<h2>Plan</h2><p>" + Encode(subscription) + "</p>"
            + "<p>This month: " + Percent(usage.CostUsd, plan.MonthlyLimitUsd) + " of the monthly allowance used.</p>"
            + (plan.WeeklyLimitUsd is { } weeklyLimit
                ? "<p>Last seven days: " + Percent(weekCostUsd, weeklyLimit) + " of the weekly allowance used.</p>"
                : string.Empty)
            + (billingAvailable
                ? Form("/account/billing", formToken, account.Plan == "pro" && account.PaddleSubscriptionId.Length > 0
                    ? "Manage subscription and invoices" : "Upgrade to Pro")
                : string.Empty)
            + "<h2>Visual Studio installations</h2>" + devices
            + "<h2>Email address</h2>"
            + "<form method=\"post\" action=\"/account/email\">" + Hidden(formToken)
            + "<input type=\"email\" name=\"email\" required autocomplete=\"email\" placeholder=\"new@example.com\">"
            + "<button type=\"submit\">Change the address</button></form>"
            + "<p class=\"muted\">A confirmation link is sent to the new address.</p>"
            + "<h2>Delete the account</h2>"
            + "<p class=\"muted\">This signs out every installation, cancels a subscription at once, and deletes the account and its usage. "
            + "Paddle keeps the invoices it issued as the reseller.</p>"
            + Form("/account/delete", formToken, "Delete my account...", "danger")
            + "<p>" + Form("/account/signout", formToken, "Sign out of this page", "link") + "</p>");
    }

    public static IResult ConfirmDeletion(string email, string formToken) => Page(
        "Delete your account?",
        "<p>The account <strong>" + Encode(email) + "</strong>, its installations and its usage will be deleted, "
        + "and a subscription will be cancelled at once without a refund of the current period. This cannot be undone.</p>"
        + "<form method=\"post\" action=\"/account/delete/confirm\">" + Hidden(formToken)
        + "<label><input type=\"checkbox\" name=\"confirm\" value=\"yes\" required> I understand</label>"
        + "<p><button type=\"submit\" class=\"danger\">Delete my account</button></p></form>"
        + "<p><a href=\"/account\">Keep my account</a></p>");

    private static string Percent(decimal used, decimal limit) =>
        (limit <= 0 ? 100 : Math.Min(100, Math.Round(used * 100 / limit))).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";

    private static string Form(string action, string formToken, string button, string style = "") =>
        "<form method=\"post\" action=\"" + Encode(action) + "\" class=\"inline\">" + Hidden(formToken)
        + "<button type=\"submit\"" + (style.Length == 0 ? string.Empty : " class=\"" + style + "\"") + ">"
        + Encode(button) + "</button></form>";

    private static string Hidden(string formToken) =>
        "<input type=\"hidden\" name=\"form\" value=\"" + Encode(formToken) + "\">";

    private static string Date(DateTimeOffset value) =>
        value.UtcDateTime.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    private static string Code(string userCode) =>
        "<p class=\"code\">Code: <strong>" + Encode(userCode) + "</strong></p>"
        + "<p class=\"muted\">Continue only if Visual Studio shows the same code.</p>";

    // Account, sign-in, and checkout pages are personal; search engines must not index them.
    internal static IResult Page(string title, string body, int statusCode = 200) => Results.Content(
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">"
        + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"robots\" content=\"noindex\">"
        + "<title>" + Encode(title) + "</title><style>"
        + ":root{color-scheme:light dark;--bg:#f6f6f8;--card:#fff;--text:#1d1d22;--muted:#5d5d68;--accent:#6e56cf;--error:#b42318}"
        + "@media (prefers-color-scheme:dark){:root{--bg:#1b1b1f;--card:#26262b;--text:#ececf1;--muted:#a0a0ab;--accent:#9d8cf0;--error:#f97066}}"
        + "body{margin:0;background:var(--bg);color:var(--text);font:16px/1.5 system-ui,sans-serif}"
        + "main{max-width:560px;margin:6vh auto;padding:32px;background:var(--card);border-radius:12px}@media (max-width:600px){main{margin:16px;padding:20px}}"
        + "h1{font-size:22px;margin:0 0 16px}.muted{color:var(--muted);font-size:14px}.error{color:var(--error)}"
        + ".code strong{font-family:ui-monospace,Consolas,monospace;font-size:20px;letter-spacing:2px}"
        + "input{width:100%;box-sizing:border-box;padding:10px;margin:8px 0;font:inherit;border:1px solid var(--muted);border-radius:6px;background:transparent;color:inherit}"
        + "button{padding:10px 18px;font:inherit;color:#fff;background:var(--accent);border:0;border-radius:6px;cursor:pointer}"
        + "button.link{padding:0;color:var(--accent);background:none;text-decoration:underline}"
        + "button:disabled{opacity:.6;cursor:wait}"
        + "button.danger{background:var(--error)}form.inline{display:inline}"
        + "h2{font-size:17px;margin:28px 0 8px}.notice{padding:10px;border-radius:6px;background:rgba(110,86,207,.12)}"
        + "table{width:100%;border-collapse:collapse;font-size:14px}th,td{text-align:left;padding:6px 4px;border-bottom:1px solid rgba(128,128,128,.25)}"
        + "a{color:var(--accent)}"
        + "</style></head><body><main><h1>" + Encode(title) + "</h1>" + body + "</main></body></html>",
        "text/html; charset=utf-8",
        statusCode: statusCode);

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
