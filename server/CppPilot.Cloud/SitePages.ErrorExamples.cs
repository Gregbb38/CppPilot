namespace CppPilot.Cloud;

public static partial class SitePages
{
    private sealed record ErrorExample(string Before, string After, string Caption);

    // One focused illustration per cause, in the same order as Guides.
    private static readonly IReadOnlyDictionary<string, ErrorExample[]> ErrorExamples =
        new Dictionary<string, ErrorExample[]>
        {
            ["LNK2019"] =
            [
                new("// main.cpp\nint Compute(int);\nint main() { return Compute(3); }\n// No definition is linked.", "// compute.cpp (compiled in the project)\nint Compute(int value) { return value * 2; }", "A declaration permits compilation; the linker also needs a definition."),
                new("On disk: compute.cpp\nApp.vcxproj: main.cpp only\nmain.obj -> Compute unresolved", "Solution Explorer > App > Add > Existing Item\nSelect compute.cpp\nmain.obj + compute.obj -> App.exe", "A file on disk must also be compiled by the project."),
                new("main.obj -> Compress unresolved\nAdditional Dependencies: inherited values only", "Linker > Input > Additional Dependencies\ncompression.lib;%(AdditionalDependencies)\nLinker > General > Additional Library Directories\n$(SolutionDir)lib\\$(Platform);%(AdditionalLibraryDirectories)", "Use the library and folder for the active platform and configuration."),
                new("// api.h\nint Compute(int);\n// compute.cpp\nint Compute(double x) { return int(x); }", "// compute.cpp\n#include \"api.h\"\nint Compute(int x) { return x; }", "These parameter types name different functions. Include the declaration in the implementation."),
                new("// api.h, consumed by C++\nint c_compute(int);\n// Definition compiled as C", "// api.h, shared by C and C++\n#ifdef __cplusplus\nextern \"C\" {\n#endif\nint c_compute(int);\n#ifdef __cplusplus\n}\n#endif", "The guard keeps the header valid in C while requesting C linkage in C++."),
                new("// twice.h\ntemplate<class T> T twice(T);\n// twice.cpp, invisible to callers\ntemplate<class T> T twice(T x) { return x + x; }", "// twice.h\n#pragma once\ntemplate<class T>\nT twice(T x) { return x + x; }", "Make the template definition visible where instantiated, or provide explicit instantiations."),
                new("App: x64\nLibrary folder: lib\\x86", "App: x64\nLibrary folder: lib\\x64", "The actual library architecture must match. A mismatch can also produce LNK1112."),
                new("int main() { return 0; }\nLinker > System > SubSystem: Windows", "int main() { return 0; }\nLinker > System > SubSystem: Console (/SUBSYSTEM:CONSOLE)", "A console program uses main; a Windows GUI program needs the appropriate WinMain entry point."),
            ],
            ["LNK2001"] =
            [
                new("// counter.h\nstruct Counter { static int count; };", "// counter.cpp\n#include \"counter.h\"\nint Counter::count = 0;", "Define the static member in one translation unit, or use inline static in C++17."),
                new("// worker.h\nstruct Worker { virtual ~Worker(); };\n// Destructor body missing", "// worker.cpp\n#include \"worker.h\"\nWorker::~Worker() = default;", "A declared non-pure virtual function needs a definition when used."),
                new("// state.h\nextern int total;\n// No definition anywhere", "// state.cpp\n#include \"state.h\"\nint total = 0;", "extern declares storage defined elsewhere; it does not create that storage here."),
                new("state.cpp -> state.obj\nApp links main.obj only", "App compiles main.cpp and state.cpp\nLink: main.obj + state.obj", "Ensure the object or library containing the definition reaches the linker."),
            ],
            ["LNK1104"] =
            [
                new("File: thirdparty\\lib\\mylib.lib\nLibrary search path: empty", "Linker > General > Additional Library Directories\n$(SolutionDir)thirdparty\\lib;%(AdditionalLibraryDirectories)", "Add the containing folder and preserve inherited directories."),
                new("App starts linking -> Core.lib absent\nCore has not built", "App > Add > Reference > Projects > Core\nCore builds -> Core.lib -> App links", "A C++ static-library project reference expresses build order and the library to link."),
                new("Build: Release | x64\nLibrary folder: lib\\Win32\\Debug", "Library folder:\n$(SolutionDir)lib\\$(Platform)\\$(Configuration)\nExample: lib\\x64\\Release", "Make the evaluated macros match the library's actual folder layout."),
                new("App.exe is running\nLinker tries to overwrite App.exe", "Close App.exe or stop its debug session\nBuild App again", "If the process has exited, identify the other tool holding the output file."),
            ],
            ["LNK2038"] =
            [
                new("App:  /MD\nCore: /MT", "App:  /MD\nCore: /MD\nDebug variants: /MDd in both", "Use compatible runtime settings across the linked objects and libraries."),
                new("App: Debug (/MDd)\nLibrary: lib\\Release\\Core.lib", "App: Debug (/MDd)\nLibrary: lib\\Debug\\Core.lib (/MDd)", "Match the configuration and runtime; iterator debugging settings must agree too."),
                new("Project default: /MDd\nlegacy.cpp override: /MTd", "legacy.cpp > Properties\nC/C++ > Code Generation > Runtime Library\nRemove the per-file override; inherit /MDd", "Check the source file's properties as well as the project's."),
                new("App: /MD\nvcpkg library: x64-windows-static (/MT)", "App: /MD\nvcpkg library: x64-windows-static-md (/MD)\nRebuild the dependency for this triplet", "Select a matching library build; renaming its .lib cannot change the runtime."),
            ],
            ["C2065"] =
            [
                new("int count = 3;\nint result = Count;", "int count = 3;\nint result = count;", "Identifiers are case-sensitive."),
                new("// <string> missing\nstd::string name = \"Ada\";", "#include <string>\nstd::string name = \"Ada\";", "Include the type's header. The exact diagnostic can vary with context."),
                new("#include <iostream>\nvoid greet() { cout << \"Hello\"; }", "#include <iostream>\nvoid greet() { std::cout << \"Hello\"; }", "A header does not import its names into the global namespace."),
                new("void run() {\n    if (true) { int count = 3; }\n    int result = count;\n}", "void run() {\n    int count = 3;\n    if (true) { count = 4; }\n    int result = count;\n}", "Declare the variable in the scope where it is needed."),
                new("// /Yu\"pch.h\" enabled\n#include \"widget.h\"\n#include \"pch.h\"\nWidget widget;", "#include \"pch.h\"\n#include \"widget.h\"\nWidget widget;", "With /Yu, MSVC skips source before the precompiled-header include."),
                new("#ifdef ENABLE_TRACE\nint traceLevel = 1;\n#endif\nint level = traceLevel;", "#ifdef ENABLE_TRACE\nint traceLevel = 1;\nint level = traceLevel;\n#endif", "Guard the use consistently or provide a value in configurations without this feature."),
            ],
            ["C1083"] =
            [
                new("File: thirdparty\\include\\json.hpp\n#include <json.hpp>\nInclude folder: not configured", "C/C++ > General > Additional Include Directories\n$(ProjectDir)thirdparty\\include;%(AdditionalIncludeDirectories)", "The compiler searches its configured directories, not every repository folder."),
                new("Debug | Win32: include directory set\nRelease | x64: include directory missing", "Project Properties\nConfiguration: All Configurations\nPlatform: All Platforms\nAdd the dependency include directory", "Apply to all configurations only if they share this dependency path."),
                new("// config.h is beside main.cpp\n#include <config.h>\n// Its folder is not on the include path.", "// Search beside the including file first.\n#include \"config.h\"", "Quoted includes search locally first; angle brackets use configured include paths."),
                new("File: include\\lib\\file.h\nInclude directory: include\\lib\n#include <lib/file.h>", "File: include\\lib\\file.h\nInclude directory: include\n#include <lib/file.h>", "The include directory plus the directive must resolve to the actual file."),
                new("#include <windows.h>\n// Windows SDK headers not installed", "Visual Studio Installer > Modify\nDesktop development with C++\nSelect the required Windows SDK", "For an external library, restore that dependency instead of changing the Windows SDK."),
            ],
            ["C4996"] =
            [
                new("#include <cstring>\nvoid greet() {\n    char text[8];\n    std::strcpy(text, \"Hello\");\n}", "#include <string>\nvoid greet() {\n    std::string text = \"Hello\";\n}", "An owned string removes the fixed-buffer copy; keep buffer sizes explicit when using C APIs."),
                new("#include <cstdio>\nvoid ask() {\n    char name[32];\n    int age = 0;\n    std::scanf(\"%31s %d\", name, &age);\n}", "#include <cstdio>\nvoid ask() {\n    char name[32];\n    int age = 0;\n    scanf_s(\"%31s %d\", name, static_cast<unsigned>(sizeof name), &age);\n}", "The size follows the buffer, as an unsigned value, for each %s, %c, or %[ conversion."),
                new("#include <cstdio>\nvoid load() {\n    FILE* file = std::fopen(\"settings.txt\", \"r\");\n    if (file) std::fclose(file);\n}", "#include <fstream>\nvoid load() {\n    std::ifstream file(\"settings.txt\");\n    if (!file) return;\n}", "In C, fopen_s(&file, \"settings.txt\", \"r\") returns 0 when the file is open."),
                new("#include <cstdio>\n#define _CRT_SECURE_NO_WARNINGS // Too late\n#include <cstring>\nvoid copy(char* to, const char* from) {\n    std::strcpy(to, from);\n}", "#define _CRT_SECURE_NO_WARNINGS // Before any header\n#include <cstdio>\n#include <cstring>\nvoid copy(char* to, const char* from) {\n    std::strcpy(to, from);\n}", "In the project: _CRT_SECURE_NO_WARNINGS;%(PreprocessorDefinitions), for All Configurations. This opt-out does not repair unsafe code."),
                new("#include <ctime>\nstd::tm today() {\n    std::time_t now = std::time(nullptr);\n    return *std::localtime(&now);\n}", "#include <ctime>\nstd::tm today() {\n    std::time_t now = std::time(nullptr);\n    std::tm local{};\n    localtime_s(&local, &now);\n    return local;\n}", "_dupenv_s allocates a copy of the variable: release it with free."),
                new("#include <cstdlib>\n#include <cstring>\nvoid keep(const char* name) {\n    char* copy = strdup(name);\n    std::free(copy);\n}", "#include <cstdlib>\n#include <cstring>\nvoid keep(const char* name) {\n    char* copy = _strdup(name);\n    std::free(copy);\n}", "Use MSVC's documented CRT name and release the allocated memory."),
                new("#include <winsock2.h>\nunsigned long loopback() {\n    return inet_addr(\"127.0.0.1\");\n}", "#include <winsock2.h>\n#include <ws2tcpip.h>\nunsigned long loopback() {\n    in_addr address{};\n    inet_pton(AF_INET, \"127.0.0.1\", &address);\n    return address.s_addr;\n}", "Link ws2_32.lib; inet_pton returns 1 when the address is valid."),
                new("[[deprecated(\"use open_session(int timeoutMs)\")]]\nvoid open_session();\nvoid open_session(int timeoutMs);\nvoid start() { open_session(); }", "[[deprecated(\"use open_session(int timeoutMs)\")]]\nvoid open_session();\nvoid open_session(int timeoutMs);\nvoid start() { open_session(1000); }", "The message repeats the reason: C4996 'open_session': use open_session(int timeoutMs)."),
                new("#include <iterator>\nstruct Range\n    : std::iterator<std::forward_iterator_tag, int> {};", "#include <cstddef>\n#include <iterator>\nstruct Range {\n    using iterator_category = std::forward_iterator_tag;\n    using value_type = int;\n    using difference_type = std::ptrdiff_t;\n    using pointer = int*;\n    using reference = int&;\n};", "For <codecvt>, the message suggests MultiByteToWideChar and WideCharToMultiByte instead."),
            ],
            ["MSB8020"] =
            [
                new("Platform Toolset: v142\nInstalled compiler: v143 only", "General > Platform Toolset: v143\nRebuild dependencies as needed", "Retarget only if the project can move to the installed compiler."),
                new("Project requires v142\nMachine has no v142 compiler", "Visual Studio Installer > Individual components\nInstall MSVC v142 build tools", "Install the required toolset if compatibility prevents retargeting."),
                new("Build agent: v143 installed\nProject defaults to v142", "MSBuild App.vcxproj /p:PlatformToolset=v143", "Override only when v143 is installed and compatible with the project and its dependencies."),
            ],
            ["MSB8036"] =
            [
                new("Windows SDK Version: 10.0.17763.0\nThat SDK is not installed", "General > Windows SDK Version\n10.0 (latest installed version)", "Retarget if the project does not require a specific SDK release."),
                new("Project requires SDK 10.0.17763.0\nThat SDK is not installed", "Visual Studio Installer > Individual components\nInstall the required SDK if available\nOtherwise obtain it from Microsoft's SDK archive", "Keep the pinned version when reproducibility or compatibility requires it."),
            ],
            ["LNK2005"] =
            [
                new("// state.h, included by a.cpp and b.cpp\nint counter = 0;", "// state.h\nextern int counter;\n// state.cpp\nint counter = 0;", "Define the variable in one source file. Include guards cannot prevent definitions across translation units."),
                new("// util.h, included by a.cpp and b.cpp\nint twice(int x) { return x + x; }", "// util.h\n#pragma once\ninline int twice(int x) { return x + x; }", "An inline function can have matching definitions in multiple translation units."),
                new("// main.cpp\n#include \"util.cpp\"\n// util.cpp also compiled separately", "// main.cpp\n#include \"util.h\"\n// Compile util.cpp once as a project source.", "Include declarations from a header and link the separately compiled implementation."),
                new("App.obj: /MD\nLegacy.lib: /MT\nConflicting CRT definitions", "App.obj: /MD\nLegacy.lib: rebuilt with /MD", "Correct the runtime mismatch rather than suppressing duplicate symbols."),
                new("App -> OldMath.lib -> Compute\nApp -> NewMath.lib -> Compute", "App -> NewMath.lib -> Compute\nRemove the redundant OldMath.lib dependency", "Link one implementation, or rename symbols if both are needed and you control their source."),
            ],
            ["LNK1120"] =
            [
                new("LNK2019: unresolved external symbol Compute\nLNK1120: 1 unresolved externals", "Investigate the preceding LNK2019\nAdd the missing definition or library\nRebuild and check the summary again", "LNK1120 counts unresolved symbols; it is not a separate root cause."),
                new("LNK2001: unresolved external symbol Counter::count\nLNK1120: 1 unresolved externals", "// counter.cpp, with counter.h included\nint Counter::count = 0;\n// Compile and link this source.", "In this case, correct the missing static-member definition."),
                new("Error List: LNK1120 only\nNo symbol name visible", "View > Output > Show output from: Build\nRead LNK2019 / LNK2001 lines above LNK1120", "The full Build output contains the individual unresolved-symbol diagnostics."),
            ],
            ["LNK1168"] =
            [
                new("App.exe still running\nLink -> cannot overwrite App.exe", "Debug > Stop Debugging\nOr close the standalone App process\nBuild again", "Check Task Manager if the program remains alive after its window closes."),
                new("A profiler holds App.dll\nLink -> cannot open for writing", "Close the tool or unload App.dll\nRetry after the file lock is released", "Identify the file-lock holder before changing project settings."),
                new("Output App.exe: Read-only checked", "App.exe > Properties > General\nClear Read-only, apply, and rebuild", "Check output-directory permissions if clearing the attribute is insufficient."),
            ],
            ["C2039"] =
            [
                new("#include <vector>\nvoid add() {\n    std::vector<int> items;\n    items.pushback(1);\n}", "#include <vector>\nvoid add() {\n    std::vector<int> items;\n    items.push_back(1);\n}", "Use the exact member name declared by the type."),
                new("// C++17, but <filesystem> missing\nauto path = std::filesystem::path{\"data\"};", "#include <filesystem>\nauto path = std::filesystem::path{\"data\"};", "The language-standard setting does not replace the required header."),
                new("#include <string>\n// Compiled as C++17\nbool test(const std::string& s) {\n    return s.starts_with(\"A\");\n}", "C/C++ > Language > C++ Language Standard\nISO C++20 Standard (/std:c++20)", "starts_with is a C++20 member; select the required standard or use an older equivalent."),
                new("struct Base {};\nstruct Derived : Base { void run(); };\nvoid call(Base& value) { value.run(); }", "struct Base {};\nstruct Derived : Base { void run(); };\nvoid call(Derived& value) { value.run(); }", "The static type must declare the member. Change the interface only when callers really have a Derived."),
            ],
            ["C2440"] =
            [
                new("char* name = \"Hello\";", "const char* name = \"Hello\";", "For mutable text, create an owned array or std::string instead."),
                new("const int value = 3;\nint* pointer = &value;", "const int value = 3;\nconst int* pointer = &value;", "Preserve constness rather than casting away protection from a read-only object."),
                new("int value = 3;\nvoid* raw = &value;\nint* pointer = raw;", "int value = 3;\nvoid* raw = &value;\nint* pointer = static_cast<int*>(raw);", "This cast is valid because raw actually points to a live int."),
                new("enum class Mode { read, write };\nint value = Mode::read;", "enum class Mode { read, write };\nint value = static_cast<int>(Mode::read);", "A scoped enumeration requires an explicit conversion to its numeric value."),
                new("struct Point { int x, y; };\nPoint point{1, 2};\nint x = point;", "struct Point { int x, y; };\nPoint point{1, 2};\nint x = point.x;", "Select the intended member rather than casting unrelated types."),
            ],
            ["C2664"] =
            [
                new("MessageBoxW(nullptr, \"Hello\", \"App\", MB_OK);", "MessageBoxW(nullptr, L\"Hello\", L\"App\", MB_OK);", "With windows.h included, the W API takes wide strings. Both text arguments need the L prefix."),
                new("#include <string>\nvoid show(std::string& text) {}\nvoid run() { show(std::string{\"Hello\"}); }", "#include <string>\nvoid show(const std::string& text) {}\nvoid run() { show(std::string{\"Hello\"}); }", "A const reference accepts a temporary when the function only reads it."),
                new("void inspect(int* value) {}\nvoid run() {\n    const int n = 3;\n    inspect(&n);\n}", "void inspect(const int* value) {}\nvoid run() {\n    const int n = 3;\n    inspect(&n);\n}", "Make the parameter read-only when the function does not modify the object."),
                new("void send(const char* host, int port);\nvoid run() { send(443, \"example.com\"); }", "void send(const char* host, int port);\nvoid run() { send(\"example.com\", 443); }", "Compare argument order with the declaration named in the diagnostic."),
            ],
            ["C4430"] =
            [
                new("// widget.h not included\nWidget makeWidget();", "#include \"widget.h\"\nWidget makeWidget();", "The return type must be known before the function declaration."),
                new("// a.h includes b.h; b.h includes a.h\n// A is not yet declared in b.h\nstruct B { A* owner; };", "// b.h\n#pragma once\nclass A;\nstruct B { A* owner; };", "A forward declaration suffices for a pointer and breaks the header cycle."),
                new("Compute(int value) { return value * 2; }", "int Compute(int value) { return value * 2; }", "Ordinary functions need an explicit return type; constructors and destructors are different."),
                new("#include <string>\nstring name;", "#include <string>\nstd::string name;", "Qualify the type with the namespace that declares it."),
            ],
            ["C2011"] =
            [
                new("// widget.h, no guard\nstruct Widget {};\n// Included twice by one source file", "// widget.h\n#pragma once\nstruct Widget {};", "Prevent a header from defining a type twice within one translation unit."),
                new("// a.h\nstruct Point { int x; };\n// b.h\nstruct Point { int x; };", "// point.h\n#pragma once\nstruct Point { int x; };\n// a.h and b.h both include point.h", "Keep the shared type in a single guarded header."),
                new("#include <windows.h>\n#include <winsock2.h>", "#include <winsock2.h>\n#include <windows.h>", "Include Winsock 2 first to prevent the older Winsock declarations from being introduced first."),
            ],
            ["C1010"] =
            [
                new("// main.cpp, /Yu\"pch.h\" enabled\nint main() { return 0; }", "#include \"pch.h\"\nint main() { return 0; }", "The include must precede code that depends on the precompiled header."),
                new("thirdparty.c inherits /Yu\"pch.h\"\nSource cannot include the C++ PCH", "thirdparty.c > Properties\nC/C++ > Precompiled Headers\nNot Using Precompiled Headers", "Apply the exception to this file rather than disabling the PCH for the whole project."),
                new("Setting: /Yu\"pch.h\"\nSource: #include \"stdafx.h\"", "Setting: /Yu\"pch.h\"\nSource: #include \"pch.h\"", "Match the included filename to the configured precompiled-header name."),
            ],
            ["C2280"] =
            [
                new("#include <memory>\nvoid run() {\n    auto p = std::make_unique<int>(3);\n    auto q = p;\n}", "#include <memory>\n#include <utility>\nvoid run() {\n    auto p = std::make_unique<int>(3);\n    auto q = std::move(p);\n}", "Ownership moves to q and p becomes empty. A mutex cannot be moved; share it by reference instead."),
                new("struct Item { std::unique_ptr<int> data; };\nItem item;\nstd::vector<Item> items;\nitems.push_back(item);", "struct Item { std::unique_ptr<int> data; };\nItem item;\nstd::vector<Item> items;\nitems.push_back(std::move(item));", "With memory, vector, and utility included, move the owner only if its previous contents are no longer needed."),
                new("auto task = [p = std::make_unique<int>(3)] { return *p; };\nstd::function<int()> fn = std::move(task);", "auto task = [p = std::make_unique<int>(3)] { return *p; };\nstd::move_only_function<int()> fn = std::move(task);", "With functional, memory, and utility included, C++23 move_only_function accepts this move-only callable."),
                new("struct Item { const int id; int value; };\nItem a{1, 2}, b{1, 3};\na = b;", "struct Item { const int id; int value; };\nItem a{1, 2}, b{1, 3};\na.value = b.value;", "Update only mutable state if that matches the intended semantics; const identity cannot be assigned."),
            ],
            ["C2143"] =
            [
                new("// Widget has not been declared\nWidget* widget;", "class Widget;\nWidget* widget;", "A pointer needs a declaration; constructing the object or accessing members requires its definition."),
                new("struct Point { int x; }\nint main() { return 0; }", "struct Point { int x; };\nint main() { return 0; }", "A class definition ends with a semicolon after its closing brace."),
                new("// a.h and b.h include each other\n// b.h sees A before its definition\nstruct B { A* parent; };", "// b.h\n#pragma once\nclass A;\nstruct B { A* parent; };", "Include the full A header in the implementation when its members are needed."),
                new("void run() {\n    int count = 1\n    count += 2;\n}", "void run() {\n    int count = 1;\n    count += 2;\n}", "The compiler may point to the next statement rather than the missing semicolon."),
            ],
            ["C2061"] =
            [
                new("void draw(Widget* widget);\n// Widget is unknown here", "class Widget;\nvoid draw(Widget* widget);", "Declare the parameter type before the function or include its header."),
                new("// renderer.h and widget.h include each other\nvoid draw(Widget& widget);", "// renderer.h\n#pragma once\nclass Widget;\nvoid draw(Widget& widget);\n// renderer.cpp includes widget.h", "A reference parameter permits a forward declaration that breaks the include cycle."),
                new("template<class T>\nvoid visit() {\n    T::value_type value{};\n}", "template<class T>\nvoid visit() {\n    typename T::value_type value{};\n}", "typename identifies a dependent type in this declaration context."),
            ],
            ["C2027"] =
            [
                new("class Widget;\nvoid run(Widget* p) { p->draw(); }", "#include \"widget.h\"\nvoid run(Widget* p) { p->draw(); }", "The compiler must see the class members to compile a member call."),
                new("// owner.h\nclass Widget;\nstruct Owner {\n    Widget* widget;\n    void draw() { widget->draw(); }\n};", "// owner.h\nclass Widget;\nstruct Owner { Widget* widget; void draw(); };\n// owner.cpp\n#include \"owner.h\"\n#include \"widget.h\"\nvoid Owner::draw() { widget->draw(); }", "Move code needing the complete type out of the header that only forward-declares it."),
                new("// owner.h, with <memory> included\nclass Impl;\nstruct Owner {\n    std::unique_ptr<Impl> impl;\n    ~Owner() = default;\n};", "// owner.h: declare ~Owner();\n// owner.cpp\n#include \"owner.h\"\n#include \"impl.h\"\nOwner::~Owner() = default;", "Define the destructor where Impl is complete."),
                new("struct Node { Node next; };", "#include <memory>\nstruct Node { std::unique_ptr<Node> next; };", "Indirection gives the node a finite size; choose ownership semantics that fit the structure."),
            ],
            ["C3861"] =
            [
                new("int main() { return Compute(3); }\nint Compute(int x) { return x * 2; }", "int Compute(int);\nint main() { return Compute(3); }\nint Compute(int x) { return x * 2; }", "The declaration must precede the call, even if the definition is later in the same file."),
                new("// <algorithm> missing\nint largest = std::max(2, 3);", "#include <algorithm>\nint largest = std::max(2, 3);", "Include the function's own header instead of relying on transitive includes."),
                new("namespace utils { int Compute(int); }\nint main() { return Compute(3); }", "namespace utils { int Compute(int); }\nint main() { return utils::Compute(3); }", "Qualification names the intended declaration; its definition must still be linked."),
                new("#ifdef ENABLE_TRACE\nvoid trace();\n#endif\nvoid run() { trace(); }", "#ifdef ENABLE_TRACE\nvoid trace();\n#endif\nvoid run() {\n#ifdef ENABLE_TRACE\n    trace();\n#endif\n}", "Keep the declaration and call consistent in configurations with the feature disabled."),
            ],
            ["C2512"] =
            [
                new("struct Point { Point(int, int); };\nPoint origin;", "struct Point { Point(int, int); };\nPoint origin{0, 0};", "Supply the arguments and provide the constructor definition when linking."),
                new("struct Point { Point(int, int); };\nstruct Line {\n    Point start, end;\n    Line() {}\n};", "struct Point { Point(int, int); };\nstruct Line {\n    Point start, end;\n    Line() : start(0, 0), end(0, 0) {}\n};", "Initialize members before the constructor body when their types have no default constructor."),
                new("// std::map<int, Point> points;\n// Point(int, int) exists, Point() does not.\npoints[1] = Point{0, 0};", "// With <map> included and C++17 enabled\npoints.try_emplace(1, 0, 0);", "operator[] may default-construct a value; try_emplace builds it from supplied arguments."),
            ],
            ["C2259"] =
            [
                new("struct Shape { virtual void draw() = 0; };\nstruct Circle : Shape {};\nCircle circle;", "struct Shape { virtual void draw() = 0; };\nstruct Circle : Shape { void draw() override {} };\nCircle circle;", "Implement all remaining pure virtual functions before instantiating the derived class."),
                new("struct Shape { virtual void draw() const = 0; };\nstruct Circle : Shape { void draw() {} };\nCircle circle;", "struct Shape { virtual void draw() const = 0; };\nstruct Circle : Shape { void draw() const override {} };\nCircle circle;", "Match constness and use override to catch signature mismatches."),
                new("struct Shape { virtual void draw() = 0; };\nShape shape;", "struct Shape { virtual void draw() = 0; };\nstruct Circle : Shape { void draw() override {} };\nCircle circle;\nShape& shape = circle;", "Create a concrete class and access it through the abstract interface."),
            ],
            ["C2084"] =
            [
                new("// util.h, included twice in main.cpp\nint Compute(int x) { return x; }", "// util.h\n#pragma once\ninline int Compute(int x) { return x; }", "The guard prevents duplicates in one translation unit; inline permits the header in multiple translation units."),
                new("struct Worker { int run() { return 1; } };\nint Worker::run() { return 2; }", "struct Worker { int run(); };\nint Worker::run() { return 2; }", "Keep one function body in the translation unit."),
                new("#include \"util.cpp\"\nint Compute(int x) { return x; }\n// util.cpp also defines Compute", "#include \"util.h\"\n// util.h declares Compute; util.cpp defines it.\n// Remove the second body from this file.", "Compile the implementation once rather than including it into another source file."),
            ],
            ["C1004"] =
            [
                new("int main() {\n    return 0;\n// End of file", "int main() {\n    return 0;\n}", "Match opening and closing braces, starting at the earliest unclosed block."),
                new("// api.h\nnamespace api {\nvoid run();\n// No closing namespace brace", "// api.h\nnamespace api {\nvoid run();\n}", "A header should close the blocks it opens instead of leaving them to includers."),
                new("#define BEGIN_SCOPE {\n#define END_SCOPE }\nvoid run() BEGIN_SCOPE\n    int n = 0;", "#define BEGIN_SCOPE {\n#define END_SCOPE }\nvoid run() BEGIN_SCOPE\n    int n = 0;\nEND_SCOPE", "Paired macros can hide an unmatched brace; inspect the expanded source."),
                new("#if ENABLE_FEATURE\nvoid feature() {}\n// Missing #endif", "#if ENABLE_FEATURE\nvoid feature() {}\n#endif", "Every conditional block needs its closing directive, including blocks skipped by the preprocessor. The exact diagnostic can vary by context."),
            ],
            ["C2001"] =
            [
                new("const char* text = \"Hello\nworld\";", "const char* text = \"Hello \"\n                   \"world\";", "Close each literal on its source line; adjacent string literals are concatenated."),
                new("const char* path = \"C:\\Data\\\";", "const char* path = R\"(C:\\Data\\)\";", "A raw string avoids treating the trailing backslash as an escape for the closing quote."),
                new("Source: UTF-8 without BOM\nCompiler: system code page\nNon-ASCII text decoded incorrectly", "C/C++ > Command Line > Additional Options\n/utf-8\nSave the source as UTF-8", "Make the source encoding explicit rather than depending on the build machine's locale."),
            ],
            ["C4244"] =
            [
                new("double measured = 3.75;\nint result = measured;", "double measured = 3.75;\ndouble result = measured;", "Keep a floating-point type when the fractional part matters."),
                new("double value = 3.75;\nint whole = value;", "double value = 3.75;\n// After checking it fits in int:\nint whole = static_cast<int>(value);", "This deliberately truncates toward zero. Choose rounding if needed and check the destination's range."),
                new("short a = 100, b = 200;\nshort sum = a + b;", "short a = 100, b = 200;\nint sum = a + b;", "Keeping the promoted result avoids narrowing; cast back only after checking the range."),
            ],
            ["C4267"] =
            [
                new("std::vector<int> items{1, 2, 3};\nint count = items.size();", "std::vector<int> items{1, 2, 3};\nauto count = items.size();", "With vector included, auto preserves the container's size type on x86 and x64."),
                new("// std::string text;\nint length = text.size();", "// Include <limits>, <stdexcept>, and <string>.\nif (text.size() > static_cast<std::size_t>((std::numeric_limits<int>::max)()))\n    throw std::length_error(\"text too long\");\nint length = static_cast<int>(text.size());", "Check the size before converting to an API's int length. Parentheses also avoid the Windows max macro."),
            ],
            ["LNK1112"] =
            [
                new("App: x64\nLibrary folder: lib\\x86", "App: x64\nLibrary folder: lib\\x64\nInspect architecture with dumpbin /headers", "Select a library actually built for the target architecture."),
                new("Configuration: x64\nAdditional Options: /MACHINE:X86", "Linker > Advanced > Target Machine\nNot Set\nRemove conflicting /MACHINE from Additional Options", "Let the selected platform determine the machine type unless an override is required."),
                new("Win32 and x64 both write obj\\main.obj", "General > Intermediate Directory\n$(Platform)\\$(Configuration)\\$(ProjectName)\nClean and rebuild the affected projects", "Separate intermediate files by architecture, configuration, and project."),
            ],
            ["LNK1181"] =
            [
                new("Disk: lib\\Debug\\zlibd.lib\nAdditional Dependencies: zlib.lib", "Debug > Linker > Input > Additional Dependencies\nzlibd.lib;%(AdditionalDependencies)", "Use the actual filename produced by the library build."),
                new("Disk: thirdparty\\lib\\zlib.lib\nSearch paths omit thirdparty\\lib", "Linker > General > Additional Library Directories\n$(SolutionDir)thirdparty\\lib;%(AdditionalLibraryDirectories)", "The dependency names the input; library directories tell the linker where to find it."),
                new("App links Core.lib before Core builds", "App > Add > Reference > Projects > Core\nCore builds first -> Core.lib -> App", "Prefer a project reference for a library built in the same solution."),
                new("// Linker Additional Options\nC:\\Vendor SDK\\lib\\vendor.lib", "// Linker Additional Options\n\"C:\\Vendor SDK\\lib\\vendor.lib\"", "Quote a path containing spaces so the linker reads one input."),
            ],
            ["LNK4098"] =
            [
                new("App: /MD\nVendor library: /MT", "App: /MD\nVendor library: matching /MD build", "Use compatible runtime variants instead of default-library suppression."),
                new("App: Debug (/MDd)\nCore: Release (/MD)", "App: Debug (/MDd)\nCore: Debug (/MDd)", "Keep Debug dependencies separate from Release dependencies."),
                new("Mixed /MD and /MT objects\nAdditional Options: /NODEFAULTLIB:MSVCRT", "Rebuild or replace mismatched objects\nUse compatible runtime settings\nRemove the suppression hiding this mismatch", "Suppressing a library does not make incompatible runtime ownership safe."),
            ],
            ["LNK2026"] =
            [
                new("Win32 app: /SAFESEH\nLegacy.lib: old objects without SafeSEH metadata", "Rebuild Legacy.lib for Win32\nUse a toolset and objects compatible with /SAFESEH", "Prefer a compatible library build to disabling the protection."),
                new("MASM input: handler.asm\nAssembler: ml /c handler.asm", "MASM > Advanced > Use Safe Exception Handlers\nYes (/safeseh)\nDeclare applicable handlers with .SAFESEH", "Mark actual assembly exception handlers as required; /safeseh alone cannot repair arbitrary old objects."),
                new("Win32 app needs an irreplaceable legacy library\nLink fails with LNK2026", "Win32 > Linker > Advanced\nImage Has Safe Exception Handlers\nNo (/SAFESEH:NO)", "This compatibility workaround disables SafeSEH. Prefer rebuilding or replacing the library."),
            ],
            ["MSB3073"] =
            [
                new("copy $(ProjectDir)config.json $(OutDir)\nrem Expanded paths contain spaces", "copy \"$(ProjectDir)config.json\" \"$(OutDir)config.json\"", "Quote both paths; an explicit destination filename avoids trailing-separator ambiguity."),
                new("pack-assets.exe input.json\nrem Not on PATH: exit code 9009", "\"$(SolutionDir)tools\\pack-assets.exe\" \"$(ProjectDir)input.json\"", "Use the actual tool location instead of assuming it is on the build machine's PATH."),
                new("robocopy \"$(ProjectDir)assets\" \"$(OutDir)assets\" /E\nrem Files copied; robocopy returns 1\nrem MSBuild sees a nonzero exit as a failure", "robocopy \"$(ProjectDir)assets\" \"$(OutDir)assets\" /E\nif errorlevel 8 exit /b %errorlevel%\nexit /b 0", "In a batch event, keep robocopy failure codes of 8 or higher and normalize its non-failure codes to zero."),
                new("Post-build copy -> App.dll\nAnother process has loaded App.dll", "Close the process holding App.dll\nRun the build event again", "Release the file lock instead of masking the command's exit code."),
            ],
            ["MSB6006"] =
            [
                new("CL.exe: fatal error C1060: compiler is out of heap space\nMSB6006: \"CL.exe\" exited with code 2", "View > Output > Build\nInvestigate C1060 before the MSB6006 summary", "The preceding diagnostic usually contains the cause; MSB6006 reports the tool exit."),
                new("Many projects compile many files in parallel\nCL.exe runs out of memory", "Tools > Options > Projects and Solutions\nVC++ Project Settings\nLower Maximum concurrent C++ compilations", "Measure memory pressure and reduce concurrency; the right limit depends on the machine and project."),
                new("Custom command: pack-assets.exe input.json\ncmd.exe returns 9009", "Custom command:\n\"$(SolutionDir)tools\\pack-assets.exe\" \"$(ProjectDir)input.json\"", "Check the custom tool's output, working directory, and return code."),
                new("Security software quarantines CL.exe\nCompiler task cannot complete", "Review the security product's detection log\nRestore or repair trusted build tools after review\nApply a narrow approved exception only if needed", "Confirm a security-product block before changing exclusions; do not broadly exclude the repository."),
            ],
        };

