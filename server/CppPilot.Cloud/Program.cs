using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text.Json.Nodes;
using CppPilot.Cloud;

// CppPilot Cloud: an OpenAI Responses API relay for the Codex CLI started by CppPilot. It
// authenticates CppPilot tokens, applies the model and monthly allowance of the account's plan,
// and records token usage. It never logs or stores prompts, code, or answers. Accounts sign in
// from Visual Studio through the browser, and the pro plan is sold through Paddle.
var builder = WebApplication.CreateBuilder(args);
var options = builder.Configuration.GetSection("Cloud").Get<CloudOptions>() ?? new CloudOptions();
var store = new AccountStore(Path.GetFullPath(options.DataDirectory, builder.Environment.ContentRootPath));

// dotnet run -- create-account <email> <plan>: issues a token for that email and prints it once.
if (args.Length >= 1 && args[0] == "create-account")
{
    var plan = args.Length >= 3 ? args[2] : "free";
    if (args.Length < 2 || !options.Plans.ContainsKey(plan))
    {
        Console.Error.WriteLine("Usage: create-account <email> [" + string.Join("|", options.Plans.Keys) + "]");
        return 1;
    }
    var (account, token) = store.IssueToken(args[1], plan);
    Console.WriteLine("Account " + account.Id + " (" + account.Plan + "): " + token);
    return 0;
}

var apiKey = string.IsNullOrWhiteSpace(options.Upstream.ApiKey)
    ? Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? string.Empty
    : options.Upstream.ApiKey;
if (apiKey.Length == 0)
{
    Console.Error.WriteLine("Set OPENAI_API_KEY or Cloud:Upstream:ApiKey.");
    return 1;
}
options.Paddle.ApiKey = Secret(options.Paddle.ApiKey, "PADDLE_API_KEY");
options.Paddle.WebhookSecret = Secret(options.Paddle.WebhookSecret, "PADDLE_WEBHOOK_SECRET");
options.Email.Password = Secret(options.Email.Password, "SMTP_PASSWORD");
options.Email.BrevoApiKey = Secret(options.Email.BrevoApiKey, "BREVO_API_KEY");
options.StatsPassword = Secret(options.StatsPassword, "STATS_PASSWORD");
if (!string.IsNullOrWhiteSpace(options.PublicUrl))
{
    options.Site.Url = options.PublicUrl.TrimEnd('/');
}

builder.Services.AddHttpClient("upstream", client =>
{
    client.BaseAddress = new Uri(options.Upstream.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = Timeout.InfiniteTimeSpan;
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
});
builder.Services.AddSingleton(options.Paddle);
builder.Services.AddSingleton(options);
builder.Services.AddSingleton(store);
builder.Services.AddHostedService<DatabaseBackup>();
builder.Services.AddHttpClient<PaddleClient>();
builder.Services.AddHttpClient<BrevoUnsubscribeRelease>(client => client.Timeout = TimeSpan.FromSeconds(10));
var app = builder.Build();
var running = new ConcurrentDictionary<string, SemaphoreSlim>();
var signIns = new SignInStore();
var email = new EmailSender(options.Email, app.Logger, app.Services.GetRequiredService<BrevoUnsubscribeRelease>());

// Visits of the website from a tagged link (see Stats), counted once the page was served.
app.Use(async (context, next) =>
{
    // Capture before the HEAD compatibility middleware temporarily rewrites the method.
    var isGet = HttpMethods.IsGet(context.Request.Method);
    await next(context);
    if (isGet && context.Response.StatusCode == StatusCodes.Status200OK
        && Stats.VisitSource(context.Request.Query["from"], context.Request.Headers.UserAgent) is { } source
        && Stats.PageName(context.Request.Path.Value ?? string.Empty) is { } page)
    {
        CountEvent(source, page);
    }
    if (isGet && context.Request.Path == "/install" && context.Response.StatusCode == StatusCodes.Status302Found
        && Stats.IsInstallNavigation(context.Request)
        && Stats.InstallPage(context.Request.Query["page"], context.Request.Headers.UserAgent) is { } from)
    {
        CountEvent(Stats.Install, from);
    }
});

// HEAD requests (link checkers, some crawlers) get the headers of the GET page. Kestrel sends no
// body for a HEAD request, and the method is restored before the visit counter above looks at it.
app.Use(async (context, next) =>
{
    if (!HttpMethods.IsHead(context.Request.Method))
    {
        await next(context);
        return;
    }
    context.Request.Method = HttpMethods.Get;
    try
    {
        await next(context);
    }
    finally
    {
        context.Request.Method = HttpMethods.Head;
    }
});
// Consolidate case and trailing-slash variants of known website pages. Preserve attribution
// parameters; never normalize API paths, sign-in tokens, or unknown URLs into public pages.
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "/";
    if (HttpMethods.IsGet(context.Request.Method) && SitePages.CanonicalPublicPath(path) is { } canonical
        && !string.Equals(path, canonical, StringComparison.Ordinal))
    {
        context.Response.Redirect(canonical + context.Request.QueryString, permanent: true);
        return;
    }
    await next(context);
});

// Routing must choose the endpoint after the method above was rewritten.
app.UseRouting();

