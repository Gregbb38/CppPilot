using CppPilot.Cloud;

namespace CppPilot.Cloud.Tests;

public sealed class AccountAndSignInTests : IDisposable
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
    public void EachInstallationGetsItsOwnTokenOnOneAccount()
    {
        var store = new AccountStore(directory);
        var (first, firstToken) = store.IssueToken("Dev@Example.com");
        var (second, secondToken) = store.IssueToken("dev@example.com ");
        Assert.Equal(first.Id, second.Id);
        Assert.Equal("free", first.Plan);
        Assert.Equal(first.Id, store.FindByToken(firstToken)!.Id);
        Assert.True(store.RevokeToken(firstToken));
        Assert.Null(store.FindByToken(firstToken));
        Assert.Equal(first.Id, new AccountStore(directory).FindByToken(secondToken)!.Id);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var stored = string.Concat(Directory.GetFiles(directory).Select(path =>
            System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path))));
        Assert.DoesNotContain(secondToken, stored);
        Assert.Contains(AccountStore.Hash(secondToken), stored);
    }

    [Fact]
    public void SigningInAgainFromAComputerReplacesItsEarlierSignIn()
    {
        var store = new AccountStore(directory);
        var (account, lost) = store.IssueToken("dev@example.com", deviceName: "DESKTOP-1");
        var (_, laptop) = store.IssueToken("dev@example.com", deviceName: "LAPTOP");
        var (_, current) = store.IssueToken("dev@example.com", deviceName: "DESKTOP-1");
        Assert.Null(store.FindByToken(lost));
        Assert.NotNull(store.FindByToken(laptop));
        Assert.NotNull(store.FindByToken(current));
        Assert.Equal(new[] { "DESKTOP-1", "LAPTOP" },
            store.FindByToken(current)!.Devices.Select(device => device.Name).OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(account.Id, store.FindByToken(current)!.Id);
    }

    [Fact]
    public void SubscriptionEventsChangeThePlanInOrder()
    {
        var store = new AccountStore(directory);
        var (account, token) = store.IssueToken("dev@example.com");
        Assert.Equal(SubscriptionUpdate.Applied, store.ApplySubscription(account.Id, "sub_1", "ctm_1", "active", "pro", Now));
        Assert.Equal("pro", store.FindByToken(token)!.Plan);

        // Later events may omit the custom data: the subscription identifies the account.
        Assert.Equal(SubscriptionUpdate.Applied, store.ApplySubscription(null, "sub_1", "ctm_1", "canceled", "free", Now.AddDays(30)));
        Assert.Equal("free", store.FindByToken(token)!.Plan);

        // An older event delivered late does not undo the cancellation.
        Assert.Equal(SubscriptionUpdate.Outdated, store.ApplySubscription(null, "sub_1", "ctm_1", "active", "pro", Now.AddDays(1)));
        Assert.Equal("free", store.FindByToken(token)!.Plan);

        Assert.Equal(SubscriptionUpdate.UnknownAccount, store.ApplySubscription(null, "sub_unknown", "ctm_2", "active", "pro", Now));
    }

    [Fact]
    public void ABrowserSignInIssuesItsEmailOnce()
    {
        var signIns = new SignInStore();
        var (secret, publicId, userCode) = signIns.Start(Now, "DEV-PC");
        Assert.Matches("^[A-Z]{4}-[A-Z]{4}$", userCode);
        Assert.Equal(SignInState.Pending, signIns.Poll(secret, Now).State);

        var link = signIns.RequestLink(publicId, "Dev@Example.com", Now)!;
        Assert.Equal(("dev@example.com", userCode), signIns.PeekLink(link, Now));
        Assert.Equal(SignInState.Pending, signIns.Poll(secret, Now).State);

        Assert.Equal(("dev@example.com", userCode), signIns.Confirm(link, Now));
        Assert.Null(signIns.Confirm(link, Now));
        Assert.Equal((SignInState.Approved, "dev@example.com", "DEV-PC"), signIns.Poll(secret, Now));
        Assert.Equal(SignInState.Expired, signIns.Poll(secret, Now).State);
    }

    [Fact]
    public void SignInsExpireAndLimitEmails()
    {
        var signIns = new SignInStore();
        var (secret, publicId, _) = signIns.Start(Now);
        Assert.NotNull(signIns.RequestLink(publicId, "a@example.com", Now));
        Assert.Null(signIns.RequestLink(publicId, "a@example.com", Now.AddSeconds(30)));
        Assert.NotNull(signIns.RequestLink(publicId, "b@example.com", Now));
        Assert.NotNull(signIns.RequestLink(publicId, "c@example.com", Now));
        Assert.Null(signIns.RequestLink(publicId, "d@example.com", Now));

        var late = Now + SignInStore.Lifetime + TimeSpan.FromSeconds(1);
        Assert.Equal(SignInState.Expired, signIns.Poll(secret, late).State);
        Assert.Null(signIns.GetUserCode(publicId, late));
    }

    [Fact]
    public void CheckoutTicketsExpire()
    {
        var signIns = new SignInStore();
        var ticket = signIns.CreateCheckoutTicket("account", Now);
        Assert.Equal("account", signIns.FindCheckoutAccount(ticket, Now.AddMinutes(10)));
        Assert.Null(signIns.FindCheckoutAccount(ticket, Now + SignInStore.Lifetime + TimeSpan.FromSeconds(1)));
        Assert.Null(signIns.FindCheckoutAccount("unknown", Now));
    }
}
