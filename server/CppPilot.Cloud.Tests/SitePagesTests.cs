using CppPilot.Cloud;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CppPilot.Cloud.Tests;

public class SitePagesTests
{
    private static string Html(IResult result) => Assert.IsType<ContentHttpResult>(result).ResponseContent!;

    [Theory]
    [InlineData("/Errors/C2065/", "/errors/c2065")]
    [InlineData("/GUIDES/Precompiled-Headers/", "/guides/precompiled-headers")]
    [InlineData("/Pricing/", "/pricing")]
    [InlineData("/DOCS/", "/docs")]
    [InlineData("/SEARCH/", "/search")]
    [InlineData("/", "/")]
    [InlineData("/errors/c9999", null)]
    [InlineData("/signin/AbC/", null)]
    [InlineData("/v1/Responses", null)]
    public void OnlyKnownWebsitePathsAreCanonicalized(string path, string? expected)
    {
        Assert.Equal(expected, SitePages.CanonicalPublicPath(path));
    }

    private static System.Text.Json.JsonElement[] StructuredData(string html) =>
        System.Text.RegularExpressions.Regex.Matches(html, "<script type=\"application/ld\\+json\">(.*?)</script>")
            .Select(match =>
            {
                using var document = System.Text.Json.JsonDocument.Parse(match.Groups[1].Value);
                return document.RootElement.Clone();
            }).ToArray();

    [Fact]
    public void SiteIdentityAndArticleBreadcrumbsUseTheCanonicalAddress()
    {
        var site = new SiteOptions { Url = "https://cpppilot.com" };
        var graph = Assert.Single(StructuredData(Html(SitePages.Home(site))), item => item.TryGetProperty("@graph", out _))
            .GetProperty("@graph");
        var website = Assert.Single(graph.EnumerateArray(), item => item.GetProperty("@type").GetString() == "WebSite");
        Assert.Equal("CppPilot", website.GetProperty("name").GetString());
        Assert.Equal("https://cpppilot.com/", website.GetProperty("url").GetString());

        foreach (var (path, page) in new[]
        {
            ("/errors/c2065", SitePages.Error(site, "C2065")),
            ("/guides/precompiled-headers", SitePages.TopicPage(site, "/guides/precompiled-headers")),
        })
        {
            var html = Html(page);
            var data = StructuredData(html);
            var article = Assert.Single(data, item => item.GetProperty("@type").GetString() == "TechArticle");
            Assert.Equal(site.Url + path, article.GetProperty("mainEntityOfPage").GetProperty("@id").GetString());
            Assert.Equal("CppPilot", article.GetProperty("author").GetProperty("name").GetString());
            Assert.Equal("en", article.GetProperty("inLanguage").GetString());
            Assert.Contains("<time datetime=\"" + article.GetProperty("dateModified").GetString() + "\">", html);
            Assert.Contains("<meta property=\"og:type\" content=\"article\">", html);
            var breadcrumb = Assert.Single(data, item => item.GetProperty("@type").GetString() == "BreadcrumbList");
            var items = breadcrumb.GetProperty("itemListElement");
            Assert.Equal(3, items.GetArrayLength());
            Assert.Equal(site.Url + "/", items[0].GetProperty("item").GetString());
            Assert.Equal(site.Url + path, items[2].GetProperty("item").GetString());
        }
    }

