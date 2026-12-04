using System.Globalization;
using System.Text.Json;

namespace CppPilot.Cloud;

public static partial class SitePages
{
    // Only known public pages are normalized; API paths, tokens, and unknown URLs are untouched.
    public static string? CanonicalPublicPath(string path)
    {
        var normalized = path.TrimEnd('/').ToLowerInvariant();
        if (normalized.Length == 0)
        {
            normalized = "/";
        }
        if (Languages.Any(language => language.Code != "en" && normalized == "/" + language.Code)) return normalized + "/";
        var source = EnglishPath(normalized);
        return IsPublicPage(source) || source == "/search" ? normalized : null;
    }

    private static string JsonLd(object value) =>
        "<script type=\"application/ld+json\">" + JsonSerializer.Serialize(value) + "</script>";

    // The public places of CppPilot, linked from the footer and given to search engines as the
    // same organization.
    private const string GitHubRepository = "https://github.com/Gregbb38/CppPilot";
    private const string YouTubeChannel = "https://www.youtube.com/@CppPilot";

    private static Dictionary<string, object> Publisher(SiteOptions site) => new()
    {
        ["@type"] = "Organization",
        ["@id"] = site.Url + "/#organization",
        ["name"] = "CppPilot",
        ["url"] = site.Url + "/",
        ["sameAs"] = new[] { GitHubRepository, YouTubeChannel },
    };

    private static string SiteIdentity(SiteOptions site) => JsonLd(new Dictionary<string, object>
    {
        ["@context"] = "https://schema.org",
        ["@graph"] = new object[]
        {
            Publisher(site),
            new Dictionary<string, object>
            {
                ["@type"] = "WebSite",
                ["@id"] = site.Url + "/#website",
                ["name"] = "CppPilot",
                ["url"] = site.Url + "/",
                ["inLanguage"] = "en",
                ["publisher"] = new Dictionary<string, string> { ["@id"] = site.Url + "/#organization" },
            },
        },
    });

    private static string BreadcrumbData(SiteOptions site, string path, string title)
    {
        if (path == "/")
        {
            return string.Empty;
        }
        var trail = new List<(string Path, string Name)> { ("/", "CppPilot") };
        if (path.StartsWith("/errors/", StringComparison.Ordinal))
        {
            trail.Add(("/errors", "MSVC build errors"));
            title = path["/errors/".Length..].ToUpperInvariant();
        }
        else if (path.StartsWith("/guides/", StringComparison.Ordinal))
        {
            trail.Add(("/guides", "How-to guides"));
            title = TitleOf(path);
        }
        else if (path.StartsWith("/features/", StringComparison.Ordinal))
        {
            trail.Add(("/features", "Features"));
            title = TitleOf(path);
        }
        trail.Add((path, title));
        return JsonLd(new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "BreadcrumbList",
            ["itemListElement"] = trail.Select((item, index) => new Dictionary<string, object>
            {
                ["@type"] = "ListItem",
                ["position"] = index + 1,
                ["name"] = item.Name,
                ["item"] = site.Url + item.Path,
            }).ToArray(),
        });
    }

    private static string ArticleData(SiteOptions site, string path, string headline, string description) =>
        JsonLd(new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "TechArticle",
            ["@id"] = site.Url + path + "#article",
            ["headline"] = headline,
            ["description"] = description,
            ["url"] = site.Url + path,
            ["mainEntityOfPage"] = new Dictionary<string, string> { ["@type"] = "WebPage", ["@id"] = site.Url + path },
            ["inLanguage"] = "en",
            ["dateModified"] = ContentDate(path),
            ["author"] = Publisher(site),
            ["publisher"] = Publisher(site),
            ["about"] = "Microsoft Visual C++ (MSVC)",
        });

    private static string ArticleByline(string path = "/errors") => "<p class=\"article-byline\">By CppPilot <span aria-hidden=\"true\">&middot;</span> Updated <time datetime=\""
        + ContentDate(path) + "\">" + DateOnly.ParseExact(ContentDate(path), "yyyy-MM-dd", CultureInfo.InvariantCulture)
            .ToString("d MMMM yyyy", CultureInfo.InvariantCulture) + "</time></p>";
}
