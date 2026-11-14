using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CppPilot.Cloud;

public static partial class SitePages
{
    private sealed record DocumentationEntry(string Path, string Title, string Description, string Kind, string Project,
        string[] Areas, string Text, string Aliases);
    private sealed record SearchHit(DocumentationEntry Entry, int Score);

    private static readonly (string Value, string Label)[] SearchKinds =
        [("error", "Error guides"), ("guide", "How-to guides"), ("example", "Examples and diagrams"), ("feature", "CppPilot features"), ("reference", "Official references")];
    private static readonly (string Value, string Label)[] SearchProjects = [("msbuild", "MSBuild (.vcxproj)"), ("cmake", "CMake")];
    private static readonly (string Value, string Label)[] SearchAreas =
        [("compilation", "Compilation and linking"), ("configuration", "Project configuration"), ("dependencies", "Libraries and dependencies"),
         ("cmake", "CMake and presets"), ("debugging", "Debugging and dumps"), ("performance", "Build performance")];

    private static readonly Lazy<DocumentationEntry[]> DocumentationCatalog = new(BuildDocumentationCatalog);
    private static readonly IReadOnlyDictionary<string, Lazy<Dictionary<string, (string Title, string Text)>>> LocalizedSearchFields = Languages
        .Where(language => language.Code != "en").ToDictionary(language => language.Code, language => new Lazy<Dictionary<string, (string Title, string Text)>>(() =>
        {
            var site = new SiteOptions().ForLanguage(language.Code);
            return DocumentationCatalog.Value.ToDictionary(entry => entry.Path,
                entry => (NormalizeSearch(WebsiteTranslations.Text(entry.Title, site)), NormalizeSearch(LocalizedDescription(entry, site))), StringComparer.Ordinal);
        }));
    private static readonly Regex PlainTags = new("<[^>]+>", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SearchWords = new(@"[\p{L}\p{N}_+]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex DiagnosticCodes = new(@"\b(?:LNK|MSB|C)\d{4}\b", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly HashSet<string> SearchStopWords = new(StringComparer.Ordinal)
        { "the", "a", "an", "is", "in", "of", "for", "to", "with", "how", "my", "i", "and", "not", "does", "why", "on", "it", "this",
          "de", "le", "la", "les", "un", "une", "des", "du", "est", "pas", "mon", "ma",
          "der", "die", "das", "ein", "eine", "einen", "und", "mit", "wie", "nicht", "mein", "meine", "im", "auf", "zu", "fur", "von", "ist",
          "come", "per", "con", "il", "lo", "gli", "uno", "non", "nel", "nella",
          "como", "por", "para", "mi", "mis", "el", "al", "los", "las", "que", "una", "del" };

    public static IEnumerable<string> TranslationTextSources() => DocumentationCatalog.Value.SelectMany(entry => entry.Kind == "example" ? new[] { entry.Title } : new[] { entry.Title, entry.Description })
        .Concat(SearchKinds.Select(kind => kind.Label)).Concat(["MSBuild", "MSBuild + CMake", "CMake", "External"]).Distinct(StringComparer.Ordinal);

    private static string LocalizedDescription(DocumentationEntry entry, SiteOptions site) => entry.Kind == "example"
        ? PlainText(WebsiteTranslations.Html("<div>" + entry.Description + "</div>", site)) : WebsiteTranslations.Text(entry.Description, site);

    private static string PlainText(string html) => WebUtility.HtmlDecode(PlainTags.Replace(html, " "));

    private static string NormalizeSearch(string text)
    {
        var normalized = new StringBuilder();
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                normalized.Append(char.ToLowerInvariant(character));
            }
        }
        return string.Join(' ', SearchWords.Matches(normalized.ToString()).Select(match => match.Value));
    }

    private static string ShortDescription(string text, int length = 240)
    {
        var plain = Regex.Replace(PlainText(text), @"\s+", " ").Trim();
        if (plain.Length <= length)
        {
            return plain;
        }
        var end = plain.LastIndexOf(' ', length);
        return plain[..(end > 0 ? end : length)] + "…";
    }