// The public website.
IResult PublicPage(HttpContext context)
{
    var path = context.Request.Path.Value ?? "/";
    context.Response.Headers.ContentLanguage = SitePages.PathLanguage(path);
    return SitePages.RenderPublicPage(options.Site, path, context.Request.QueryString.Value ?? string.Empty);
}
foreach (var route in new[] { "/", "/docs", "/search", "/get-started", "/errors", "/errors/{code}",
    "/guides", "/guides/{slug}", "/features", "/features/{slug}", "/pricing", "/terms", "/refunds", "/privacy", "/fr/{**page}", "/de/{**page}", "/it/{**page}", "/es/{**page}" })
    app.MapGet(route, PublicPage);
// Redirect every client; the middleware counts only user-activated browser navigations.
app.MapGet("/install", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Redirect(options.Site.MarketplaceUrl);
});
app.MapGet("/robots.txt", (HttpContext context) => SitePages.Robots(options.Site, context.Request.Host.Host));
app.MapGet("/sitemap.xml", () => SitePages.Sitemap(options.Site));
app.MapGet("/favicon.png", () => SitePages.Favicon());
app.MapGet("/examples/{name}", (string name) => SitePages.DownloadErrorExample(name));
app.MapGet("/favicon.ico", () => Results.Redirect("/favicon.png", permanent: true));
app.MapGet("/images/{name}", (string name, HttpContext context) =>
{
    context.Response.Headers.CacheControl = "public, max-age=86400";
    return SitePages.Image(name);
});
app.MapGet("/videos/{name}", (string name, HttpContext context) =>
{
    context.Response.Headers.CacheControl = "public, max-age=86400";
    return SitePages.Video(name);
});

app.MapGet("/stats", (HttpContext context) =>
{
    if (string.IsNullOrEmpty(options.StatsPassword))
    {
        return Results.NotFound();
    }
    if (!Stats.IsAuthorized(context.Request.Headers.Authorization, options.StatsPassword))
    {
        context.Response.Headers.WWWAuthenticate = "Basic realm=\"CppPilot Cloud statistics\", charset=\"UTF-8\"";
        return Results.Unauthorized();
    }
    context.Response.Headers.CacheControl = "no-store";
    var now = DateTimeOffset.UtcNow;
    return Stats.Page(store.GetEventCounts(now.AddDays(-89)), now, store.GetPlanUsage(AccountStore.CurrentMonth(now)));
});

// For the hosting platform's health check: the service runs and its database answers.
app.MapGet("/healthz", () =>
{
    store.FindById(string.Empty);
    return Results.Text("ok");
});

app.MapGet("/v1/cpppilot/account", (HttpContext context) =>
{
    var account = Authenticate(context);
    if (account == null)
    {
        return Error(StatusCodes.Status401Unauthorized, "invalid_token", "The CppPilot Cloud token is not valid.");
    }
    var now = DateTimeOffset.UtcNow;
    var plan = options.Plans[account.Plan];
    var usage = store.GetUsage(account.Id, AccountStore.CurrentMonth(now));
    var week = store.GetRollingWeek(account.Id, now);
    return Results.Json(new
    {
        email = account.Email,
        plan = account.Plan,
        model = plan.Model,
        chat = plan.Chat,
        subscription = account.SubscriptionStatus,
        used_usd = Math.Round(usage.CostUsd, 4),
        limit_usd = plan.MonthlyLimitUsd,
        requests = usage.Requests,
        resets_at = AccountStore.NextMonth(now),
        weekly_used_usd = plan.WeeklyLimitUsd == null ? (decimal?)null : Math.Round(week.CostUsd, 4),
        weekly_limit_usd = plan.WeeklyLimitUsd,
        weekly_releases_at = plan.WeeklyLimitUsd == null ? null : week.NextRelease,
        ends_at = account.SubscriptionEndsAt,
        account_url = PublicUrl(context) + "/account?from=vs"
    });
});

// Sign-in from Visual Studio: start, open the returned URL in the browser, then poll.
app.MapPost("/v1/cpppilot/auth/start", (HttpContext context, AuthStart? request) =>
{
    var device = (request?.Device ?? string.Empty).Trim();
    var (secret, publicId, userCode) = signIns.Start(
        DateTimeOffset.UtcNow, device.Length > 64 ? device.Substring(0, 64) : device);
    CountEvent(Stats.Funnel, Stats.SignInStarted);
    return Results.Json(new
    {
        session = secret,
        user_code = userCode,
        url = PublicUrl(context) + "/signin/" + publicId,
        expires_in = (int)SignInStore.Lifetime.TotalSeconds,
        interval = 3
    });
});

app.MapPost("/v1/cpppilot/auth/poll", (AuthPoll request) =>
{
    var (state, signedInEmail, deviceName) = signIns.Poll(request.Session ?? string.Empty, DateTimeOffset.UtcNow);
    if (state == SignInState.Pending)
    {
        return Results.Json(new { status = "pending" }, statusCode: StatusCodes.Status202Accepted);
    }
    if (state == SignInState.Expired)
    {
        return Error(StatusCodes.Status410Gone, "expired", "The sign-in expired. Start it again from Visual Studio.");
    }
    var (account, token) = store.IssueToken(signedInEmail!, deviceName: deviceName);
    signIns.Complete(request.Session ?? string.Empty);
    app.Logger.LogInformation("Account {Account} signed in a new installation.", account.Id);
    CountEvent(Stats.Funnel, Stats.SignedIn);
    return Results.Json(new { status = "approved", token, email = account.Email, plan = account.Plan });
});

