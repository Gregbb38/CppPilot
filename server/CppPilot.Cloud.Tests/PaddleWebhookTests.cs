using System.Security.Cryptography;
using System.Text;
using CppPilot.Cloud;

namespace CppPilot.Cloud.Tests;

public class PaddleWebhookTests
{
    private const string Secret = "pdl_ntfset_test_secret";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static string Sign(string body, long timestamp, string secret = Secret) =>
        "ts=" + timestamp + ";h1=" + Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + ":" + body))).ToLowerInvariant();

    [Fact]
    public void AcceptsARecentSignatureOfTheExactBody()
    {
        const string body = "{\"event_type\":\"subscription.created\"}";
        Assert.True(PaddleWebhook.IsValid(Sign(body, Now.ToUnixTimeSeconds()), body, Secret, Now));
    }

    [Fact]
    public void RejectsAModifiedBodyAWrongSecretAndAMissingHeader()
    {
        const string body = "{\"event_type\":\"subscription.created\"}";
        var header = Sign(body, Now.ToUnixTimeSeconds());
        Assert.False(PaddleWebhook.IsValid(header, body + " ", Secret, Now));
        Assert.False(PaddleWebhook.IsValid(Sign(body, Now.ToUnixTimeSeconds(), "other"), body, Secret, Now));
        Assert.False(PaddleWebhook.IsValid(null, body, Secret, Now));
        Assert.False(PaddleWebhook.IsValid(header, body, string.Empty, Now));
    }

    [Fact]
    public void RejectsAReplayedEvent()
    {
        const string body = "{}";
        Assert.False(PaddleWebhook.IsValid(Sign(body, Now.ToUnixTimeSeconds() - 6), body, Secret, Now));
        Assert.False(PaddleWebhook.IsValid(Sign(body, Now.ToUnixTimeSeconds() + 6), body, Secret, Now));
    }

    [Fact]
    public void AcceptsAnySignatureDuringSecretRotation()
    {
        const string body = "{}";
        var valid = Sign(body, Now.ToUnixTimeSeconds());
        var rotated = "ts=" + Now.ToUnixTimeSeconds() + ";h1=" + new string('0', 64) + ";" + valid.Split(';')[1];
        Assert.True(PaddleWebhook.IsValid(rotated, body, Secret, Now));
    }

    [Fact]
    public void ReadsSubscriptionEventsAndIgnoresOthers()
    {
        var subscription = PaddleWebhook.ReadSubscriptionEvent("""
            {"event_id":"evt_1","event_type":"subscription.updated","occurred_at":"2026-10-23T10:00:00Z",
             "notification_id":"ntf_1","data":{"id":"sub_1","status":"past_due","customer_id":"ctm_1",
             "custom_data":{"account_id":"acc"}}}
            """);
        Assert.Equal(new PaddleSubscriptionEvent("acc", "sub_1", "ctm_1", "past_due",
            DateTimeOffset.Parse("2026-10-23T10:00:00Z")), subscription);
        Assert.Null(PaddleWebhook.ReadSubscriptionEvent("""
            {"event_type":"transaction.completed","occurred_at":"2026-10-23T10:00:00Z","data":{}}
            """));
        Assert.Null(PaddleWebhook.ReadSubscriptionEvent("""
            {"event_type":"subscription.created","occurred_at":"2026-10-23T10:00:00Z",
             "data":{"id":"sub_1","status":"active","customer_id":"ctm_1","custom_data":null}}
            """)!.AccountId);
    }

    [Theory]
    [InlineData("active", "pro")]
    [InlineData("trialing", "pro")]
    [InlineData("past_due", "pro")]
    [InlineData("canceled", "free")]
    [InlineData("paused", "free")]
    [InlineData("unknown", "free")]
    public void MapsSubscriptionStatusesToPlans(string status, string plan) =>
        Assert.Equal(plan, PaddleWebhook.PlanFor(status));
}