    private static string[] ErrorAreas(string code) => code switch
    {
        "LNK2038" or "LNK4098" or "LNK1112" => ["compilation", "configuration", "dependencies"],
        "LNK2019" or "LNK2001" or "LNK1104" or "LNK1181" or "C1083" => ["compilation", "dependencies"],
        "MSB8020" or "MSB8036" or "C1010" => ["compilation", "configuration"],
        _ => ["compilation"],
    };

    private static (string[] Areas, string Aliases) TopicSearchTerms(string path) => path switch
    {
        "/guides/speed-up-cpp-builds" => (["performance"], "slow build build slow long compilation build takes forever compilation lente build lent parallel compilation"),
        "/guides/precompiled-headers" => (["performance", "compilation"], "pch precompiled header stdafx repeated headers"),
        "/guides/vcpkg-visual-studio" => (["dependencies"], "install library add package external dependency bibliotheque dependance manifest triplet"),
        "/guides/upgrade-cpp-project" => (["configuration"], "upgrade migrate migration old project newer visual studio binary compatibility ABI GL LTCG C1047"),
        "/guides/analyze-crash-dump" => (["debugging"], "crash dump dmp pdb symbols symbol call stack access violation null pointer plantage"),
        "/features/debugging" => (["debugging"], "breakpoint not hit breakpoint ignored hollow breakpoint point arret non atteint deadlock hang thread lock variables debugger"),
        "/features/crash-analysis" => (["debugging"], "crash access violation null pointer plantage dump exception"),
        "/features/project-analysis" => (["configuration"], "props inherited settings runtime mismatch shared intermediate directory configuration projet"),
        "/features/fix-build-errors" => (["compilation"], "compiler error build failed warning correction erreur compilation"),
        _ => ([], "review git changes code review revue git"),
    };

    private static DocumentationEntry[] BuildDocumentationCatalog()
    {
        var entries = new List<DocumentationEntry>();
        foreach (var guide in Guides)
        {
            var text = guide.Message + " " + PlainText(guide.Intro) + " "
                + string.Join(' ', guide.Causes.Select(cause => PlainText(cause.Cause + " " + cause.Fix)));
            entries.Add(new(guide.Path, guide.Code + ": " + guide.Title, guide.Description, "error", ProjectScope(guide.Path),
                ErrorAreas(guide.Code), NormalizeSearch(text), NormalizeSearch(guide.Code + " " + guide.Title)));
            for (var index = 0; index < guide.Causes.Length; index++)
            {
                var cause = guide.Causes[index];
                var example = ErrorExamples[guide.Code][index];
                entries.Add(new(guide.Path + "#cause-" + (index + 1).ToString(CultureInfo.InvariantCulture),
                    guide.Code + ": " + PlainText(cause.Cause), cause.Fix, "example", ProjectScope(guide.Path), ErrorAreas(guide.Code),
                    NormalizeSearch(PlainText(cause.Fix) + " " + example.Before + " " + example.After + " " + example.Caption), NormalizeSearch(guide.Code)));
            }
        }
        foreach (var topic in Topics)
        {
            var (areas, aliases) = TopicSearchTerms(topic.Path);
            var text = topic.Lead + " " + string.Join(' ', topic.Sections.Select(section => section.Heading + " " + PlainText(section.Html)));
            entries.Add(new(topic.Path, topic.Title, topic.Description, topic.IsGuide ? "guide" : "feature", ProjectScope(topic.Path),
                areas, NormalizeSearch(PlainText(text)), NormalizeSearch(aliases)));
            for (var index = 0; index < topic.Sections.Length; index++)
            {
                var illustration = TopicSectionIllustration(topic.Path, index);
                if (illustration.Length == 0) continue;
                var section = topic.Sections[index];
                entries.Add(new(topic.Path + "#section-" + (index + 1).ToString(CultureInfo.InvariantCulture), topic.Title + ": " + section.Heading,
                    section.Html, "example", ProjectScope(topic.Path), areas, NormalizeSearch(PlainText(illustration) + " " + PlainText(section.Html)), NormalizeSearch(aliases)));
            }
        }
        entries.AddRange(ExternalDocumentation.Select(item => new DocumentationEntry(item.Url, item.Title, item.Description, "reference", item.Project,
            [item.Area], NormalizeSearch(item.Title + " " + item.Description), NormalizeSearch(item.Aliases))));
        return entries.ToArray();
    }