    [Fact]
    public void SitemapPagesHaveUniqueSearchMetadataAndOneVisibleHeading()
    {
        var site = new SiteOptions();
        var sitemap = System.Xml.Linq.XDocument.Parse(Html(SitePages.Sitemap(site)));
        System.Xml.Linq.XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var titles = new HashSet<string>(StringComparer.Ordinal);
        var descriptions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var loc in sitemap.Descendants(ns + "loc"))
        {
            var path = new Uri(loc.Value).AbsolutePath;
            var page = SitePages.RenderPublicPage(site, path);
            var html = Html(page);
            var title = System.Text.RegularExpressions.Regex.Match(html, "<title>(.*?)</title>").Groups[1].Value;
            var description = System.Text.RegularExpressions.Regex.Match(html, "<meta name=\"description\" content=\"([^\"]+)\">").Groups[1].Value;
            Assert.True(System.Net.WebUtility.HtmlDecode(title).Length <= 70, path + ": title longer than 70 characters: " + title);
            if (SitePages.PathLanguage(path) == "en") Assert.Contains("CppPilot", title);
            Assert.True(titles.Add(title), "Duplicate title: " + path);
            Assert.False(string.IsNullOrWhiteSpace(description), path);
            Assert.True(descriptions.Add(description), "Duplicate description: " + path);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<h1(?:>| )"));
            Assert.Contains("<link rel=\"canonical\" href=\"" + loc.Value + "\">", html);
            Assert.DoesNotContain("content=\"noindex", html);
            StructuredData(html); // Every JSON-LD block must parse, including titles containing quotes.
        }
        Assert.Contains("<meta name=\"robots\" content=\"noindex\">", Html(Pages.AccountSignIn()));
    }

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
        foreach (var page in new[] { "/", "/docs", "/features", "/get-started", "/errors", "/errors/lnk2019", "/errors/c1083",
            "/guides", "/guides/speed-up-cpp-builds", "/features/debugging", "/pricing", "/terms", "/refunds", "/privacy" })
        {
            var date = page is "/pricing" or "/terms" or "/refunds" or "/privacy" ? "2026-11-12"
                : page is "/" ? "2026-11-13" : page is "/get-started" ? "2026-12-06"
                : "2026-12-04";
            Assert.Contains("<loc>https://cpppilot.com" + page + "</loc><lastmod>" + date + "</lastmod>", sitemap);
        }
        Assert.DoesNotContain("<loc>https://cpppilot.com/errors/msb6006<", sitemap);
        Assert.Contains("<loc>https://cpppilot.com/fr/</loc>", sitemap);
        Assert.DoesNotContain("<loc>https://cpppilot.com/fr/errors/", sitemap);
        Assert.Contains("Disallow: /install\n", robots);
        Assert.NotNull(typeof(SitePages).Assembly.GetManifestResourceStream("favicon.png"));
    }

    [Fact]
    public void FilmedErrorGuidesShowTheirVideoWithSubtitlesInThePageLanguage()
    {
        var site = new SiteOptions();
        foreach (var name in new[] { "lnk2019", "c1083", "lnk2038", "c2065", "lnk1104", "lnk2005", "lnk2001", "c1010", "c3861", "c2039", "c2280", "c2512", "c2440", "c2664", "c2259", "c2143", "c2011", "c2027", "c2061", "c2084", "c4996", "c2001", "c4430", "c4244", "lnk1120", "lnk1112", "c4267", "msb3073", "msb8020" })
        {
            var english = Html(SitePages.RenderPublicPage(site, "/errors/" + name));
            Assert.Contains("<source src=\"/videos/" + name + ".mp4\" type=\"video/mp4\"", english);
            Assert.Contains("preload=\"none\"", english);
            Assert.Contains("srclang=\"en\" label=\"English\" src=\"/videos/" + name + ".en.vtt\" default=\"default\"", english);
            var french = Html(SitePages.RenderPublicPage(site, "/fr/errors/" + name));
            Assert.Contains("srclang=\"fr\" label=\"Français\" src=\"/videos/" + name + ".fr.vtt\" default=\"default\"", french);
            Assert.DoesNotContain(".en.vtt\" default", french);
            foreach (var file in new[] { name + ".mp4", name + ".poster.jpg", name + ".es.vtt" })
                Assert.NotNull(typeof(SitePages).Assembly.GetManifestResourceStream("videos/" + file));

            // Search engines get the video in the page language, with a transcript.
            Assert.Contains("\"@type\":\"VideoObject\"", english);
            Assert.Contains("\"contentUrl\":\"https://cpppilot.com/videos/" + name + ".mp4\"", english);
            Assert.Contains("in Visual Studio, by hand and with CppPilot", english);
            var data = System.Text.RegularExpressions.Regex.Match(french, "<script type=\"application/ld\\+json\">(\\{[^<]*\"VideoObject\"[^<]*)</script>").Groups[1].Value;
            using var video = System.Text.Json.JsonDocument.Parse(data);
            Assert.EndsWith("dans Visual Studio, à la main et avec CppPilot", video.RootElement.GetProperty("name").GetString());
            Assert.Contains("CppPilot", video.RootElement.GetProperty("transcript").GetString());
            Assert.Contains("<figcaption>" + video.RootElement.GetProperty("description").GetString() + "</figcaption>",
                System.Net.WebUtility.HtmlDecode(french));
            // Search Console warns about a date without a time and a time zone.
            Assert.Equal("2026-11-17T11:00:00+01:00", video.RootElement.GetProperty("uploadDate").GetString());
            Assert.Contains("<summary>Transcription</summary>", french);
        }
        var sitemap = Html(SitePages.Sitemap(site));
        // Only the English pages are indexed, and of the error guides only those on YouTube.
        Assert.Contains("<loc>https://cpppilot.com/errors/c1083</loc><lastmod>2026-12-04</lastmod><video:video>", sitemap);
        Assert.Contains("<video:content_loc>https://cpppilot.com/videos/lnk2019.mp4</video:content_loc><video:duration>114</video:duration>", sitemap);
        Assert.Contains("<video:title>Fix LNK2019 in Visual Studio, by hand and with CppPilot</video:title>", sitemap);
        Assert.DoesNotContain("lnk2038.mp4", sitemap);
        Assert.Equal(14, System.Text.RegularExpressions.Regex.Matches(sitemap, "<video:video>").Count);
        Assert.DoesNotContain("<video", Html(SitePages.RenderPublicPage(site, "/errors/lnk1168")));
        Assert.IsType<NotFound>(SitePages.Video("lnk2019.exe"));
        Assert.IsType<NotFound>(SitePages.Video("missing.mp4"));
        Assert.IsNotType<NotFound>(SitePages.Video("lnk2019.mp4"));

        // A video published on YouTube is linked from its page, in the page language, and named in its video data.
        var published = Html(SitePages.RenderPublicPage(site, "/fr/errors/c2065"));
        Assert.Contains("<a href=\"https://www.youtube.com/watch?v=H3vc9yZpSuQ\" rel=\"noopener\">Voir sur YouTube</a>", published);
        Assert.Contains("\"sameAs\":\"https://www.youtube.com/watch?v=H3vc9yZpSuQ\"", published);
        var notYetPublished = Html(SitePages.RenderPublicPage(site, "/errors/lnk2038"));
        Assert.DoesNotContain("youtube.com/watch", notYetPublished);
    }

    [Fact]
    public void FilmedFeaturePagesShowTheirVideoInThePageLanguage()
    {
        var site = new SiteOptions();
        foreach (var (path, name) in new[] { ("/features/fix-build-errors", "fixall"), ("/features/project-analysis", "analysis"), ("/features/code-review", "review"), ("/features/crash-analysis", "crash"), ("/guides/analyze-crash-dump", "dump"), ("/guides/speed-up-cpp-builds", "speedup"), ("/guides/upgrade-cpp-project", "upgrade"), ("/guides/precompiled-headers", "pch") })
        {
            var english = Html(SitePages.RenderPublicPage(site, path));
            Assert.Contains("<source src=\"/videos/" + name + ".mp4\" type=\"video/mp4\"", english);
            Assert.Contains("\"@type\":\"VideoObject\"", english);
            Assert.NotNull(typeof(SitePages).Assembly.GetManifestResourceStream("videos/" + name + ".de.vtt"));
            var german = Html(SitePages.RenderPublicPage(site, "/de" + path));
            Assert.Contains("srclang=\"de\" label=\"Deutsch\" src=\"/videos/" + name + ".de.vtt\" default=\"default\"", german);
            foreach (var html in new[] { english, german })
            {
                var video = Assert.Single(StructuredData(html), data => data.GetProperty("@type").GetString() == "VideoObject");
                Assert.Contains("<figcaption>" + video.GetProperty("description").GetString() + "</figcaption>",
                    System.Net.WebUtility.HtmlDecode(html));
            }
            Assert.Contains("<summary>Transkript</summary>", german);
        }
        var sitemap = Html(SitePages.Sitemap(site));
        Assert.Contains("<video:content_loc>https://cpppilot.com/videos/fixall.mp4</video:content_loc>", sitemap);
        Assert.DoesNotContain("<video", Html(SitePages.RenderPublicPage(site, "/features/debugging")));
    }

    // The Marketplace description (marketplace/overview.md) shows these screenshots from the site.
    [Fact]
    public void SiteServesTheMarketplaceScreenshots()
    {
        var overview = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "marketplace", "overview.md"));
        var names = System.Text.RegularExpressions.Regex.Matches(overview, @"https://cpppilot\.com/images/([a-z0-9-]+\.png)")
            .Select(match => match.Groups[1].Value).ToArray();
        Assert.Equal(7, names.Length);
        foreach (var name in names)
        {
            Assert.IsType<FileStreamHttpResult>(SitePages.Image(name));
        }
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
            "lnk2005", "lnk1120", "lnk1168", "c2039", "c2440", "c2664", "c4430", "c2011", "c1010", "c2280",
            "c2143", "c2061", "c2027", "c3861", "c2512", "c2259", "c2084", "c1004", "c2001", "c4244", "c4267",
            "lnk1112", "lnk1181", "lnk4098", "lnk2026", "msb3073", "msb6006" })
        {
            Assert.Contains("href=\"/errors/" + code + "\"", index);
            var guide = Html(SitePages.Error(site, code.ToUpperInvariant()));
            Assert.Contains("<link rel=\"canonical\" href=\"https://cpppilot.com/errors/" + code + "\">", guide);
            Assert.Contains("\"@type\":\"TechArticle\"", guide);
            Assert.Contains("href=\"/install?page=%2Ferrors%2F" + code + "\" rel=\"nofollow\"", guide);
            Assert.DoesNotContain("href=\"" + site.MarketplaceUrl, guide);
            var causeCount = System.Text.RegularExpressions.Regex.Matches(guide, "<li id=\"cause-[0-9]+\">").Count;
            Assert.True(causeCount > 0, code);
            Assert.Equal(causeCount, System.Text.RegularExpressions.Regex.Matches(guide, "<figure class=\"error-example\">").Count);
            Assert.Equal(causeCount, System.Text.RegularExpressions.Regex.Matches(guide, "<h3>Problem</h3>").Count);
            Assert.Equal(causeCount, System.Text.RegularExpressions.Regex.Matches(guide, "<h3>Correction</h3>").Count);
            for (var example = 1; example <= causeCount; example++)
            {
                Assert.Contains("href=\"#cause-" + example + "\"", guide);
            }
            foreach (var related in System.Text.RegularExpressions.Regex.Matches(guide, "href=\"/errors/([a-z0-9]+)\"").Select(match => match.Groups[1].Value))
            {
                Assert.IsType<ContentHttpResult>(SitePages.Error(site, related));
            }
        }
        Assert.IsType<NotFound>(SitePages.Error(site, "C9999"));
        Assert.Contains("codex login", Html(SitePages.GetStarted(site)));
        var undeclared = Html(SitePages.Error(site, "C2065"));
        Assert.Contains("#include &lt;iostream&gt;", System.Text.RegularExpressions.Regex.Replace(undeclared, "</?span[^>]*>", string.Empty));
        Assert.DoesNotContain("#include <iostream>", undeclared);
    }

    [Fact]
    public void HowToGuidesAndFeaturePagesLinkOnlyToPagesThatExist()
    {
        var site = new SiteOptions { Url = "https://cpppilot.com" };
        var guides = Html(SitePages.HowToIndex(site));
        var features = Html(SitePages.FeatureIndex(site));
        var home = Html(SitePages.Home(site));
        foreach (var path in new[] { "/guides/speed-up-cpp-builds", "/guides/precompiled-headers", "/guides/vcpkg-visual-studio",
            "/guides/upgrade-cpp-project", "/guides/analyze-crash-dump", "/features/fix-build-errors", "/features/code-review",
            "/features/crash-analysis", "/features/project-analysis", "/features/debugging" })
        {
            Assert.Contains("href=\"" + path + "\"", path.StartsWith("/guides/", StringComparison.Ordinal) ? guides : features);
            var page = Html(SitePages.TopicPage(site, path));
            Assert.Contains("<figure class=\"workflow-figure\">", page);
            Assert.Contains("<figure class=\"error-example topic-example\">", page);
            Assert.Contains("class=\"topic-section\" id=\"section-1\"", page);
            Assert.Contains("href=\"#section-1\"", page);
            Assert.Contains("<link rel=\"canonical\" href=\"https://cpppilot.com" + path + "\">", page);
            Assert.Contains("href=\"/install?page=" + Uri.EscapeDataString(path) + "\"", page);
            Assert.Equal(path.StartsWith("/guides/", StringComparison.Ordinal), page.Contains("\"@type\":\"TechArticle\"", StringComparison.Ordinal));
            foreach (var link in System.Text.RegularExpressions.Regex.Matches(page, "href=\"(/(?:errors|guides|features)[a-z0-9/-]*)\"")
                .Select(match => match.Groups[1].Value))
            {
                Assert.True(SitePages.IsPublicPage(link), link + " on " + path);
            }
        }
        foreach (var feature in new[] { "/features/fix-build-errors", "/features/code-review", "/features/crash-analysis",
            "/features/project-analysis", "/features/debugging" })
        {
            Assert.Contains("href=\"" + feature + "\"", home);
        }
        Assert.Contains("href=\"/guides\"", home);
        Assert.Contains("href=\"/docs\"", home);
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(guides, "<svg ").Count);
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(features, "<svg ").Count);
        Assert.IsType<NotFound>(SitePages.TopicPage(site, "/guides/missing"));
        Assert.IsType<NotFound>(SitePages.TopicPage(site, "/features/../guides"));
    }

    [Fact]
    public void GettingStartedHasThreeIndependentConnectionRoutesAndPracticalChecks()
    {
        var html = Html(SitePages.GetStarted(new SiteOptions()));
        foreach (var anchor in new[] { "requirements", "install", "choose-ai", "codex-route", "claude-route", "cloud-route", "first-action", "permissions", "troubleshooting" })
        {
            Assert.Contains("id=\"" + anchor + "\"", html);
            Assert.Contains("href=\"#" + anchor + "\"", html);
        }
        Assert.Contains("no CppPilot subscription is required", html);
        Assert.Contains("codex login", html);
        Assert.Contains("claude --version", html);
        Assert.Contains("codex-command-runner.exe", html);
        Assert.Contains("<figure class=\"error-example topic-example\">", html);
        Assert.Contains("/images/build-errors.png", html);
        Assert.Contains("how these limits reset", html);
        Assert.DoesNotContain("AI Chat is unavailable with Cloud", html);
    }
}
