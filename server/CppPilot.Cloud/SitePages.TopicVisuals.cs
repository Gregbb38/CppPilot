using System.Text;

namespace CppPilot.Cloud;

public static partial class SitePages
{
    private sealed record Workflow(string Title, string Caption, (string Title, string Detail)[] Steps);

    private static readonly IReadOnlyDictionary<string, Workflow> TopicWorkflows = new Dictionary<string, Workflow>
    {
        ["/guides/speed-up-cpp-builds"] = new("Measure before changing settings", "Find the expensive build stage, change one setting, then measure the same build again.",
            [("Measure", "Build output / Build Insights"), ("Locate", "Compilation or linking?"), ("Change", "One relevant setting"), ("Compare", "Same build, same machine")]),
        ["/guides/precompiled-headers"] = new("Create once, reuse across source files", "The /Yc source creates a .pch file. Sources using /Yu reuse that file within the matching build configuration.",
            [("pch.h", "Stable, shared headers"), ("pch.cpp /Yc", "Creates the .pch file"), ("app.cpp /Yu", "Reuses the compiled headers")]),
        ["/guides/vcpkg-visual-studio"] = new("From a dependency to a linked program", "The manifest names the libraries; the triplet selects their architecture and runtime; MSBuild integrates the resulting files.",
            [("vcpkg.json", "Declare dependencies"), ("Triplet", "Choose architecture + runtime"), ("MSBuild", "Restore, compile, and link")]),
        ["/guides/upgrade-cpp-project"] = new("Upgrade in stages", "Keep a working baseline and test after each stage so a new failure can be traced to the change that introduced it.",
            [("Baseline", "Keep the previous build"), ("Retarget", "Installed toolset + SDK"), ("Rebuild", "Code and dependencies"), ("Test", "Check runtime behavior")]),
        ["/guides/analyze-crash-dump"] = new("Reconstruct the recorded crash", "The dump captures the program state. Matching symbols translate the recorded addresses into the source locations and variables you can inspect.",
            [("Capture", "Crash dump (.dmp)"), ("Match", "Symbols from that build (.pdb)"), ("Inspect", "Exception, stack, locals")]),
        ["/features/fix-build-errors"] = new("From a diagnostic to a checked correction", "An explanation does not change files. Request a fix, review the requested actions, then use the rebuild to check which diagnostics remain.",
            [("Read", "Diagnostic + project context"), ("Explain", "Likely cause"), ("Review", "Requested correction"), ("Rebuild", "Check the result")]),
        ["/features/code-review"] = new("Review changes before applying corrections", "A review produces findings with locations. Choose which findings to send back for correction; the initial review does not edit files.",
            [("Choose", "Changes, file, or branch"), ("Review", "Findings + locations"), ("Select", "Keep relevant findings"), ("Correct", "Review requested edits")]),
        ["/features/crash-analysis"] = new("Use debugger evidence to investigate a crash", "The AI receives a bounded debugger snapshot and proposes a likely cause. You decide whether to request a correction.",
            [("Capture", "Live break or crash dump"), ("Inspect", "Stack, arguments, locals"), ("Explain", "Evidence + likely cause"), ("Decide", "Request a fix if needed")]),
        ["/features/project-analysis"] = new("Read the effective project configuration", "CppPilot checks the settings Visual Studio actually evaluates, including inherited values, rather than only the text of the project file.",
            [("Read", "Solution + project files"), ("Evaluate", "Configuration + property sheets"), ("Report", "Property, file, and line")]),
        ["/features/debugging"] = new("An inspection loop while the debugger is paused", "With your own Codex or Claude account, inspect a paused frame, approve a requested debugger action, then examine the new state.",
            [("Pause", "Choose a relevant frame"), ("Ask", "Inspect a value or stack"), ("Approve", "Breakpoint or step request"), ("Inspect", "Read the next stopped state")]),
    };

