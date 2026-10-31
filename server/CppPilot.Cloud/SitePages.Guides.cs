using System.Text;
using System.Text.Json;

namespace CppPilot.Cloud;

// Guides to common MSVC build errors, written for developers who search for an error code, and the
// getting started page. Each guide ends with how CppPilot fixes the error in Visual Studio.
public static partial class SitePages
{
    private sealed record Guide(
        string Code, string Title, string Message, string Description, string Intro, (string Cause, string Fix)[] Causes, string[] Related)
    {
        public string Path => "/errors/" + Code.ToLowerInvariant();
    }

    private static readonly Guide[] Guides =
    [
        new("LNK2019", "unresolved external symbol",
            "error LNK2019: unresolved external symbol \"int __cdecl Compute(int)\" (?Compute@@YAHH@Z) referenced in function main",
            "What LNK2019 unresolved external symbol means in Visual Studio, its common causes, and how to fix each of them.",
            "The compiler found a declaration of the function or variable, so the code compiled, but the linker found no definition of it in any "
            + "object file or library it was given. The message names the missing symbol and the function that uses it.",
            [
                ("The function is declared but never defined.", "Write its body, or remove the call. A declaration in a header is only a promise "
                    + "that a definition exists somewhere."),
                ("The <code>.cpp</code> file that defines it is not part of the project.", "Add the file to the project in Solution Explorer: a file "
                    + "on disk that is not in the project is never compiled."),
                ("The library that defines it is not linked.", "Add the <code>.lib</code> to <strong>Linker &gt; Input &gt; Additional "
                    + "Dependencies</strong> and its folder to <strong>Linker &gt; General &gt; Additional Library Directories</strong>, for every "
                    + "configuration and platform. For a library built in the same solution, add a project reference instead."),
                ("The declaration and the definition do not match.", "Compare the signature: a missing <code>const</code>, a different parameter "
                    + "type, another namespace, or a member function defined without its <code>Class::</code> prefix declares a different symbol."),
                ("C code is called from C++ without <code>extern \"C\"</code>.", "Wrap the C declarations in <code>extern \"C\" { }</code> in "
                    + "the header, so that C++ looks for the undecorated name."),
                ("A template or an inline function is defined in a <code>.cpp</code> file.", "Move its definition to the header: it must be "
                    + "visible wherever it is used."),
                ("The library was built for another platform.", "Link the x64 library in x64 builds and the x86 library in Win32 builds."),
                ("<code>main</code> or <code>WinMain</code> is missing.", "An unresolved <code>main</code> referenced in <code>invoke_main</code> "
                    + "means that <strong>Linker &gt; System &gt; SubSystem</strong> does not match the entry point: Console expects "
                    + "<code>main</code>, Windows expects <code>WinMain</code>."),
            ],
            ["LNK2001", "LNK1120", "LNK1104", "LNK2005"]),
        new("LNK2001", "unresolved external symbol",
            "error LNK2001: unresolved external symbol \"public: static int Counter::count\" (?count@Counter@@2HA)",
            "What LNK2001 unresolved external symbol means, how it differs from LNK2019, and how to fix static members, virtual functions, and globals.",
            "Like <a href=\"/errors/lnk2019\">LNK2019</a>, the linker found no definition of a symbol, but here no function references it "
            + "directly: the reference comes from data, such as a virtual function table or a variable.",
            [
                ("A static data member is declared but not defined.", "Define it once in a <code>.cpp</code> file "
                    + "(<code>int Counter::count = 0;</code>), or declare it <code>inline static</code> in C++17."),
                ("A virtual function has no definition.", "Define every virtual function that is not pure, including the destructor. A class whose "
                    + "first virtual function is never defined has no virtual table."),
                ("A global variable is only declared <code>extern</code>.", "Define it, without <code>extern</code>, in exactly one "
                    + "<code>.cpp</code> file."),
                ("A library or a source file is missing.", "The causes of <a href=\"/errors/lnk2019\">LNK2019</a> apply too: check that the "
                    + "defining file is in the project and that its library is linked for this configuration and platform."),
            ],
            ["LNK2019", "LNK1120", "LNK2038"]),
        new("LNK1104", "cannot open file",
            "fatal error LNK1104: cannot open file 'mylib.lib'",
            "Fix LNK1104 cannot open file in Visual Studio: missing library paths, libraries not built yet, and output files locked by a running program.",
            "The linker could not open a file it needs: a library it was told to link, or the executable it writes.",
            [
                ("The library folder is not in the search path.", "Add it to <strong>Linker &gt; General &gt; Additional Library "
                    + "Directories</strong> for the configuration and platform you build. Paths set only for Debug or only for Win32 are a "
                    + "common trap."),
                ("The library is built by another project that has not been built yet.", "Add a project reference, or a build dependency in "
                    + "<strong>Project Dependencies</strong>, so that the library is built first."),
                ("The file name contains the wrong configuration or platform.", "Check macros such as <code>$(Configuration)</code> and "
                    + "<code>$(Platform)</code> in the dependency name and in the library directories."),
                ("The file is the program itself, and it is still running.", "When the message names your <code>.exe</code> or "
                    + "<code>.dll</code>, close the running program or stop debugging; an antivirus scanning the file can also lock it "
                    + "briefly."),
            ],
            ["LNK1168", "LNK2019", "C1083"]),
        new("LNK2038", "mismatch detected",
            "error LNK2038: mismatch detected for 'RuntimeLibrary': value 'MT_StaticRelease' doesn't match value 'MD_DynamicRelease' in main.obj",
            "Fix LNK2038 mismatch detected for RuntimeLibrary or _ITERATOR_DEBUG_LEVEL: make every project and library use the same runtime.",
            "Every object file records the C runtime and the iterator debug level it was compiled with. The linker refuses to mix object files "
            + "and libraries that disagree, because they would use incompatible versions of the standard library.",
            [
                ("Projects use different runtime libraries.", "Set the same <strong>C/C++ &gt; Code Generation &gt; Runtime Library</strong> in "
                    + "every project of the program: <code>/MD</code> everywhere, or <code>/MT</code> everywhere, with <code>/MDd</code> or "
                    + "<code>/MTd</code> in Debug."),
                ("A Release library is linked into a Debug build.", "A mismatch on <code>_ITERATOR_DEBUG_LEVEL</code> (0 against 2) means "
                    + "that Debug and Release code are mixed: link the Debug version of the library in Debug builds."),
                ("A single file overrides the project.", "A <code>.cpp</code> file can have its own Runtime Library setting. Remove the "
                    + "override in its properties so it inherits the project's."),
                ("A prebuilt third-party library uses another runtime.", "Use the variant built for your runtime, or rebuild it with your "
                    + "settings, for example with the matching vcpkg triplet."),
            ],
            ["LNK2019", "LNK2001"]),
        new("C2065", "undeclared identifier",
            "error C2065: 'cout': undeclared identifier",
            "What C2065 undeclared identifier means in MSVC and how to fix typos, missing headers, namespaces, and precompiled header mistakes.",
            "The compiler met a name it has no declaration for at that point of the file.",
            [
                ("The name is misspelled.", "C++ is case-sensitive: <code>Count</code> and <code>count</code> are different names."),
                ("The header that declares it is not included.", "Include it in the file that uses the name, instead of relying on another "
                    + "header to include it."),
                ("The name lives in a namespace.", "Write <code>std::cout</code>, or add a <code>using</code> declaration."),
                ("The declaration is in another scope, or comes later.", "A variable declared inside a block or a loop does not exist after it, "
                    + "and a name must be declared before its first use."),
                ("Code comes before the precompiled header.", "With precompiled headers, everything before <code>#include \"pch.h\"</code> is "
                    + "ignored. Make it the first line of the file."),
                ("The declaration is excluded by the preprocessor.", "Check the <code>#if</code> or <code>#ifdef</code> around it and the "
                    + "preprocessor definitions of the configuration."),
            ],
            ["C2039", "C4430", "C1083", "C1010"]),
        new("C1083", "cannot open include file",
            "fatal error C1083: Cannot open include file: 'json.hpp': No such file or directory",
            "Fix C1083 cannot open include file in Visual Studio: include directories, configurations, quotes, and missing SDKs.",
            "The compiler did not find the header named by an <code>#include</code> in any directory it searched.",
            [
                ("Its folder is not an include directory.", "Add it to <strong>C/C++ &gt; General &gt; Additional Include Directories</strong>, "
                    + "relative to the project with <code>$(ProjectDir)</code> or <code>$(SolutionDir)</code> rather than as an absolute path."),
                ("It is set for another configuration or platform.", "Settings made for Debug or Win32 only do not apply to Release or x64: "
                    + "select <strong>All Configurations</strong> and <strong>All Platforms</strong> when you add the directory."),
                ("Quotes and angle brackets search differently.", "<code>#include \"file.h\"</code> looks first next to the including file; "
                    + "<code>&lt;file.h&gt;</code> only in the include directories."),
                ("The path in the directive is wrong.", "Check the folder names in <code>#include \"lib/file.h\"</code> against the directory "
                    + "you added."),
                ("A dependency or an SDK is not installed.", "For Windows or standard headers, install the Windows SDK or the C++ workload in "
                    + "the Visual Studio Installer; for a library, restore it, for example with vcpkg."),
            ],
            ["C2065", "LNK1104", "MSB8036"]),
        new("C4996", "function may be unsafe or deprecated",
            "warning C4996: 'strcpy': This function or variable may be unsafe. Consider using strcpy_s instead.",
            "Fix C4996 in MSVC: replace unsafe CRT functions such as strcpy and sprintf, or POSIX names, instead of hiding the warning.",
            "MSVC marks some C runtime functions as unsafe or deprecated. C4996 is a warning, but it stops the build when "
            + "<strong>SDL checks</strong> (<code>/sdl</code>) or <strong>Treat Warnings As Errors</strong> are on, as in new projects.",
            [
                ("A string function can overflow its buffer.", "Prefer <code>std::string</code>, or the bounded functions such as "
                    + "<code>strcpy_s</code> and <code>snprintf</code>."),
                ("A POSIX name is used.", "Functions such as <code>open</code> or <code>strdup</code> have ISO C++ names with an underscore: "
                    + "<code>_open</code>, <code>_strdup</code>."),
                ("Portable code must keep the standard functions.", "Define <code>_CRT_SECURE_NO_WARNINGS</code> in the project's preprocessor "
                    + "definitions, for that project only, rather than disabling C4996 for everything: it also reports your own "
                    + "<code>[[deprecated]]</code> functions."),
            ],
            ["C2065"]),
        new("MSB8020", "build tools cannot be found",
            "error MSB8020: The build tools for v142 (Platform Toolset = 'v142') cannot be found.",
            "Fix MSB8020 in Visual Studio: install the missing platform toolset or retarget the project to the installed one.",
            "The project asks for a version of the MSVC compiler, its platform toolset, that is not installed in this Visual Studio.",
            [
                ("The project comes from an older Visual Studio.", "Right-click the solution and choose <strong>Retarget solution</strong>, or set "
                    + "<strong>General &gt; Platform Toolset</strong> to the installed toolset, such as v143."),
                ("The project must keep its toolset.", "Install it from the Visual Studio Installer: <strong>Individual components</strong>, "
                    + "MSVC build tools of that version."),
                ("A build server lacks the toolset.", "Install the same Build Tools components on the server, or pass "
                    + "<code>/p:PlatformToolset=v143</code> to MSBuild."),
            ],
            ["MSB8036", "C1083"]),
        new("MSB8036", "Windows SDK version not found",
            "error MSB8036: The Windows SDK version 10.0.17763.0 was not found.",
            "Fix MSB8036: install the Windows SDK version the project asks for, or retarget it to an installed one.",
            "The project names a Windows SDK version that is not installed.",
            [
                ("The project names an old SDK.", "Set <strong>General &gt; Windows SDK Version</strong> to <strong>10.0 (latest installed "
                    + "version)</strong>, or choose <strong>Retarget solution</strong>."),
                ("The project needs that exact SDK.", "Install it from the Visual Studio Installer, under <strong>Individual "
                    + "components</strong>."),
            ],
            ["MSB8020", "C1083"]),
        new("LNK2005", "symbol already defined",
            "error LNK2005: \"int counter\" (?counter@@3HA) already defined in main.obj",
            "Fix LNK2005 already defined in Visual Studio: definitions in headers, included .cpp files, and mixed runtime libraries.",
            "The linker found two definitions of the same function or variable. C++ allows one definition per program; LNK1169 usually "
            + "follows with the number of symbols defined more than once.",
            [
                ("A variable is defined in a header.", "Every <code>.cpp</code> file that includes the header defines it again. Declare it "
                    + "<code>extern int counter;</code> in the header and define it in one <code>.cpp</code> file, or make it "
                    + "<code>inline int counter = 0;</code> in C++17."),
                ("A function is defined in a header without <code>inline</code>.", "Mark it <code>inline</code>, or keep only its "
                    + "declaration in the header and move its body to a <code>.cpp</code> file. Member functions defined inside the class "
                    + "are already inline."),
                ("A <code>.cpp</code> file is included.", "<code>#include \"util.cpp\"</code> compiles that file twice. Include its header "
                    + "instead."),
                ("Runtime library symbols are defined twice.", "Symbols already defined in <code>LIBCMT.lib</code> or "
                    + "<code>MSVCRT.lib</code> mean that libraries built with <code>/MT</code> and <code>/MD</code> are mixed: use the same "
                    + "runtime everywhere, as for <a href=\"/errors/lnk2038\">LNK2038</a>."),
                ("Two libraries define the same symbol.", "Link only one of them, or rename the symbol in the code you control."),
            ],
            ["LNK2038", "LNK2019"]),
        new("LNK1120", "unresolved externals",
            "fatal error LNK1120: 1 unresolved externals",
            "LNK1120 counts the unresolved external symbols of a link: fix the LNK2019 and LNK2001 errors reported before it.",
            "LNK1120 is a summary: it ends the link and counts the symbols the linker could not resolve. The errors to fix are the "
            + "<a href=\"/errors/lnk2019\">LNK2019</a> and <a href=\"/errors/lnk2001\">LNK2001</a> errors listed before it.",
            [
                ("LNK2019 errors precede it.", "Each one names a function used but never defined. See <a href=\"/errors/lnk2019\">how to fix "
                    + "LNK2019</a>."),
                ("LNK2001 errors precede it.", "Each one names a static member, a virtual function, or a variable never defined. See "
                    + "<a href=\"/errors/lnk2001\">how to fix LNK2001</a>."),
                ("The Error List shows only LNK1120.", "Open the Build output: it lists every unresolved symbol, with the object file that "
                    + "uses it."),
            ],
            ["LNK2019", "LNK2001"]),
        new("LNK1168", "cannot open file for writing",
            "fatal error LNK1168: cannot open C:\\Projects\\App\\x64\\Debug\\App.exe for writing",
            "Fix LNK1168 cannot open for writing: the program you build is still running or another process locks it.",
            "The linker could not overwrite the program it builds, because another process holds the file open.",
            [
                ("The program is still running.", "Close it, or stop debugging. A console program that waits for a key, or a process that "
                    + "hangs after its window closed, keeps the file locked: end it in Task Manager."),
                ("Another tool holds the file.", "An antivirus scanning the new file, a profiler, or a process that loaded the DLL can lock it "
                    + "for a moment: build again, or close that tool."),
                ("The file is read-only.", "Clear the read-only attribute of the output file or folder."),
            ],
            ["LNK1104"]),
        new("C2039", "is not a member of",
            "error C2039: 'filesystem': is not a member of 'std'",
            "Fix C2039 is not a member of in MSVC: typos, missing headers, the C++ language standard, and members of another class.",
            "The name after <code>.</code>, <code>-&gt;</code>, or <code>::</code> is not a member of that class or namespace, as far as "
            + "the compiler knows at that point.",
            [
                ("The member name is misspelled.", "Check the spelling and the case, for example <code>push_back</code>."),
                ("The header that declares it is not included.", "<code>std::filesystem</code> needs <code>&lt;filesystem&gt;</code>, "
                    + "<code>std::optional</code> needs <code>&lt;optional&gt;</code>: include the header of what you use."),
                ("The member needs a newer C++ standard.", "<code>std::filesystem</code> needs C++17, <code>starts_with</code> C++20: set "
                    + "<strong>C/C++ &gt; Language &gt; C++ Language Standard</strong>."),
                ("The member belongs to another class.", "The variable may have another type than you think, such as a pointer that needs "
                    + "<code>-&gt;</code>, or a base class that does not declare the member."),
            ],
            ["C2065"]),
        new("C2440", "cannot convert",
            "error C2440: 'initializing': cannot convert from 'const char [6]' to 'char *'",
            "Fix C2440 cannot convert in MSVC: string literals, const pointers, void pointers, and enum class values.",
            "The compiler has no implicit conversion from the type of the value to the type it is assigned, returned, or cast to.",
            [
                ("A string literal is assigned to <code>char*</code>.", "String literals are constant. Since conformance mode "
                    + "(<code>/permissive-</code>) is on in new projects, write <code>const char*</code> or use <code>std::string</code>."),
                ("A <code>const</code> pointer becomes non-const.", "Make the destination <code>const</code> too, rather than casting "
                    + "<code>const</code> away."),
                ("A <code>void*</code> becomes a typed pointer.", "C++ needs an explicit <code>static_cast&lt;T*&gt;</code>, for example on "
                    + "the result of <code>malloc</code>."),
                ("An <code>enum class</code> is used as an integer.", "Scoped enumerations do not convert implicitly: use "
                    + "<code>static_cast&lt;int&gt;</code>."),
                ("The types are unrelated.", "No cast makes unrelated types compatible safely: check that you use the variable you meant."),
            ],
            ["C2664"]),
        new("C2664", "cannot convert argument",
            "error C2664: 'int MessageBoxW(HWND,LPCWSTR,LPCWSTR,UINT)': cannot convert argument 2 from 'const char [6]' to 'LPCWSTR'",
            "Fix C2664 cannot convert argument in MSVC: Unicode strings, references to temporaries, and const arguments.",
            "An argument of a function call cannot be converted to the type of its parameter.",
            [
                ("A narrow string is passed to a Unicode Windows function.", "With <strong>Character Set</strong> set to Unicode, "
                    + "<code>MessageBox</code> is <code>MessageBoxW</code> and expects wide strings: write <code>L\"Hello\"</code>, call "
                    + "<code>MessageBoxA</code>, or use <code>TEXT(\"Hello\")</code>."),
                ("A temporary is passed to a non-const reference.", "A parameter <code>std::string&amp;</code> does not accept a literal or a "
                    + "temporary: take <code>const std::string&amp;</code> when the function does not change it."),
                ("A const object is passed to a non-const parameter.", "Make the parameter <code>const</code>, or pass a copy."),
                ("The arguments are in the wrong order.", "Compare the call with the declaration the message shows; another overload may be "
                    + "the one you meant."),
            ],
            ["C2440"]),
        new("C4430", "missing type specifier",
            "error C4430: missing type specifier - int assumed. Note: C++ does not support default-int",
            "Fix C4430 missing type specifier in MSVC: unknown type names, missing includes, circular includes, and missing return types.",
            "The compiler expected a type and did not find one. Most often, a type name is unknown at that point, and C2143 or C2061 errors "
            + "come with it.",
            [
                ("The type is not declared yet.", "Include the header that declares it, before the line that uses it."),
                ("Two headers include each other.", "With a circular include, one class is not declared when the other uses it. Replace the "
                    + "include with a forward declaration (<code>class Widget;</code>) where a pointer or a reference is enough."),
                ("A function has no return type.", "Write it, for example <code>void</code> or <code>int</code>: C++ has no default "
                    + "<code>int</code>."),
                ("The type is in a namespace.", "Qualify it, for example <code>std::string</code>."),
            ],
            ["C2065", "C2011"]),
        new("C2011", "type redefinition",
            "error C2011: 'sockaddr': 'struct' type redefinition",
            "Fix C2011 type redefinition in MSVC: include guards, duplicate definitions, and winsock.h against winsock2.h.",
            "The compiler saw the definition of a class, struct, or enum twice in the same file, usually through headers.",
            [
                ("A header has no include guard.", "Add <code>#pragma once</code> at the top of the header, so that including it twice "
                    + "defines its types once."),
                ("Two headers define the same type.", "Keep one definition, in one header, and include it from the other."),
                ("<code>windows.h</code> is included before <code>winsock2.h</code>.", "<code>windows.h</code> includes the old "
                    + "<code>winsock.h</code>, which redefines <code>sockaddr</code>: include <code>winsock2.h</code> first, or define "
                    + "<code>WIN32_LEAN_AND_MEAN</code> before <code>windows.h</code>."),
            ],
            ["C4430"]),
        new("C1010", "unexpected end of file while looking for precompiled header",
            "fatal error C1010: unexpected end of file while looking for precompiled header. Did you forget to add '#include \"pch.h\"' "
            + "to your source?",
            "Fix C1010 in Visual Studio: include the precompiled header first, or turn precompiled headers off for that file.",
            "The project uses a precompiled header, and this file never includes it.",
            [
                ("The file does not include the precompiled header.", "Add <code>#include \"pch.h\"</code>, or <code>stdafx.h</code> in older "
                    + "projects, as the first line of the file."),
                ("The file should not use it.", "For C files and third-party sources, set <strong>C/C++ &gt; Precompiled Headers &gt; "
                    + "Precompiled Header</strong> to <strong>Not Using Precompiled Headers</strong> in that file's properties."),
                ("The name does not match the setting.", "The include must name the file set in <strong>Precompiled Header File</strong>, "
                    + "exactly."),
            ],
            ["C2065"]),
        new("C2280", "attempting to reference a deleted function",
            "error C2280: 'std::unique_ptr<Widget,std::default_delete<Widget>>::unique_ptr(const std::unique_ptr<Widget,"
            + "std::default_delete<Widget>> &)': attempting to reference a deleted function",
            "Fix C2280 attempting to reference a deleted function: copies of move-only types such as unique_ptr, mutex, and thread.",
            "The code calls a function that is deleted, most often the copy constructor or the copy assignment of a type that can only be "
            + "moved.",
            [
                ("A move-only object is copied.", "<code>std::unique_ptr</code>, <code>std::thread</code>, and <code>std::mutex</code> cannot be "
                    + "copied: pass them by reference, or transfer them with <code>std::move</code>."),
                ("A class that contains one is copied.", "A class with a <code>unique_ptr</code> member is move-only too: move it into "
                    + "containers (<code>push_back(std::move(item))</code> or <code>emplace_back</code>), or define its copy yourself."),
                ("A lambda that owns one is stored in <code>std::function</code>.", "<code>std::function</code> requires a copyable callable: "
                    + "use <code>std::move_only_function</code> in C++23, or a <code>std::shared_ptr</code>."),
                ("A member makes assignment impossible.", "A <code>const</code> or reference member deletes the copy assignment: assign "
                    + "member by member, or store a pointer."),
            ],
            ["C2440"]),
    ];

