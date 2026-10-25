using System.Net;
using CppPilot.Cloud;
using Microsoft.Extensions.Logging.Abstractions;

namespace CppPilot.Cloud.Tests;

public class BrevoUnsubscribeReleaseTests
{
    private sealed class FakeBrevo : HttpMessageHandler
    {
        public List<string> Requests { get; } = new();
        public string BlockedJson { get; set; } = "{\"contacts\":[],\"count\":0}";
        public HttpStatusCode ListStatus { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("brevo-key", request.Headers.GetValues("api-key").Single());
            Requests.Add(request.Method + " " + request.RequestUri!.PathAndQuery);
            return Task.FromResult(request.Method == HttpMethod.Get
                ? new HttpResponseMessage(ListStatus) { Content = new StringContent(BlockedJson) }
                : new HttpResponseMessage(HttpStatusCode.NoContent));
        }
    }

    private static (BrevoUnsubscribeRelease Release, FakeBrevo Brevo) Create(string apiKey = "brevo-key")
    {
        var brevo = new FakeBrevo();
        var options = new CloudOptions();
        options.Email.From = "CppPilot <noreply@cpppilot.com>";
        options.Email.BrevoApiKey = apiKey;
        options.Email.BrevoApiUrl = "https://brevo.test/v3";
        return (new BrevoUnsubscribeRelease(new HttpClient(brevo), options, NullLogger<BrevoUnsubscribeRelease>.Instance), brevo);
    }

    private static string Blocked(string email, string code) =>
        "{\"contacts\":[{\"email\":\"" + email + "\",\"reason\":{\"code\":\"" + code + "\",\"message\":\"\"},\"senderEmail\":\"noreply@cpppilot.com\"}],\"count\":1}";

    [Fact]
    public async Task AnAddressThatUsedTheUnsubscribeLinkIsReleased()
    {
        var (release, brevo) = Create();
        brevo.BlockedJson = Blocked("Dev+test@example.com", "unsubscribedViaEmail");
        await release.ReleaseAsync("dev+test@example.com", CancellationToken.None);
        Assert.Equal(new[]
        {
            "GET /v3/smtp/blockedContacts?limit=100&offset=0&senders=noreply%40cpppilot.com",
            "DELETE /v3/smtp/blockedContacts/dev%2Btest%40example.com"
        }, brevo.Requests);
    }

    [Theory]
    [InlineData("hardBounce")]
    [InlineData("contactFlaggedAsSpam")]
    [InlineData("adminBlocked")]
    [InlineData("unsubscribedViaApi")]
    public async Task OtherBlocksAreKept(string code)
    {
        var (release, brevo) = Create();
        brevo.BlockedJson = Blocked("dev@example.com", code);
        await release.ReleaseAsync("dev@example.com", CancellationToken.None);
        Assert.DoesNotContain(brevo.Requests, request => request.StartsWith("DELETE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NothingIsSentWithoutAKeyAndFailuresAreSwallowed()
    {
        var (withoutKey, unused) = Create(apiKey: string.Empty);
        await withoutKey.ReleaseAsync("dev@example.com", CancellationToken.None);
        Assert.Empty(unused.Requests);

        var (release, brevo) = Create();
        brevo.ListStatus = HttpStatusCode.Unauthorized;
        await release.ReleaseAsync("dev@example.com", CancellationToken.None);
        Assert.Single(brevo.Requests);
    }
}
