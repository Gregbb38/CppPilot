using System.Net;
using System.Text;

namespace CppPilot.Cloud;

// The how-to guides, written for developers who search for a Visual Studio C++ task, and the pages
// that describe each CppPilot feature in more detail than the home page. Both end with how
// CppPilot helps and link to related pages.
public static partial class SitePages
{
    private sealed record Topic(
        string Path, string Title, string Headline, string Description, string Lead, string? Image, string ImageAlt,
        (string Heading, string Html)[] Sections, string[] Related)
    {
        public bool IsGuide => Path.StartsWith("/guides/", StringComparison.Ordinal);
    }

    private static readonly Topic[] HowTos =
    [
        new("/guides/speed-up-cpp-builds", "Speed up C++ builds in Visual Studio",
            "How to speed up C++ builds in Visual Studio: parallel compilation, precompiled headers, and faster linking",
            "Make MSVC builds faster: measure them, compile in parallel with /MP, use precompiled headers, include less, and link faster in Debug.",
            "Most slow C++ builds come from a few settings: files compiled one at a time, headers parsed again in every file, and Release "
            + "options in Debug. Measure first, then change the settings that matter.", null, "",
            [
                ("Measure where the time goes", """
                    <p>Set <strong>Tools &gt; Options &gt; Projects and Solutions &gt; VC++ Project Settings &gt; Build Timing</strong> to Yes:
                    the Build output then shows the time of each project and each step. For details per file and per header, run
                    <strong>Build Insights</strong> (<strong>Build &gt; Run Build Insights</strong> in Visual Studio 2022 17.8 and later): it
                    shows the files that take longest to compile and the headers included most often.</p>
                    """),
                ("Compile files in parallel", """
                    <p>For MSBuild C++ projects, check <strong>C/C++ &gt; General &gt; Multi-processor Compilation</strong> (<code>/MP</code>):
                    it lets an MSVC compiler invocation compile multiple source files in parallel. It may already be enabled by your project
                    template. Visual Studio also builds independent MSBuild projects in
                    parallel: <strong>Tools &gt; Options &gt; Projects and Solutions &gt; Build and Run &gt; maximum number of parallel project
                    builds</strong>.</p>
                    <p>If the compiler then runs out of memory (C1060, C1076, or <a href="/errors/msb6006">MSB6006</a>), lower
                    <strong>Maximum concurrent C++ compilations</strong> in <strong>VC++ Project Settings</strong> rather than turning
                    <code>/MP</code> off.</p>
                    """),
                ("Use a precompiled header", """
                    <p>Large headers such as <code>windows.h</code>, the standard library, or Qt and Boost are parsed again in every file that
                    includes them. A precompiled header parses them once per project. Put stable, heavy headers in <code>pch.h</code>, never
                    the headers you edit every day: a change to <code>pch.h</code> rebuilds the whole project. See
                    <a href="/guides/precompiled-headers">how to set up precompiled headers</a>.</p>
                    """),
                ("Include less", """
                    <p>Every <code>#include</code> in a header is paid by every file that includes that header. Where a header only uses a
                    pointer or a reference to a class, forward-declare it (<code>class Widget;</code>) and include its header in the
                    <code>.cpp</code> file. Build Insights' <strong>Included Files</strong> view shows which headers cost the most.</p>
                    """),
                ("Keep Debug builds light", """
                    <ul>
                      <li><strong>Whole Program Optimization</strong> (<code>/GL</code> and <code>/LTCG</code>) belongs in Release only: in
                      Debug it delays all code generation to the link.</li>
                      <li><strong>Linker &gt; General &gt; Enable Incremental Linking</strong> should be Yes in Debug, so that a small change
                      relinks quickly.</li>
                      <li>Give each project its own <strong>Intermediate Directory</strong>: projects that share one overwrite each other's
                      files and rebuild more than needed.</li>
                    </ul>
                    """),
                ("Check build settings with CppPilot", """
                    <p>Right-click the solution and choose <strong>CppPilot &gt; Build Performance and Modernization</strong>. CppPilot reads
                    the settings Visual Studio evaluates for every configuration, property sheets included, and lists the projects without
                    parallel compilation, large projects without a precompiled header, whole program optimization or no incremental linking in
                    Debug, and shared intermediate directories, each with the property to change.</p>
                    """),
            ],
            ["/guides/precompiled-headers", "/features/project-analysis", "/errors/msb6006"]),
        new("/guides/precompiled-headers", "Precompiled headers in Visual Studio",
            "Precompiled headers in Visual Studio: set up pch.h and fix C1010 and C1083 errors",
            "How to set up a precompiled header (pch.h, /Yc and /Yu) in a Visual Studio C++ project, what to put in it, and how to fix its errors.",
            "A precompiled header saves compiled state for a set of headers, which compatible source files can reuse. Each build "
            + "configuration needs compatible compiler options and its own output. This can reduce repeated header parsing.", null, "",
            [
                ("Set it up", """
                    <ol>
                      <li>Create <code>pch.h</code> with the stable headers the project uses most, for example <code>&lt;windows.h&gt;</code>,
                      <code>&lt;string&gt;</code>, <code>&lt;vector&gt;</code>, and third-party libraries.</li>
                      <li>Create <code>pch.cpp</code> that contains only <code>#include "pch.h"</code>.</li>
                      <li>In the project properties, for all configurations, set <strong>C/C++ &gt; Precompiled Headers &gt; Precompiled
                      Header</strong> to <strong>Use (/Yu)</strong> and <strong>Precompiled Header File</strong> to <code>pch.h</code>.</li>
                      <li>In the properties of <code>pch.cpp</code> only, set <strong>Precompiled Header</strong> to <strong>Create
                      (/Yc)</strong>.</li>
                      <li>Make <code>#include "pch.h"</code> the first line of every <code>.cpp</code> file.</li>
                    </ol>
                    <p>New Visual Studio projects come with this already done. Older projects name the file <code>stdafx.h</code>; it works the
                    same way.</p>
                    """),
                ("What to put in it", """
                    <p>Headers that are large, included by many files, and rarely changed: system headers, the standard library, and external
                    libraries. Keep your own headers out of it, or only the most stable ones: each change to a header in <code>pch.h</code>
                    recompiles every file of the project.</p>
                    """),
                ("Without changing every file", """
                    <p>Set <strong>C/C++ &gt; Advanced &gt; Forced Include File</strong> to <code>pch.h</code>, and the compiler includes it at
                    the top of every file. This is convenient for an existing project, but the files then compile only with this setting.</p>
                    """),
                ("Fix its errors", """
                    <ul>
                      <li><a href="/errors/c1010">C1010</a> <em>unexpected end of file while looking for precompiled header</em>: a file
                      does not include <code>pch.h</code>. Include it first, or set that file to <strong>Not Using Precompiled
                      Headers</strong>, which C files and third-party sources need.</li>
                      <li><a href="/errors/c1083">C1083</a> <em>cannot open precompiled header file</em> (<code>.pch</code>): no file of the
                      project creates it. Check that <code>pch.cpp</code> is set to <strong>Create (/Yc)</strong> for this configuration and
                      platform.</li>
                      <li><a href="/errors/c2065">C2065</a> after adding a precompiled header: code placed before <code>#include
                      "pch.h"</code> is ignored. Move the include to the first line.</li>
                    </ul>
                    """),
            ],
            ["/guides/speed-up-cpp-builds", "/errors/c1010", "/errors/c1083"]),
        new("/guides/vcpkg-visual-studio", "Use vcpkg libraries in Visual Studio",
            "How to use vcpkg libraries in Visual Studio C++ projects with a manifest file",
            "Add C++ libraries to a Visual Studio project with vcpkg in manifest mode, choose the right triplet, and fix the errors it causes.",
            "vcpkg downloads and builds C++ libraries, and its MSBuild integration adds their include directories, libraries, and DLLs to "
            + "your project. In manifest mode, the libraries are listed in a <code>vcpkg.json</code> file next to the project.", null, "",
            [
                ("Install and integrate vcpkg", """
                    <p>vcpkg is a component of the <strong>Desktop development with C++</strong> workload in Visual Studio 2022 17.6 and
                    later, available in the Developer PowerShell. You can also clone it from GitHub and run <code>bootstrap-vcpkg.bat</code>.
                    Then run <code>vcpkg integrate install</code> once, so that MSBuild projects can use it.</p>
                    """),
                ("Add a library", """
                    <ol>
                      <li>In the Developer PowerShell, in the project folder, run <code>vcpkg new --application</code>. It creates
                      <code>vcpkg.json</code> and <code>vcpkg-configuration.json</code>.</li>
                      <li>Add the libraries: <code>vcpkg add port fmt</code>.</li>
                      <li>In the project properties, set <strong>vcpkg &gt; Use Vcpkg Manifest</strong> to Yes.</li>
                      <li>Build: vcpkg builds the libraries the first time, then Visual Studio finds their headers and links them.</li>
                    </ol>
                    """),
                ("Choose the triplet", """
                    <p>The triplet decides how the libraries are built. It must match the runtime library of your project, or the link fails
                    with <a href="/errors/lnk2038">LNK2038</a> or <a href="/errors/lnk4098">LNK4098</a>:</p>
                    <ul>
                      <li><code>x64-windows</code>: DLLs, with the dynamic runtime (<code>/MD</code>), the default. vcpkg copies the DLLs next
                      to your program.</li>
                      <li><code>x64-windows-static</code>: static libraries with the static runtime (<code>/MT</code>).</li>
                      <li><code>x64-windows-static-md</code>: static libraries with the dynamic runtime (<code>/MD</code>).</li>
                    </ul>
                    <p>Set it in <strong>vcpkg &gt; Triplet</strong>, or with <strong>Use Static Libraries</strong>, for each platform.</p>
                    """),
                ("Fix the usual errors", """
                    <ul>
                      <li><a href="/errors/c1083">C1083</a> <em>cannot open include file</em>: the manifest is not enabled for this
                      configuration, or the library is not in <code>vcpkg.json</code>.</li>
                      <li><a href="/errors/lnk2019">LNK2019</a>: the library is installed for another platform or triplet, or the project was
                      not integrated. Check the vcpkg section of the Build output.</li>
                      <li><a href="/errors/lnk2038">LNK2038</a> on <code>RuntimeLibrary</code>: the triplet does not match
                      <strong>Runtime Library</strong>.</li>
                    </ul>
                    """),
            ],
            ["/errors/lnk2038", "/errors/c1083", "/errors/lnk2019"]),
        new("/guides/upgrade-cpp-project", "Upgrade an old C++ project to a newer Visual Studio",
            "How to upgrade an old C++ project to a newer Visual Studio and MSVC toolset",
            "Move a C++ project from an older Visual Studio to Visual Studio 2022 or 2026: retarget the toolset and SDK, then fix the new errors.",
            "Opening an old solution in a new Visual Studio is the easy part. The new toolset is stricter, some old libraries no longer "
            + "link, and settings that once were defaults are now outdated. Upgrade step by step.", null, "",
            [
                ("Retarget the toolset and the SDK", """
                    <p>Right-click the solution and choose <strong>Retarget solution</strong>, or set <strong>General &gt; Platform
                    Toolset</strong> (v143 for Visual Studio 2022) and <strong>General &gt; Windows SDK Version</strong> (<strong>10.0 (latest
                    installed version)</strong>) in every project and configuration. A toolset or SDK that is not installed causes
                    <a href="/errors/msb8020">MSB8020</a> or <a href="/errors/msb8036">MSB8036</a>.</p>
                    """),
                ("Fix the stricter compiler", """
                    <p>Newer compilers follow the standard more closely, and new projects turn conformance mode (<code>/permissive-</code>) on.
                    Expect errors on code that older versions accepted:</p>
                    <ul>
                      <li>string literals assigned to <code>char*</code> (<a href="/errors/c2440">C2440</a>);</li>
                      <li>missing <code>typename</code> before dependent types in templates (<a href="/errors/c2061">C2061</a>);</li>
                      <li>functions removed from the standard: <code>std::auto_ptr</code>, <code>std::random_shuffle</code>, and
                      <code>std::bind1st</code> are gone in C++17;</li>
                      <li>unsafe C runtime functions reported as deprecated (<a href="/errors/c4996">C4996</a>).</li>
                    </ul>
                    <p>Fix them rather than turning conformance off: the code becomes portable and ready for newer standards.</p>
                    """),
                ("Raise the C++ standard", """
                    <p>MSVC compiles C++14 by default. Set <strong>C/C++ &gt; Language &gt; C++ Language Standard</strong> to C++17 or C++20 to
                    use <code>std::filesystem</code>, <code>std::optional</code>, and newer features, in every project of the solution.</p>
                    """),
                ("Rebuild old libraries", """
                    <p>MSVC libraries built with Visual Studio 2015 to 2026 have a binary-compatibility guarantee with restrictions. The linker
                    and Redistributable must be at least as recent as the newest input's build tools. Objects and static libraries compiled
                    with <code>/GL</code> or used with <code>/LTCG</code> require exactly matching build tools, including minor versions;
                    otherwise a rebuild may be needed. See <a href="https://learn.microsoft.com/en-us/cpp/porting/binary-compat-2015-2017">Microsoft's compatibility rules</a>.</p>
                    <p>Libraries built with Visual Studio 2013 or older do not have this guarantee and generally need rebuilding. They can reference C runtime functions that
                    no longer exist (<a href="/errors/lnk2019">LNK2019</a> on <code>__iob_func</code> or <code>sprintf</code>).
                    <code>legacy_stdio_definitions.lib</code> restores the old <code>printf</code> family, but rebuilding is the lasting fix.</p>
                    """),
                ("Review project settings with CppPilot", """
                    <p>Right-click the solution and choose <strong>CppPilot &gt; Build Performance and Modernization</strong>: CppPilot lists
                    old toolsets, the Windows 8.1 SDK, C++14, conformance mode off, and inconsistent settings between projects. Then build and
                    choose <strong>Fix all errors</strong> to request corrections from the selected AI. CppPilot rebuilds the relevant project
                    to check which errors remain.</p>
                    """),
            ],
            ["/features/project-analysis", "/errors/msb8020", "/errors/c2440"]),
        new("/guides/analyze-crash-dump", "Analyze a crash dump in Visual Studio",
            "How to create and analyze a crash dump of a C++ program in Visual Studio",
            "Create a .dmp file when a C++ program crashes, open it in Visual Studio with the right symbols, and read the exception and call stack.",
            "A crash dump records the state of a program at the moment it crashed: the threads, their call stacks, and, in a full dump, all "
            + "the memory. With the matching symbols, Visual Studio shows it as if the debugger had stopped on the crash.", null, "",
            [
                ("Create a dump", """
                    <ul>
                      <li><strong>Automatically on every crash:</strong> create the registry key
                      <code>HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps</code>, with
                      <code>DumpFolder</code> (the folder) and <code>DumpType</code> = 2 for full dumps. Windows then writes a dump each time
                      a program crashes.</li>
                      <li><strong>From a running or hung program:</strong> in Task Manager, right-click the process and choose
                      <strong>Create memory dump file</strong>.</li>
                      <li><strong>While debugging:</strong> <strong>Debug &gt; Save Dump As</strong>.</li>
                    </ul>
                    """),
                ("Keep the symbols", """
                    <p>A dump without symbols shows only addresses. Keep the <code>.pdb</code> files of every build you ship, including
                    Release (<strong>Linker &gt; Debugging &gt; Generate Debug Info</strong>): the symbols must come from the exact build that
                    crashed. For Windows DLLs, enable the Microsoft Symbol Servers in <strong>Tools &gt; Options &gt; Debugging &gt;
                    Symbols</strong>.</p>
                    """),
                ("Open it", """
                    <p>Choose <strong>File &gt; Open &gt; File</strong> and select the <code>.dmp</code> file. The Dump Summary shows the
                    exception and the modules; choose <strong>Set symbol paths</strong> to add the folder of your <code>.pdb</code> files,
                    then <strong>Debug with Native Only</strong>. Visual Studio stops on the crash: the Call Stack, Locals, and Watch windows
                    work as during debugging.</p>
                    """),
                ("Read the exception code", """
                    <ul>
                      <li><code>0xC0000005</code>, access violation: a null, dangling, or out-of-range pointer. The address read or written is
                      in the message; near <code>0x0</code>, it is a null pointer.</li>
                      <li><code>0xC00000FD</code>, stack overflow: usually an unbounded recursion, visible as a repeated call stack.</li>
                      <li><code>0xC0000374</code>, heap corruption: memory written past its end or freed twice, often long before the
                      crash.</li>
                      <li><code>0xC0000409</code>, stack buffer overrun or fail fast: a buffer overflow detected by <code>/GS</code>, or a call
                      to <code>abort</code> or <code>std::terminate</code>.</li>
                    </ul>
                    <p>In Release builds, some variables are shown as optimized away: look at the caller's frame, or at the registers.</p>
                    """),
                ("Analyze the dump with CppPilot", """
                    <p>Choose <strong>Extensions &gt; CppPilot &gt; Analyze Crash Dump...</strong>, pick the <code>.dmp</code> file and the
                    folders of the <code>.pdb</code> files. CppPilot opens the dump with these symbols, reads the exception, the call stack,
                    the arguments, and the local variables, then asks the selected AI for a likely cause and a proposed correction.</p>
                    """),
            ],
            ["/features/crash-analysis", "/features/debugging"]),
    ];