    // A case filmed in Visual Studio (scripts/Record-ExplainerVideos.ps1). Duration is ISO 8601,
    // as search engines expect it; the description is translated by the site catalogs.
    private sealed record ErrorVideo(int Cause, string Name, string Duration, string Description);

    // With a time and a time zone, as search engines expect for uploadDate.
    private const string VideosUploaded = "2026-11-17T11:00:00+01:00";

    // The videos published on the CppPilot YouTube channel (docs/youtube/videos.md), by name, with
    // the day their page got the link: the page links to them, its video data names them as the
    // same video, and its date in the sitemap moves to that day.
    private static readonly IReadOnlyDictionary<string, (string Id, string Linked)> YouTubeVideos =
        new Dictionary<string, (string Id, string Linked)>(StringComparer.Ordinal)
        {
            ["c1010"] = ("Xw_bNHSPPuc", "2026-12-04"),
            ["c1083"] = ("g_LaL77UWXQ", "2026-12-04"),
            ["c2065"] = ("H3vc9yZpSuQ", "2026-12-04"),
            ["c4996"] = ("V4F-L8Nz44Y", "2026-12-14"),
            ["fixall"] = ("-m8yEOojRtI", "2026-12-09"),
            ["lnk2001"] = ("AzF50u77C-s", "2026-12-04"),
            ["lnk2019"] = ("k6ilPFKuTNE", "2026-12-04"),
        };