app.MapPost("/v1/cpppilot/auth/revoke", (HttpContext context) =>
{
    var token = BearerToken(context);
    return token != null && store.RevokeToken(token)
        ? Results.NoContent()
        : Error(StatusCodes.Status401Unauthorized, "invalid_token", "The CppPilot Cloud token is not valid.");
});

// Steps of the extension's setup, counted as anonymous daily totals: the token only keeps
// strangers from adding counts, and neither the account nor any detail is recorded.
app.MapPost("/v1/cpppilot/events", (HttpContext context, ClientEvent? request) =>
{
    var account = Authenticate(context);
    if (account == null)
    {
        return Error(StatusCodes.Status401Unauthorized, "invalid_token", "The CppPilot Cloud token is not valid.");
    }
    if (request?.Name is { } eventName && Stats.ActionOf(eventName) is { } action)
    {
        app.Logger.LogInformation("Account {Account} ({Plan}) started {Action}.", account.Id, account.Plan, action);
        CountEvent(Stats.Action, action);
        return Results.NoContent();
    }
    if (request?.Name is not { } name || !Stats.IsClientEvent(name))
    {
        return Error(StatusCodes.Status400BadRequest, "invalid_request", "Unknown event.");
    }
    CountEvent(Stats.Client, name);
    return Results.NoContent();
});

// Opening the link only shows a confirmation: mail scanners that open links must not sign in.
app.MapGet("/signin/confirm", (string? t) =>
{
    var link = string.IsNullOrEmpty(t) ? null : signIns.PeekLink(t, DateTimeOffset.UtcNow);
    if (link != null)
    {
        CountEvent(Stats.Funnel, Stats.SignInConfirmationOpened);
    }
    return link == null
        ? Pages.Message("Invalid or expired link", "Start the sign-in again from Visual Studio.", StatusCodes.Status410Gone)
        : Pages.Confirm(t!, link.Value.Email, link.Value.UserCode);
});

app.MapPost("/signin/confirm", async (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var receipt = form["t"].ToString();
    var confirmed = signIns.Confirm(receipt, DateTimeOffset.UtcNow);
    if (confirmed != null)
    {
        CountEvent(Stats.Funnel, Stats.SignInConfirmed);
    }
    return confirmed == null
        ? Pages.Message("Invalid or expired link", "Start the sign-in again from Visual Studio.", StatusCodes.Status410Gone)
        : Pages.SignedIn(confirmed.Value.Email, receipt);
});

app.MapGet("/signin/status", (string? t, HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Json(new { status = signIns.ConfirmationStatus(t ?? string.Empty, DateTimeOffset.UtcNow) });
});

app.MapGet("/signin/{publicId}", (string publicId) =>
{
    var userCode = signIns.GetUserCode(publicId, DateTimeOffset.UtcNow);
    return userCode == null
        ? Pages.Message("Sign-in expired", "Start the sign-in again from Visual Studio.", StatusCodes.Status410Gone)
        : Pages.SignIn(publicId, userCode);
});

app.MapPost("/signin/{publicId}", async (string publicId, HttpContext context) =>
{
    var now = DateTimeOffset.UtcNow;
    var userCode = signIns.GetUserCode(publicId, now);
    if (userCode == null)
    {
        return Pages.Message("Sign-in expired", "Start the sign-in again from Visual Studio.", StatusCodes.Status410Gone);
    }
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var address = form["email"].ToString().Trim();
    if (address.Length > 254 || !MailAddress.TryCreate(address, out var parsed) || parsed.Address != address)
    {
        return Pages.SignIn(publicId, userCode, "Enter a valid email address.");
    }
    var linkToken = signIns.RequestLink(publicId, address, now);
    if (linkToken == null)
    {
        return Pages.SignIn(publicId, userCode, "Wait at least one minute between emails. You can request up to three links per sign-in. If you have used all three, start again from Visual Studio.");
    }
    await email.SendAsync(
        address,
        "Sign in to CppPilot Cloud",
        "Keep Visual Studio open. Check that it shows code " + userCode + ".\n\n"
            + "1. Open this link:\n\n"
            + PublicUrl(context) + "/signin/confirm?t=" + linkToken
            + "\n\n2. Click Connect Visual Studio on the page, then return to Visual Studio."
            + "\n\nThe sign-in expires 15 minutes after it was started in Visual Studio. Requesting another email does not extend it."
            + " If you did not request it, ignore this email.",
        context.RequestAborted);
    CountEvent(Stats.Funnel, Stats.SignInEmailSent);
    var expiresAt = signIns.GetExpiresAt(publicId, DateTimeOffset.UtcNow);
    return expiresAt == null
        ? Pages.Message("Sign-in expired", "Start the sign-in again from Visual Studio.", StatusCodes.Status410Gone)
        : Pages.CheckEmail(address, userCode, publicId, expiresAt.Value);
});

