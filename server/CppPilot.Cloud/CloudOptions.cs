namespace CppPilot.Cloud;

public sealed class CloudOptions
{
    public string DataDirectory { get; set; } = "data";

    // The address users open in a browser (sign-in and checkout links), without a trailing slash.
    public string PublicUrl { get; set; } = string.Empty;
    public PaddleOptions Paddle { get; set; } = new();
    public EmailOptions Email { get; set; } = new();
    public SiteOptions Site { get; set; } = new();
    public UpstreamOptions Upstream { get; set; } = new();
    public Dictionary<string, PlanOptions> Plans { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Prices in US dollars per million tokens, by model. They must follow the provider's price
    // list: a request for a model without a price is refused rather than given away.
    public Dictionary<string, ModelPrice> Prices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // What the service may spend on the AI provider per UTC day, all accounts together: a bug
    // or an abuse stops there instead of draining the provider account.
    public decimal MaximumDailySpendUsd { get; set; } = 50;

    // The password of the statistics page (/stats, any user name); read from the STATS_PASSWORD
    // environment variable when empty. Without one, the page does not exist.
    public string StatsPassword { get; set; } = string.Empty;

    // Daily database copies kept in the backups folder of the data folder.
    public int BackupsKept { get; set; } = 14;

    // Requests that may run at the same time for one account.
    public int MaximumConcurrentRequests { get; set; } = 2;
    public long MaximumRequestBytes { get; set; } = 16 * 1024 * 1024;
}

public sealed class UpstreamOptions
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";

    // Read from the OPENAI_API_KEY environment variable when empty; never committed.
    public string ApiKey { get; set; } = string.Empty;
}

public sealed class PlanOptions
{
    public string Model { get; set; } = string.Empty;
    public string? ReasoningEffort { get; set; }
    public decimal MonthlyLimitUsd { get; set; }

    // A limit over the last seven days, so that a month's allowance is not spent in a day;
    // none when null.
    public decimal? WeeklyLimitUsd { get; set; }

    // Whether the AI chat of CppPilot is included; the other actions always are.
    public bool Chat { get; set; } = true;
}

public sealed class ModelPrice
{
    public decimal InputPerMillion { get; set; }
    public decimal CachedInputPerMillion { get; set; }
    public decimal OutputPerMillion { get; set; }

    public decimal Cost(TokenUsage usage)
    {
        var cached = Math.Min(usage.CachedInputTokens, usage.InputTokens);
        return ((usage.InputTokens - cached) * InputPerMillion
            + cached * CachedInputPerMillion
            + usage.OutputTokens * OutputPerMillion) / 1_000_000m;
    }
}

public readonly record struct TokenUsage(long InputTokens, long CachedInputTokens, long OutputTokens);