    public static IResult Errors(SiteOptions site) => Page("Fix common MSVC build errors: LNK2019, C1083, C2065 and more",
        "Guides to common Visual Studio C++ compiler, linker, and MSBuild errors: what each means, why it happens, and how to fix it.",
        "/errors", site, $$"""
        <h1>Fix common MSVC build errors</h1>
        <p class="lead">What the most frequent Visual Studio C++ compiler, linker, and MSBuild errors mean, why they happen, and how to fix
        each cause.</p>
        {{GuideGroup("Linker errors", "LNK")}}
        {{GuideGroup("Compiler errors and warnings", "C")}}
        {{GuideGroup("MSBuild errors", "MSB")}}
        {{GuideCallToAction(site)}}
        """);

    public static IResult Error(SiteOptions site, string code)
    {
        var guide = Guides.FirstOrDefault(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase));
        if (guide == null)
        {
            return Results.NotFound();
        }
        var causes = new StringBuilder();
        foreach (var (cause, fix) in guide.Causes)
        {
            causes.Append("<li><strong>").Append(cause).Append("</strong> ").Append(fix).Append("</li>");
        }
        var related = string.Join(", ", guide.Related.Select(other =>
            "<a href=\"/errors/" + other.ToLowerInvariant() + "\">" + other + "</a>"));
        return Page(guide.Code + ": " + guide.Title + " - how to fix it in Visual Studio", guide.Description, guide.Path, site, $$"""
            <p class="muted"><a href="/errors">MSVC build errors</a> &gt; {{guide.Code}}</p>
            <h1>{{guide.Code}}: {{Encode(guide.Title)}}</h1>
            <pre><code>{{Encode(guide.Message)}}</code></pre>
            <p class="lead">{{guide.Intro}}</p>
            <h2>Causes and fixes</h2>
            <ol class="causes">{{causes}}</ol>
            <h2>Fix {{guide.Code}} with CppPilot</h2>
            <p>CppPilot reads the error, your code, and the project settings Visual Studio evaluates for the active configuration, then explains
            which of these causes applies. Choose <strong>Fix</strong> and the AI corrects it; CppPilot rebuilds the project and checks that the
            error is gone. Every change appears in Visual Studio for your approval.</p>
            {{GuideCallToAction(site)}}
            <p>Related errors: {{related}}. See <a href="/errors">all guides</a>.</p>
            """, Article(site, guide));
    }

    public static IResult GetStarted(SiteOptions site) => Page("Get started with CppPilot in Visual Studio",
        "Install CppPilot, connect Codex, Claude, or CppPilot Cloud, and fix your first C++ build error in Visual Studio.",
        "/get-started", site, $$"""
        <h1>Get started with CppPilot</h1>
        <p class="lead">Install the extension, choose the AI, and fix your first build error, in a few minutes.</p>
        <p><a class="button" href="{{Encode(site.MarketplaceUrl)}}">Get CppPilot free</a></p>
        <ol class="steps">
          <li><h2>Install CppPilot</h2>
          <p>In Visual Studio 2022 or later, open <strong>Extensions &gt; Manage Extensions</strong>, search for CppPilot, install it, and
          restart Visual Studio. You can also install it from the <a href="{{Encode(site.MarketplaceUrl)}}">Visual Studio Marketplace</a>.
          A separate CppPilot package exists for Visual Studio 2019. The MSVC C++ build tools are required, and Git for reviews.</p></li>
          <li><h2>Choose the AI</h2>
          <p>Open <strong>Extensions &gt; CppPilot &gt; AI CLI Settings...</strong> and pick one:</p>
          <ul>
            <li><strong>Codex CLI</strong>, with your ChatGPT account. When Codex is not signed in, CppPilot offers <strong>Sign In</strong>,
            which starts the official <code>codex login</code> in your browser.</li>
            <li><strong>Claude Code CLI</strong>, with your Claude account. If Claude reports that it is not signed in, run
            <code>claude</code> once in a terminal to sign in.</li>
            <li><strong>CppPilot Cloud</strong>, with no AI account: sign in with your email address and start with the
            <a href="/pricing">free plan</a>. CppPilot downloads the official Codex CLI, verifies it, and runs no installer.</li>
          </ul>
          <p>When neither Codex nor Claude is installed, <strong>Extensions &gt; CppPilot &gt; Home</strong> offers CppPilot Cloud or the
          official installation guides.</p></li>
          <li><h2>Fix your first build error</h2>
          <p>Build your solution. When it fails, choose <strong>Extensions &gt; CppPilot &gt; Check Last Build Errors</strong>, or
          right-click an error in the Error List and choose <strong>Fix with CppPilot</strong>. Pick an error and choose <strong>Fix</strong>,
          or <strong>Fix all errors</strong>: CppPilot explains the cause, corrects the code, rebuilds, and checks the result. Every command
          or file change the AI asks for appears for your approval.</p></li>
          <li><h2>Go further</h2>
          <ul>
            <li><strong>Review before you commit:</strong> <strong>Review with CppPilot</strong> in the Git Changes window.</li>
            <li><strong>Crashes:</strong> when the debugger breaks on an exception, CppPilot offers to explain it; <strong>Extensions &gt;
            CppPilot &gt; Analyze Crash Dump...</strong> opens a <code>.dmp</code> file.</li>
            <li><strong>Build settings:</strong> right-click the solution and choose <strong>CppPilot &gt; Analyze Solution</strong>.</li>
            <li><strong>Questions about your code:</strong> right-click a selection and choose <strong>Explain with CppPilot</strong>, or open
            <strong>Extensions &gt; CppPilot &gt; AI Chat...</strong> with your own Codex or Claude account.</li>
          </ul></li>
        </ol>
        <p>Stuck on a specific error? See the <a href="/errors">guides to common MSVC build errors</a>.</p>
        """);

    private static string GuideGroup(string title, string prefix) =>
        "<h2>" + title + "</h2><div class=\"grid\">" + string.Concat(Guides
            .Where(guide => guide.Code.StartsWith(prefix, StringComparison.Ordinal) && char.IsDigit(guide.Code[prefix.Length]))
            .Select(guide => "<a class=\"card guide\" href=\"" + guide.Path + "\"><h3>" + guide.Code + "</h3><p>" + Encode(guide.Title)
                + "</p></a>")) + "</div>";

    private static string GuideCallToAction(SiteOptions site) => $$"""
        <section class="cta">
          <h2>Let the AI fix it in Visual Studio</h2>
          <p>CppPilot is a free extension that explains and fixes MSVC build errors with Codex, Claude, or CppPilot Cloud.</p>
          <p><a class="button" href="{{Encode(site.MarketplaceUrl)}}">Get CppPilot free</a>
          <a class="button secondary" href="/get-started">Get started</a></p>
        </section>
        """;

    // Lets search engines show a guide as a technical article of the site.
    private static string Article(SiteOptions site, Guide guide) =>
        "<script type=\"application/ld+json\">" + JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "TechArticle",
            ["headline"] = guide.Code + ": " + guide.Title,
            ["description"] = guide.Description,
            ["url"] = site.Url + guide.Path,
            ["about"] = "Microsoft Visual C++ (MSVC)",
            ["publisher"] = new Dictionary<string, string> { ["@type"] = "Organization", ["name"] = "CppPilot", ["url"] = site.Url + "/" },
        }) + "</script>";
}
