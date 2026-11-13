using CppPilot.Cloud;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using System.Text.RegularExpressions;

namespace CppPilot.Cloud.Tests;

public class DocumentationSearchTests
{
    private static readonly SiteOptions Site = new() { WebAnalyticsToken = string.Empty };
    private static string Html(IResult result) => Assert.IsType<ContentHttpResult>(result).ResponseContent!;
    private static string FirstResult(string html) => Regex.Match(html, "<li class=\"search-result\">.*?<h2><a href=\"([^\"]+)\"", RegexOptions.Singleline).Groups[1].Value;
    private static string[] ResultLinks(string html) => Regex.Matches(html, "<li class=\"search-result\">.*?<h2><a href=\"([^\"]+)\"", RegexOptions.Singleline)
        .Select(match => match.Groups[1].Value).ToArray();

    [Theory]
    [InlineData("LNK2019", "/errors/lnk2019")]
    [InlineData("main.obj : error LNK2019: unresolved external symbol Compute referenced in function main", "/errors/lnk2019")]
    [InlineData("error C2065: 'Count': undeclared identifier", "/errors/c2065")]
    [InlineData("slow build", "/guides/speed-up-cpp-builds")]
    [InlineData("compilation lente", "/guides/speed-up-cpp-builds")]
    [InlineData("C1047", "/guides/upgrade-cpp-project")]
    [InlineData("breakpoint not hit", "https://learn.microsoft.com/en-us/visualstudio/debugger/troubleshooting-breakpoints")]
    public void CodesMessagesAndSymptomsFindRelevantResults(string query, string expected)
    {
        Assert.Equal(expected, FirstResult(Html(SitePages.Search(Site, query))));
    }

    [Fact]
    public void ExamplesLeadToTheirExactSection()
    {
        var links = ResultLinks(Html(SitePages.Search(Site, "C2065", kind: "example")));
        Assert.NotEmpty(links);
        Assert.All(links, path => Assert.StartsWith("/errors/c2065#cause-", path));
    }

    [Fact]
    public void ProjectAndContentFiltersExcludeInapplicableArticles()
    {
        var links = ResultLinks(Html(SitePages.Search(Site, kind: "guide", project: "cmake")));
        Assert.Equal(new[] { "/guides/analyze-crash-dump" }, links);
        var references = ResultLinks(Html(SitePages.Search(Site, "CMake presets", kind: "reference", project: "cmake", area: "cmake")));
        Assert.NotEmpty(references);
        Assert.All(references, path => Assert.StartsWith("https://learn.microsoft.com/", path));
        Assert.Contains("cmake-presets-vs", references[0]);
    }

    [Fact]
    public void UnknownQueriesDoNotInventAnswersAndSearchPagesAreNotIndexed()
    {
        var html = Html(SitePages.Search(Site, "zznonexistentdiagnostic937"));
        Assert.Contains("No matching guide yet", html);
        Assert.Empty(ResultLinks(html));
        Assert.Contains("<meta name=\"robots\" content=\"noindex,follow\">", html);
        Assert.DoesNotContain("<loc>https://cpppilot.com/search", Html(SitePages.Sitemap(Site)));
        Assert.DoesNotContain("Disallow: /search", Html(SitePages.Robots(Site, "cpppilot.com")));
    }

    [Fact]
    public void QueryTextIsEscapedAndPaginationRetainsFilters()
    {
        var html = Html(SitePages.Search(Site, "\"><script>alert(1)</script>"));
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.DoesNotContain("<script>alert(1)</script>", html);
        var paged = Html(SitePages.Search(Site, kind: "example", project: "msbuild", page: 2));
        Assert.Contains("&amp;kind=example&amp;project=msbuild", paged);
        Assert.Equal(20, ResultLinks(paged).Length);
        Assert.Contains("Page 2 of", paged);
        Assert.NotEmpty(ResultLinks(Html(SitePages.Search(Site, page: int.MaxValue))));
        Assert.Contains("No matching guide yet", Html(SitePages.Search(Site, new string('z', 999) + "😀")));
    }

    [Fact]
    public void PortalGroupsExistingArticlesAndIdentifiesExternalReferences()
    {
        var html = Html(SitePages.Documentation(Site));
        foreach (var area in new[] { "compilation", "configuration", "dependencies", "cmake", "debugging", "performance" })
        {
            Assert.Contains("id=\"" + area + "\"", html);
            Assert.Contains("href=\"/search?area=" + area + "\"", html);
        }
        Assert.Contains("External reference", html);
        Assert.Contains("method=\"get\" action=\"/search\" role=\"search\"", html);
        Assert.Contains("href=\"/docs\"", Html(SitePages.Home(Site)));
        Assert.Contains("Official references", Html(SitePages.Error(Site, "LNK2001")));
        Assert.Contains("linker-tools-error-lnk2001", Html(SitePages.Error(Site, "LNK2001")));
        Assert.Contains("/GL", Html(SitePages.TopicPage(Site, "/guides/upgrade-cpp-project")));
        Assert.DoesNotContain("The code itself compiled", Html(SitePages.Error(Site, "MSB3073")));
    }
}
