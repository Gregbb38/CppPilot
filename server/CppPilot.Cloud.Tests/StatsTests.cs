using System.Text;
using CppPilot.Cloud;
using Microsoft.AspNetCore.Http;

namespace CppPilot.Cloud.Tests;

public sealed class StatsTests : IDisposable
{
    private const string Browser = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/130.0";
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-05T10:00:00Z");
    private readonly string directory = Path.Combine(Path.GetTempPath(), "cpppilot-cloud-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void OnlyTaggedVisitsOfBrowsersAreCounted()
    {
        Assert.Equal("vs", Stats.VisitSource("vs", Browser));
        Assert.Equal("marketplace", Stats.VisitSource("marketplace", Browser));
        Assert.Equal("youtube", Stats.VisitSource("youtube", Browser));
        Assert.Equal("github", Stats.VisitSource("github", Browser));
        Assert.Equal("listing", Stats.VisitSource("listing", Browser));
        Assert.Null(Stats.VisitSource(null, Browser));
        Assert.Null(Stats.VisitSource("newsletter", Browser));
        Assert.Null(Stats.VisitSource("vs", null));
        Assert.Null(Stats.VisitSource("marketplace", "Mozilla/5.0 (compatible; Googlebot/2.1)"));
    }

    [Fact]
    public void PagesAreNamedWithoutTheirDetails()
    {
        Assert.Equal("/", Stats.PageName("/"));
        Assert.Equal("/pricing", Stats.PageName("/pricing/"));
        Assert.Equal("/account", Stats.PageName("/account"));
        Assert.Equal("/errors/*", Stats.PageName("/errors/lnk2019"));
        Assert.Equal("/guides", Stats.PageName("/guides"));
        Assert.Equal("/guides/*", Stats.PageName("/guides/precompiled-headers"));
        Assert.Equal("/features/*", Stats.PageName("/features/code-review"));
        Assert.Null(Stats.PageName("/install"));
        Assert.Null(Stats.PageName("/checkout/abc"));
        Assert.Null(Stats.PageName("/stats"));
        Assert.Null(Stats.PageName("/v1/responses"));
    }

    [Fact]
    public void InstallClicksAreCountedByPageOfTheWebsite()
    {
        Assert.Equal("/errors/lnk2019", Stats.InstallPage("/errors/lnk2019", Browser));
        Assert.Equal("/", Stats.InstallPage("/", Browser));
        Assert.Equal("/guides/speed-up-cpp-builds", Stats.InstallPage("/guides/speed-up-cpp-builds", Browser));
        Assert.Null(Stats.InstallPage("/errors/c9999", Browser));
        Assert.Null(Stats.InstallPage("/account", Browser));
        Assert.Null(Stats.InstallPage(null, Browser));
        Assert.Null(Stats.InstallPage("/", "Mozilla/5.0 (compatible; bingbot/2.0)"));
        Assert.Null(Stats.InstallPage("/", null));

        var store = new AccountStore(directory);
        store.CountEvent(Stats.Install, "/errors/lnk2019", Now);
        var html = Render(Stats.Page(store.GetEventCounts(Now.AddDays(-89)), Now));
        Assert.Contains("<h2>Install clicks on the website, by page</h2>", html);
        Assert.Contains("<tr><td>/errors/lnk2019</td><td>1</td><td>1</td><td>1</td><td>1</td></tr>", html);
    }

    [Fact]
    public void ThePageAsksForItsPassword()
    {
        static string Basic(string credentials) => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials));
        Assert.True(Stats.IsAuthorized(Basic("me:s3cret"), "s3cret"));
        Assert.True(Stats.IsAuthorized(Basic(":s3cret"), "s3cret"));
        Assert.False(Stats.IsAuthorized(Basic("me:wrong"), "s3cret"));
        Assert.False(Stats.IsAuthorized(Basic("me:s3cret"), string.Empty));
        Assert.False(Stats.IsAuthorized("Basic not-base64!", "s3cret"));
        Assert.False(Stats.IsAuthorized(null, "s3cret"));
    }

    [Theory]
    [InlineData("GET", "?1", "navigate", "document", null, null, true)]
    [InlineData("HEAD", "?1", "navigate", "document", null, null, false)]
    [InlineData("POST", "?1", "navigate", "document", null, null, false)]
    [InlineData("GET", null, null, null, null, null, false)]
    [InlineData("GET", null, "navigate", "document", null, null, false)]
    [InlineData("GET", "?0", "navigate", "document", null, null, false)]
    [InlineData("GET", "?1", "cors", "empty", null, null, false)]
    [InlineData("GET", "?1", "navigate", "iframe", null, null, false)]
    [InlineData("GET", "?1", "navigate", "document", "prefetch", null, false)]
    [InlineData("GET", "?1", "navigate", "document", null, "prefetch;prerender", false)]
    public void InstallCountsRequireUserNavigationInsteadOfLinkChecksOrPrefetch(
        string method, string? user, string? mode, string? destination, string? purpose, string? secPurpose, bool expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = method;
        foreach (var (name, value) in new[] {
            ("Sec-Fetch-User", user), ("Sec-Fetch-Mode", mode), ("Sec-Fetch-Dest", destination),
            ("Purpose", purpose), ("Sec-Purpose", secPurpose) })
        {
            if (value != null) request.Headers[name] = value;
        }
        Assert.Equal(expected, Stats.IsInstallNavigation(request));
    }

    [Fact]
    public void CountsAddUpByDaySourceAndName()
    {
        var store = new AccountStore(directory);
        store.CountEvent("vs", "/pricing", Now);
        store.CountEvent("vs", "/pricing", Now);
        store.CountEvent("marketplace", "/", Now.AddDays(-3));
        store.CountEvent(Stats.Funnel, Stats.SignInStarted, Now.AddDays(-40));

        var counts = store.GetEventCounts(Now.AddDays(-29));
        Assert.Contains(new EventCount("2026-11-05", "vs", "/pricing", 2), counts);
        Assert.Contains(new EventCount("2026-11-02", "marketplace", "/", 1), counts);
        Assert.Equal(2, counts.Count);

        var html = Render(Stats.Page(store.GetEventCounts(Now.AddDays(-89)), Now));
        Assert.Contains("<tr><td>/pricing</td><td>2</td><td>2</td><td>2</td><td>2</td></tr>", html);
        Assert.Contains("<tr><td>Sign-ins started from Visual Studio</td><td>0</td><td>0</td><td>0</td><td>1</td></tr>", html);
        Assert.Contains("noindex", html);
    }

    [Fact]
    public void UsageIsShownByPlanWithRelayOutcomes()
    {
        var store = new AccountStore(directory);
        var (active, _) = store.IssueToken("active@example.com");
        store.IssueToken("idle@example.com");
        store.IssueToken("paying@example.com", "pro");
        store.AddUsage(active.Id, "2026-11", new TokenUsage(1000, 0, 100), 0.0015m, Now);
        store.AddUsage(active.Id, "2026-11", new TokenUsage(1000, 0, 100), 0.0015m, Now);
        store.AddUsage(active.Id, "2026-10", new TokenUsage(1000, 0, 100), 0.5m, Now.AddDays(-30));
        store.CountEvent(Stats.Relay, Stats.RelayAnswered, Now);
        store.CountEvent(Stats.Relay, "cpppilot_quota_exceeded", Now);
        store.CountEvent(Stats.Client, "codex-download-declined", Now);
        Assert.True(Stats.IsClientEvent("codex-download-failed"));
        Assert.False(Stats.IsClientEvent("anything-else"));
        store.CountEvent(Stats.Action, "fix-build", Now);
        Assert.Equal("fix-build", Stats.ActionOf("action-fix-build"));
        Assert.Null(Stats.ActionOf("action-anything-else"));
        Assert.Null(Stats.ActionOf("fix-build"));

        var usage = store.GetPlanUsage("2026-11");
        Assert.Equal(new[] { new PlanUsage("free", 2, 1, 2, 0.003m), new PlanUsage("pro", 1, 0, 0, 0m) }, usage);

        var html = Render(Stats.Page(store.GetEventCounts(Now.AddDays(-89)), Now, usage));
        Assert.Contains("<tr><td>free</td><td>2</td><td>1</td><td>2</td><td>0.0030</td></tr>", html);
        Assert.Contains("<tr><td>Answered</td><td>1</td><td>1</td><td>1</td><td>1</td></tr>", html);
        Assert.Contains("<tr><td>Refused: monthly allowance used up</td><td>1</td><td>1</td><td>1</td><td>1</td></tr>", html);
        Assert.Contains("<tr><td>Codex download declined</td><td>1</td><td>1</td><td>1</td><td>1</td></tr>", html);
        Assert.Contains("<tr><td>Fix all build errors</td><td>1</td><td>1</td><td>1</td><td>1</td></tr>", html);
    }

    [Fact]
    public void SignInStagesRemainSeparateAcrossPersistenceAndReporting()
    {
        var store = new AccountStore(directory);
        store.CountEvent(Stats.Funnel, Stats.SignInEmailSent, Now);
        store.CountEvent(Stats.Funnel, Stats.SignInEmailSent, Now);
        store.CountEvent(Stats.Funnel, Stats.SignInConfirmationOpened, Now);
        store.CountEvent(Stats.Funnel, Stats.SignInConfirmed, Now.AddDays(-1));

        var html = Render(Stats.Page(new AccountStore(directory).GetEventCounts(Now.AddDays(-89)), Now));
        Assert.Contains("<tr><td>Sign-in emails sent</td><td>2</td><td>2</td><td>2</td><td>2</td></tr>", html);
        Assert.Contains("<tr><td>Sign-in confirmation page views</td><td>1</td><td>1</td><td>1</td><td>1</td></tr>", html);
        Assert.Contains("<tr><td>Sign-ins confirmed in the browser</td><td>0</td><td>1</td><td>1</td><td>1</td></tr>", html);
        Assert.Contains("<tr><td>Sign-ins completed</td><td>0</td><td>0</td><td>0</td><td>0</td></tr>", html);
    }

    private static string Render(IResult result) =>
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.ContentHttpResult>(result).ResponseContent!;
}