// Upgrade or manage the subscription: Visual Studio asks for a link and opens it.
app.MapPost("/v1/cpppilot/billing/link", async (HttpContext context, PaddleClient paddle) =>
{
    var account = Authenticate(context);
    if (account == null)
    {
        return Error(StatusCodes.Status401Unauthorized, "invalid_token", "The CppPilot Cloud token is not valid.");
    }
    var url = await BillingLinkAsync(account, context, paddle);
    return url == null
        ? Error(StatusCodes.Status503ServiceUnavailable, "billing_unavailable", "Subscription management is temporarily unavailable.")
        : Results.Json(new { url });
});

app.MapGet("/checkout/{ticket}", (string ticket, HttpContext context) =>
{
    var accountId = signIns.FindCheckoutAccount(ticket, DateTimeOffset.UtcNow);
    var account = accountId == null ? null : store.FindById(accountId);
    if (account == null || !options.Paddle.CheckoutConfigured)
    {
        return Pages.Message("Link expired", "Open the upgrade again from Visual Studio.", StatusCodes.Status410Gone);
    }
    CountEvent(Stats.Funnel, Stats.CheckoutOpened);
    return Pages.Checkout(options.Paddle, account.Email, account.Id, PublicUrl(context) + "/checkout-complete");
});

app.MapGet("/checkout-complete", () => Pages.Message(
    "Thank you",
    "Your CppPilot Cloud Pro subscription starts as soon as Paddle confirms the payment, usually within a minute. You can close this page."));

app.MapPost("/paddle/webhook", async (HttpContext context) =>
{
    using var reader = new StreamReader(context.Request.Body);
    var body = await reader.ReadToEndAsync(context.RequestAborted);
    if (!PaddleWebhook.IsValid(
        context.Request.Headers["Paddle-Signature"].ToString(), body, options.Paddle.WebhookSecret, DateTimeOffset.UtcNow))
    {
        app.Logger.LogWarning("A Paddle webhook was rejected: invalid or expired signature.");
        return Results.Unauthorized();
    }
    var subscription = PaddleWebhook.ReadSubscriptionEvent(body);
    if (subscription == null)
    {
        return Results.Ok();
    }
    var plan = PaddleWebhook.PlanFor(subscription.Status);
    var planBefore = subscription.AccountId == null ? null : store.FindById(subscription.AccountId)?.Plan;
    switch (store.ApplySubscription(subscription.AccountId, subscription.SubscriptionId, subscription.CustomerId,
        subscription.Status, plan, subscription.OccurredAt, subscription.EndsAt))
    {
        case SubscriptionUpdate.Applied:
            app.Logger.LogInformation("Paddle subscription {Subscription} is {Status}: plan {Plan}.",
                subscription.SubscriptionId, subscription.Status, plan);
            if (planBefore != null && planBefore != plan)
            {
                CountEvent(Stats.Funnel, plan == "pro" ? Stats.Subscribed : Stats.Unsubscribed);
            }
            break;
        case SubscriptionUpdate.Outdated:
            app.Logger.LogInformation("Paddle subscription {Subscription}: an older {Status} event was ignored.",
                subscription.SubscriptionId, subscription.Status);
            break;
        case SubscriptionUpdate.DeletedAccount:
            app.Logger.LogInformation("Paddle subscription {Subscription} belonged to a deleted account: {Status} event ignored.",
                subscription.SubscriptionId, subscription.Status);
            break;
        default:
            // Paddle retries failed deliveries: an unknown account is acknowledged and logged, not retried.
            app.Logger.LogError("Paddle subscription {Subscription} matches no account.", subscription.SubscriptionId);
            break;
    }
    return Results.Ok();
});

// The account page: signed in with an emailed link, kept by an HttpOnly cookie for an hour.
// Every form posts the session's form token back, so that another site cannot submit one.
const string AccountCookie = "cpppilot_account";

// Actions that change something redirect here with a notice, so that reloading the page never
// submits a form or a one-time link again.
app.MapGet("/account", (HttpContext context, string? done) =>
{
    var session = signIns.FindWebSession(context.Request.Cookies[AccountCookie], DateTimeOffset.UtcNow);
    var account = session == null ? null : store.FindById(session.Value.AccountId);
    if (account == null)
    {
        return Pages.AccountSignIn();
    }
    var notice = done switch
    {
        "email" => "Your account now uses " + account.Email + ".",
        "email-sent" => "A confirmation link was sent to the new address.",
        "revoked" => "The installation was signed out. It must sign in again to use CppPilot Cloud.",
        _ => null
    };
    return AccountPage(account, session!.Value.FormToken, notice);
});

app.MapPost("/account/signin", async (HttpContext context) =>
{
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var address = form["email"].ToString().Trim();
    if (address.Length > 254 || !MailAddress.TryCreate(address, out var parsed) || parsed.Address != address)
    {
        return Pages.AccountSignIn("Enter a valid email address.");
    }
    // The answer is the same whether or not the address has an account, so that the page
    // does not reveal who uses CppPilot Cloud.
    if (store.FindByEmail(address) != null)
    {
        var token = signIns.RequestWebLink(WebLinkPurpose.SignIn, address, null, DateTimeOffset.UtcNow);
        if (token != null)
        {
            await email.SendAsync(
                address,
                "Your CppPilot Cloud account",
                "Open this link to manage your CppPilot Cloud account:\n\n"
                    + PublicUrl(context) + "/account/confirm?t=" + token
                    + "\n\nThe link expires in 15 minutes. If you did not request it, ignore this email.",
                context.RequestAborted);
        }
    }
    return Pages.LinkSent(address);
});

