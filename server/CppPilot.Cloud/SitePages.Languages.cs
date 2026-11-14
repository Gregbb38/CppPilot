using Microsoft.AspNetCore.WebUtilities;

namespace CppPilot.Cloud;

public static partial class SitePages
{
    public sealed record WebsiteLanguage(string Code, string Name, string Culture, string OpenGraphLocale);
    public static IReadOnlyList<WebsiteLanguage> Languages { get; } = Array.AsReadOnly(new[]
    {
        new WebsiteLanguage("en", "English", "en-US", "en_US"),
        new WebsiteLanguage("fr", "Français", "fr-FR", "fr_FR"),
        new WebsiteLanguage("de", "Deutsch", "de-DE", "de_DE"),
        new WebsiteLanguage("it", "Italiano", "it-IT", "it_IT"),
        new WebsiteLanguage("es", "Español", "es-ES", "es_ES"),
    });

    public static string PathLanguage(string path) => Languages.FirstOrDefault(language => language.Code != "en"
        && (path == "/" + language.Code || path.StartsWith("/" + language.Code + "/", StringComparison.Ordinal)))?.Code ?? "en";

    public static string EnglishPath(string path)
    {
        var language = PathLanguage(path);
        return language == "en" ? path : path.Length <= 4 ? "/" : path[3..];
    }

    public static string LanguagePath(string path, string language) => language == "en" ? path
        : path == "/" ? "/" + language + "/" : "/" + language + path;
    public static string FrenchPath(string path) => LanguagePath(path, "fr");
    public static string FrenchLink(string link) => LanguageLink(link, "fr");

    public static string LanguageLink(string link, string language)
    {
        if (!link.StartsWith("/", StringComparison.Ordinal) || link.StartsWith("//", StringComparison.Ordinal)) return link;
        var end = link.IndexOfAny(['?', '#']);
        var path = end >= 0 ? link[..end] : link;
        var source = EnglishPath(path);
        return IsPublicPage(source) || source == "/search" ? LanguagePath(source, language)
            + (end >= 0 ? link[end..] : string.Empty) : link;
    }

    private static string LanguageLinks(SiteOptions site, string path) =>
        "<nav class=\"language-switch\" aria-label=\"Language\">" + string.Concat(Languages.Select(language =>
            "<a data-language-link=\"true\" lang=\"" + language.Code + "\" hreflang=\"" + language.Code + "\" href=\""
            + Encode(LanguagePath(path, language.Code) + site.RequestQuery) + "\""
            + (site.Language == language.Code ? " aria-current=\"true\"" : string.Empty) + ">" + language.Name + "</a>")) + "</nav>";

    public static IResult RenderPublicPage(SiteOptions source, string path, string query = "")
    {
        var language = PathLanguage(path);
        path = EnglishPath(path);
        var site = source.ForLanguage(language, query);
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
