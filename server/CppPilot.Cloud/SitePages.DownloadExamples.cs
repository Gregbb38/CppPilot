using System.IO.Compression;

namespace CppPilot.Cloud;

public static partial class SitePages
{
    private sealed record ErrorDownload(string Description, string ExpectedOutput, string VerifiedOn, string[]? NamedSources = null,
        string Compiler = "MSVC 19.51.36260");

    private static readonly Dictionary<string, ErrorDownload> DownloadableErrors = new(StringComparer.Ordinal)
    {
        ["LNK2001"] = new("A global pointer takes the address of a declared static data member whose storage is never defined. The correction adds one definition outside the class. The reference is in data rather than in a function: directly using the missing member from main can produce LNK2019 instead.", "3", "2026-11-26"),
        ["C2440"] = new("The failing program assigns a void pointer to an int pointer without an explicit conversion. The correction uses static_cast because the original pointer refers to a live int. This does not make arbitrary void pointers safe to dereference.", "3", "2026-11-26"),
        ["C2664"] = new("The function expects a wide string, but the failing call supplies a narrow string literal. The correction adds the L prefix to supply a wide string. This console example needs no Windows SDK headers or graphical dialog.", "Hello", "2026-11-26"),
        ["C2065"] = new("Both versions use std::cout. In the first build, including only <string> leaves cout undeclared. MSVC reports C2039 and C2065. Adding <iostream> makes the declaration visible.", "C2065 fixed", "2026-12-04"),
        ["C1083"] = new("Both builds use the same main.cpp and header. The first build reports C1083 for message.hpp even though it exists under include/. The second passes /Iinclude to MSVC so it can find the header.", "C1083 fixed", "2026-12-04",
            ["main.cpp", "include/message.hpp"]),
        ["C1010"] = new("Both builds create the precompiled header with /Yc and compile main.cpp with /Yu. The first build reaches the end of main.cpp without finding pch.h and reports C1010. The fixed source includes pch.h first.", "C1010 fixed", "2026-12-04",
            ["pch.h", "pch.cpp", "broken/main.cpp", "fixed/main.cpp"]),
        ["LNK2019"] = new("main.cpp compiles because compute.h declares Compute. The first build leaves compute.cpp out, so the linker reports LNK2019 for Compute and then LNK1120. The fixed build compiles compute.cpp and links its object file with main.obj.", "Compute(21) = 42", "2026-12-04",
            ["main.cpp", "compute.h", "compute.cpp"]),
        ["C4996"] = new("Both builds turn on SDL checks (/sdl), as new Visual Studio projects do, so C4996 is reported as an error. The first build copies a string with strcpy, which does not know the size of the array. The fixed source calls strcpy_s, which takes it from the array.", "C4996 fixed", "2026-12-16",
            Compiler: "MSVC 19.52.37029"),
    };

    private static readonly string[] BeforeAndAfterSources = ["broken/main.cpp", "fixed/main.cpp"];

    private static string ExampleResource(string code, string file) => "examples/" + code.ToLowerInvariant() + "/" + file;

    private static Stream OpenExampleResource(string code, string file)
    {
        var assembly = typeof(SitePages).Assembly;
        // RecursiveDir uses the build host's directory separator in the logical name.
        var name = assembly.GetManifestResourceNames().SingleOrDefault(name =>
            name.Replace('\\', '/') == ExampleResource(code, file));
        return name == null ? throw new InvalidOperationException("Missing example resource: " + ExampleResource(code, file))
            : assembly.GetManifestResourceStream(name)!;
    }

    private static string ExampleSource(string code, string file)
    {
        using var reader = new StreamReader(OpenExampleResource(code, file));
        return reader.ReadToEnd().ReplaceLineEndings();
    }

    public static IResult DownloadErrorExample(string name)
    {
        var (code, example) = DownloadableErrors.SingleOrDefault(entry => name == entry.Key.ToLowerInvariant() + ".zip");
        if (example == null) return Results.NotFound();

        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            string[] files = ["README.txt", "build.cmd", .. (example.NamedSources ?? BeforeAndAfterSources)];
            foreach (var file in files)
            {
                var entry = archive.CreateEntry(file);
                entry.LastWriteTime = new DateTimeOffset(2026, 11, 26, 0, 0, 0, TimeSpan.Zero);
                using var destination = entry.Open();
                using var source = OpenExampleResource(code, file);
                source.CopyTo(destination);
            }
        }
        return Results.File(output.ToArray(), "application/zip", "cpppilot-" + name);
    }

    private static string ReproducibleErrorExample(string code)
    {
        if (!DownloadableErrors.TryGetValue(code, out var example)) return string.Empty;
        var sources = example.NamedSources is { } namedSources
            ? string.Concat(namedSources.Select(file => "<h3><code>" + Encode(file) + "</code></h3><pre><code>"
                + Encode(ExampleSource(code, file)) + "</code></pre>"))
            : $$"""
                <h3>Before correction</h3>
                <pre><code>{{Encode(ExampleSource(code, "broken/main.cpp"))}}</code></pre>
                <h3>After correction</h3>
                <pre><code>{{Encode(ExampleSource(code, "fixed/main.cpp"))}}</code></pre>
                """;
        return $$"""
            <section class="reference-sources" id="reproduce">
              <p class="error-eyebrow">Try it locally</p>
              <h2>Reproduce the error and verify the correction</h2>
              <p>{{Encode(example.Description)}}</p>
              <p><a href="/examples/{{code.ToLowerInvariant()}}.zip" download="">Download the complete example (ZIP)</a></p>
              <p>The archive contains the source files, a build script, and instructions in English. No third-party dependencies are required.</p>
              {{sources}}
              <h3>Build and check</h3>
              <p>Extract the ZIP, open an x64 Native Tools Command Prompt for Visual Studio, and change to the extracted directory. Install the Desktop development with C++ workload if the compiler is unavailable.</p>
              <pre><code>{{Encode(string.Join(Environment.NewLine, "build.cmd broken", "build.cmd fixed", @"build\fixed\example.exe"))}}</code></pre>
              <p>The first build must fail with the diagnostic shown in this article. The second must succeed. The corrected executable prints the following output and returns success:</p>
              <pre><code>{{Encode(example.ExpectedOutput)}}</code></pre>
              {{(example.NamedSources == null ? "<p>Use the same compiler and build options for both versions. The build script selects C++17, strict conformance, and disabled optimization. Exact diagnostic wording can vary by compiler version.</p>" : string.Empty)}}
              <p>Verification environment</p>
              <pre><code>{{Encode(example.Compiler + " / x64 / Windows" + Environment.NewLine + example.VerifiedOn)}}</code></pre>
            </section>
            """;
    }
}
