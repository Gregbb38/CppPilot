using Microsoft.AspNetCore.WebUtilities;

namespace CppPilot.Cloud;

public static partial class SitePages
{
    public static string EnglishPath(string path) => path is "/fr" or "/fr/" ? "/"
        : path.StartsWith("/fr/", StringComparison.Ordinal) ? path[3..] : path;

    public static string FrenchPath(string path) => path == "/" ? "/fr/" : "/fr" + path;

    public static string FrenchLink(string link)
    {
        if (!link.StartsWith("/", StringComparison.Ordinal) || link.StartsWith("//", StringComparison.Ordinal)) return link;
        var end = link.IndexOfAny(['?', '#']);
        var path = end >= 0 ? link[..end] : link;
        if (path.StartsWith("/fr/", StringComparison.Ordinal)) return link;
        return IsPublicPage(path) || path == "/search" ? FrenchPath(path) + (end >= 0 ? link[end..] : string.Empty) : link;
    }

    private static string LanguageLinks(SiteOptions site, string path) =>
        "<nav class=\"language-switch\" aria-label=\"Language\"><a data-language-link=\"true\" lang=\"en\" hreflang=\"en\" href=\""
        + Encode(path + site.RequestQuery) + "\"" + (site.Language == "en" ? " aria-current=\"true\"" : string.Empty) + ">English</a>"
        + "<a data-language-link=\"true\" lang=\"fr\" hreflang=\"fr\" href=\"" + Encode(FrenchPath(path) + site.RequestQuery)
        + "\"" + (site.Language == "fr" ? " aria-current=\"true\"" : string.Empty) + ">Français</a></nav>";

    public static IResult RenderPublicPage(SiteOptions source, string path, string query = "")
    {
        var french = path is "/fr" or "/fr/" || path.StartsWith("/fr/", StringComparison.Ordinal);
        path = EnglishPath(path);
        var site = source.ForLanguage(french ? "fr" : "en", query);
        var parameters = QueryHelpers.ParseQuery(query);
        string Parameter(string name) => parameters.TryGetValue(name, out var value) ? value.ToString() : string.Empty;
        return path switch
        {
            "/" => Home(site), "/docs" => Documentation(site), "/features" => FeatureIndex(site), "/guides" => HowToIndex(site),
            "/errors" => Errors(site), "/get-started" => GetStarted(site), "/pricing" => Pricing(site), "/terms" => Terms(site),
            "/refunds" => Refunds(site), "/privacy" => Privacy(site),
            "/search" => Search(site, Parameter("q"), Parameter("kind"), Parameter("project"), Parameter("area"),
                int.TryParse(Parameter("page"), out var page) ? page : 1),
            _ when path.StartsWith("/errors/", StringComparison.Ordinal) => Error(site, path["/errors/".Length..]),
            _ when path.StartsWith("/guides/", StringComparison.Ordinal) || path.StartsWith("/features/", StringComparison.Ordinal) => TopicPage(site, path),
            _ => Results.NotFound(),
        };
    }
}