app.MapGet("/account/confirm", (string? t) =>
{
    var link = string.IsNullOrEmpty(t) ? null : signIns.PeekWebLink(t, DateTimeOffset.UtcNow);
    return link?.Purpose switch
    {
        WebLinkPurpose.SignIn => Pages.ConfirmLink(
            "Open your account", "Sign in to the CppPilot Cloud account " + link.Email + "?",
            "/account/confirm", t!, "Open my account"),
        WebLinkPurpose.ChangeEmail => Pages.ConfirmLink(
            "Confirm the new address", "Use " + link.Email + " for your CppPilot Cloud account?",
            "/account/confirm", t!, "Use this address"),
        _ => Pages.Message("Invalid or expired link", "Request a new link from the account page.", StatusCodes.Status410Gone)
    };
});

app.MapPost("/account/confirm", async (HttpContext context) =>
{
    var now = DateTimeOffset.UtcNow;
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var link = signIns.ConsumeWebLink(form["t"].ToString(), now);
    var account = link?.Purpose == WebLinkPurpose.ChangeEmail
        ? (link.AccountId == null ? null : store.FindById(link.AccountId))
        : (link == null ? null : store.FindByEmail(link.Email));
    if (link == null || account == null)
    {
        return Pages.Message("Invalid or expired link", "Request a new link from the account page.", StatusCodes.Status410Gone);
    }
    if (link.Purpose == WebLinkPurpose.ChangeEmail)
    {
        if (store.ChangeEmail(account.Id, link.Email) == EmailChange.AddressInUse)
        {
            return Pages.Message("Address already used", "Another CppPilot Cloud account uses " + link.Email + ".", StatusCodes.Status409Conflict);
        }
        app.Logger.LogInformation("Account {Account} changed its email address.", account.Id);
    }
    var (cookie, _) = signIns.StartWebSession(account.Id, now);
    context.Response.Cookies.Append(AccountCookie, cookie, new CookieOptions
    {
        HttpOnly = true,
        Secure = context.Request.IsHttps || PublicUrl(context).StartsWith("https://", StringComparison.Ordinal),
        SameSite = SameSiteMode.Lax,
        Path = "/account",
        MaxAge = SignInStore.WebSessionLifetime
    });
    return Results.Redirect(link.Purpose == WebLinkPurpose.ChangeEmail ? "/account?done=email" : "/account");
});

app.MapPost("/account/devices/{deviceId}/revoke", async (string deviceId, HttpContext context) =>
{
    var (account, formToken) = await AccountFormAsync(context);
    if (account == null)
    {
        return Pages.AccountSignIn("Your session expired. Sign in again.");
    }
    return Results.Redirect(store.RevokeDevice(account.Id, deviceId) ? "/account?done=revoked" : "/account");
});

app.MapPost("/account/billing", async (HttpContext context, PaddleClient paddle) =>
{
    var (account, formToken) = await AccountFormAsync(context);
    if (account == null)
    {
        return Pages.AccountSignIn("Your session expired. Sign in again.");
    }
    var url = await BillingLinkAsync(account, context, paddle);
    return url == null
        ? AccountPage(account, formToken!, "Subscription management is temporarily unavailable.")
        : Results.Redirect(url);
});

app.MapPost("/account/email", async (HttpContext context) =>
{
    var (account, formToken) = await AccountFormAsync(context);
    if (account == null)
    {
        return Pages.AccountSignIn("Your session expired. Sign in again.");
    }
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var address = form["email"].ToString().Trim();
    if (address.Length > 254 || !MailAddress.TryCreate(address, out var parsed) || parsed.Address != address)
    {
        return AccountPage(account, formToken!, "Enter a valid email address.");
    }
    if (store.FindByEmail(address) is { } other && other.Id != account.Id)
    {
        return AccountPage(account, formToken!, "Another CppPilot Cloud account uses this address.");
    }
    var token = signIns.RequestWebLink(WebLinkPurpose.ChangeEmail, address, account.Id, DateTimeOffset.UtcNow);
    if (token == null)
    {
        return AccountPage(account, formToken!, "Too many links were requested. Wait a minute and try again.");
    }
    await email.SendAsync(
        address,
        "Confirm your new CppPilot Cloud address",
        "Open this link to use this address for your CppPilot Cloud account:\n\n"
            + PublicUrl(context) + "/account/confirm?t=" + token
            + "\n\nThe link expires in 15 minutes. If you did not request it, ignore this email.",
        context.RequestAborted);
    return Results.Redirect("/account?done=email-sent");
});

app.MapPost("/account/delete", async (HttpContext context) =>
{
    var (account, formToken) = await AccountFormAsync(context);
    return account == null
        ? Pages.AccountSignIn("Your session expired. Sign in again.")
        : Pages.ConfirmDeletion(account.Email, formToken!);
});