    private static string IllustrateWorkflow(Workflow workflow)
    {
        var steps = new StringBuilder();
        for (var index = 0; index < workflow.Steps.Length; index++)
        {
            var step = workflow.Steps[index];
            steps.Append("<li><span class=\"workflow-number\" aria-hidden=\"true\">")
                .Append((index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0'))
                .Append("</span><strong>").Append(Encode(step.Title)).Append("</strong><span>")
                .Append(Encode(step.Detail)).Append("</span></li>");
        }
        return "<figure class=\"workflow-figure\"><figcaption><span class=\"error-eyebrow\">How it works</span><strong>"
            + Encode(workflow.Title) + "</strong></figcaption><ol class=\"workflow-diagram\">" + steps
            + "</ol><p class=\"workflow-caption\">" + Encode(workflow.Caption) + "</p></figure>";
    }

    private static string IllustratedCodePair(string leftTitle, string left, string rightTitle, string right, string caption, bool compare = true) =>
        "<figure class=\"error-example topic-example\"><div class=\"example-comparison\">"
        + "<div class=\"example-pane example-before\"><h3>" + Encode(leftTitle) + "</h3><pre><code>"
        + FormatExampleCode(left, compare ? right : left) + "</code></pre></div>"
        + "<div class=\"example-pane example-after\"><h3>" + Encode(rightTitle) + "</h3><pre><code>"
        + FormatExampleCode(right, compare ? left : right) + "</code></pre></div></div>"
        + "<figcaption><span class=\"example-note\">Example</span><span>" + Encode(caption) + "</span></figcaption></figure>";

    private static string TopicSectionIllustration(string path, int index) => (path, index) switch
    {
        ("/guides/speed-up-cpp-builds", 1) => """
            <figure class="parallel-figure"><figcaption><span class="error-eyebrow">Compilation</span><strong>Serial work versus parallel work</strong></figcaption>
              <div class="compile-row"><span>Serial</span><div class="compile-lanes serial"><span>a.cpp</span><span>b.cpp</span><span>c.cpp</span></div></div>
              <div class="compile-row"><span>Parallel</span><div class="compile-lanes parallel"><span>a.cpp</span><span>b.cpp</span><span>c.cpp</span></div></div>
              <p class="workflow-caption">Schematic only, not a timing measurement. Independent compilations can overlap; memory and CPU limits determine the benefit.</p>
            </figure>
            """,
        ("/guides/speed-up-cpp-builds", 4) => IllustratedCodePair("Debug: settings to investigate", "Whole Program Optimization: Yes (/GL)\nIncremental Linking: No\nIntermediate Directory: obj\\", "Debug: typical development settings", "Whole Program Optimization: No\nIncremental Linking: Yes (/INCREMENTAL)\nIntermediate Directory:\n$(Platform)\\$(Configuration)\\$(ProjectName)\\", "These settings address different costs. Measure your build before and after each change."),
        ("/guides/precompiled-headers", 0) => IllustratedCodePair("pch.cpp — create (/Yc)", "#include \"pch.h\"\n// This source creates the precompiled header.", "app.cpp — use (/Yu)", "#include \"pch.h\"\n#include \"app.h\"\n\nint main() { return 0; }", "pch.h contains the stable shared headers. Configure pch.cpp to Create and the consuming sources to Use.", compare: false),
        ("/guides/precompiled-headers", 1) => IllustratedCodePair("pch.h — stable shared headers", "#pragma once\n#include <string>\n#include <vector>\n#include <memory>", "app.cpp — frequently edited code", "#include \"pch.h\"\n#include \"changing_feature.h\"\n\n// Changes here do not regenerate the PCH.", "Keep frequently changed project headers outside the shared PCH to reduce unnecessary regeneration.", compare: false),
        ("/guides/vcpkg-visual-studio", 1) => IllustratedCodePair("vcpkg.json — declare the library", "{\n  \"dependencies\": [\n    \"fmt\"\n  ]\n}", "main.cpp — use it", "#include <fmt/core.h>\n\nint main() {\n    fmt::print(\"Hello from C++\\n\");\n}", "Enable Use Vcpkg Manifest for the project and configuration. The manifest declares the dependency; integration supplies its headers and library.", compare: false),
        ("/guides/vcpkg-visual-studio", 2) => """
            <figure class="settings-figure"><figcaption><span class="error-eyebrow">Compatibility</span><strong>Match the library build to the project</strong></figcaption>
              <div class="table-scroll"><table><thead><tr><th>Triplet</th><th>Library linkage</th><th>Release runtime</th></tr></thead><tbody>
              <tr><td><code>x64-windows</code></td><td>Dynamic</td><td><code>/MD</code></td></tr>
              <tr><td><code>x64-windows-static</code></td><td>Static</td><td><code>/MT</code></td></tr>
              <tr><td><code>x64-windows-static-md</code></td><td>Static</td><td><code>/MD</code></td></tr>
              </tbody></table></div><p class="workflow-caption">Debug builds use the corresponding /MDd or /MTd runtime. Match architecture and configuration as well.</p>
            </figure>
            """,
        ("/guides/upgrade-cpp-project", 0) => IllustratedCodePair("Project from an older environment", "Platform Toolset: v142\nWindows SDK Version: 10.0.17763.0\n// Neither is installed on this machine.", "Example target: Visual Studio 2022", "Platform Toolset: v143\nWindows SDK Version: 10.0 (latest installed)\n// Select versions installed on your machine.", "This is a retargeting example, not a requirement to move every project to v143. Install pinned tools when the project must retain them."),
        ("/guides/upgrade-cpp-project", 1) => IllustratedCodePair("Code rejected in conformance mode", "char* label = \"Hello\";\n// String literals are read-only.", "Keep the read-only type", "const char* label = \"Hello\";\n// Use std::string if you need mutable text.", "Correct the type instead of disabling conformance mode to keep the old conversion."),
        ("/guides/analyze-crash-dump", 1) => IllustrateWorkflow(new("Keep artifacts from the same build", "A similarly named PDB from a later rebuild is not a substitute for the symbols of the crashed executable.",
            [("Build A", "App.exe + App.pdb"), ("Run A", "Capture crash.dmp"), ("Inspect A", "Dump + matching App.pdb")])),
        ("/guides/analyze-crash-dump", 3) => IllustratedCodePair("Illustrative debugger snapshot", "Exception: 0xC0000005\nOperation: read at address 0x00000000\nFrame: ReadValue(int* value)\nLocals: value = nullptr", "Source at the stopped location", "int ReadValue(int* value) {\n    return *value; // Null pointer dereference\n}", "A null pointer explains this stopped instruction. Inspect callers to determine why the pointer was null; the source alone does not establish the right fix.", compare: false),
        ("/features/fix-build-errors", 1) => IllustratedCodePair("C2065 — undeclared identifier", "int count = 3;\nint result = Count;", "Proposed correction", "int count = 3;\nint result = count;", "After you request a fix, CppPilot rebuilds the relevant project to check whether the diagnostic remains."),
        ("/features/fix-build-errors", 3) => IllustratedCodePair("Diagnostic context", "LNK2038: mismatch detected for RuntimeLibrary\nApp links Core.lib", "Project settings to compare", "App | Release | x64:  /MD\nCore | Release | x64: /MT\n\n// A compatible runtime choice is needed.", "The AI receives evaluated project settings so it can investigate the build configuration as well as the source.", compare: false),
        ("/features/code-review", 1) => IllustratedCodePair("Reviewed change", "int sum(const std::vector<int>& items) {\n    int total = 0;\n    for (std::size_t i = 0; i <= items.size(); ++i)\n        total += items[i];\n    return total;\n}", "Example correction", "int sum(const std::vector<int>& items) {\n    int total = 0;\n    for (std::size_t i = 0; i < items.size(); ++i)\n        total += items[i];\n    return total;\n}", "With vector and cstddef included, the <= bound reads past the end. A finding identifies the line and explains the risk; requesting its correction is a separate action."),
        ("/features/crash-analysis", 0) => IllustratedCodePair("Evidence from the paused program", "Exception: access violation on read\nLocation: ReadValue, line 2\nArgument: value = nullptr\nCaller: LoadSetting", "Source under investigation", "int ReadValue(int* value) {\n    return *value;\n}", "The bounded debugger snapshot gives the AI evidence for a likely cause. Review the caller before deciding how a missing value should be handled.", compare: false),
        ("/features/crash-analysis", 1) => IllustrateWorkflow(new("Analyze a dump with its symbols", "CppPilot opens the dump in Visual Studio's native debugger and restores the previous symbol path when debugging stops.",
            [("Choose", ".dmp file"), ("Locate", "Matching .pdb folders"), ("Analyze", "Recorded stack + variables")])),
        ("/features/project-analysis", 1) => IllustratedCodePair("Evaluated settings", "App | Release | x64:  Runtime Library = /MD\nCore | Release | x64: Runtime Library = /MT\nApp links Core.lib", "Finding location", "Project: Core\nConfiguration: Release | x64\nProperty: RuntimeLibrary\nDefined in: shared.props\n\n// Choose a runtime compatible with App.", "Illustrative finding: inherited values can be the source of a mismatch even when the project file itself looks consistent.", compare: false),
        ("/features/project-analysis", 2) => IllustrateWorkflow(new("Inspect before requesting a project-file change", "Analysis is read-only. Request a correction only after checking whether the reported setting is intentional for this project.",
            [("Locate", "Property, configuration, file"), ("Review", "Understand the reason"), ("Request", "Fix selected findings")])),
        ("/features/debugging", 0) => IllustratedCodePair("Example paused frame", "Frame: ProcessItems\nindex = 4\nitems.size() = 4\n\n// Next instruction accesses items[index].", "Question in AI Chat", "Why is index equal to items.size()?\nCheck the loop bound and the caller's arguments.\nDo not change code yet.", "The AI can inspect read-only expressions while paused. An index equal to size is outside the valid element range.", compare: false),
        ("/features/debugging", 1) => IllustrateWorkflow(new("A debugger action still needs your approval", "The AI requests an action and waits for the approval handled by CppPilot before stepping or changing a breakpoint.",
            [("Request", "Step over the next statement"), ("Approve", "Review the action in Visual Studio"), ("Observe", "New location and values")])),
        _ => string.Empty,
    };

    private static string TopicIcon(string path)
    {
        var drawing = path switch
        {
            "/guides/speed-up-cpp-builds" => "<path d=\"M12 18h65M12 32h43M12 46h28\"/><path d=\"m83 23 9 9-9 9M67 32h25\"/>",
            "/guides/precompiled-headers" => "<rect x=\"10\" y=\"17\" width=\"28\" height=\"30\" rx=\"4\"/><path d=\"M38 32h20m0 0V16h22m-22 16h22m-22 0v16h22\"/><path d=\"M86 11v10m0 6v10m0 6v10\"/>",
            "/guides/vcpkg-visual-studio" => "<path d=\"m24 20 28-12 28 12v27L52 59 24 47Zm0 0 28 13 28-13M52 33v26M38 14l28 13\"/>",
            "/guides/upgrade-cpp-project" => "<path d=\"M15 50h23V35h24V20h25M74 9l13 11-13 11\"/>",
            "/guides/analyze-crash-dump" => "<rect x=\"18\" y=\"9\" width=\"48\" height=\"47\" rx=\"5\"/><path d=\"M29 21h25M29 30h18M29 39h13\"/><circle cx=\"73\" cy=\"43\" r=\"11\"/><path d=\"m81 51 10 10\"/>",
            "/features/fix-build-errors" => "<path d=\"m28 18-14 14 14 14m43-28 14 14-14 14M57 13 45 51\"/><path d=\"m74 51 7 6 14-15\"/>",
            "/features/code-review" => "<path d=\"M20 17h59M20 32h35M20 47h30\"/><path d=\"m64 43 10 10 20-23\"/>",
            "/features/crash-analysis" => "<path d=\"M8 35h22l9-21 15 39 12-25 8 7h23\"/>",
            "/features/project-analysis" => "<rect x=\"40\" y=\"7\" width=\"28\" height=\"17\" rx=\"3\"/><rect x=\"10\" y=\"43\" width=\"28\" height=\"17\" rx=\"3\"/><rect x=\"70\" y=\"43\" width=\"28\" height=\"17\" rx=\"3\"/><path d=\"M54 24v10H24v9m30-9h30v9\"/>",
            _ => "<circle cx=\"24\" cy=\"20\" r=\"6\"/><path d=\"M40 20h43M40 33h32M40 46h43\"/><path d=\"m17 43 7 7-7 7\"/>",
        };
        return "<svg viewBox=\"0 0 108 68\" width=\"108\" height=\"68\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2.5\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\" focusable=\"false\">" + drawing + "</svg>";
    }
}