    private static readonly Topic[] Features =
    [
        new("/features/fix-build-errors", "Fix build errors with AI",
            "Fix MSVC build errors with AI in Visual Studio - CppPilot",
            "CppPilot explains and fixes MSVC compiler, linker, and MSBuild errors and warnings in Visual Studio, then rebuilds to check each fix.",
            "CppPilot reads each compiler, linker, or MSBuild error with your code and the project settings Visual Studio evaluates, explains its "
            + "likely cause, and lets you request corrections. Rebuilds show whether each correction resolved the diagnostic.",
            "build-errors", "CppPilot in Visual Studio listing two C2065 build errors, each with Fix and Open location, and the AI's explanation",
            [
                ("From the Error List or the Build output", """
                    <p>Right-click an error in the Error List and choose <strong>Fix with CppPilot</strong>, or choose <strong>Extensions &gt;
                    CppPilot &gt; Check Last Build Errors</strong> after a failed build. Each error appears as a card with its explanation,
                    <strong>Open location</strong>, and <strong>Fix</strong>. Compiler (<code>Cxxxx</code>), linker (<code>LNKxxxx</code>), and
                    MSBuild (<code>MSBxxxx</code>) errors are supported, with clickable source, project, props, and targets locations.</p>
                    """),
                ("Request fixes and check the result", """
                    <p><strong>Fix all errors</strong> asks the AI to work through the errors in several passes. After each fix, CppPilot rebuilds
                    the C++ project concerned and follows every error through its states: ready, correcting, verifying, resolved, or still
                    present. A fix that does not remove the error is visible at once.</p>
                    """),
                ("Review and correct warnings", """
                    <p><strong>Check Last Build Warnings</strong> shows one card per warning, with <strong>Fix</strong> and <strong>Fix all
                    warnings</strong>. The AI is instructed to correct the underlying issue, such as a narrowing conversion or an unsafe call,
                    without disabling the warning, and each fix is verified by rebuilding.</p>
                    """),
                ("Project context sent to the AI", """
                    <p>Linker errors often come from settings, not code. CppPilot gives the AI the include directories, preprocessor
                    definitions, C++ standard, runtime library, and linked libraries of the project, as Visual Studio evaluates them for the
                    active configuration, property sheets included. This context helps it investigate a missing library or a mismatched signature in
                    <a href="/errors/lnk2019">LNK2019</a>, or which project uses another runtime in <a href="/errors/lnk2038">LNK2038</a>.</p>
                    """),
                ("You approve every change", """
                    <p>Every file change, command, or build the AI asks for appears in Visual Studio: allow it once, for the operation, for the
                    repository, or deny it. Every operation can be cancelled.</p>
                    """),
            ],
            ["/errors", "/features/project-analysis", "/get-started"]),
        new("/features/code-review", "Review Git changes with AI",
            "AI code review of Git changes in Visual Studio - CppPilot",
            "Review your C++ Git changes with AI before you commit, from the Git Changes window of Visual Studio, and fix the findings you keep.",
            "Start a review from the Git Changes window before you commit. CppPilot asks your selected AI to look for bugs and risks in "
            + "your changes, and shows each finding with its priority and location.",
            "review", "A CppPilot review finding: a high-priority out-of-bounds read in a loop, with its location and the fix",
            [
                ("Review what you are about to commit", """
                    <p>Choose <strong>Review with CppPilot</strong> in the Git Changes window to review the staged, unstaged, and untracked
                    changes. You can also review the current file, only the changes of the current file, or a whole branch against the parent
                    branch CppPilot detects.</p>
                    """),
                ("Read the findings", """
                    <p>Each finding is a card with a priority, a clear title, a clickable file and line, and an explanation: an out-of-bounds
                    read, a leaked handle, a missing lock, an unchecked return value. The review itself never changes a file.</p>
                    """),
                ("Fix the findings you keep", """
                    <p>Select the findings that matter and choose <strong>Fix review findings</strong>: CppPilot sends only those back to the
                    AI for a focused correction, with your approval for each change. Or choose <strong>Continue in chat</strong> to discuss a
                    finding with your own Codex or Claude account.</p>
                    """),
            ],
            ["/features/fix-build-errors", "/features/crash-analysis", "/get-started"]),
        new("/features/crash-analysis", "Explain crashes and dumps with AI",
            "AI analysis of C++ crashes and crash dumps in Visual Studio - CppPilot",
            "CppPilot explains native C++ crashes in Visual Studio from the call stack, arguments, and local variables, live or from a .dmp file.",
            "When your program crashes under the debugger, or when a user sends you a crash dump, CppPilot reads what the debugger sees and "
            + "asks the selected AI for a likely cause, supporting evidence, and a proposed correction.",
            "crash-analysis", "CppPilot crash analysis of a dump: a null-pointer dereference in ComputeTotal, with the evidence and a minimal fix",
            [
                ("When the debugger breaks", """
                    <p>When Visual Studio breaks on a native exception, an assertion, or a debug break, CppPilot offers an analysis in a
                    notification that does not interrupt you. It captures a bounded snapshot of the active location, the call stack, the
                    arguments, and the local variables, and asks the AI to explain the likely cause. You can turn these notifications off.</p>
                    """),
                ("From a crash dump", """
                    <p>Choose <strong>Extensions &gt; CppPilot &gt; Analyze Crash Dump...</strong>, pick the <code>.dmp</code> file and the
                    folders that contain the program's <code>.pdb</code> files. CppPilot opens the dump in the native debugger with these
                    symbols and explains the crash from the recorded state. Your symbol path is restored afterwards, and the symbol folders are
                    remembered. New to dumps? See <a href="/guides/analyze-crash-dump">how to create and analyze a crash dump</a>.</p>
                    """),
                ("Read-only until you decide", """
                    <p>The analysis changes nothing. If you want the proposed correction, apply it, and approve each file change as
                    usual.</p>
                    """),
            ],
            ["/guides/analyze-crash-dump", "/features/debugging", "/features/code-review"]),
        new("/features/project-analysis", "Check your build settings",
            "Analyze Visual Studio C++ solution and project settings - CppPilot",
            "CppPilot finds inconsistent, accidental, slow, and outdated settings in Visual Studio C++ solutions, property sheets included.",
            "Many build problems are settings problems: a project linked with another runtime, a Release configuration that builds a Debug "
            + "project, an include directory that drops inherited values. CppPilot checks for these patterns and explains its findings.",
            "project-analysis", "CppPilot project analysis: runtime library conflicts and shared intermediate directories between projects",
            [
                ("Analyze a solution or a project", """
                    <p>Right-click the solution or a project in Solution Explorer and choose <strong>CppPilot &gt; Analyze Solution</strong>,
                    <strong>Analyze Selected Project</strong>, or <strong>Build Performance and Modernization</strong>. CppPilot reads the
                    <code>.sln</code> or <code>.slnx</code> file and the <code>.vcxproj</code> files, with the values Visual Studio evaluates
                    for every configuration and platform, property sheets included.</p>
                    <p>This analysis targets Visual Studio MSBuild C++ project files. A folder-based CMake workspace does not provide the same
                    <code>.vcxproj</code> settings model; use its targets and presets to inspect configuration.</p>
                    """),
                ("Settings checked", """
                    <ul>
                      <li><strong>Inconsistent:</strong> static libraries linked with another runtime library (<a href="/errors/lnk2038">LNK2038</a>),
                      a Release configuration that builds a Debug project, different toolsets or C++ standards, two projects sharing an
                      intermediate directory or writing the same output.</li>
                      <li><strong>Accidental:</strong> include directories or definitions that drop inherited values, absolute paths, files
                      compiled with their own settings, <code>_DEBUG</code> in Release.</li>
                      <li><strong>Slow:</strong> no parallel compilation, no precompiled header in a large project, whole program
                      optimization or no incremental linking in Debug. See <a href="/guides/speed-up-cpp-builds">how to speed up C++
                      builds</a>.</li>
                      <li><strong>Outdated:</strong> old toolsets, the Windows 8.1 SDK, C++14, conformance mode off. See
                      <a href="/guides/upgrade-cpp-project">how to upgrade an old project</a>.</li>
                    </ul>
                    """),
                ("Each finding points to the line to change", """
                    <p>Findings name the property, the configuration, and the file and line where it is set, a property sheet included. The
                    AI reviews and explains each one, and <strong>Fix review findings</strong> can correct the project files after your
                    approval. The analysis itself never changes a file.</p>
                    """),
            ],
            ["/guides/speed-up-cpp-builds", "/guides/upgrade-cpp-project", "/features/fix-build-errors"]),
        new("/features/debugging", "Debug with the AI",
            "Debug C++ with Codex or Claude in Visual Studio - CppPilot",
            "Use your own Codex or Claude account to inspect a paused C++ program in Visual Studio and request debugger actions with your approval.",
            "CppPilot connects either Codex or Claude to the Visual Studio debugger using your own account. While your program is paused, "
            + "the AI can inspect its state and request breakpoints or stepping, with your approval. This workflow uses AI chat, which is "
            + "also included in CppPilot Cloud Free and Pro.", null, "",
            [
                ("Read values while paused", """
                    <p>The AI evaluates a variable, a member, an array element, or a comparison in the current frame or a caller's, with its
                    members. Expressions that could change the program, such as assignments or function calls, are refused.</p>
                    """),
                ("Breakpoints and stepping, with your approval", """
                    <p>The AI lists the breakpoints and sets or removes one, with an optional condition. It continues, steps over, into, or out
                    of a function, or breaks into the running program, then sees where it stopped. Each of these actions waits for your
                    approval, and the AI never starts or stops debugging.</p>
                    """),
                ("Threads and modules", """
                    <p>For hangs and deadlocks, the AI reads the threads of the paused program with their call stacks. When a breakpoint is not
                    hit, it reads the loaded modules and whether their symbols are loaded.</p>
                    """),
                ("Your code as Visual Studio sees it", """
                    <p>The AI also reads the outline of a file, its classes, functions, and variables with their lines, and finds the file an
                    <code>#include</code> names as the compiler would for the project and configuration. It reads open documents as the editor
                    shows them, unsaved changes included.</p>
                    """),
                ("How to use it", """
                    <p>Debugging with the AI works in <strong>Extensions &gt; CppPilot &gt; AI Chat...</strong> with your own Codex or Claude
                    account: pause your program, then ask, for example, why a value is wrong or which thread holds a lock. The tools come from
                    CppPilot's integrated MCP server, which is configured by the extension.</p>
                    """),
            ],
            ["/features/crash-analysis", "/guides/analyze-crash-dump", "/get-started"]),
    ];