    private static string? YouTubeUrl(string name) =>
        YouTubeVideos.TryGetValue(name, out var video) ? "https://www.youtube.com/watch?v=" + video.Id : null;

    private static string? YouTubeLinked(string name) =>
        YouTubeVideos.TryGetValue(name, out var video) ? video.Linked : null;

    private static readonly IReadOnlyDictionary<string, ErrorVideo> ErrorVideos = new Dictionary<string, ErrorVideo>
    {
        ["LNK2019"] = new(1, "lnk2019", "PT1M54S", "compute.cpp exists on disk but is not part of the project, so the linker reports LNK2019. "
            + "The video includes the file by hand in Solution Explorer, then lets CppPilot fix the same error."),
        ["C1083"] = new(0, "c1083", "PT2M9S", "json.hpp exists, but its folder is not an include directory, so the compiler reports C1083. "
            + "The video adds the folder in the project properties by hand, then lets CppPilot fix the same error."),
        ["LNK2038"] = new(0, "lnk2038", "PT2M6S", "An application built with /MD links a static library built with /MT, so the linker reports LNK2038. "
            + "The video aligns the runtime libraries by hand, then lets CppPilot fix the same error."),
        ["C2065"] = new(1, "c2065", "PT1M31S", "main.cpp uses std::cout but only includes the string header, so the compiler reports C2065. "
            + "The video adds the missing include by hand, then lets CppPilot fix the same error."),
        ["LNK1104"] = new(0, "lnk1104", "PT2M9S", "mylib.lib exists, but its folder is not a library directory, so the linker reports LNK1104. "
            + "The video adds the folder in the project properties by hand, then lets CppPilot fix the same error."),
        ["LNK2005"] = new(1, "lnk2005", "PT1M39S", "A function defined in a header included by two source files makes the linker report LNK2005. "
            + "The video marks the function inline by hand, then lets CppPilot fix the same error."),
        ["LNK2001"] = new(0, "lnk2001", "PT1M45S", "Counter declares a static member that is never defined, so the linker reports LNK2001. "
            + "The video defines it by hand in counter.cpp, then lets CppPilot fix the same error."),
        ["C1010"] = new(0, "c1010", "PT1M44S", "A source file of a project that uses precompiled headers does not include pch.h, so the compiler reports C1010. "
            + "The video adds the include by hand, then lets CppPilot fix the same error."),
        ["C3861"] = new(0, "c3861", "PT1M30S", "main calls a function that is only defined below it, so the compiler reports C3861. "
            + "The video declares the function before main by hand, then lets CppPilot fix the same error."),
        ["C2039"] = new(0, "c2039", "PT1M28S", "push_back is misspelled pushback, so the compiler reports C2039. "
            + "The video corrects the name by hand, then lets CppPilot fix the same error."),
        ["C2280"] = new(0, "c2280", "PT1M33S", "A std::unique_ptr is copied instead of moved, so the compiler reports C2280. "
            + "The video moves it with std::move by hand, then lets CppPilot fix the same error."),
        ["C2512"] = new(0, "c2512", "PT1M35S", "An object is created without arguments while its class only has a constructor with parameters, so the compiler reports C2512. "
            + "The video passes the arguments by hand, then lets CppPilot fix the same error."),
        ["C2440"] = new(0, "c2440", "PT1M27S", "A string literal is assigned to a char pointer, so the compiler reports C2440. "
            + "The video declares the pointer const char* by hand, then lets CppPilot fix the same error."),
        ["C2664"] = new(1, "c2664", "PT1M27S", "A string literal is passed to a non-const std::string reference, so the compiler reports C2664. "
            + "The video makes the parameter a const reference by hand, then lets CppPilot fix the same error."),
        ["C2259"] = new(1, "c2259", "PT1M33S", "An override misses the const of the pure virtual function it should replace, so the compiler reports C2259. "
            + "The video adds const by hand, then lets CppPilot fix the same error."),
        ["C2143"] = new(0, "c2143", "PT1M34S", "A pointer member uses a class that is declared only further down, so the compiler reports C2143. "
            + "The video forward-declares the class by hand, then lets CppPilot fix the same error."),
        ["C2011"] = new(0, "c2011", "PT1M37S", "A header without an include guard is included twice, so the compiler reports C2011. "
            + "The video adds #pragma once by hand, then lets CppPilot fix the same error."),
        ["C2027"] = new(0, "c2027", "PT1M40S", "A source file calls a member of a class it only knows by a forward declaration, so the compiler reports C2027. "
            + "The video includes the header of the class by hand, then lets CppPilot fix the same error."),
        ["C2061"] = new(0, "c2061", "PT1M29S", "A parameter uses string without its std namespace, so the compiler reports C2061. "
            + "The video qualifies the type as std::string by hand, then lets CppPilot fix the same error."),
        ["C2084"] = new(1, "c2084", "PT1M27S", "A member function is defined in its class and again outside it, so the compiler reports C2084. "
            + "The video keeps one definition by hand, then lets CppPilot fix the same error."),
        ["C4996"] = new(0, "c4996", "PT1M31S", "strcpy is called in a project with SDL checks on, so the compiler reports C4996 as an error. "
            + "The video switches to strcpy_s by hand, then lets CppPilot fix the same error."),
        ["C2001"] = new(1, "c2001", "PT1M29S", "A Windows path ends with a backslash that escapes the closing quote, so the compiler reports C2001. "
            + "The video doubles the backslashes by hand, then lets CppPilot fix the same error."),
        ["C4430"] = new(2, "c4430", "PT1M26S", "A function is defined without a return type, so the compiler reports C4430. "
            + "The video writes the return type by hand, then lets CppPilot fix the same error."),
        ["C4244"] = new(0, "c4244", "PT1M34S", "A double result is stored in an int in a project that treats warnings as errors, so C4244 stops the build. "
            + "The video declares the variable as a double by hand, then lets CppPilot fix the same warning."),
        ["LNK1120"] = new(0, "lnk1120", "PT1M43S", "A function is defined under a misspelled name, so the link fails with LNK2019, then LNK1120. "
            + "The video corrects the name of the definition by hand, then lets CppPilot fix the same error."),
        ["LNK1112"] = new(1, "lnk1112", "PT1M53S", "Target Machine is set to x86 by hand in an x64 project, so the linker reports LNK1112. "
            + "The video sets it back to Not Set by hand, then lets CppPilot fix the same error."),
        ["C4267"] = new(0, "c4267", "PT1M36S", "A container size is stored in an int in a project that treats warnings as errors, so C4267 stops the build. "
            + "The video declares the variable as size_t by hand, then lets CppPilot fix the same warning."),
        ["MSB3073"] = new(0, "msb3073", "PT1M52S", "A post-build copy names a file whose path contains a space, without quotes, so the build ends with MSB3073. "
            + "The video quotes the paths by hand, then lets CppPilot fix the same error."),
        ["MSB8020"] = new(0, "msb8020", "PT1M44S", "The project asks for the Visual Studio 2013 toolset, which is not installed, so the build stops with MSB8020. "
            + "The video selects the installed toolset by hand, then lets CppPilot fix the same error."),
    };

