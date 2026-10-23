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
        + "<p>Enter your email address. We will send you a sign-in link.</p>"
        + (error == null ? string.Empty : "<p class=\"error\">" + Encode(error) + "</p>")
        + "<form method=\"post\" action=\"/signin/" + Encode(publicId) + "\">"
        + "<input type=\"email\" name=\"email\" required autocomplete=\"email\" placeholder=\"you@example.com\">"
        + "<button type=\"submit\">Send the link</button></form>");

    public static IResult CheckEmail(string email, string userCode) => Page(
        "Check your email",
        Code(userCode)
        + "<p>A sign-in link was sent to <strong>" + Encode(email) + "</strong>. It expires in 15 minutes.</p>");

    public static IResult Confirm(string linkToken, string email, string userCode) => Page(
        "Confirm the sign-in",
        Code(userCode)
        + "<p>Sign in to CppPilot Cloud as <strong>" + Encode(email) + "</strong>?</p>"
        + "<form method=\"post\" action=\"/signin/confirm\">"
        + "<input type=\"hidden\" name=\"t\" value=\"" + Encode(linkToken) + "\">"
        + "<button type=\"submit\">Confirm</button></form>");

    public static IResult SignedIn(string email) => Page(
        "You are signed in",
        "<p>Visual Studio is now signed in to CppPilot Cloud as <strong>" + Encode(email)
        + "</strong>. You can close this page.</p>");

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
            "Upgrade to CppPilot Cloud Pro",
            "<p>The secure Paddle checkout opens on this page. Paddle is the reseller and merchant of record for CppPilot Cloud.</p>"
            + "<button type=\"button\" onclick=\"Paddle.Checkout.open(checkout)\">Open the checkout</button>"
            + "<script src=\"https://cdn.paddle.com/paddle/v2/paddle.js\"></script>"
            + "<script>" + environment
            + "Paddle.Initialize({ token: " + JsonSerializer.Serialize(paddle.ClientToken) + " });"
            + "const checkout = " + settings + ";"
            + "Paddle.Checkout.open(checkout);</script>");
    }

    private static string Code(string userCode) =>
        "<p class=\"code\">Code: <strong>" + Encode(userCode) + "</strong></p>"
        + "<p class=\"muted\">Continue only if Visual Studio shows the same code.</p>";

    private static IResult Page(string title, string body, int statusCode = 200) => Results.Content(
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">"
        + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
        + "<title>" + Encode(title) + "</title><style>"
        + ":root{color-scheme:light dark;--bg:#f6f6f8;--card:#fff;--text:#1d1d22;--muted:#5d5d68;--accent:#6e56cf;--error:#b42318}"
        + "@media (prefers-color-scheme:dark){:root{--bg:#1b1b1f;--card:#26262b;--text:#ececf1;--muted:#a0a0ab;--accent:#9d8cf0;--error:#f97066}}"
        + "body{margin:0;background:var(--bg);color:var(--text);font:16px/1.5 system-ui,sans-serif}"
        + "main{max-width:480px;margin:10vh auto;padding:32px;background:var(--card);border-radius:12px}"
        + "h1{font-size:22px;margin:0 0 16px}.muted{color:var(--muted);font-size:14px}.error{color:var(--error)}"
        + ".code strong{font-family:ui-monospace,Consolas,monospace;font-size:20px;letter-spacing:2px}"
        + "input{width:100%;box-sizing:border-box;padding:10px;margin:8px 0;font:inherit;border:1px solid var(--muted);border-radius:6px;background:transparent;color:inherit}"
        + "button{padding:10px 18px;font:inherit;color:#fff;background:var(--accent);border:0;border-radius:6px;cursor:pointer}"
        + "</style></head><body><main><h1>" + Encode(title) + "</h1>" + body + "</main></body></html>",
        "text/html; charset=utf-8",
        statusCode: statusCode);

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
