using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using CppPilot.Cloud;

// CppPilot Cloud: an OpenAI Responses API relay for the Codex CLI started by CppPilot. It
// authenticates CppPilot tokens, applies the model and monthly allowance of the account's plan,
// and records token usage. It never logs or stores prompts, code, or answers.
var builder = WebApplication.CreateBuilder(args);
var options = builder.Configuration.GetSection("Cloud").Get<CloudOptions>() ?? new CloudOptions();
var store = new AccountStore(Path.GetFullPath(options.DataDirectory, builder.Environment.ContentRootPath));

// dotnet run -- create-account <email> <plan>: creates an account and prints its token once.
if (args.Length >= 1 && args[0] == "create-account")
{
    var plan = args.Length >= 3 ? args[2] : "free";
    if (args.Length < 2 || !options.Plans.ContainsKey(plan))
    {
        Console.Error.WriteLine("Usage: create-account <email> [" + string.Join("|", options.Plans.Keys) + "]");
        return 1;
    }
    var (account, token) = store.Create(args[1], plan);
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

builder.Services.AddHttpClient("upstream", client =>
{
    client.BaseAddress = new Uri(options.Upstream.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = Timeout.InfiniteTimeSpan;
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
});
var app = builder.Build();
var running = new ConcurrentDictionary<string, SemaphoreSlim>();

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
    return Results.Json(new
    {
        plan = account.Plan,
        model = plan.Model,
        used_usd = Math.Round(usage.CostUsd, 4),
        limit_usd = plan.MonthlyLimitUsd,
        requests = usage.Requests,
        resets_at = AccountStore.NextMonth(now)
    });
});

app.MapPost("/v1/responses", (HttpContext context, IHttpClientFactory clients) =>
    RelayAsync(context, clients, "responses"));
app.MapPost("/v1/responses/compact", (HttpContext context, IHttpClientFactory clients) =>
    RelayAsync(context, clients, "responses/compact"));

app.Run();
return 0;

Account? Authenticate(HttpContext context)
{
    var header = context.Request.Headers.Authorization.ToString();
    var account = header.StartsWith("Bearer ", StringComparison.Ordinal)
        ? store.FindByToken(header.Substring(7).Trim())
        : null;
    return account != null && options.Plans.ContainsKey(account.Plan) ? account : null;
}

async Task<IResult> RelayAsync(HttpContext context, IHttpClientFactory clients, string path)
{
    var account = Authenticate(context);
    if (account == null)
    {
        return Error(StatusCodes.Status401Unauthorized, "invalid_token", "The CppPilot Cloud token is not valid.");
    }

    var plan = options.Plans[account.Plan];
    var month = AccountStore.CurrentMonth(DateTimeOffset.UtcNow);
    if (store.GetUsage(account.Id, month).CostUsd >= plan.MonthlyLimitUsd)
    {
        return Error(StatusCodes.Status402PaymentRequired, "cpppilot_quota_exceeded",
            "The monthly CppPilot Cloud allowance of the " + account.Plan
            + " plan is used up. Upgrade the plan or wait for the next month.");
    }
    if (!options.Prices.TryGetValue(plan.Model, out var price))
    {
        app.Logger.LogError("No price is configured for model {Model}.", plan.Model);
        return Error(StatusCodes.Status503ServiceUnavailable, "cpppilot_unavailable",
            "CppPilot Cloud is temporarily unavailable.");
    }

    var gate = running.GetOrAdd(account.Id, _ => new SemaphoreSlim(options.MaximumConcurrentRequests));
    if (!await gate.WaitAsync(0))
    {
        return Error(StatusCodes.Status429TooManyRequests, "cpppilot_concurrency",
            "Too many CppPilot Cloud requests are running for this account.");
    }
    try
    {
        var request = await ReadRequestAsync(context, plan);
        if (request == null)
        {
            return Error(StatusCodes.Status400BadRequest, "invalid_request", "The request is not a Responses API request.");
        }

        var streamed = request["stream"] is JsonValue stream && stream.TryGetValue<bool>(out var value) && value;
        var requestJson = request.ToJsonString();
        var reader = new ResponseUsageReader(streamed);
        var succeeded = false;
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
                await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
            }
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
        }
        return Results.Empty;
    }
    finally
    {
        gate.Release();
    }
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