    // Videos of feature pages, by English path: CppPilot alone, on a demo project.
    private sealed record PageVideo(string Name, string Duration, string Title, string Description);

    private static readonly Dictionary<string, PageVideo> PageVideos = new(StringComparer.Ordinal)
    {
        ["/features/fix-build-errors"] = new("fixall", "PT1M6S", "Fix five C++ build errors at once with CppPilot in Visual Studio",
            "Library fails to build with five errors of three kinds. CppPilot shows each one as a card, and Fix all errors corrects them in one "
            + "pass, then rebuilds the project to check every fix."),
        ["/features/project-analysis"] = new("analysis", "PT1M25S", "Analyze and fix the build settings of a C++ solution with CppPilot",
            "CppPilot analyzes a solution with an application and a static library, finds runtime libraries that differ in Release and _DEBUG "
            + "defined in a Release build, then fixes the two project files on request."),
        ["/features/code-review"] = new("review", "PT1M19S", "Review a C++ change with AI before the commit with CppPilot",
            "CppPilot reviews an uncommitted C++ change from the Git Changes window of Visual Studio, finds an out-of-bounds read and a "
            + "division by zero, then fixes both findings on request."),
        ["/features/crash-analysis"] = new("crash", "PT1M15S", "Explain and fix a C++ crash with AI in the Visual Studio debugger",
            "A C++ program breaks on an access violation under the Visual Studio debugger. CppPilot explains the null pointer from the call "
            + "stack and local variables, then fixes it on request."),
        ["/guides/analyze-crash-dump"] = new("dump", "PT1M1S", "Analyze a C++ crash dump in Visual Studio with CppPilot",
            "A program wrote a crash dump on a user's machine. CppPilot opens it in the Visual Studio debugger with the program's symbols, "
            + "and explains the null pointer from the call stack and the local variables."),
        ["/guides/speed-up-cpp-builds"] = new("speedup", "PT1M20S", "Find and fix slow C++ build settings with CppPilot in Visual Studio",
            "CppPilot checks the build settings of a C++ project, turns on parallel compilation, and restores incremental linking in Debug, "
            + "then the project is built again."),
        ["/guides/upgrade-cpp-project"] = new("upgrade", "PT1M18S", "Modernize the settings of an old C++ project with CppPilot in Visual Studio",
            "CppPilot finds the outdated settings of an old C++ project, C++14, conformance mode off, and Minimal Rebuild, then moves it to "
            + "C++17 with conformance mode on."),
        ["/guides/precompiled-headers"] = new("pch", "PT1M16S", "Set up precompiled headers in a C++ project with CppPilot",
            "CppPilot finds a C++ project of eleven files without a precompiled header, then creates pch.h and pch.cpp and sets the project "
            + "to use them, and the project builds again."),
    };

