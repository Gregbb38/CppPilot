using CppPilot.Cloud;

namespace CppPilot.Cloud.Tests;

public sealed class AccountPageTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-23T10:00:00Z");
    private readonly string directory = Path.Combine(Path.GetTempPath(), "cpppilot-cloud-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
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
        Assert.DoesNotContain("TokenHashes", File.ReadAllText(Path.Combine(directory, "accounts.json")));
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

        // A request still running when the account was deleted records nothing.
        store.AddUsage(account.Id, "2026-10", new TokenUsage(10, 0, 1), 0.5m);
        Assert.DoesNotContain(account.Id, File.ReadAllText(Path.Combine(directory, "usage.json")));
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