    private static SearchHit[] FindDocumentation(string query, string kind, string project, string area, string language = "en")
    {
        var normalized = NormalizeSearch(query);
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= 2 && !SearchStopWords.Contains(word))
            .Distinct(StringComparer.Ordinal).Take(40).ToArray();
        var codes = DiagnosticCodes.Matches(query).Select(match => match.Value.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToArray();
        var phrases = new[] { "breakpoint not hit", "hollow breakpoint", "slow build", "build slow", "long compilation", "access violation", "point arret", "build lent", "compilation lente" }
            .Where(phrase => normalized.Contains(phrase, StringComparison.Ordinal)).ToArray();
        return DocumentationCatalog.Value
            .Where(entry => (kind.Length == 0 || entry.Kind == kind) && (project.Length == 0 || entry.Project == "both" || entry.Project == project)
                && (area.Length == 0 || entry.Areas.Contains(area, StringComparer.Ordinal)))
            .Select(entry =>
            {
                var title = NormalizeSearch(entry.Title) + (language != "en" ? " " + LocalizedSearchFields[language].Value[entry.Path].Title : string.Empty);
                var searchable = title + " " + entry.Text + " " + entry.Aliases + (language != "en" ? " " + LocalizedSearchFields[language].Value[entry.Path].Text : string.Empty);
                var score = 0;
                if (normalized.Length > 0)
                {
                    var codeNames = " " + title + " " + entry.Aliases + " ";
                    var codeMatch = codes.Any(code => codeNames.Contains(" " + code + " ", StringComparison.Ordinal));
                    if (codes.Length > 0 && !codeMatch)
                    {
                        return new SearchHit(entry, 0);
                    }
                    score += codeMatch ? (entry.Kind == "error" ? 1200 : 400) : 0;
                    var matches = words.Count(word => searchable.Contains(word, StringComparison.Ordinal));
                    var required = codes.Length > 0 ? 0 : Math.Min(2, words.Length);
                    if (words.Length == 0 || matches < required)
                    {
                        return new SearchHit(entry, 0);
                    }
                    score += matches * 6 + words.Count(word => title.Contains(word, StringComparison.Ordinal)) * 18;
                    if (title.Contains(normalized, StringComparison.Ordinal)) score += 120;
                    if (entry.Aliases.Contains(normalized, StringComparison.Ordinal)) score += 90;
                    score += phrases.Count(phrase => entry.Aliases.Contains(phrase, StringComparison.Ordinal)) * 100;
                    score += entry.Kind == "guide" ? 15 : entry.Kind == "error" ? 8 : entry.Kind == "feature" ? 5 : 0;
                }
                else
                {
                    score = entry.Kind == "guide" ? 30 : entry.Kind == "error" ? 20 : 10;
                }
                return new SearchHit(entry, score);
            })
            .Where(hit => hit.Score > 0).OrderByDescending(hit => hit.Score)
            .ThenBy(hit => hit.Entry.Kind == "example" ? 1 : 0).ThenBy(hit => hit.Entry.Title, StringComparer.Ordinal).ToArray();
    }

    private static string SearchForm(string query = "", string kind = "", string project = "", string area = "", bool filters = false)
    {
        string Select(string name, string label, (string Value, string Label)[] options, string selected) =>
            "<label>" + label + "<select name=\"" + name + "\"><option value=\"\">All</option>"
            + string.Concat(options.Select(option => "<option value=\"" + option.Value + "\"" + (option.Value == selected ? " selected" : string.Empty)
                + ">" + Encode(option.Label) + "</option>")) + "</select></label>";
        return "<form class=\"documentation-search\" method=\"get\" action=\"/search\" role=\"search\">"
            + "<label class=\"search-label\" for=\"documentation-query\">Search C++ and Visual Studio documentation</label>"
            + "<div class=\"search-input-row\"><input id=\"documentation-query\" name=\"q\" type=\"search\" maxlength=\"1000\" value=\"" + Encode(query)
            + "\" placeholder=\"LNK2019, breakpoint not hit, slow build…\"><button type=\"submit\">Search <span aria-hidden=\"true\">&rarr;</span></button></div>"
            + (filters ? "<div class=\"search-filters\">" + Select("kind", "Content", SearchKinds, kind) + Select("project", "Project", SearchProjects, project)
                + Select("area", "Topic", SearchAreas, area) + "</div>" : string.Empty) + "</form>";
    }

