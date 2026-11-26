using System.IO.Compression;

namespace CppPilot.Cloud;

public static partial class SitePages
{
    private static readonly string[] DownloadableErrors = ["LNK2001", "C2440", "C2664"];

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

    private static string ExampleSource(string code, string version)
    {
        using var reader = new StreamReader(OpenExampleResource(code, version + "/main.cpp"));
        return reader.ReadToEnd();
    }

    public static IResult DownloadErrorExample(string name)
    {
        var code = DownloadableErrors.SingleOrDefault(code => name == code.ToLowerInvariant() + ".zip");
        if (code == null) return Results.NotFound();

        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in new[] { "README.txt", "build.cmd", "broken/main.cpp", "fixed/main.cpp" })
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
        if (!DownloadableErrors.Contains(code, StringComparer.Ordinal)) return string.Empty;
        var explanation = code switch
        {
            "LNK2001" => "A global pointer takes the address of a declared static data member whose storage is never defined. The correction adds one definition outside the class. The reference is in data rather than in a function: directly using the missing member from main can produce LNK2019 instead.",
            "C2440" => "The failing program assigns a void pointer to an int pointer without an explicit conversion. The correction uses static_cast because the original pointer refers to a live int. This does not make arbitrary void pointers safe to dereference.",
            _ => "The function expects a wide string, but the failing call supplies a narrow string literal. The correction adds the L prefix to supply a wide string. This console example needs no Windows SDK headers or graphical dialog.",
        };
        return $$"""
            <section class="reference-sources" id="reproduce">
              <p class="error-eyebrow">Try it locally</p>
              <h2>Reproduce the error and verify the correction</h2>
              <p>{{explanation}}</p>
              <p><a href="/examples/{{code.ToLowerInvariant()}}.zip" download="">Download the complete example (ZIP)</a></p>
              <p>The archive contains both complete source files, a build script, and instructions in English. No third-party dependencies are required.</p>
              <h3>Before correction</h3>
              <pre><code>{{Encode(ExampleSource(code, "broken"))}}</code></pre>
              <h3>After correction</h3>
              <pre><code>{{Encode(ExampleSource(code, "fixed"))}}</code></pre>
              <h3>Build and check</h3>
              <p>Extract the ZIP, open an x64 Native Tools Command Prompt for Visual Studio, and change to the extracted directory. Install the Desktop development with C++ workload if the compiler is unavailable.</p>
              <pre><code>{{Encode(string.Join(Environment.NewLine, "build.cmd broken", "build.cmd fixed", @"build\fixed\example.exe"))}}</code></pre>
              <p>The first build must fail with the diagnostic shown in this article. The second must succeed. The corrected executable prints the following output and returns success:</p>
              <pre><code>{{(code == "C2664" ? "Hello" : "3")}}</code></pre>
              <p>Use the same compiler and build options for both versions. The build script selects C++17, strict conformance, and disabled optimization. Exact diagnostic wording can vary by compiler version.</p>
              <p>Verification environment</p>
              <pre><code>{{Encode("MSVC 19.51.36260 / x64 / Windows" + Environment.NewLine + "2026-11-26")}}</code></pre>
            </section>
            """;
    }
}
