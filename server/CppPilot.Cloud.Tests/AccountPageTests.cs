using CppPilot.Cloud;

namespace CppPilot.Cloud.Tests;

public sealed class AccountPageTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-23T10:00:00Z");
    private readonly string directory = Path.Combine(Path.GetTempPath(), "cpppilot-cloud-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        // Pooled SQLite connections keep the database open.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void TokensSavedBeforeDevicesKeepWorking()
    {
        Directory.CreateDirectory(directory);
        var hash = AccountStore.Hash("cpk_legacy");
        File.WriteAllText(Path.Combine(directory, "accounts.json"),
            "[{\"Id\":\"a1\",\"Email\":\"dev@example.com\",\"Plan\":\"pro\",\"TokenHashes\":[\"" + hash + "\"]}]");
        var store = new AccountStore(directory);
        var account = store.FindByToken("cpk_legacy");
        Assert.Equal("a1", account!.Id);
        Assert.Equal(hash, Assert.Single(account.Devices).TokenHash);
        Assert.False(File.Exists(Path.Combine(directory, "accounts.json")));
        Assert.True(File.Exists(Path.Combine(directory, "accounts.json.imported")));

        // Imported once: a new store over the same folder keeps the same account.
        Assert.Equal("a1", new AccountStore(directory).FindByToken("cpk_legacy")!.Id);
    }

    [Fact]
    public void DevicesAreNamedAndRevokedOneByOne()
    {
        var store = new AccountStore(directory);
        var (account, laptop) = store.IssueToken("dev@example.com", deviceName: "LAPTOP");
        var (_, desktop) = store.IssueToken("dev@example.com", deviceName: "DESKTOP");
        var devices = store.FindById(account.Id)!.Devices;
        Assert.Equal(new[] { "LAPTOP", "DESKTOP" }, devices.Select(device => device.Name));

        Assert.True(store.RevokeDevice(account.Id, devices[0].Id));
        Assert.Null(store.FindByToken(laptop));
        Assert.NotNull(store.FindByToken(desktop));
        Assert.False(store.RevokeDevice("other", devices[1].Id));
    }

    [Fact]
    public void AnEmailChangeKeepsAddressesUnique()
    {
        var store = new AccountStore(directory);
        var (first, token) = store.IssueToken("first@example.com");
        store.IssueToken("second@example.com");
        Assert.Equal(EmailChange.AddressInUse, store.ChangeEmail(first.Id, "Second@Example.com"));
        Assert.Equal(EmailChange.Changed, store.ChangeEmail(first.Id, "New@Example.com"));
        Assert.Equal("new@example.com", store.FindByToken(token)!.Email);
        Assert.Null(store.FindByEmail("first@example.com"));
    }

    [Fact]
    public void DeletingAnAccountRemovesItsTokensAndUsage()
    {
        var store = new AccountStore(directory);
        var (account, token) = store.IssueToken("dev@example.com");
        store.AddUsage(account.Id, "2026-10", new TokenUsage(10, 0, 1), 0.5m);
        Assert.True(store.Delete(account.Id));
        Assert.Null(store.FindByToken(token));
        Assert.Equal(0, store.GetUsage(account.Id, "2026-10").Requests);

        // A request still running when the account was deleted records nothing for it, but
        // its cost still counts toward the service's daily spending.
        store.AddUsage(account.Id, "2026-10", new TokenUsage(10, 0, 1), 0.5m, Now);
        Assert.Equal(0, store.GetUsage(account.Id, "2026-10").Requests);
        Assert.Equal(0.5m, store.GetDailySpend(Now));
    }

    [Fact]
    public void DailySpendingAddsUpAcrossAccountsExactly()
    {
        var store = new AccountStore(directory);
        var (first, _) = store.IssueToken("first@example.com");
        var (second, _) = store.IssueToken("second@example.com");
        store.AddUsage(first.Id, "2026-10", new TokenUsage(1, 0, 1), 0.0013929m, Now);
        store.AddUsage(second.Id, "2026-10", new TokenUsage(1, 0, 1), 0.000268690m, Now);
        store.AddUsage(first.Id, "2026-10", new TokenUsage(1, 0, 1), 1m, Now.AddDays(1));
        Assert.Equal(0.00166159m, store.GetDailySpend(Now));
        Assert.Equal(1.0013929m, store.GetUsage(first.Id, "2026-10").CostUsd);
        Assert.Equal(2, store.GetUsage(first.Id, "2026-10").Requests);
    }

    [Fact]
    public void BackupsAreCompleteDatabasesAndOnlyTheLatestAreKept()
    {
        var store = new AccountStore(directory);
        var (account, token) = store.IssueToken("dev@example.com");
        var environment = new HostEnvironment { ContentRootPath = directory };
        var backup = new DatabaseBackup(store, new CloudOptions { DataDirectory = directory, BackupsKept = 2 }, environment,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DatabaseBackup>.Instance);
        var paths = Enumerable.Range(0, 3).Select(day => backup.Back(Now.AddDays(day))).ToArray();

        var kept = Directory.GetFiles(Path.Combine(directory, "backups")).OrderBy(path => path).ToArray();
        Assert.Equal(paths.Skip(1), kept);
        var restored = Path.Combine(directory, "restored");
        Directory.CreateDirectory(restored);
        File.Copy(kept.Last(), Path.Combine(restored, "cloud.db"));
        Assert.Equal(account.Id, new AccountStore(restored).FindByToken(token)!.Id);
    }

    private sealed class HostEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "CppPilot.Cloud.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    [Fact]
    public void TheWeekRollsOverSevenUtcDays()
    {
        var store = new AccountStore(directory);
        var (account, _) = store.IssueToken("dev@example.com");
        var monday = DateTimeOffset.Parse("2026-10-19T09:00:00Z");
        store.AddUsage(account.Id, "2026-10", new TokenUsage(1, 0, 1), 0.50m, monday);
        store.AddUsage(account.Id, "2026-10", new TokenUsage(1, 0, 1), 0.25m, monday.AddDays(2));
        store.AddUsage(account.Id, "2026-10", new TokenUsage(1, 0, 1), 0.10m, monday.AddDays(2).AddHours(5));

        // Monday is the oldest day: the total goes down at midnight UTC seven days later.
        Assert.Equal((0.85m, DateTimeOffset.Parse("2026-10-26T00:00:00Z")), store.GetRollingWeek(account.Id, monday.AddDays(6).AddHours(14)));
        Assert.Equal((0.35m, DateTimeOffset.Parse("2026-10-28T00:00:00Z")), store.GetRollingWeek(account.Id, DateTimeOffset.Parse("2026-10-26T00:00:00Z")));
        Assert.Equal((0m, (DateTimeOffset?)null), store.GetRollingWeek(account.Id, DateTimeOffset.Parse("2026-10-28T00:00:00Z")));

        // The month keeps counting what the week forgot.
        Assert.Equal(0.85m, store.GetUsage(account.Id, "2026-10").CostUsd);
    }

    [Fact]
    public void DeletedAccountsKeepNoDailyUsage()
    {
        var store = new AccountStore(directory);
        var (account, _) = store.IssueToken("dev@example.com");
        store.AddUsage(account.Id, "2026-10", new TokenUsage(1, 0, 1), 0.5m, Now);
        store.Delete(account.Id);
        store.AddUsage(account.Id, "2026-10", new TokenUsage(1, 0, 1), 0.5m, Now);
        Assert.Equal(0m, store.GetRollingWeek(account.Id, Now).CostUsd);
    }

    [Fact]
    public void EventsAboutADeletedAccountAreRecognized()
    {
        var store = new AccountStore(directory);
        var (account, _) = store.IssueToken("dev@example.com");
        store.ApplySubscription(account.Id, "sub_1", "ctm_1", "active", "pro", Now);
        store.Delete(account.Id);
        Assert.Equal(SubscriptionUpdate.DeletedAccount,
            store.ApplySubscription(null, "sub_1", "ctm_1", "canceled", "free", Now.AddMinutes(1)));
        Assert.Equal(SubscriptionUpdate.UnknownAccount,
            store.ApplySubscription(null, "sub_2", "ctm_2", "active", "pro", Now));
    }

    [Fact]
    public void AScheduledCancellationKeepsProUntilItsEnd()
    {
        var store = new AccountStore(directory);
        var (account, token) = store.IssueToken("dev@example.com");
        var end = Now.AddDays(31);
        store.ApplySubscription(account.Id, "sub_1", "ctm_1", "active", "pro", Now, end);
        Assert.Equal(("pro", end), (store.FindByToken(token)!.Plan, store.FindByToken(token)!.SubscriptionEndsAt));

        store.ApplySubscription(null, "sub_1", "ctm_1", "canceled", "free", end);
        Assert.Equal(("free", (DateTimeOffset?)null), (store.FindByToken(token)!.Plan, store.FindByToken(token)!.SubscriptionEndsAt));
    }

    [Fact]
    public void ReadsTheEndOfAScheduledCancellation()
    {
        var subscription = PaddleWebhook.ReadSubscriptionEvent("""
            {"event_type":"subscription.updated","occurred_at":"2026-10-23T10:00:00Z",
             "data":{"id":"sub_1","status":"active","customer_id":"ctm_1","custom_data":null,
             "scheduled_change":{"action":"cancel","effective_at":"2026-11-23T14:42:00Z","resume_at":null}}}
            """);
        Assert.Equal(DateTimeOffset.Parse("2026-11-23T14:42:00Z"), subscription!.EndsAt);
        Assert.Null(PaddleWebhook.ReadSubscriptionEvent("""
            {"event_type":"subscription.updated","occurred_at":"2026-10-23T10:00:00Z",
             "data":{"id":"sub_1","status":"active","customer_id":"ctm_1","scheduled_change":{"action":"pause","effective_at":"2026-11-23T14:42:00Z"}}}
            """)!.EndsAt);
    }

    [Fact]
    public void WebLinksAreUsedOnceAndSessionsExpire()
    {
        var signIns = new SignInStore();
        var token = signIns.RequestWebLink(WebLinkPurpose.ChangeEmail, "New@Example.com", "a1", Now)!;
        Assert.Null(signIns.RequestWebLink(WebLinkPurpose.SignIn, "new@example.com", null, Now.AddSeconds(10)));
        Assert.Equal(new WebLink(WebLinkPurpose.ChangeEmail, "new@example.com", "a1"), signIns.PeekWebLink(token, Now));
        Assert.Equal(new WebLink(WebLinkPurpose.ChangeEmail, "new@example.com", "a1"), signIns.ConsumeWebLink(token, Now));
        Assert.Null(signIns.ConsumeWebLink(token, Now));

        var (cookie, formToken) = signIns.StartWebSession("a1", Now);
        Assert.Equal(("a1", formToken), signIns.FindWebSession(cookie, Now.AddMinutes(30)));
        Assert.Null(signIns.FindWebSession(cookie, Now + SignInStore.WebSessionLifetime + TimeSpan.FromSeconds(1)));
        signIns.EndAccountSessions("a1");
        Assert.Null(signIns.FindWebSession(cookie, Now));
    }
}
