namespace CppPilot.Cloud;

public static partial class SitePages
{
    private sealed record ReferenceLink(string Title, string Url);

    private static string DiagnosticReference(string code)
    {
        const string cpp = "https://learn.microsoft.com/en-us/cpp/error-messages/";
        if (code.StartsWith("MSB", StringComparison.Ordinal))
        {
            return "https://learn.microsoft.com/en-us/visualstudio/msbuild/errors/" + code.ToLowerInvariant();
        }
        if (code.StartsWith("LNK", StringComparison.Ordinal))
        {
            return cpp + "tool-errors/linker-tools-" + (code == "LNK4098" ? "warning-" : "error-") + code.ToLowerInvariant();
        }
        return cpp + "compiler-" + (code switch
        {
            "C1004" or "C1010" or "C1083" => "errors-1/fatal-error-" + code.ToLowerInvariant(),
            "C4430" => "warnings/compiler-warning-c4430",
            "C2512" or "C2664" or "C3861" => "errors-2/compiler-error-" + code.ToLowerInvariant(),
            "C4996" => "warnings/compiler-warning-level-3-c4996",
            "C4244" => "warnings/compiler-warning-level-2-c4244",
            "C4267" => "warnings/compiler-warning-level-3-c4267",
            _ => "errors-1/compiler-error-" + code.ToLowerInvariant(),
        });
    }

    private static ReferenceLink[] ReferenceSources(string path) => path == "/errors/lnk2001"
        ? [new("Microsoft: LNK2001 diagnostic reference", DiagnosticReference("LNK2001")),
           new("Microsoft: pure virtual destructors", "https://learn.microsoft.com/en-us/cpp/cpp/abstract-classes-cpp")]
        : path.StartsWith("/errors/", StringComparison.Ordinal)
        ? [new("Microsoft: " + path["/errors/".Length..].ToUpperInvariant() + " diagnostic reference", DiagnosticReference(path["/errors/".Length..].ToUpperInvariant()))]
        : path switch
        {
            "/guides/speed-up-cpp-builds" =>
            [
                new("Microsoft: C++ Build Insights", "https://learn.microsoft.com/en-us/cpp/build-insights/get-started-with-cpp-build-insights"),
                new("Microsoft: /MP parallel compilation", "https://learn.microsoft.com/en-us/cpp/build/reference/mp-build-with-multiple-processes"),
            ],
            "/guides/precompiled-headers" =>
            [
                new("Microsoft: creating precompiled headers", "https://learn.microsoft.com/en-us/cpp/build/creating-precompiled-header-files"),
                new("Microsoft: /Yu use precompiled header", "https://learn.microsoft.com/en-us/cpp/build/reference/yu-use-precompiled-header-file"),
            ],
            "/guides/vcpkg-visual-studio" =>
            [
                new("Microsoft: vcpkg with MSBuild", "https://learn.microsoft.com/en-us/vcpkg/get_started/get-started-msbuild"),
                new("Microsoft: vcpkg triplets", "https://learn.microsoft.com/en-us/vcpkg/users/triplets"),
            ],
            "/guides/upgrade-cpp-project" =>
            [
                new("Microsoft: MSVC binary-compatibility restrictions", "https://learn.microsoft.com/en-us/cpp/porting/binary-compat-2015-2017"),
                new("Microsoft: porting and upgrading C++ projects", "https://learn.microsoft.com/en-us/cpp/porting/visual-cpp-porting-and-upgrading-guide"),
            ],
            "/guides/analyze-crash-dump" =>
            [
                new("Microsoft: using dump files in Visual Studio", "https://learn.microsoft.com/en-us/visualstudio/debugger/using-dump-files"),
                new("Microsoft: collecting user-mode dumps", "https://learn.microsoft.com/en-us/windows/win32/wer/collecting-user-mode-dumps"),
            ],
            _ => [],
        };

    // Compiler and linker concepts can apply to either project system. Property-page instructions
    // in these articles are explicitly identified as MSBuild instructions in the context panel.
    private static string ProjectScope(string path) => path.StartsWith("/errors/msb", StringComparison.Ordinal)
        || path is "/guides/speed-up-cpp-builds" or "/guides/precompiled-headers" or "/guides/vcpkg-visual-studio"
            or "/guides/upgrade-cpp-project" or "/features/project-analysis" ? "msbuild" : "both";

    private static string ReferenceContext(string path)
    {
        var context = ProjectScope(path) == "msbuild"
            ? "Visual Studio MSBuild C++ projects (.vcxproj)"
            : "MSVC on Windows; code and debugger concepts apply to MSBuild and CMake";
        return "<div class=\"reference-context\"><div><span>Applies to</span><strong>" + Encode(context)
            + "</strong></div><div><span>Examples</span><strong>Focused excerpts; required context is stated alongside each example</strong></div></div>"
            + "<p class=\"reference-scope-note\">Visual Studio property-page paths describe MSBuild projects. For CMake, configure the corresponding target or preset. "
            + "Menu names can vary by Visual Studio version; use the cited reference for your toolset.</p>";
    }

    private static string SourceNotes(string path)
    {
        var sources = ReferenceSources(path);
        if (sources.Length == 0)
        {
            return string.Empty;
        }
        return "<section class=\"reference-sources\"><p class=\"error-eyebrow\">Sources and scope</p><h2>Official references</h2><ul>"
            + string.Concat(sources.Select(source => "<li><a href=\"" + Encode(source.Url) + "\">" + Encode(source.Title) + "</a></li>"))
            + "</ul><p>These links document the compiler, build system, or debugger behavior discussed here. "
            + "Use the version selector on Microsoft Learn for your toolset. Example blocks are focused excerpts; required headers and build settings are stated alongside them.</p></section>";
    }
}
