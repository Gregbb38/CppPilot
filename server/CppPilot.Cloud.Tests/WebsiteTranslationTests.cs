using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CppPilot.Cloud;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CppPilot.Cloud.Tests;

public class WebsiteTranslationTests
{
    private static string Render(SiteOptions site, string path, string query = "") =>
        Assert.IsType<ContentHttpResult>(SitePages.RenderPublicPage(site, path, query)).ResponseContent!;
    private static string Body(string html) => Regex.Match(html, "<body[^>]*>(.*)</body>", RegexOptions.Singleline).Groups[1].Value;
    private static string[] Code(string html) => Regex.Matches(html, "<pre\\b[^>]*>(.*?)</pre>", RegexOptions.Singleline)
        .Select(match => WebUtility.HtmlDecode(Regex.Replace(match.Groups[1].Value, "<[^>]+>", string.Empty))).ToArray();

    [Theory]
    [InlineData("Example Publisher")]
    [InlineData("CppPilot")]
    public void EveryPublicPageHasACompleteFrenchBodyAndPreservesCode(string seller)
    {
        var site = new SiteOptions { SellerName = seller, SellerAddress = "1 Example Street", ContactEmail = "contact@example.invalid", WebAnalyticsToken = "preview" };
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var paths = XDocument.Parse(Assert.IsType<ContentHttpResult>(SitePages.Sitemap(site)).ResponseContent!)
            .Descendants(ns + "loc").Select(loc => new Uri(loc.Value).AbsolutePath).Where(path => !path.StartsWith("/fr", StringComparison.Ordinal)).ToArray();
        Assert.Equal(56, paths.Length);
        foreach (var path in paths)
        {
            var english = Render(site, path);
            var missing = WebsiteTranslations.HtmlUnits(Body(english), site).Where(unit => !WebsiteTranslations.HasTranslation(unit));
            Assert.True(!missing.Any(), path + ": " + string.Join("\n", missing));
            foreach (Match value in Regex.Matches(english, "<title>(.*?)</title>|<meta (?:name|property)=\"(?:description|og:title|og:description|og:image:alt|twitter:title|twitter:description|twitter:image:alt)\" content=\"([^\"]*)\">"))
            {
                var text = WebUtility.HtmlDecode(value.Groups[1].Success ? value.Groups[1].Value : value.Groups[2].Value);
                foreach (var unit in WebsiteTranslations.TextUnits(text, site))
                    Assert.True(WebsiteTranslations.HasTranslation(unit), path + " metadata: " + unit);
            }
            var french = Render(site, SitePages.FrenchPath(path));
            var untranslated = WebsiteTranslations.HtmlUnits(Body(french), site)
                .Where(unit => WebsiteTranslations.Catalog.TryGetValue(unit, out var translation) && translation != unit);
            Assert.True(!untranslated.Any(), path + " still contains English: " + string.Join("\n", untranslated));
            Assert.Contains("<html lang=\"fr\">", french);
            Assert.Contains("<link rel=\"canonical\" href=\"" + site.Url + SitePages.FrenchPath(path) + "\">", french);
            Assert.Contains("hreflang=\"en\" href=\"" + site.Url + path + "\">", french);
            Assert.Contains("hreflang=\"fr\" href=\"" + site.Url + SitePages.FrenchPath(path) + "\">", english);
            Assert.Equal(Code(english), Code(french));
            Assert.DoesNotContain("i18n-protected", french);
            Assert.Contains("content=\"fr_FR\"", french);
            foreach (Match script in Regex.Matches(french, "<script type=\"application/ld\\+json\">(.*?)</script>"))
            {
                using var document = System.Text.Json.JsonDocument.Parse(script.Groups[1].Value);
                if (document.RootElement.TryGetProperty("inLanguage", out var language)) Assert.Equal("fr", language.GetString());
            }
            Assert.DoesNotMatch(@"\{\d+\}", Regex.Replace(Body(french), "<pre\\b[^>]*>.*?</pre>|<script\\b[^>]*>.*?</script>", string.Empty, RegexOptions.Singleline));
        }
        Assert.Equal("en", site.Language); // A request cannot change the shared options.
        foreach (var text in SitePages.TranslationTextSources())
            foreach (var unit in WebsiteTranslations.TextUnits(text, site))
                Assert.True(WebsiteTranslations.HasTranslation(unit), "Search field: " + unit);
    }

    [Fact]
    public void FrenchSearchFindsFrenchWordsAndKeepsFiltersAndUserInput()
    {
        var html = WebUtility.HtmlDecode(Render(new SiteOptions(), "/fr/search", "?q=bibliothèque&kind=example&project=msbuild&page=2"));
        Assert.Contains("<html lang=\"fr\">", html);
        Assert.Contains("action=\"/fr/search\"", html);
        Assert.Contains("/fr/errors/", html);
        Assert.Contains("href=\"/search?q=bibliothèque&kind=example&project=msbuild&page=2\"", html);
        Assert.Contains("href=\"/fr/search?q=bibliothèque&kind=example&project=msbuild&page=2\"", html);
        Assert.Contains("noindex", html);
        Assert.Contains("résultats", html);
        var malicious = Render(new SiteOptions(), "/fr/search", "?q=%3Cscript%3Ealert(1)%3C%2Fscript%3E");
        Assert.DoesNotContain("<script>alert(1)</script>", malicious);
        Assert.Contains("&lt;script&gt;", malicious);
    }

    [Theory]
    [InlineData("/fr", "/fr/")]
    [InlineData("/FR/Errors/LNK2019/", "/fr/errors/lnk2019")]
    [InlineData("/fr/search/", "/fr/search")]
    [InlineData("/fr/account", null)]
    [InlineData("/fr/errors/c9999", null)]
    public void FrenchCanonicalizationOnlyAcceptsKnownPages(string path, string? canonical) =>
        Assert.Equal(canonical, SitePages.CanonicalPublicPath(path));

    [Fact]
    public void LanguageLinksPreserveAnchorsAssetsAndExternalDestinations()
    {
        Assert.Equal("/fr/errors/lnk2019#cause-1", SitePages.FrenchLink("/errors/lnk2019#cause-1"));
        Assert.Equal("/images/build.png", SitePages.FrenchLink("/images/build.png"));
        Assert.Equal("/account", SitePages.FrenchLink("/account"));
        Assert.Equal("https://learn.microsoft.com/", SitePages.FrenchLink("https://learn.microsoft.com/"));
        Assert.Equal("/fr/docs", SitePages.FrenchLink("/fr/docs"));
        Assert.Equal("/errors/*", Stats.PageName("/fr/errors/lnk2019"));
    }

    [Fact]
    public void CatalogPreservesEveryPlaceholder()
    {
        foreach (var (source, translated) in WebsiteTranslations.Catalog)
            Assert.Equal(Regex.Matches(source, @"\{\d+\}").Select(match => match.Value).Order(),
                Regex.Matches(translated, @"\{\d+\}").Select(match => match.Value).Order());
    }
}
