using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace CppPilot.Cloud;

public sealed class Account
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Plan { get; set; } = "free";

    // Each signed-in Visual Studio installation has its own token.
    public List<Device> Devices { get; set; } = new();

    // Tokens of accounts saved before devices were recorded, read only when importing them.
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

public sealed record EventCount(string Day, string Source, string Name, int Count);

// A plan's accounts and what they used in a month, for the statistics page.
public sealed record PlanUsage(string Plan, int Accounts, int ActiveAccounts, int Requests, decimal CostUsd);

public enum SubscriptionUpdate
{
    Applied,
    Outdated,
    DeletedAccount,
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

// Accounts, devices, and usage in a SQLite database (cloud.db in the data folder). Amounts
// are stored as whole nano-dollars so that adding usage never rounds. Accounts saved by the
// earlier JSON storage are imported once, and their files renamed.
public sealed class AccountStore
{
    private const decimal NanoDollars = 1_000_000_000m;

    // Recording each use would write on every request: once an hour is enough to tell a
    // device in use from a forgotten one.
    private static readonly TimeSpan LastUsedPrecision = TimeSpan.FromHours(1);
    private readonly string connectionString;

    public AccountStore(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDirectory, "cloud.db"),
            Pooling = true
        }.ToString();
        using (var connection = Open())
        {
            Execute(connection, null, """
                PRAGMA journal_mode = WAL;
                CREATE TABLE IF NOT EXISTS accounts (
                    id TEXT PRIMARY KEY,
                    email TEXT NOT NULL UNIQUE,
                    plan TEXT NOT NULL,
                    created_at TEXT NOT NULL,
                    paddle_customer_id TEXT NOT NULL DEFAULT '',
                    paddle_subscription_id TEXT NOT NULL DEFAULT '',
                    subscription_status TEXT NOT NULL DEFAULT '',
                    subscription_updated_at TEXT,
                    subscription_ends_at TEXT);
                CREATE INDEX IF NOT EXISTS accounts_subscription ON accounts (paddle_subscription_id);
                CREATE TABLE IF NOT EXISTS devices (
                    id TEXT PRIMARY KEY,
                    account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
                    token_hash TEXT NOT NULL UNIQUE,
                    name TEXT NOT NULL,
                    created_at TEXT NOT NULL,
                    last_used_at TEXT);
                CREATE TABLE IF NOT EXISTS usage (
                    account_id TEXT NOT NULL,
                    month TEXT NOT NULL,
                    cost_nano INTEGER NOT NULL,
                    input_tokens INTEGER NOT NULL,
                    cached_input_tokens INTEGER NOT NULL,
                    output_tokens INTEGER NOT NULL,
                    requests INTEGER NOT NULL,
                    PRIMARY KEY (account_id, month));
                CREATE TABLE IF NOT EXISTS account_days (
                    account_id TEXT NOT NULL,
                    day TEXT NOT NULL,
                    cost_nano INTEGER NOT NULL,
                    PRIMARY KEY (account_id, day));
                CREATE TABLE IF NOT EXISTS daily_spend (
                    day TEXT PRIMARY KEY,
                    cost_nano INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS deleted_subscriptions (
                    subscription_id TEXT PRIMARY KEY,
                    deleted_at TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS event_counts (
                    day TEXT NOT NULL,
                    source TEXT NOT NULL,
                    name TEXT NOT NULL,
                    count INTEGER NOT NULL,
                    PRIMARY KEY (day, source, name));
                """);
        }
        ImportJson(dataDirectory);
    }

    public static string CurrentMonth(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static string CurrentDay(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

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
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction,
            "INSERT OR IGNORE INTO accounts (id, email, plan, created_at) VALUES ($id, $email, $plan, $now)",
            ("$id", NewId()), ("$email", normalized), ("$plan", plan), ("$now", Text(now)));
        var accountId = (string)Scalar(connection, transaction, "SELECT id FROM accounts WHERE email = $email", ("$email", normalized))!;
        // A computer keeps one sign-in: signing in again from it, for instance after its
        // preferences were reset, replaces the earlier one instead of adding a second entry.
        if (!string.IsNullOrWhiteSpace(deviceName))
        {
            Execute(connection, transaction, "DELETE FROM devices WHERE account_id = $account AND name = $name",
                ("$account", accountId), ("$name", deviceName.Trim()));
        }
        Execute(connection, transaction,
            "INSERT INTO devices (id, account_id, token_hash, name, created_at, last_used_at) VALUES ($id, $account, $hash, $name, $now, $now)",
            ("$id", NewId()), ("$account", accountId), ("$hash", Hash(token)),
            ("$name", string.IsNullOrWhiteSpace(deviceName) ? "Visual Studio" : deviceName.Trim()), ("$now", Text(now)));
        transaction.Commit();
        return (ReadAccount(connection, "id", accountId)!, token);
    }

    public Account? FindByToken(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }
        using var connection = Open();
        using var command = Command(connection, null,
            "SELECT id, account_id, last_used_at FROM devices WHERE token_hash = $hash", ("$hash", Hash(token)));
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }
        var deviceId = reader.GetString(0);
        var accountId = reader.GetString(1);
        var lastUsed = reader.IsDBNull(2) ? (DateTimeOffset?)null : ParseTime(reader.GetString(2));
        reader.Close();
        var now = DateTimeOffset.UtcNow;
        if (lastUsed == null || now - lastUsed > LastUsedPrecision)
        {
            Execute(connection, null, "UPDATE devices SET last_used_at = $now WHERE id = $id", ("$now", Text(now)), ("$id", deviceId));
        }
        return ReadAccount(connection, "id", accountId);
    }

    public Account? FindById(string id)
    {
        using var connection = Open();
        return ReadAccount(connection, "id", id);
    }

    public Account? FindByEmail(string email)
    {
        using var connection = Open();
        return ReadAccount(connection, "email", NormalizeEmail(email));
    }

    public bool RevokeToken(string token)
    {
        using var connection = Open();
        return Execute(connection, null, "DELETE FROM devices WHERE token_hash = $hash", ("$hash", Hash(token))) > 0;
    }

    public bool RevokeDevice(string accountId, string deviceId)
    {
        using var connection = Open();
        return Execute(connection, null, "DELETE FROM devices WHERE id = $id AND account_id = $account",
            ("$id", deviceId), ("$account", accountId)) > 0;
    }

    public EmailChange ChangeEmail(string accountId, string newEmail)
    {
        var normalized = NormalizeEmail(newEmail);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        if (Scalar(connection, transaction, "SELECT 1 FROM accounts WHERE id = $id", ("$id", accountId)) == null)
        {
            return EmailChange.UnknownAccount;
        }
        if (Scalar(connection, transaction, "SELECT 1 FROM accounts WHERE email = $email AND id <> $id",
            ("$email", normalized), ("$id", accountId)) != null)
        {
            return EmailChange.AddressInUse;
        }
        Execute(connection, transaction, "UPDATE accounts SET email = $email WHERE id = $id", ("$email", normalized), ("$id", accountId));
        transaction.Commit();
        return EmailChange.Changed;
    }

    // Deleting an account removes its email, devices, and usage. Its subscription is kept so
    // that Paddle's later events about it are recognized. Paddle keeps the invoices it issued
    // as the merchant of record.
    public bool Delete(string accountId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        var subscription = (string?)Scalar(connection, transaction,
            "SELECT paddle_subscription_id FROM accounts WHERE id = $id", ("$id", accountId));
        if (subscription == null)
        {
            return false;
        }
        if (subscription.Length > 0)
        {
            Execute(connection, transaction,
                "INSERT OR IGNORE INTO deleted_subscriptions (subscription_id, deleted_at) VALUES ($id, $now)",
                ("$id", subscription), ("$now", Text(DateTimeOffset.UtcNow)));
        }
        Execute(connection, transaction, "DELETE FROM devices WHERE account_id = $id", ("$id", accountId));
        Execute(connection, transaction, "DELETE FROM usage WHERE account_id = $id", ("$id", accountId));
        Execute(connection, transaction, "DELETE FROM account_days WHERE account_id = $id", ("$id", accountId));
        Execute(connection, transaction, "DELETE FROM accounts WHERE id = $id", ("$id", accountId));
        transaction.Commit();
        return true;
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
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        var account = (string.IsNullOrEmpty(accountId) ? null : ReadAccount(connection, "id", accountId!, transaction))
            ?? ReadAccount(connection, "paddle_subscription_id", subscriptionId, transaction);
        if (account == null)
        {
            return Scalar(connection, transaction, "SELECT 1 FROM deleted_subscriptions WHERE subscription_id = $id",
                ("$id", subscriptionId)) != null
                ? SubscriptionUpdate.DeletedAccount
                : SubscriptionUpdate.UnknownAccount;
        }
        if (account.PaddleSubscriptionId == subscriptionId
            && account.SubscriptionUpdatedAt is { } last && occurredAt < last)
        {
            return SubscriptionUpdate.Outdated;
        }
        Execute(connection, transaction, """
            UPDATE accounts SET paddle_subscription_id = $subscription, paddle_customer_id = $customer,
                subscription_status = $status, subscription_updated_at = $occurred,
                subscription_ends_at = $ends, plan = $plan
            WHERE id = $id
            """,
            ("$subscription", subscriptionId), ("$customer", customerId), ("$status", status),
            ("$occurred", Text(occurredAt)), ("$ends", plan == "pro" && endsAt != null ? Text(endsAt.Value) : null),
            ("$plan", plan), ("$id", account.Id));
        transaction.Commit();
        return SubscriptionUpdate.Applied;
    }

    public MonthlyUsage GetUsage(string accountId, string month)
    {
        using var connection = Open();
        using var command = Command(connection, null, """
            SELECT cost_nano, input_tokens, cached_input_tokens, output_tokens, requests
            FROM usage WHERE account_id = $account AND month = $month
            """, ("$account", accountId), ("$month", month));
        using var reader = command.ExecuteReader();
        var usage = new MonthlyUsage { AccountId = accountId, Month = month };
        if (reader.Read())
        {
            usage.CostUsd = reader.GetInt64(0) / NanoDollars;
            usage.InputTokens = reader.GetInt64(1);
            usage.CachedInputTokens = reader.GetInt64(2);
            usage.OutputTokens = reader.GetInt64(3);
            usage.Requests = reader.GetInt32(4);
        }
        return usage;
    }

    // What the service spent on the AI provider that UTC day, all accounts together.
    // Anonymous totals for the statistics page: a counter per day, source, and event, never
    // tied to an account or a visitor.
    public void CountEvent(string source, string name, DateTimeOffset now)
    {
        using var connection = Open();
        Execute(connection, null, """
            INSERT INTO event_counts (day, source, name, count) VALUES ($day, $source, $name, 1)
            ON CONFLICT (day, source, name) DO UPDATE SET count = count + 1
            """, ("$day", CurrentDay(now)), ("$source", source), ("$name", name));
    }

    public List<PlanUsage> GetPlanUsage(string month)
    {
        using var connection = Open();
        using var command = Command(connection, null, """
            SELECT a.plan, COUNT(*), COUNT(u.account_id), COALESCE(SUM(u.requests), 0), COALESCE(SUM(u.cost_nano), 0)
            FROM accounts a LEFT JOIN usage u ON u.account_id = a.id AND u.month = $month AND u.requests > 0
            GROUP BY a.plan ORDER BY a.plan
            """, ("$month", month));
        using var reader = command.ExecuteReader();
        var plans = new List<PlanUsage>();
        while (reader.Read())
        {
            plans.Add(new PlanUsage(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3),
                reader.GetInt64(4) / NanoDollars));
        }
        return plans;
    }

    public List<EventCount> GetEventCounts(DateTimeOffset since)
    {
        using var connection = Open();
        using var command = Command(connection, null,
            "SELECT day, source, name, count FROM event_counts WHERE day >= $day ORDER BY day",
            ("$day", CurrentDay(since)));
        using var reader = command.ExecuteReader();
        var counts = new List<EventCount>();
        while (reader.Read())
        {
            counts.Add(new EventCount(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3)));
        }
        return counts;
    }

    public decimal GetDailySpend(DateTimeOffset now)
    {
        using var connection = Open();
        var nano = Scalar(connection, null, "SELECT cost_nano FROM daily_spend WHERE day = $day", ("$day", CurrentDay(now)));
        return nano == null ? 0 : (long)nano / NanoDollars;
    }

    public void AddUsage(string accountId, string month, TokenUsage tokens, decimal costUsd, DateTimeOffset? now = null)
    {
        var nano = (long)Math.Round(costUsd * NanoDollars);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        // The provider was paid even when the account was deleted while its request ran.
        Execute(connection, transaction, """
            INSERT INTO daily_spend (day, cost_nano) VALUES ($day, $cost)
            ON CONFLICT (day) DO UPDATE SET cost_nano = cost_nano + $cost
            """, ("$day", CurrentDay(now ?? DateTimeOffset.UtcNow)), ("$cost", nano));
        Execute(connection, transaction, """
            INSERT INTO usage (account_id, month, cost_nano, input_tokens, cached_input_tokens, output_tokens, requests)
            SELECT $account, $month, $cost, $input, $cached, $output, 1 WHERE EXISTS (SELECT 1 FROM accounts WHERE id = $account)
            ON CONFLICT (account_id, month) DO UPDATE SET
                cost_nano = cost_nano + $cost, input_tokens = input_tokens + $input,
                cached_input_tokens = cached_input_tokens + $cached, output_tokens = output_tokens + $output,
                requests = requests + 1
            """, ("$account", accountId), ("$month", month), ("$cost", nano), ("$input", tokens.InputTokens),
            ("$cached", tokens.CachedInputTokens), ("$output", tokens.OutputTokens));
        // Each account's cost per UTC day, for the rolling week; older days are no longer needed.
        var day = (now ?? DateTimeOffset.UtcNow).UtcDateTime.Date;
        Execute(connection, transaction, """
            INSERT INTO account_days (account_id, day, cost_nano)
            SELECT $account, $day, $cost WHERE EXISTS (SELECT 1 FROM accounts WHERE id = $account)
            ON CONFLICT (account_id, day) DO UPDATE SET cost_nano = cost_nano + $cost
            """, ("$account", accountId), ("$day", DayText(day)), ("$cost", nano));
        Execute(connection, transaction, "DELETE FROM account_days WHERE account_id = $account AND day < $oldest",
            ("$account", accountId), ("$oldest", DayText(day.AddDays(-RollingDays))));
        transaction.Commit();
    }

    public const int RollingDays = 7;

    // An account's cost over the last seven UTC days, today included, and when that total
    // next goes down: at midnight UTC after the oldest day with usage leaves the window.
    public (decimal CostUsd, DateTimeOffset? NextRelease) GetRollingWeek(string accountId, DateTimeOffset now)
    {
        var today = now.UtcDateTime.Date;
        using var connection = Open();
        using var command = Command(connection, null, """
            SELECT COALESCE(SUM(cost_nano), 0), MIN(day) FROM account_days
            WHERE account_id = $account AND day > $start AND cost_nano > 0
            """, ("$account", accountId), ("$start", DayText(today.AddDays(-RollingDays))));
        using var reader = command.ExecuteReader();
        reader.Read();
        var cost = reader.GetInt64(0) / NanoDollars;
        DateTimeOffset? release = reader.IsDBNull(1)
            ? null
            : new DateTimeOffset(DateTime.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture)
                .AddDays(RollingDays), TimeSpan.Zero);
        return (cost, release);
    }

    private static string DayText(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // A consistent copy of the database, made by SQLite while requests may still write.
    public void BackupTo(string path)
    {
        using var connection = Open();
        Execute(connection, null, "VACUUM INTO $path", ("$path", path));
    }

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string NewId() => Guid.NewGuid().ToString("N");

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        Execute(connection, null, "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;");
        return connection;
    }

    private static Account? ReadAccount(SqliteConnection connection, string column, string value, SqliteTransaction? transaction = null)
    {
        using var command = Command(connection, transaction, """
            SELECT id, email, plan, created_at, paddle_customer_id, paddle_subscription_id,
                subscription_status, subscription_updated_at, subscription_ends_at
            FROM accounts WHERE
            """ + " " + column + " = $value", ("$value", value));
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }
        var account = new Account
        {
            Id = reader.GetString(0),
            Email = reader.GetString(1),
            Plan = reader.GetString(2),
            CreatedAt = ParseTime(reader.GetString(3)),
            PaddleCustomerId = reader.GetString(4),
            PaddleSubscriptionId = reader.GetString(5),
            SubscriptionStatus = reader.GetString(6),
            SubscriptionUpdatedAt = reader.IsDBNull(7) ? null : ParseTime(reader.GetString(7)),
            SubscriptionEndsAt = reader.IsDBNull(8) ? null : ParseTime(reader.GetString(8))
        };
        reader.Close();
        using var devices = Command(connection, transaction,
            "SELECT id, token_hash, name, created_at, last_used_at FROM devices WHERE account_id = $id ORDER BY created_at",
            ("$id", account.Id));
        using var deviceReader = devices.ExecuteReader();
        while (deviceReader.Read())
        {
            account.Devices.Add(new Device
            {
                Id = deviceReader.GetString(0),
                TokenHash = deviceReader.GetString(1),
                Name = deviceReader.GetString(2),
                CreatedAt = ParseTime(deviceReader.GetString(3)),
                LastUsedAt = deviceReader.IsDBNull(4) ? null : ParseTime(deviceReader.GetString(4))
            });
        }
        return account;
    }

    // The JSON files of the prototype storage are imported into an empty database, then kept
    // aside with an .imported extension.
    private void ImportJson(string dataDirectory)
    {
        var accountsPath = Path.Combine(dataDirectory, "accounts.json");
        var usagePath = Path.Combine(dataDirectory, "usage.json");
        if (!File.Exists(accountsPath))
        {
            return;
        }
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        if (Scalar(connection, transaction, "SELECT 1 FROM accounts LIMIT 1") != null)
        {
            return;
        }
        var accounts = JsonSerializer.Deserialize<List<Account>>(File.ReadAllText(accountsPath)) ?? new List<Account>();
        foreach (var account in accounts)
        {
            Execute(connection, transaction, """
                INSERT INTO accounts (id, email, plan, created_at, paddle_customer_id, paddle_subscription_id,
                    subscription_status, subscription_updated_at, subscription_ends_at)
                VALUES ($id, $email, $plan, $created, $customer, $subscription, $status, $updated, $ends)
                """, ("$id", account.Id), ("$email", NormalizeEmail(account.Email)), ("$plan", account.Plan),
                ("$created", Text(account.CreatedAt)), ("$customer", account.PaddleCustomerId),
                ("$subscription", account.PaddleSubscriptionId), ("$status", account.SubscriptionStatus),
                ("$updated", account.SubscriptionUpdatedAt == null ? null : Text(account.SubscriptionUpdatedAt.Value)),
                ("$ends", account.SubscriptionEndsAt == null ? null : Text(account.SubscriptionEndsAt.Value)));
            var devices = account.Devices.Concat((account.TokenHashes ?? new List<string>()).Select(hash => new Device
            {
                Id = NewId(),
                TokenHash = hash,
                Name = "Visual Studio",
                CreatedAt = account.CreatedAt
            }));
            foreach (var device in devices)
            {
                Execute(connection, transaction, """
                    INSERT INTO devices (id, account_id, token_hash, name, created_at, last_used_at)
                    VALUES ($id, $account, $hash, $name, $created, $used)
                    """, ("$id", device.Id.Length > 0 ? device.Id : NewId()), ("$account", account.Id),
                    ("$hash", device.TokenHash), ("$name", device.Name), ("$created", Text(device.CreatedAt)),
                    ("$used", device.LastUsedAt == null ? null : Text(device.LastUsedAt.Value)));
            }
        }
        if (File.Exists(usagePath))
        {
            foreach (var entry in JsonSerializer.Deserialize<List<MonthlyUsage>>(File.ReadAllText(usagePath)) ?? new List<MonthlyUsage>())
            {
                Execute(connection, transaction, """
                    INSERT INTO usage (account_id, month, cost_nano, input_tokens, cached_input_tokens, output_tokens, requests)
                    VALUES ($account, $month, $cost, $input, $cached, $output, $requests)
                    """, ("$account", entry.AccountId), ("$month", entry.Month), ("$cost", (long)Math.Round(entry.CostUsd * NanoDollars)),
                    ("$input", entry.InputTokens), ("$cached", entry.CachedInputTokens), ("$output", entry.OutputTokens),
                    ("$requests", entry.Requests));
            }
        }
        transaction.Commit();
        File.Move(accountsPath, accountsPath + ".imported", overwrite: true);
        if (File.Exists(usagePath))
        {
            File.Move(usagePath, usagePath + ".imported", overwrite: true);
        }
    }

    private static SqliteCommand Command(
        SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        return command;
    }

    private static int Execute(
        SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, transaction, sql, parameters);
        return command.ExecuteNonQuery();
    }

    private static object? Scalar(
        SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, transaction, sql, parameters);
        var value = command.ExecuteScalar();
        return value is DBNull ? null : value;
    }

    private static string Text(DateTimeOffset value) => value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTime(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