app.MapPost("/account/delete/confirm", async (HttpContext context, PaddleClient paddle) =>
{
    var (account, formToken) = await AccountFormAsync(context);
    if (account == null)
    {
        return Pages.AccountSignIn("Your session expired. Sign in again.");
    }
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    if (form["confirm"] != "yes")
    {
        return Pages.ConfirmDeletion(account.Email, formToken!);
    }
    // The subscription is cancelled first: an account deleted with a running subscription
    // would be charged again with nothing to manage it.
    if (account.Plan == "pro" && account.PaddleSubscriptionId.Length > 0
        && !await paddle.CancelSubscriptionAsync(account.PaddleSubscriptionId, context.RequestAborted))
    {
        app.Logger.LogError("Account {Account}: Paddle could not cancel subscription {Subscription}.",
            account.Id, account.PaddleSubscriptionId);
        return AccountPage(account, formToken!,
            "The subscription could not be cancelled, so the account was kept. Try again later or contact support.");
    }
    store.Delete(account.Id);
    signIns.EndAccountSessions(account.Id);
    context.Response.Cookies.Delete(AccountCookie, new CookieOptions { Path = "/account" });
    app.Logger.LogInformation("Account {Account} was deleted by its owner.", account.Id);
    return Pages.Message("Account deleted", "Your CppPilot Cloud account and its usage were deleted.");
});

app.MapPost("/account/signout", (HttpContext context) =>
{
    signIns.EndWebSession(context.Request.Cookies[AccountCookie]);
    context.Response.Cookies.Delete(AccountCookie, new CookieOptions { Path = "/account" });
    return Pages.AccountSignIn();
});

app.MapPost("/v1/responses", (HttpContext context, IHttpClientFactory clients) =>
    RelayAsync(context, clients, "responses"));
app.MapPost("/v1/responses/compact", (HttpContext context, IHttpClientFactory clients) =>
    RelayAsync(context, clients, "responses/compact"));

app.Run();
return 0;

static string Secret(string configured, string variable) =>
    string.IsNullOrWhiteSpace(configured) ? Environment.GetEnvironmentVariable(variable) ?? string.Empty : configured;

string PublicUrl(HttpContext context) =>
    string.IsNullOrWhiteSpace(options.PublicUrl)
        ? context.Request.Scheme + "://" + context.Request.Host
        : options.PublicUrl.TrimEnd('/');

// A subscriber manages the subscription in Paddle's portal; anyone else, including a former
// subscriber, gets the checkout. Null when Paddle is not configured or cannot be reached.
async Task<string?> BillingLinkAsync(Account account, HttpContext context, PaddleClient paddle)
{
    if (account.Plan == "pro" && account.PaddleCustomerId.Length > 0 && account.PaddleSubscriptionId.Length > 0)
    {
        return await paddle.CreatePortalLinkAsync(
            account.PaddleCustomerId, account.PaddleSubscriptionId, context.RequestAborted);
    }
    if (!options.Paddle.CheckoutConfigured)
    {
        return null;
    }
    CountEvent(Stats.Funnel, Stats.CheckoutLink);
    return PublicUrl(context) + "/checkout/" + signIns.CreateCheckoutTicket(account.Id, DateTimeOffset.UtcNow);
}

// Statistics must never break the request they describe.
void CountEvent(string source, string name)
{
    try
    {
        store.CountEvent(source, name, DateTimeOffset.UtcNow);
    }
    catch (Microsoft.Data.Sqlite.SqliteException exception)
    {
        app.Logger.LogWarning(exception, "The {Source} {Name} event could not be counted.", source, name);
    }
}

IResult AccountPage(Account account, string formToken, string? notice = null) => Pages.Account(
    account,
    store.GetUsage(account.Id, AccountStore.CurrentMonth(DateTimeOffset.UtcNow)),
    store.GetRollingWeek(account.Id, DateTimeOffset.UtcNow).CostUsd,
    options.Plans[account.Plan],
    formToken,
    options.Paddle.CheckoutConfigured || account.PaddleSubscriptionId.Length > 0,
    notice);

// The account of a form posted from the account page, when its cookie and form token match.
async Task<(Account? Account, string? FormToken)> AccountFormAsync(HttpContext context)
{
    var session = signIns.FindWebSession(context.Request.Cookies[AccountCookie], DateTimeOffset.UtcNow);
    if (session == null)
    {
        return (null, null);
    }
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var posted = System.Text.Encoding.ASCII.GetBytes(form["form"].ToString());
    var expected = System.Text.Encoding.ASCII.GetBytes(session.Value.FormToken);
    return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(posted, expected)
        ? (store.FindById(session.Value.AccountId), session.Value.FormToken)
        : (null, null);
}

static string? BearerToken(HttpContext context)
{
    var header = context.Request.Headers.Authorization.ToString();
    return header.StartsWith("Bearer ", StringComparison.Ordinal) ? header.Substring(7).Trim() : null;
}

Account? Authenticate(HttpContext context)
{
    var account = store.FindByToken(BearerToken(context));
    return account != null && options.Plans.ContainsKey(account.Plan) ? account : null;
}

