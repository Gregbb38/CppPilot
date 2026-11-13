namespace CppPilot.Cloud;

public static partial class SitePages
{
    private sealed record ExternalDocument(string Title, string Url, string Description, string Area, string Project, string Aliases);
    private static readonly ExternalDocument[] ExternalDocumentation =
    [
        new("CMake Presets in Visual Studio", "https://learn.microsoft.com/en-us/cpp/build/cmake-presets-vs",
            "Microsoft's configuration guide for CMakePresets.json, configure presets, build presets, and Visual Studio integration.", "cmake", "cmake", "cmake configure preset build preset ninja CMakeSettings"),
        new("CMake projects in Visual Studio", "https://learn.microsoft.com/en-us/cpp/build/cmake-projects-in-visual-studio",
            "Microsoft's reference for opening, configuring, building, and debugging a folder-based CMake workspace.", "cmake", "cmake", "cmake open folder no solution workspace configure build target"),
        new("Troubleshoot breakpoints in Visual Studio", "https://learn.microsoft.com/en-us/visualstudio/debugger/troubleshooting-breakpoints",
            "Microsoft's checks for unbound breakpoints, missing symbols, unloaded modules, and source files that do not match the build.", "debugging", "both", "breakpoint not hit hollow breakpoint breakpoint ignored point arret non atteint symbols pdb"),
        new("MSVC runtime library options: /MD and /MT", "https://learn.microsoft.com/en-us/cpp/build/reference/md-mt-ld-use-run-time-library",
            "Microsoft's reference for selecting the dynamic or static C runtime, with the corresponding Debug variants.", "configuration", "both", "runtime library mismatch MD MT MDd MTd static dynamic CRT LNK2038"),
        new("MSVC binary compatibility and its restrictions", "https://learn.microsoft.com/en-us/cpp/porting/binary-compat-2015-2017",
            "Microsoft's compatibility rules for the linker, Redistributable, and objects built with /GL or /LTCG.", "dependencies", "both", "binary compatibility ABI C1047 GL LTCG upgrade migrate linker toolset"),
        new("C++ Build Insights", "https://learn.microsoft.com/en-us/cpp/build-insights/get-started-with-cpp-build-insights",
            "Microsoft's tools and tutorials for investigating build bottlenecks, parallelism, and repeated header parsing.", "performance", "both", "slow build build slow long compilation compilation lente build lent vcperf timing"),
    ];

    private sealed record DocumentationArea(string Key, string Title, string Description, string Icon, (string Path, string Title)[] Links);
    private static readonly DocumentationArea[] DocumentationAreas =
    [
        new("compilation", "Compilation and linking", "Understand the diagnostic, locate its cause, and check a focused correction.", "/features/fix-build-errors",
            [("/errors", "Browse all MSVC diagnostics"), ("/errors/lnk2019", "LNK2019: unresolved external symbol"), ("/errors/c2065", "C2065: undeclared identifier")]),
        new("configuration", "Project configuration", "Inspect effective settings, inherited properties, toolsets, and runtime choices.", "/features/project-analysis",
            [("/guides/upgrade-cpp-project", "Upgrade an older Visual Studio project"), ("/errors/msb8020", "Resolve a missing platform toolset"), ("/errors/lnk2038", "Investigate a runtime mismatch")]),
        new("dependencies", "Libraries and dependencies", "Connect headers, library inputs, architectures, and package configurations.", "/guides/vcpkg-visual-studio",
            [("/guides/vcpkg-visual-studio", "Use vcpkg with MSBuild"), ("/errors/c1083", "Find a missing header"), ("/errors/lnk1181", "Find a missing linker input")]),
        new("cmake", "CMake and presets", "Start from the project-system references, then use the MSVC diagnostic guides when the compiler reports an error.", "/guides/precompiled-headers",
            [("https://learn.microsoft.com/en-us/cpp/build/cmake-presets-vs", "Microsoft: configure and build with presets"),
             ("https://learn.microsoft.com/en-us/cpp/build/cmake-projects-in-visual-studio", "Microsoft: CMake projects in Visual Studio"),
             ("/errors/c1083", "MSVC include-file diagnostics")]),
        new("debugging", "Debugging and dumps", "Work from the exception, matching symbols, call stack, and paused program state.", "/guides/analyze-crash-dump",
            [("/guides/analyze-crash-dump", "Create and analyze a native crash dump"),
             ("https://learn.microsoft.com/en-us/visualstudio/debugger/troubleshooting-breakpoints", "Microsoft: troubleshoot breakpoints"),
             ("/features/debugging", "Use CppPilot's debugger integration")]),
        new("performance", "Build performance", "Measure the expensive stage before changing parallelism, headers, or link options.", "/guides/speed-up-cpp-builds",
            [("/guides/speed-up-cpp-builds", "Measure and improve C++ build time"), ("/guides/precompiled-headers", "Configure a precompiled header"),
             ("https://learn.microsoft.com/en-us/cpp/build-insights/get-started-with-cpp-build-insights", "Microsoft: C++ Build Insights")]),
    ];

