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

    [Fact]
    public void SearchEnginesIndexThePublicSiteOnItsOwnAddress()
    {
        var site = new SiteOptions { Url = "https://cpppilot.com" };
        var home = Html(SitePages.Home(site));
        Assert.Contains("<link rel=\"canonical\" href=\"https://cpppilot.com/\">", home);
        Assert.Contains("<meta name=\"description\"", home);
        Assert.Contains("\"@type\":\"SoftwareApplication\"", home);
        Assert.Contains("href=\"https://cpppilot.com/pricing\"", Html(SitePages.Pricing(site)));

        var robots = Html(SitePages.Robots(site, "cpppilot.com"));
        Assert.Contains("Disallow: /account", robots);
        Assert.Contains("Sitemap: https://cpppilot.com/sitemap.xml", robots);
        Assert.Contains("Disallow: /\n", Html(SitePages.Robots(site, "api.cpppilot.com")));

        var sitemap = Html(SitePages.Sitemap(site));
        foreach (var page in new[] { "/", "/get-started", "/errors", "/errors/lnk2019", "/errors/c1083", "/pricing", "/terms", "/refunds", "/privacy" })
        {
            Assert.Contains("<loc>https://cpppilot.com" + page + "</loc><lastmod>2026-11-05</lastmod>", sitemap);
        }
        Assert.NotNull(typeof(SitePages).Assembly.GetManifestResourceStream("favicon.png"));
    }

    [Fact]
    public void HomeShowsScreenshotsAndAnswersQuestionsForSearchEngines()
    {
        var site = new SiteOptions { Url = "https://cpppilot.com" };
        var home = Html(SitePages.Home(site));
        foreach (var image in new[] { "build-errors", "review", "crash-analysis", "project-analysis" })
        {
            Assert.Contains("<img src=\"/images/" + image + ".png\"", home);
            Assert.IsType<FileStreamHttpResult>(SitePages.Image(image + ".png"));
        }
        Assert.IsType<NotFound>(SitePages.Image("missing.png"));
        Assert.IsType<NotFound>(SitePages.Image("../favicon.png"));
        Assert.Contains("<meta property=\"og:image\" content=\"https://cpppilot.com/images/build-errors.png\">", Html(SitePages.Pricing(site)));
        Assert.Contains("\"@type\":\"FAQPage\"", home);
        Assert.Contains("<summary>Is CppPilot free?</summary>", home);
        Assert.Contains("href=\"/get-started\"", home);
        Assert.DoesNotContain("<a href", home[home.IndexOf("\"FAQPage\"", StringComparison.Ordinal)..home.IndexOf("</script>", home.IndexOf("\"FAQPage\"", StringComparison.Ordinal), StringComparison.Ordinal)]);
    }

    [Fact]
    public void VisitsAreCountedOnlyWhenATokenIsConfiguredAndThePrivacyPolicySaysSo()
    {
        var without = new SiteOptions { WebAnalyticsToken = string.Empty };
        Assert.DoesNotContain("cloudflareinsights", Html(SitePages.Home(without)));
        Assert.DoesNotContain("Cloudflare", Html(SitePages.Privacy(without)));

        var with = new SiteOptions { WebAnalyticsToken = " abc123 " };
        foreach (var page in new[] { SitePages.Home(with), SitePages.Error(with, "LNK2019"), SitePages.Pricing(with) })
        {
            Assert.Contains("data-cf-beacon=\"{&quot;token&quot;:&quot;abc123&quot;}\"", Html(page));
        }
        Assert.DoesNotContain("x\"><script>", Html(SitePages.Home(new SiteOptions { WebAnalyticsToken = "x\"><script>" })));
        Assert.Contains("Cloudflare Web Analytics", Html(SitePages.Privacy(with)));
    }

    [Fact]
    public void ErrorGuidesLinkToEachOtherAndToCppPilot()
    {
        var site = new SiteOptions { Url = "https://cpppilot.com" };
        var index = Html(SitePages.Errors(site));
        foreach (var code in new[] { "lnk2019", "lnk2001", "lnk1104", "lnk2038", "c2065", "c1083", "c4996", "msb8020", "msb8036",
            "lnk2005", "lnk1120", "lnk1168", "c2039", "c2440", "c2664", "c4430", "c2011", "c1010", "c2280" })
        {
            Assert.Contains("href=\"/errors/" + code + "\"", index);
            var guide = Html(SitePages.Error(site, code.ToUpperInvariant()));
            Assert.Contains("<link rel=\"canonical\" href=\"https://cpppilot.com/errors/" + code + "\">", guide);
            Assert.Contains("\"@type\":\"TechArticle\"", guide);
            Assert.Contains("href=\"" + site.MarketplaceUrl + "\"", guide);
            foreach (var related in System.Text.RegularExpressions.Regex.Matches(guide, "href=\"/errors/([a-z0-9]+)\"").Select(match => match.Groups[1].Value))
            {
                Assert.IsType<ContentHttpResult>(SitePages.Error(site, related));
            }
        }
        Assert.IsType<NotFound>(SitePages.Error(site, "C9999"));
        Assert.Contains("codex login", Html(SitePages.GetStarted(site)));
    }
}