    public static IResult Search(SiteOptions site, string? query = null, string? kind = null, string? project = null, string? area = null, int page = 1)
    {
        query = (query ?? string.Empty).Trim();
        if (query.Length > 1000)
        {
            query = query[..1000];
            if (char.IsHighSurrogate(query[^1])) query = query[..^1];
        }
        kind = SearchKinds.Any(option => option.Value == kind) ? kind! : string.Empty;
        project = SearchProjects.Any(option => option.Value == project) ? project! : string.Empty;
        area = SearchAreas.Any(option => option.Value == area) ? area! : string.Empty;
        var hits = FindDocumentation(query, kind, project, area, site.Language);
        const int pageSize = 20;
        var pages = Math.Max(1, (hits.Length + pageSize - 1) / pageSize);
        page = Math.Clamp(page, 1, pages);
        string PageLink(int number) => "/search?q=" + Uri.EscapeDataString(query) + "&amp;kind=" + kind + "&amp;project=" + project
            + "&amp;area=" + area + "&amp;page=" + number.ToString(CultureInfo.InvariantCulture);
        var resultHtml = string.Concat(hits.Skip((page - 1) * pageSize).Take(pageSize).Select(hit =>
            "<li class=\"search-result\"><div class=\"result-meta\"><span>" + Encode(SearchKinds.Single(item => item.Value == hit.Entry.Kind).Label)
            + "</span><span>" + (hit.Entry.Project == "msbuild" ? "MSBuild" : hit.Entry.Project == "cmake" ? "CMake" : "MSBuild + CMake")
            + "</span>" + (hit.Entry.Kind == "reference" ? "<span>External</span>" : string.Empty) + "</div><h2><a href=\"" + Encode(hit.Entry.Path) + "\">"
            + Encode(site.Language != "en" ? WebsiteTranslations.Text(hit.Entry.Title, site) : hit.Entry.Title) + "</a></h2><p>"
            + Encode(ShortDescription(site.Language != "en" ? LocalizedDescription(hit.Entry, site) : hit.Entry.Description)) + "</p></li>"));
        return Page("Search C++ and Visual Studio documentation", "Search error guides, worked examples, practical guides, and official references for C++ in Visual Studio.",
            "/search", site, $$"""
            <div class="documentation-page search-page"><section class="error-hero"><p class="error-eyebrow">C++ / Documentation search</p>
              <h1>Find the error. Find the next step.</h1><p class="lead">Search by diagnostic code, copied message, or symptom. Filter by content and project system.</p>
              {{SearchForm(query, kind, project, area, filters: true)}}
            </section>
            <div class="search-results-header"><p>{{hits.Length.ToString(CultureInfo.InvariantCulture)}} results{{(query.Length > 0 ? " for “<span data-user-content=\"true\">" + Encode(query) + "</span>”" : string.Empty)}}</p><a href="/docs">Browse documentation &rarr;</a></div>
            {{(hits.Length == 0 ? "<div class=\"search-empty\"><h2>No matching guide yet</h2><p>Try a diagnostic code such as <a href=\"/search?q=LNK2019\">LNK2019</a>, remove a filter, or use a shorter phrase. The documentation currently covers MSVC diagnostics and selected Visual Studio workflows.</p></div>" : "<ol class=\"search-results\">" + resultHtml + "</ol>")}}
            <nav class="search-pagination" aria-label="Search result pages">
              {{(page > 1 ? "<a rel=\"prev\" href=\"" + PageLink(page - 1) + "\">&larr; Previous</a>" : string.Empty)}}
              <span>Page {{page.ToString(CultureInfo.InvariantCulture)}} of {{pages.ToString(CultureInfo.InvariantCulture)}}</span>
              {{(page < pages ? "<a rel=\"next\" href=\"" + PageLink(page + 1) + "\">Next &rarr;</a>" : string.Empty)}}
            </nav></div>
            """, indexable: false);
    }
}