    private static string DocumentationAreaCards(bool compact = false) => "<div class=\"documentation-areas" + (compact ? " compact" : string.Empty) + "\">"
        + string.Concat(DocumentationAreas.Select(area => "<section class=\"documentation-area\" id=\"" + area.Key + "\"><div class=\"area-heading\"><span class=\"area-icon\">"
            + TopicIcon(area.Icon) + "</span><h2>" + Encode(area.Title) + "</h2></div><p>" + Encode(area.Description) + "</p><ul>"
            + string.Concat(area.Links.Select(link => "<li><a href=\"" + Encode(link.Path) + "\">" + Encode(link.Title)
                + (link.Path.StartsWith("https://", StringComparison.Ordinal) ? " <span class=\"external-reference\">External reference &nearr;</span>" : string.Empty) + "</a></li>"))
            + "</ul><a class=\"area-search\" href=\"/search?area=" + area.Key + "\">Search this topic <span aria-hidden=\"true\">&rarr;</span></a></section>")) + "</div>";

    private static string SearchSuggestions() => """
        <div class="search-suggestions"><span>Start with a symptom</span>
        <a href="/search?q=LNK2019">LNK2019</a><a href="/search?q=breakpoint%20not%20hit">Breakpoint not hit</a>
        <a href="/search?q=slow%20build">Slow build</a><a href="/search?q=runtime%20library">Runtime mismatch</a>
        <a href="/search?q=crash%20dump">Crash dump</a><a href="/search?q=CMake%20presets">CMake presets</a></div>
        """;

    public static IResult Documentation(SiteOptions site) => Page("C++ and MSVC documentation for Visual Studio",
        "Find MSVC error explanations, worked examples, and Visual Studio C++ guides for builds, project configuration, dependencies, CMake, debugging, and performance.",
        "/docs", site, $$"""
        <div class="documentation-page">
          <section class="error-hero"><p class="error-eyebrow">C++ / MSVC / Visual Studio</p>
            <h1>A practical reference for your C++ workspace</h1>
            <p class="lead">Understand a diagnostic, inspect a configuration, or follow a debugging workflow.
            The documentation is available independently of the CppPilot extension.</p>
            {{SearchForm()}}
            <p class="error-meta">{{Guides.Length}} error guides <span aria-hidden="true">/</span> {{Guides.Sum(guide => guide.Causes.Length)}} diagnostic examples
            <span aria-hidden="true">/</span> {{HowTos.Length}} practical guides</p>
          </section>
          {{SearchSuggestions()}}
          <section class="documentation-intro"><p class="error-eyebrow">Browse by task</p><h2>Six ways into the documentation</h2>
          <p>MSBuild property pages and CMake presets describe different project systems. Each guide states its scope; external references are identified explicitly.</p></section>
          {{DocumentationAreaCards()}}
          <section class="documentation-standards"><div><p class="error-eyebrow">Reading a guide</p><h2>Context before a correction</h2>
            <p>Technical guides identify the build context, explain focused examples, and link to official documentation.
            Check the applicable configuration and language standard before applying a change.</p></div>
            <div><p class="error-eyebrow">Using the extension</p><h2>CppPilot in Visual Studio</h2>
            <p>Connect your own Codex or Claude account, or optional CppPilot Cloud access. The documentation remains available whichever setup you use.</p>
            <a href="/get-started">Set up the extension &rarr;</a></div>
          </section>
        </div>
        """);

    private static string HomeDocumentation() => $$"""
        <section class="home-documentation"><div class="documentation-intro"><p class="error-eyebrow">Explore the reference</p>
          <h2>Start with the problem in front of you</h2><p>Browse {{Guides.Length}} diagnostic guides and practical C++ workflows, with worked examples and official references.</p></div>
          <div class="home-documentation-links">{{string.Concat(DocumentationAreas.Select(area => "<a href=\"/docs#" + area.Key + "\"><span class=\"area-icon\">" + TopicIcon(area.Icon) + "</span><span>" + Encode(area.Title) + "</span><span aria-hidden=\"true\">&rarr;</span></a>"))}}</div>
          <p><a href="/docs">Browse all documentation &rarr;</a></p>
        </section>
        """;
}
