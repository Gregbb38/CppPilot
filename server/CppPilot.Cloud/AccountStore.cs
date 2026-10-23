using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CppPilot.Cloud;

public sealed class Account
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Plan { get; set; } = "free";

    // Each signed-in Visual Studio installation has its own token.
    public List<Device> Devices { get; set; } = new();

    // Tokens of accounts saved before devices were recorded; moved into Devices on load.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? TokenHashes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string PaddleCustomerId { get; set; } = string.Empty;
    public string PaddleSubscriptionId { get; set; } = string.Empty;
    public string SubscriptionStatus { get; set; } = string.Empty;
    public DateTimeOffset? SubscriptionUpdatedAt { get; set; }

    // When a cancelled subscription ends; the plan stays pro until Paddle reports it canceled.
    public DateTimeOffset? SubscriptionEndsAt { get; set; }
}

public sealed class Device
{
    public string Id { get; set; } = string.Empty;

    // SHA-256 of the token: a token is shown once, when it is issued, and never stored.
    public string TokenHash { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
}

public enum SubscriptionUpdate
{
    Applied,
    Outdated,
    UnknownAccount
}

public enum EmailChange
{
    Changed,
    AddressInUse,
    UnknownAccount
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

    // Recording each use would rewrite the file on every request: once an hour is enough to
    // tell a device in use from a forgotten one.
    private static readonly TimeSpan LastUsedPrecision = TimeSpan.FromHours(1);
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
        foreach (var account in accounts.Where(account => account.TokenHashes != null))
        {
            account.Devices.AddRange(account.TokenHashes!.Select(hash => new Device
            {
                Id = NewId(),
                TokenHash = hash,
                Name = "Visual Studio",
                CreatedAt = account.CreatedAt
            }));
            account.TokenHashes = null;
        }
    }