    private static IEnumerable<Topic> Topics => HowTos.Concat(Features);

    public static IResult HowToIndex(SiteOptions site) => Page("C++ in Visual Studio: how-to guides",
        "Practical guides for C++ developers in Visual Studio: faster builds, precompiled headers, vcpkg, upgrading old projects, and crash dumps.",
        "/guides", site, $$"""
        <div class="topic-index"><section class="error-hero"><p class="error-eyebrow">C++ / Practical guides</p>
        <h1>How-to guides for C++ in Visual Studio</h1>
        <p class="lead">Step-by-step answers to the tasks C++ developers meet in Visual Studio. For a specific error code, see the
        <a href="/errors">guides to MSVC build errors</a>.</p>
        </section>
        {{TopicCards(HowTos)}}
        {{GuideCallToAction(site)}}
        </div>
        """);

    public static IResult FeatureIndex(SiteOptions site) => Page("CppPilot features: AI for C++ in Visual Studio",
        "What CppPilot does in Visual Studio: AI build error fixes, Git reviews, crash and dump analysis, project settings checks, and AI debugging.",
        "/features", site, $$"""
        <div class="topic-index"><section class="error-hero"><p class="error-eyebrow">CppPilot / In Visual Studio</p>
        <h1>CppPilot features</h1>
        <p class="lead">CppPilot connects Codex or Claude to your C++ workspace in Visual Studio. If you have neither account,
        CppPilot Cloud provides AI access for build fixes, reviews, crash analysis, and project checks.</p>
        <p>AI chat and interactive debugging require your own Codex or Claude account.
        See <a href="/get-started">how to connect each option</a>.</p>
        </section>
        {{TopicCards(Features)}}
        {{GuideCallToAction(site)}}
        </div>
        """);