    private static readonly (string Code, string Label)[] SubtitleLanguages =
        [("en", "English"), ("fr", "Français"), ("de", "Deutsch"), ("it", "Italiano"), ("es", "Español")];

    private static string VideoName(string code) => "Fix " + code + " in Visual Studio, by hand and with CppPilot";

    // The narration in a page language, read from the embedded subtitles: one paragraph every
    // two sentences.
    private static string[] VideoTranscript(string name, string language)
    {
        using var stream = typeof(SitePages).Assembly.GetManifestResourceStream("videos/" + name + "." + language + ".vtt")!;
        var lines = new StreamReader(stream).ReadToEnd().Replace("\r", string.Empty).Split('\n');
        var text = string.Join(' ', lines.Skip(1).Where(line => line.Length > 0 && !line.Contains("-->", StringComparison.Ordinal)
            && !line.All(char.IsDigit)));
        var sentences = System.Text.RegularExpressions.Regex.Split(text, @"(?<=[.!?])\s+");
        return sentences.Chunk(2).Select(pair => string.Join(' ', pair)).ToArray();
    }

    // The video of a page, by English path: an error guide's or a feature page's.
    private static (string Name, string Duration, string Title, string Description)? PageVideoOf(string path)
    {
        path = EnglishPath(path);
        if (PageVideos.TryGetValue(path, out var page))
        {
            return (page.Name, page.Duration, page.Title, page.Description);
        }
        var code = Guides.FirstOrDefault(guide => guide.Path == path)?.Code;
        return code != null && ErrorVideos.TryGetValue(code, out var video) ? (video.Name, video.Duration, VideoName(code), video.Description) : null;
    }

