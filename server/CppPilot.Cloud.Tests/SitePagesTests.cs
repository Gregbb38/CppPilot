using CppPilot.Cloud;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CppPilot.Cloud.Tests;

public class SitePagesTests
{
    private static string Html(IResult result) => Assert.IsType<ContentHttpResult>(result).ResponseContent!;

    [Fact]
    public void MissingLegalDetailsAreFlagged()
    {
        var site = new SiteOptions();
        foreach (var page in new[] { SitePages.Terms(site), SitePages.Privacy(site), SitePages.Refunds(site) })
        {
            Assert.Contains("<mark>", Html(page));
        }
        var complete = new SiteOptions { SellerName = "Seller", SellerAddress = "1 Street", ContactEmail = "contact@example.com" };
        Assert.DoesNotContain("<mark>", Html(SitePages.Terms(complete)));
        Assert.Contains("mailto:contact@example.com", Html(SitePages.Privacy(complete)));
    }

    [Fact]
    public void PagesStateWhatPaddleRequires()
    {
        var site = new SiteOptions { ProPrice = "10 EUR <b>per month</b>" };
        var pricing = Html(SitePages.Pricing(site));
        Assert.Contains("10 EUR &lt;b&gt;per month&lt;/b&gt;", pricing);
        Assert.Contains("Paddle", Html(SitePages.Terms(site)));
        Assert.Contains("Merchant of Record", Html(SitePages.Terms(site)));
        Assert.Contains("14 days", Html(SitePages.Refunds(site)));
        foreach (var link in new[] { "/terms", "/refunds", "/privacy", "/pricing" })
        {
            Assert.Contains("href=\"" + link + "\"", Html(SitePages.Home(site)));
        }
    }
}
