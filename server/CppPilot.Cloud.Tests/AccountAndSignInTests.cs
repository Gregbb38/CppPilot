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
    public void ResendingALinkKeepsTheOriginalDeadlineAndRequiresConfirmation()
    {
        var signIns = new SignInStore();
        var (secret, publicId, userCode) = signIns.Start(Now);
        var first = signIns.RequestLink(publicId, "dev@example.com", Now)!;
        Assert.Null(signIns.RequestLink(publicId, "dev@example.com", Now.AddSeconds(59)));
        var resent = signIns.RequestLink(publicId, "dev@example.com", Now.AddMinutes(1));
        Assert.NotNull(resent);
        Assert.Equal(Now + SignInStore.Lifetime, signIns.GetExpiresAt(publicId, Now.AddMinutes(1)));

        // Opening either email (including by a scanner) must not approve the session.
        Assert.Equal(("dev@example.com", userCode), signIns.PeekLink(first, Now.AddMinutes(1)));
        Assert.Equal(("dev@example.com", userCode), signIns.PeekLink(resent!, Now.AddMinutes(1)));
        Assert.Equal(SignInState.Pending, signIns.Poll(secret, Now.AddMinutes(1)).State);

        var expired = Now + SignInStore.Lifetime + TimeSpan.FromSeconds(1);
        Assert.Null(signIns.GetExpiresAt(publicId, expired));
        Assert.Null(signIns.Confirm(resent!, expired));
        Assert.Equal(SignInState.Expired, signIns.Poll(secret, expired).State);
    }

    [Fact]
    public void BrowserStatusWaitsUntilATokenIsIssuedAndCannotConsumeTheSignIn()
    {
        var signIns = new SignInStore();
        var (secret, publicId, _) = signIns.Start(Now);
        var link = signIns.RequestLink(publicId, "dev@example.com", Now)!;
        Assert.Equal("expired", signIns.ConfirmationStatus(link, Now));
        Assert.NotNull(signIns.Confirm(link, Now));
        Assert.Equal("waiting", signIns.ConfirmationStatus(link, Now));
        signIns.Complete(secret);
        Assert.Equal("waiting", signIns.ConfirmationStatus(link, Now));

        Assert.Equal(SignInState.Approved, signIns.Poll(secret, Now).State);
        Assert.Equal("waiting", signIns.ConfirmationStatus(link, Now));
        Assert.Null(signIns.GetUserCode(publicId, Now));
        signIns.Complete(secret);
        Assert.Equal("completed", signIns.ConfirmationStatus(link, Now));
        Assert.Equal(SignInState.Expired, signIns.Poll(secret, Now).State);
        Assert.Null(signIns.Confirm(link, Now));
        Assert.Equal("expired", signIns.ConfirmationStatus(secret, Now));
        Assert.Equal("expired", signIns.ConfirmationStatus("unknown", Now));
    }

    [Fact]
    public void BrowserStatusExpiresWhenVisualStudioNeverFinishesAndAfterARestart()
    {
        var signIns = new SignInStore();
        var (secret, publicId, _) = signIns.Start(Now);
        var link = signIns.RequestLink(publicId, "dev@example.com", Now)!;
        Assert.NotNull(signIns.Confirm(link, Now));
        Assert.Equal("waiting", signIns.ConfirmationStatus(link, Now.AddMinutes(14)));
        var expired = Now + SignInStore.Lifetime + TimeSpan.FromSeconds(1);
        Assert.Equal("expired", signIns.ConfirmationStatus(link, expired));
        signIns.Start(expired); // Cleanup must preserve the expired state.
        Assert.Equal("expired", signIns.ConfirmationStatus(link, expired));
        Assert.Equal(SignInState.Expired, signIns.Poll(secret, expired).State);
        Assert.Equal("expired", new SignInStore().ConfirmationStatus(link, Now));
    }

    [Fact]
    public void ConcurrentPollsCanOnlyClaimTheApprovedSessionOnce()
    {
        var signIns = new SignInStore();
        var (secret, publicId, _) = signIns.Start(Now);
        var link = signIns.RequestLink(publicId, "dev@example.com", Now)!;
        signIns.Confirm(link, Now);
        var results = new System.Collections.Concurrent.ConcurrentBag<SignInState>();
        Parallel.For(0, 20, _ => results.Add(signIns.Poll(secret, Now).State));
        Assert.Single(results, state => state == SignInState.Approved);
        Assert.Equal(19, results.Count(state => state == SignInState.Expired));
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