    // A how-to guide or a feature page; not found when the path names neither.
    public static IResult TopicPage(SiteOptions site, string path)
    {
        var topic = Topics.FirstOrDefault(item => string.Equals(item.Path, path.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
        if (topic == null)
        {
            return Results.NotFound();
        }
        var sections = new StringBuilder();
        for (var index = 0; index < topic.Sections.Length; index++)
        {
            var (heading, html) = topic.Sections[index];
            var number = (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            sections.Append("<section class=\"topic-section\" id=\"section-").Append(number)
                .Append("\"><div class=\"cause-heading\"><span class=\"cause-number\" aria-hidden=\"true\">")
                .Append(number.PadLeft(2, '0')).Append("</span><h2>").Append(Encode(heading)).Append("</h2></div>")
                .Append(html).Append(TopicSectionIllustration(topic.Path, index));
            if (index == 0 && topic.Image != null)
            {
                sections.Append("<figure class=\"product-screenshot\">").Append(Screenshot(topic.Image, topic.ImageAlt, false))
                    .Append("<figcaption>").Append(Encode(topic.ImageAlt)).Append("</figcaption></figure>");
            }
            sections.Append("</section>");
        }
        var related = string.Join(", ", topic.Related.Select(other =>
            "<a href=\"" + other + "\">" + Encode(TitleOf(other)) + "</a>"));
        var parent = topic.IsGuide ? "<a href=\"/guides\">How-to guides</a>" : "<a href=\"/features\">Features</a>";
        // A guide's headline is a sentence, too long for a search result: its title names it.
        return Page(topic.IsGuide ? topic.Title : topic.Headline, topic.Description, topic.Path, site, $$"""
            <article class="topic-guide">
              <nav class="error-breadcrumb" aria-label="Breadcrumb">{{parent}}<span aria-hidden="true">/</span>{{Encode(topic.Title)}}</nav>
              <section class="error-hero"><p class="error-eyebrow">{{(topic.IsGuide ? "Practical guide" : "CppPilot feature")}} <span aria-hidden="true">/</span> Visual Studio C++</p>
                <h1>{{Encode(topic.Title)}}</h1>
                <p class="lead">{{topic.Lead}}</p>
                {{(topic.IsGuide ? ArticleByline(topic.Path) : string.Empty)}}
                {{(topic.IsGuide ? ReferenceContext(topic.Path) : string.Empty)}}
              </section>
              <div class="error-layout">
                <aside class="error-sidebar"><nav class="error-sections" aria-label="On this page"><p class="error-eyebrow">On this page</p><ol>
                  {{string.Concat(topic.Sections.Select((section, index) => "<li><a href=\"#section-" + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"><span class=\"toc-number\" aria-hidden=\"true\">" + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0') + "</span><span>" + Encode(section.Heading) + "</span></a></li>"))}}
                </ol><a class="error-back" href="{{(topic.IsGuide ? "/guides" : "/features")}}">{{(topic.IsGuide ? "All how-to guides" : "All features")}} <span aria-hidden="true">&rarr;</span></a></nav></aside>
                <div class="error-main">
                  {{FilmFeature(topic.Path, site.Language)}}
                  {{IllustrateWorkflow(TopicWorkflows[topic.Path])}}
                  {{sections}}
                  {{SourceNotes(topic.Path)}}
                  {{GuideCallToAction(site)}}
                  <div class="error-related"><p class="error-eyebrow">Related reading</p><p>{{related}}</p></div>
                </div>
              </div>
            </article>
            """, (topic.IsGuide ? ArticleData(site, topic.Path, topic.Title, topic.Description) : string.Empty) + VideoData(site, topic.Path));
    }

    private static string TitleOf(string path) =>
        Topics.FirstOrDefault(topic => topic.Path == path)?.Title
        ?? (path.StartsWith("/errors/", StringComparison.Ordinal) ? path["/errors/".Length..].ToUpperInvariant() : null)
        ?? path switch
        {
            "/errors" => "MSVC build error guides",
            "/get-started" => "Get started",
            _ => path,
        };

    private static string TopicCards(IEnumerable<Topic> topics) =>
        "<div class=\"topic-cards\">" + string.Concat(topics.Select(topic => "<a class=\"card guide topic-card\" href=\"" + topic.Path
            + "\"><div class=\"topic-card-art\">" + TopicIcon(topic.Path) + "</div><div><p class=\"error-eyebrow\">"
            + (topic.IsGuide ? "How-to guide" : "Feature") + "</p><h2>" + Encode(topic.Title) + "</h2><p>" + Encode(topic.Description)
            + "</p><span class=\"card-read\">Read " + (topic.IsGuide ? "guide" : "details") + " <span aria-hidden=\"true\">&rarr;</span></span></div></a>")) + "</div>";

}