    // Lets search engines index the video of a page, in the page language.
    private static string VideoData(SiteOptions site, string path)
    {
        if (PageVideoOf(path) is not { } video)
        {
            return string.Empty;
        }
        var data = new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "VideoObject",
            ["name"] = video.Title,
            ["description"] = video.Description,
            ["thumbnailUrl"] = site.Url + "/videos/" + video.Name + ".poster.jpg",
            ["contentUrl"] = site.Url + "/videos/" + video.Name + ".mp4",
            ["uploadDate"] = VideosUploaded,
            ["duration"] = video.Duration,
            ["transcript"] = string.Join(' ', VideoTranscript(video.Name, site.Language)),
            ["publisher"] = Publisher(site),
        };
        if (YouTubeUrl(video.Name) is { } youTube)
        {
            data["sameAs"] = youTube;
        }
        return JsonLd(data);
    }

    // Video entries of the sitemap, for a page in one language.
    private static string VideoSitemap(SiteOptions site, string path, string language)
    {
        if (PageVideoOf(path) is not { } video)
        {
            return string.Empty;
        }
        var local = site.ForLanguage(language);
        // XML escaping only: the sitemap keeps accented letters as they are.
        static string Xml(string value) => System.Security.SecurityElement.Escape(value);
        var seconds = (int)System.Xml.XmlConvert.ToTimeSpan(video.Duration).TotalSeconds;
        return "<video:video><video:thumbnail_loc>" + Xml(site.Url + "/videos/" + video.Name + ".poster.jpg") + "</video:thumbnail_loc>"
            + "<video:title>" + Xml(WebsiteTranslations.Text(video.Title, local)) + "</video:title>"
            + "<video:description>" + Xml(WebsiteTranslations.Text(video.Description, local)) + "</video:description>"
            + "<video:content_loc>" + Xml(site.Url + "/videos/" + video.Name + ".mp4") + "</video:content_loc>"
            + "<video:duration>" + seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + "</video:duration>"
            + "<video:publication_date>" + VideosUploaded + "</video:publication_date></video:video>";
    }

    // The video of a cause, loaded only when played; subtitles and transcript in the page language.
    private static string FilmError(string code, int index, string language)
    {
        if (!ErrorVideos.TryGetValue(code, out var video) || video.Cause != index)
        {
            return string.Empty;
        }
        return Film(video.Name, language, "error-example error-video", video.Description);
    }

    // The video of a feature page, under its introduction.
    private static string FilmFeature(string path, string language)
    {
        if (!PageVideos.TryGetValue(EnglishPath(path), out var video))
        {
            return string.Empty;
        }
        return Film(video.Name, language, "error-example error-video feature-video", video.Description);
    }

    private static string Film(string name, string language, string classes, string caption)
    {
        var transcript = "<details class=\"video-transcript\"><summary>Transcript</summary><div data-site-value=\"true\">"
            + string.Concat(VideoTranscript(name, language).Select(paragraph => "<p>" + Encode(paragraph) + "</p>")) + "</div></details>";
        var tracks = string.Concat(SubtitleLanguages.Select(track =>
            "<track kind=\"subtitles\" srclang=\"" + track.Code + "\" label=\"" + track.Label + "\" src=\"/videos/" + name + "." + track.Code + ".vtt\""
            + (track.Code == language ? " default=\"default\"" : string.Empty) + " />"));
        var youTube = YouTubeUrl(name) is { } url
            ? "<p class=\"video-youtube\"><a href=\"" + url + "\" rel=\"noopener\">Watch on YouTube</a></p>"
            : string.Empty;
        return "<figure class=\"" + classes + "\"><video controls=\"controls\" preload=\"none\" playsinline=\"playsinline\" width=\"1600\" height=\"900\" poster=\"/videos/"
            + name + ".poster.jpg\"><source src=\"/videos/" + name + ".mp4\" type=\"video/mp4\" />" + tracks + "</video>"
            + "<figcaption>" + Encode(caption) + "</figcaption></figure>" + youTube + transcript;
    }

    private static string IllustrateError(string code, int index)
    {
        var example = ErrorExamples[code][index];
        return "<figure class=\"error-example\"><div class=\"example-comparison\">"
            + "<div class=\"example-pane example-before\"><h3>Problem</h3><pre><code>"
            + FormatExampleCode(example.Before, example.After) + "</code></pre></div>"
            + "<div class=\"example-pane example-after\"><h3>Correction</h3><pre><code>"
            + FormatExampleCode(example.After, example.Before) + "</code></pre></div></div>"
            + "<figcaption><span class=\"example-note\">Note "
            + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "</span><span>"
            + Encode(example.Caption) + "</span></figcaption></figure>";
    }
}
