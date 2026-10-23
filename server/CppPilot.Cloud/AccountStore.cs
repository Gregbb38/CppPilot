using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CppPilot.Cloud;

public sealed class Account
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Plan { get; set; } = "free";

    // SHA-256 of the token: the token itself is shown once, at creation, and never stored.
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class MonthlyUsage
{
    public string AccountId { get; set; } = string.Empty;
    public string Month { get; set; } = string.Empty;
    public decimal CostUsd { get; set; }
    public long InputTokens { get; set; }
    public long CachedInputTokens { get; set; }
    public long OutputTokens { get; set; }
    public int Requests { get; set; }
}

// Prototype storage in two JSON files. A production service replaces it with a database;
// the rest of the service only depends on these methods.
public sealed class AccountStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object gate = new();
    private readonly string accountsPath;
    private readonly string usagePath;
    private readonly List<Account> accounts;
    private readonly List<MonthlyUsage> usage;

    public AccountStore(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        accountsPath = Path.Combine(dataDirectory, "accounts.json");
        usagePath = Path.Combine(dataDirectory, "usage.json");
        accounts = Load<Account>(accountsPath);
        usage = Load<MonthlyUsage>(usagePath);
    }

    public static string CurrentMonth(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM");

    public static DateTimeOffset NextMonth(DateTimeOffset now)
    {
        var utc = now.UtcDateTime;
        return new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1);
    }

    public (Account Account, string Token) Create(string email, string plan)
    {
        var token = "cpk_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var account = new Account
        {
            Id = Guid.NewGuid().ToString("N"),
            Email = email,
            Plan = plan,
            TokenHash = Hash(token),
            CreatedAt = DateTimeOffset.UtcNow
        };
        lock (gate)
        {
            accounts.Add(account);
            Save(accountsPath, accounts);
        }
        return (account, token);
    }

    public Account? FindByToken(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }
        var hash = Encoding.ASCII.GetBytes(Hash(token));
        lock (gate)
        {
            return accounts.FirstOrDefault(account =>
                CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(account.TokenHash), hash));
        }
    }

    public MonthlyUsage GetUsage(string accountId, string month)
    {
        lock (gate)
        {
            var current = usage.FirstOrDefault(entry => entry.AccountId == accountId && entry.Month == month);
            return current == null
                ? new MonthlyUsage { AccountId = accountId, Month = month }
                : Copy(current);
        }
    }

    public void AddUsage(string accountId, string month, TokenUsage tokens, decimal costUsd)
    {
        lock (gate)
        {
            var current = usage.FirstOrDefault(entry => entry.AccountId == accountId && entry.Month == month);
            if (current == null)
            {
                current = new MonthlyUsage { AccountId = accountId, Month = month };
                usage.Add(current);
            }
            current.CostUsd += costUsd;
            current.InputTokens += tokens.InputTokens;
            current.CachedInputTokens += tokens.CachedInputTokens;
            current.OutputTokens += tokens.OutputTokens;
            current.Requests++;
            Save(usagePath, usage);
        }
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static MonthlyUsage Copy(MonthlyUsage value) => new()
    {
        AccountId = value.AccountId,
        Month = value.Month,
        CostUsd = value.CostUsd,
        InputTokens = value.InputTokens,
        CachedInputTokens = value.CachedInputTokens,
        OutputTokens = value.OutputTokens,
        Requests = value.Requests
    };

    private static List<T> Load<T>(string path) =>
        File.Exists(path)
            ? JsonSerializer.Deserialize<List<T>>(File.ReadAllText(path)) ?? new List<T>()
            : new List<T>();

    private static void Save<T>(string path, List<T> values)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(values, JsonOptions));
        File.Move(temporary, path, overwrite: true);
    }
}
