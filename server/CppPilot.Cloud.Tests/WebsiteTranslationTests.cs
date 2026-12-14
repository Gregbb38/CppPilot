using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CppPilot.Cloud;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CppPilot.Cloud.Tests;

public class WebsiteTranslationTests
{
    [Fact]
    public void SearchEnginesIndexTheHomePagesTheEnglishPagesAndTheErrorGuidesOnYouTube()
    {
        var site = new SiteOptions();
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        XNamespace xhtml = "http://www.w3.org/1999/xhtml";
        var sitemap = XDocument.Parse(Assert.IsType<ContentHttpResult>(SitePages.Sitemap(site)).ResponseContent!);
        var listed = sitemap.Root!.Elements(ns + "url").Select(page => new Uri(page.Element(ns + "loc")!.Value).AbsolutePath).ToHashSet();
        foreach (var path in SitePages.PublicPaths)
        {
            foreach (var language in SitePages.Languages)
            {
                var localPath = SitePages.LanguagePath(path, language.Code);
                var indexed = SitePages.IsIndexed(path, language.Code);
                Assert.Equal(indexed, listed.Contains(localPath));
                var html = Render(site, localPath);
                Assert.Equal(!indexed, html.Contains("<meta name=\"robots\" content=\"noindex,follow\">", StringComparison.Ordinal));
                // Only the home pages, indexed in every language, point to each other.
                Assert.Equal(path == "/", html.Contains("<link rel=\"alternate\" hreflang=", StringComparison.Ordinal));
                if (path == "/")
                {
                    foreach (var alternate in SitePages.Languages)
                        Assert.Contains("<link rel=\"alternate\" hreflang=\"" + alternate.Code + "\" href=\"" + site.Url + SitePages.LanguagePath("/", alternate.Code) + "\">", html);
                    Assert.Contains("<link rel=\"alternate\" hreflang=\"x-default\" href=\"" + site.Url + "/\">", html);
                }
            }
        }
        Assert.True(SitePages.IsIndexed("/errors/c4996", "en"));
        Assert.False(SitePages.IsIndexed("/errors/lnk2038", "en")); // Filmed, but not on YouTube yet.
        Assert.False(SitePages.IsIndexed("/errors/msb6006", "en"));
        Assert.True(SitePages.IsIndexed("/guides/precompiled-headers", "en"));
        Assert.False(SitePages.IsIndexed("/fr/errors/c4996", "fr"));
        Assert.True(SitePages.IsIndexed("/fr/", "fr"));
        Assert.False(SitePages.IsIndexed("/fr/pricing", "fr"));
        var withAlternates = sitemap.Root!.Elements(ns + "url").Where(page => page.Elements(xhtml + "link").Any())
            .Select(page => new Uri(page.Element(ns + "loc")!.Value).AbsolutePath).Order().ToArray();
        Assert.Equal(new[] { "/", "/de/", "/es/", "/fr/", "/it/" }, withAlternates);
        Assert.All(sitemap.Root!.Elements(ns + "url").Where(page => page.Elements(xhtml + "link").Any()),
            page => Assert.Equal(SitePages.Languages.Count + 1, page.Elements(xhtml + "link").Count()));
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("de")]
    [InlineData("it")]
    [InlineData("es")]
    public void TechnicalTermsRetainTheirCppMeaning(string language)
    {
        var site = new SiteOptions();
        var enums = WebUtility.HtmlDecode(Render(site, "/" + language + "/errors/c2440"));
        Assert.Contains("scoped", enums, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("enum class", enums);
        var ownership = WebUtility.HtmlDecode(Render(site, "/" + language + "/errors/c2280"));
        Assert.Contains("move-only", ownership);
        var warnings = WebUtility.HtmlDecode(Render(site, "/" + language + "/features/fix-build-errors"));
        Assert.Contains("narrowing conversion", warnings);
        var virtuals = WebUtility.HtmlDecode(Render(site, "/" + language + "/errors/c2259"));
        Assert.DoesNotContain("invalidación", virtuals);
        var runtime = WebUtility.HtmlDecode(Render(site, "/" + language + "/errors/lnk2038"));
        Assert.DoesNotContain("invalida la configuración", runtime);
        Assert.DoesNotContain("invalidación", runtime);
    }

    private static string Render(SiteOptions site, string path, string query = "") =>
        Assert.IsType<ContentHttpResult>(SitePages.RenderPublicPage(site, path, query)).ResponseContent!;
    private static string Body(string html) => Regex.Match(html, "<body[^>]*>(.*)</body>", RegexOptions.Singleline).Groups[1].Value;
    private static string[] Code(string html) => Regex.Matches(html, "<pre\\b[^>]*>(.*?)</pre>", RegexOptions.Singleline)
        .Select(match => WebUtility.HtmlDecode(Regex.Replace(match.Groups[1].Value, "<[^>]+>", string.Empty))).ToArray();

    [Theory]
    [InlineData("Example Publisher", "fr")]
    [InlineData("CppPilot", "fr")]
    [InlineData("CppPilot", "de")]
    [InlineData("CppPilot", "it")]
    [InlineData("CppPilot", "es")]
    public void EveryPublicPageHasACompleteLocalizedBodyAndPreservesCode(string seller, string language)
    {
        var site = new SiteOptions { SellerName = seller, SellerAddress = "1 Example Street", ContactEmail = "contact@example.invalid", WebAnalyticsToken = "preview" };
        var paths = SitePages.PublicPaths.ToArray();
        Assert.Equal(56, paths.Length);
        foreach (var path in paths)
        {
            var english = Render(site, path);
            var missing = WebsiteTranslations.HtmlUnits(Body(english), site).Where(unit => !WebsiteTranslations.HasTranslation(unit, language));
            Assert.True(!missing.Any(), path + ": " + string.Join("\n", missing));
            foreach (Match value in Regex.Matches(english, "<title>(.*?)</title>|<meta (?:name|property)=\"(?:description|og:title|og:description|og:image:alt|twitter:title|twitter:description|twitter:image:alt)\" content=\"([^\"]*)\">"))
            {
                var text = WebUtility.HtmlDecode(value.Groups[1].Success ? value.Groups[1].Value : value.Groups[2].Value);
                foreach (var unit in WebsiteTranslations.TextUnits(text, site))
                    Assert.True(WebsiteTranslations.HasTranslation(unit, language), path + " metadata: " + unit);
            }
            var french = Render(site, SitePages.LanguagePath(path, language));
            var untranslated = WebsiteTranslations.HtmlUnits(Body(french), site)
                .Where(unit => WebsiteTranslations.CatalogFor(language).TryGetValue(unit, out var translation) && translation != unit);
            Assert.True(!untranslated.Any(), path + " still contains English: " + string.Join("\n", untranslated));
            Assert.Contains("<html lang=\"" + language + "\">", french);
            Assert.Contains("<link rel=\"canonical\" href=\"" + site.Url + SitePages.LanguagePath(path, language) + "\">", french);
            Assert.Equal(path != "/", french.Contains("<meta name=\"robots\" content=\"noindex,follow\">", StringComparison.Ordinal));
            Assert.Equal(Code(english), Code(french));
            Assert.DoesNotContain("i18n-protected", french);
            Assert.Contains("content=\"" + SitePages.Languages.Single(item => item.Code == language).OpenGraphLocale + "\"", french);
            foreach (Match script in Regex.Matches(french, "<script type=\"application/ld\\+json\">(.*?)</script>"))
            {
                using var document = System.Text.Json.JsonDocument.Parse(script.Groups[1].Value);
                if (document.RootElement.TryGetProperty("inLanguage", out var structuredLanguage)) Assert.Equal(language, structuredLanguage.GetString());
            }
            Assert.DoesNotMatch(@"\{\d+\}", Regex.Replace(Body(french), "<pre\\b[^>]*>.*?</pre>|<script\\b[^>]*>.*?</script>", string.Empty, RegexOptions.Singleline));
        }
        Assert.Equal("en", site.Language); // A request cannot change the shared options.
        foreach (var text in SitePages.TranslationTextSources())
            foreach (var unit in WebsiteTranslations.TextUnits(text, site))
                Assert.True(WebsiteTranslations.HasTranslation(unit, language), "Search field: " + unit);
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
        foreach (var language in SitePages.Languages.Where(item => item.Code != "en"))
        foreach (var (source, translated) in WebsiteTranslations.CatalogFor(language.Code))
            Assert.Equal(Regex.Matches(source, @"\{\d+\}").Select(match => match.Value).Order(),
                Regex.Matches(translated, @"\{\d+\}").Select(match => match.Value).Order());
    }

    [Fact]
    public void AdditionalCatalogsPreserveProductNamesAndTranslateParagraphs()
    {
        var brands = new[] { "CppPilot", "CppPilot Cloud", "Codex", "Claude", "OpenAI", "Anthropic", "Paddle", "Visual Studio", "MSBuild", "vcpkg", "CMake", "MSVC", "Pro" };
        foreach (var language in new[] { "fr", "de", "it", "es" })
        foreach (var (source, translation) in WebsiteTranslations.CatalogFor(language))
        {
            foreach (var brand in brands)
                Assert.True(!Regex.IsMatch(source, @"(?<!\w)" + Regex.Escape(brand) + @"(?!\w)")
                    || Regex.IsMatch(translation, @"(?<!\w)" + Regex.Escape(brand) + @"(?!\w)"),
                    language + " changed " + brand + ": " + source);
            if (source.Length > 85 && !source.Contains(" > ", StringComparison.Ordinal))
                Assert.NotEqual(source, translation);
        }
    }

    [Fact]
    public void CatalogsHaveNoLineBreaksInSingleLineUnits()
    {
        foreach (var language in SitePages.Languages.Where(item => item.Code != "en"))
        foreach (var (source, translation) in WebsiteTranslations.CatalogFor(language.Code))
            Assert.True(source.Contains('\n') || !translation.Contains('\n'), language.Code + ": " + source);
    }

    [Theory]
    [InlineData("de", "Veranstaltung|Zuschuss|Zulage|Einheimische|Anrufer|kaputt geht|Speicherauszug|Gehäuse|Seriennummer|Requisiten|Zusammenstellung|Rezension|Behauptung|Projekte und Lösungen|Mitglied|ungelöst|Kennung")]
    [InlineData("es", "vertedero|/Usa |Mercado de Visual Studio|[Tt]rillizo|accesorios|candado|fotograma|personas que llaman|cita de cierre|camino termina|vinculador|depurador falla|\\btú\\b|\\bTú\\b|la nube")]
    [InlineData("it", "Mercato di Visual Studio|custodia|maniglia|lucchetto|terzina|oggetti di scena|discaric|digitato|autorizzazioni e i limiti|Potete|vostro garante|caratteri piccoli|intelligenza artificiale")]
    public void AdditionalCatalogsAvoidReviewedMistranslations(string language, string forbidden)
    {
        foreach (var (source, translation) in WebsiteTranslations.CatalogFor(language))
            Assert.False(Regex.IsMatch(translation, forbidden), language + ": " + translation);
    }

    [Theory]
    [InlineData("fr", "Modifier", "Revoir avec CppPilot", "Paramètres du CLI IA")]
    [InlineData("de", "Ändern", "Mit CppPilot prüfen", "KI-CLI-Einstellungen")]
    [InlineData("it", "Modifica", "Rivedi con CppPilot", "Impostazioni CLI IA")]
    [InlineData("es", "Cambiar", "Revisar con CppPilot", "Configuración de CLI de IA")]
    public void CitedLabelsMatchTheExtensionAndTheIde(string language, string change, string review, string settings)
    {
        // Extension labels follow CppPilotLocalizer.cs; Visual Studio's own menus stay in English outside French.
        var expected = new Dictionary<string, string> { ["Change"] = change, ["Review with CppPilot"] = review, ["AI CLI Settings"] = settings };
        foreach (var (source, translation) in WebsiteTranslations.CatalogFor(language))
        foreach (Match slot in Regex.Matches(source, @"\{(\d+)\}([^{}]+)\{(\d+)\}"))
        {
            var text = slot.Groups[2].Value;
            if (expected.TryGetValue(text, out var label))
                Assert.Contains("{" + slot.Groups[1].Value + "}" + label + "{" + slot.Groups[3].Value + "}", translation);
            else if (language != "fr" && text.StartsWith("Linker > ", StringComparison.Ordinal))
                Assert.Contains(slot.Value, translation);
        }
    }

    [Theory]
    [InlineData("de", "Wenn der Debugger anhält")]
    [InlineData("it", "Quando il debugger si interrompe")]
    [InlineData("es", "Cuando el depurador se detiene")]
    public void CrashAnalysisDescribesAPausedDebugger(string language, string heading)
    {
        var html = WebUtility.HtmlDecode(Render(new SiteOptions(), "/" + language + "/features/crash-analysis"));
        Assert.Contains(heading, html);
        Assert.DoesNotContain("depurador falla", html);
        Assert.DoesNotContain("Behauptung", html);
    }

    [Fact]
    public void PricingAndReviewCopyPreserveTheIntendedMeaning()
    {
        var spanish = WebUtility.HtmlDecode(Render(new SiteOptions(), "/es/pricing"));
        Assert.Contains("ventana móvil de siete días", spanish);
        Assert.DoesNotContain("Profesional", spanish);
        var italian = WebUtility.HtmlDecode(Render(new SiteOptions(), "/it/"));
        Assert.Contains("prima di creare un commit", italian);
        Assert.DoesNotContain("L'interno", italian);
        Assert.DoesNotContain("impegnarti", italian);
        var english = WebUtility.HtmlDecode(Render(new SiteOptions(), "/errors/lnk2001"));
        Assert.Contains("pure virtual destructor also needs a definition", english);
        Assert.DoesNotContain("first virtual function is never defined has no virtual table", english);
    }

    [Theory]
    [InlineData("de", "Bibliothek", "Ergebnisse")]
    [InlineData("it", "libreria", "risultati")]
    [InlineData("es", "biblioteca", "resultados")]
    public void SearchUsesTheSelectedLanguage(string language, string query, string results)
    {
        var html = WebUtility.HtmlDecode(Render(new SiteOptions(), "/" + language + "/search", "?q=" + query + "&kind=example"));
        Assert.Contains("action=\"/" + language + "/search\"", html);
        Assert.Contains("/" + language + "/errors/", html);
        Assert.Contains(results, html, StringComparison.OrdinalIgnoreCase);
        foreach (var other in SitePages.Languages)
            Assert.Contains("href=\"" + SitePages.LanguagePath("/search", other.Code) + "?q=" + query + "&kind=example\"", html);
        Assert.Contains("noindex", html);
    }

    [Theory]
    [InlineData("/DE", "/de/")]
    [InlineData("/IT/Errors/LNK2019/", "/it/errors/lnk2019")]
    [InlineData("/es/guides/precompiled-headers/", "/es/guides/precompiled-headers")]
    [InlineData("/de/account", null)]
    [InlineData("/it/errors/c9999", null)]
    public void AdditionalLanguagesCanonicalizeOnlyKnownPages(string path, string? expected) =>
        Assert.Equal(expected, SitePages.CanonicalPublicPath(path));
}