    public static string CurrentMonth(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM");

    public static DateTimeOffset NextMonth(DateTimeOffset now)
    {
        var utc = now.UtcDateTime;
        return new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1);
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    // Signing in with an unknown email creates a free account.
    public (Account Account, string Token) IssueToken(string email, string plan = "free", string deviceName = "")
    {
        var token = "cpk_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var normalized = NormalizeEmail(email);
        var now = DateTimeOffset.UtcNow;
        lock (gate)
        {
            var account = accounts.FirstOrDefault(candidate => candidate.Email == normalized);
            if (account == null)
            {
                account = new Account
                {
                    Id = NewId(),
                    Email = normalized,
                    Plan = plan,
                    CreatedAt = now
                };
                accounts.Add(account);
            }
            account.Devices.Add(new Device
            {
                Id = NewId(),
                TokenHash = Hash(token),
                Name = string.IsNullOrWhiteSpace(deviceName) ? "Visual Studio" : deviceName.Trim(),
                CreatedAt = now,
                LastUsedAt = now
            });
            Save(accountsPath, accounts);
            return (Copy(account), token);
        }
    }

    public Account? FindByToken(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }
        var hash = Encoding.ASCII.GetBytes(Hash(token));
        var now = DateTimeOffset.UtcNow;
        lock (gate)
        {
            foreach (var account in accounts)
            {
                var device = account.Devices.FirstOrDefault(candidate =>
                    CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(candidate.TokenHash), hash));
                if (device == null)
                {
                    continue;
                }
                if (device.LastUsedAt == null || now - device.LastUsedAt > LastUsedPrecision)
                {
                    device.LastUsedAt = now;
                    Save(accountsPath, accounts);
                }
                return Copy(account);
            }
            return null;
        }
    }

    public Account? FindById(string id)
    {
        lock (gate)
        {
            var account = accounts.FirstOrDefault(candidate => candidate.Id == id);
            return account == null ? null : Copy(account);
        }
    }

    public Account? FindByEmail(string email)
    {
        var normalized = NormalizeEmail(email);
        lock (gate)
        {
            var account = accounts.FirstOrDefault(candidate => candidate.Email == normalized);
            return account == null ? null : Copy(account);
        }
    }

    public bool RevokeToken(string token)
    {
        var hash = Hash(token);
        lock (gate)
        {
            foreach (var account in accounts)
            {
                if (account.Devices.RemoveAll(device => device.TokenHash == hash) > 0)
                {
                    Save(accountsPath, accounts);
                    return true;
                }
            }
            return false;
        }
    }

    public bool RevokeDevice(string accountId, string deviceId)
    {
        lock (gate)
        {
            var account = accounts.FirstOrDefault(candidate => candidate.Id == accountId);
            if (account == null || account.Devices.RemoveAll(device => device.Id == deviceId) == 0)
            {
                return false;
            }
            Save(accountsPath, accounts);
            return true;
        }
    }

    public EmailChange ChangeEmail(string accountId, string newEmail)
    {
        var normalized = NormalizeEmail(newEmail);
        lock (gate)
        {
            var account = accounts.FirstOrDefault(candidate => candidate.Id == accountId);
            if (account == null)
            {
                return EmailChange.UnknownAccount;
            }
            if (accounts.Any(candidate => candidate.Id != accountId && candidate.Email == normalized))
            {
                return EmailChange.AddressInUse;
            }
            account.Email = normalized;
            Save(accountsPath, accounts);
            return EmailChange.Changed;
        }
    }

    // Deleting an account removes its email, devices, and usage. Paddle keeps the invoices it
    // issued as the merchant of record.
    public bool Delete(string accountId)
    {
        lock (gate)
        {
            if (accounts.RemoveAll(account => account.Id == accountId) == 0)
            {
                return false;
            }
            usage.RemoveAll(entry => entry.AccountId == accountId);
            Save(accountsPath, accounts);
            Save(usagePath, usage);
            return true;
        }
    }

    // Paddle may deliver events out of order: an event older than the last one applied to the
    // subscription is ignored. The account is found by the identifier given to the checkout,
    // or by the subscription for events Paddle sends later.
    public SubscriptionUpdate ApplySubscription(
        string? accountId,
        string subscriptionId,
        string customerId,
        string status,
        string plan,
        DateTimeOffset occurredAt,
        DateTimeOffset? endsAt = null)
    {
        lock (gate)
        {
            var account = accounts.FirstOrDefault(candidate =>
                    !string.IsNullOrEmpty(accountId) && candidate.Id == accountId)
                ?? accounts.FirstOrDefault(candidate => candidate.PaddleSubscriptionId == subscriptionId);
            if (account == null)
            {
                return SubscriptionUpdate.UnknownAccount;
            }
            if (account.PaddleSubscriptionId == subscriptionId
                && account.SubscriptionUpdatedAt is { } last && occurredAt < last)
            {
                return SubscriptionUpdate.Outdated;
            }
            account.PaddleSubscriptionId = subscriptionId;
            account.PaddleCustomerId = customerId;
            account.SubscriptionStatus = status;
            account.SubscriptionUpdatedAt = occurredAt;
            account.SubscriptionEndsAt = plan == "pro" ? endsAt : null;
            account.Plan = plan;
            Save(accountsPath, accounts);
            return SubscriptionUpdate.Applied;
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
            // An account deleted while one of its requests was running records nothing.
            if (accounts.All(account => account.Id != accountId))
            {
                return;
            }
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

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static Account Copy(Account value) => new()
    {
        Id = value.Id,
        Email = value.Email,
        Plan = value.Plan,
        Devices = value.Devices.Select(device => new Device
        {
            Id = device.Id,
            TokenHash = device.TokenHash,
            Name = device.Name,
            CreatedAt = device.CreatedAt,
            LastUsedAt = device.LastUsedAt
        }).ToList(),
        CreatedAt = value.CreatedAt,
        PaddleCustomerId = value.PaddleCustomerId,
        PaddleSubscriptionId = value.PaddleSubscriptionId,
        SubscriptionStatus = value.SubscriptionStatus,
        SubscriptionUpdatedAt = value.SubscriptionUpdatedAt,
        SubscriptionEndsAt = value.SubscriptionEndsAt
    };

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