async Task<IResult> RelayAsync(HttpContext context, IHttpClientFactory clients, string path)
{
    var account = Authenticate(context);
    if (account == null)
    {
        return Refuse(null, StatusCodes.Status401Unauthorized, "invalid_token", "The CppPilot Cloud token is not valid.");
    }

    var plan = options.Plans[account.Plan];
    // CppPilot names the action in a header of the Codex provider it configures: chat turns
    // are refused when the plan does not include the chat.
    if (!plan.Chat && string.Equals(context.Request.Headers["X-CppPilot-Action"], "chat", StringComparison.Ordinal))
    {
        return Refuse(account, StatusCodes.Status403Forbidden, "cpppilot_chat_not_included",
            "The AI chat is not included in the " + account.Plan + " plan of CppPilot Cloud.");
    }
    if (store.GetDailySpend(DateTimeOffset.UtcNow) >= options.MaximumDailySpendUsd)
    {
        app.Logger.LogError("The daily spending limit of {Limit} USD is reached: requests are refused until midnight UTC.",
            options.MaximumDailySpendUsd);
        return Refuse(account, StatusCodes.Status503ServiceUnavailable, "cpppilot_capacity",
            "CppPilot Cloud has reached its capacity for today. Try again tomorrow.");
    }
    var month = AccountStore.CurrentMonth(DateTimeOffset.UtcNow);
    if (plan.WeeklyLimitUsd is { } weeklyLimit)
    {
        var week = store.GetRollingWeek(account.Id, DateTimeOffset.UtcNow);
        if (week.CostUsd >= weeklyLimit)
        {
            return Refuse(account, StatusCodes.Status402PaymentRequired, "cpppilot_weekly_quota_exceeded",
                "The weekly CppPilot Cloud allowance of the " + account.Plan + " plan is used up. It frees up progressively over seven days"
                + (week.NextRelease is { } release ? ", starting " + release.ToString("yyyy-MM-dd HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture) : string.Empty)
                + ".");
        }
    }
    if (store.GetUsage(account.Id, month).CostUsd >= plan.MonthlyLimitUsd)
    {
        return Refuse(account, StatusCodes.Status402PaymentRequired, "cpppilot_quota_exceeded",
            "The monthly CppPilot Cloud allowance of the " + account.Plan
            + " plan is used up. Upgrade from CppPilot Home > CppPilot Cloud in Visual Studio, or wait for the next month.");
    }
    if (!options.Prices.TryGetValue(plan.Model, out var price))
    {
        app.Logger.LogError("No price is configured for model {Model}.", plan.Model);
        return Refuse(account, StatusCodes.Status503ServiceUnavailable, "cpppilot_unavailable",
            "CppPilot Cloud is temporarily unavailable.");
    }

    var gate = running.GetOrAdd(account.Id, _ => new SemaphoreSlim(options.MaximumConcurrentRequests));
    if (!await gate.WaitAsync(0))
    {
        return Refuse(account, StatusCodes.Status429TooManyRequests, "cpppilot_concurrency",
            "Too many CppPilot Cloud requests are running for this account.");
    }
    try
    {
        var request = await ReadRequestAsync(context, plan);
        if (request == null)
        {
            return Refuse(account, StatusCodes.Status400BadRequest, "invalid_request", "The request is not a Responses API request.");
        }

        var streamed = request["stream"] is JsonValue stream && stream.TryGetValue<bool>(out var value) && value;
        var requestJson = request.ToJsonString();
        var reader = new ResponseUsageReader(streamed);
        var succeeded = false;
        var status = 0;
        // The start of a failed answer, for the log: the provider's error, never the user's code.
        using var failure = new MemoryStream();
        try
        {
            using var upstreamRequest = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent(requestJson, System.Text.Encoding.UTF8, "application/json")
            };
            upstreamRequest.Headers.Accept.ParseAdd(streamed ? "text/event-stream" : "application/json");
            using var upstream = await clients.CreateClient("upstream").SendAsync(
                upstreamRequest,
                HttpCompletionOption.ResponseHeadersRead,
                context.RequestAborted);
            succeeded = upstream.IsSuccessStatusCode;
            status = (int)upstream.StatusCode;

            // The service's own OpenAI key was refused (expired, revoked, or without access to
            // the model): passing 401 on would make Codex and CppPilot blame the user's sign-in.
            if (IsServiceKeyFault(status))
            {
                await using var refusal = await upstream.Content.ReadAsStreamAsync(context.RequestAborted);
                var excerpt = new byte[1000];
                var length = 0;
                int count;
                while (length < excerpt.Length
                    && (count = await refusal.ReadAsync(excerpt.AsMemory(length), context.RequestAborted)) > 0)
                {
                    length += count;
                }
                failure.Write(excerpt, 0, length);
                return Error(StatusCodes.Status503ServiceUnavailable, "cpppilot_unavailable",
                    "CppPilot Cloud is temporarily unavailable.");
            }

            context.Response.StatusCode = (int)upstream.StatusCode;
            context.Response.ContentType = upstream.Content.Headers.ContentType?.ToString() ?? "application/json";
            await using var body = await upstream.Content.ReadAsStreamAsync(context.RequestAborted);
            var buffer = new byte[16 * 1024];
            int read;
            while ((read = await body.ReadAsync(buffer, context.RequestAborted)) > 0)
            {
                if (succeeded)
                {
                    reader.Append(buffer.AsSpan(0, read));
                }
                else if (failure.Length < 1000)
                {
                    failure.Write(buffer, 0, Math.Min(read, 1000 - (int)failure.Length));
                }
                await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
            }
        }
        catch (HttpRequestException exception) when (!context.RequestAborted.IsCancellationRequested && status == 0)
        {
            var message = System.Text.Encoding.UTF8.GetBytes(exception.Message);
            failure.Write(message, 0, Math.Min(message.Length, 1000));
            return Error(StatusCodes.Status503ServiceUnavailable, "cpppilot_unavailable",
                "CppPilot Cloud is temporarily unavailable.");
        }
        catch (Exception exception) when (
            context.RequestAborted.IsCancellationRequested
            && (exception is OperationCanceledException || exception is IOException))
        {
            // Codex closes the connection as soon as it has the final event, and a cancelled
            // operation closes it earlier: either way, what was used is still billed below.
        }
        finally
        {
            reader.Complete();
            RecordUsage(account, month, price, reader.Usage, succeeded, requestJson.Length);
            if (succeeded)
            {
                CountEvent(Stats.Relay, Stats.RelayAnswered);
            }
            else
            {
                CountEvent(Stats.Relay, status == 0 ? Stats.RelayUnreachable
                    : IsServiceKeyFault(status) ? Stats.RelayKeyRefused : Stats.RelayProviderError);
                app.Logger.Log(
                    IsServiceKeyFault(status) ? LogLevel.Error : LogLevel.Warning,
                    "Account {Account}: the AI provider answered {Status} to a {Path} request: {Error}",
                    account.Id,
                    status == 0 ? "nothing" : status.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    path,
                    System.Text.Encoding.UTF8.GetString(failure.GetBuffer(), 0, (int)failure.Length).ReplaceLineEndings(" "));
            }
        }
        return Results.Empty;
    }
    finally
    {
        gate.Release();
    }
}

static bool IsServiceKeyFault(int status) =>
    status == StatusCodes.Status401Unauthorized || status == StatusCodes.Status403Forbidden;

// A relay request refused before it reaches the provider: logged and counted, so that a
// signed-in account without usage shows why.
IResult Refuse(Account? account, int status, string code, string message)
{
    CountEvent(Stats.Relay, code);
    app.Logger.LogWarning("Account {Account}: a request was refused with {Status} {Code}.",
        account?.Id ?? "(unknown token)", status, code);
    return Error(status, code, message);
}

// OpenAI bills a request even when its answer is interrupted. Without a reported usage, the
// input is estimated at four characters per token so that a cancelled request is never free.
void RecordUsage(Account account, string month, ModelPrice price, TokenUsage? reported, bool succeeded, int requestCharacters)
{
    if (!succeeded)
    {
        return;
    }
    var usage = reported ?? new TokenUsage(requestCharacters / 4, 0, 0);
    var cost = price.Cost(usage);
    store.AddUsage(account.Id, month, usage, cost);
    if (reported == null)
    {
        app.Logger.LogWarning(
            "Account {Account}: the answer ended before reporting its usage; {Input} input tokens estimated, {Cost} USD.",
            account.Id, usage.InputTokens, cost);
    }
    else
    {
        app.Logger.LogInformation(
            "Account {Account} used {Input} input ({Cached} cached) and {Output} output tokens, {Cost} USD.",
            account.Id, usage.InputTokens, usage.CachedInputTokens, usage.OutputTokens, cost);
    }
}

// The plan decides the model and the effort: the client's choice is replaced, and options that
// raise the price, such as a priority service tier, are removed.
async Task<JsonObject?> ReadRequestAsync(HttpContext context, PlanOptions plan)
{
    if (context.Request.ContentLength > options.MaximumRequestBytes)
    {
        return null;
    }
    using var limited = new MemoryStream();
    var buffer = new byte[16 * 1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(buffer, context.RequestAborted)) > 0)
    {
        if (limited.Length + read > options.MaximumRequestBytes)
        {
            return null;
        }
        limited.Write(buffer, 0, read);
    }
    JsonObject? request;
    try
    {
        request = JsonNode.Parse(limited.ToArray()) as JsonObject;
    }
    catch (System.Text.Json.JsonException)
    {
        return null;
    }
    if (request == null)
    {
        return null;
    }
    request["model"] = plan.Model;
    request.Remove("service_tier");
    if (!string.IsNullOrWhiteSpace(plan.ReasoningEffort))
    {
        var reasoning = request["reasoning"] as JsonObject ?? new JsonObject();
        reasoning["effort"] = plan.ReasoningEffort;
        request["reasoning"] = reasoning;
    }
    return request;
}

static IResult Error(int status, string code, string message) =>
    Results.Json(new { error = new { message, type = code, code } }, statusCode: status);

public sealed record AuthPoll(string? Session);

public sealed record ClientEvent(string? Name);

public sealed record AuthStart(string? Device);
