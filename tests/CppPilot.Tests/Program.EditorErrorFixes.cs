using System.IO;
using System.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void EditorLightBulbOffersSourceDiagnosticsOfTheLatestBuild()
        {
            var work = Path.Combine(Path.GetTempPath(), "CppPilotEditorFix");
            var main = Path.Combine(work, "app", "main.cpp");
            var output = string.Join("\r\n",
                "Build started...",
                "1>------ Build started: Project: app, Configuration: Debug x64 ------",
                "1>" + main + "(12,13): error C2065: 'old': undeclared identifier",
                "========== Build: 0 succeeded, 1 failed, 0 up-to-date, 0 skipped ==========",
                "Build started...",
                "1>------ Build started: Project: app, Configuration: Debug x64 ------",
                "1>main.cpp",
                "1>" + main + "(12,13): error C2065: 'y': undeclared identifier",
                "1>" + main + "(12,13): error C2065: 'y': undeclared identifier",
                "1>" + main + "(20,5): error C2143: syntax error: missing ';' before '}'",
                "1>" + main + "(30,1): warning C4244: 'argument': conversion from 'double' to 'int'",
                "1>app\\util.h(3,1): error C2011: 'Point': 'struct' type redefinition",
                "1>main.obj : error LNK2019: unresolved external symbol foo",
                "========== Build: 0 succeeded, 1 failed, 0 up-to-date, 0 skipped ==========");

            var errors = EditorErrorFixes.ReadBuildDiagnostics(output, work);
            Assert(errors.All(error => error.Message.IndexOf("'old'", System.StringComparison.Ordinal) < 0),
                "The light bulb offered an error of an earlier build.");
            Assert(errors.Where(error => !EditorErrorFixes.IsWarning(error))
                    .All(error => error.Code.StartsWith("C2", System.StringComparison.Ordinal)),
                "The light bulb offered a linker error that has no source line.");
            var warning = errors.Last();
            Assert(warning.Code == "C4244" && warning.Line == 30 && EditorErrorFixes.IsWarning(warning)
                && errors.Count(EditorErrorFixes.IsWarning) == 1,
                "The light bulb did not offer the build warning after the errors.");
            AssertEqual(1, errors.Count(error => error.Line == 12),
                "A build error repeated in the Build output was offered twice.");
            Assert(errors.Any(error => error.FilePath == Path.Combine(work, "app", "util.h") && error.Line == 3),
                "A build error with a relative path was not resolved against the solution folder.");

            var forMain = EditorErrorFixes.ForFile(errors, main.ToUpperInvariant());
            AssertEqual(3, forMain.Count, "The errors and warnings of an open file were not found by its path, ignoring case.");
            AssertEqual(0, EditorErrorFixes.ForFile(errors, Path.Combine(work, "other.cpp")).Count,
                "The light bulb offered the errors of another file.");
            AssertEqual(0, EditorErrorFixes.ForFile(errors, null).Count,
                "A buffer without a file was offered build errors.");
            AssertEqual(0, EditorErrorFixes.ReadBuildDiagnostics(string.Empty, work).Count,
                "An empty Build output produced light bulb fixes.");
        }

        private static void EditorLightBulbActionTextIsShortAndTranslated()
        {
            var error = new BuildDiagnostic("C:\\work\\main.cpp", 12, 13, "C2065",
                "'y': undeclared identifier", "raw");
            AssertEqual("Fix with CppPilot: C2065 'y': undeclared identifier",
                EditorErrorFixes.CreateActionText(error), "The light bulb text changed.");

            var longError = new BuildDiagnostic("C:\\work\\main.cpp", 1, 1, "C2664",
                new string('x', 300), "raw");
            Assert(EditorErrorFixes.CreateActionText(longError).Length < 110,
                "A long compiler message made the light bulb entry too wide.");

            try
            {
                CppPilotLocalizer.Configure(1036);
                AssertEqual("Corriger avec CppPilot : C2065 'y': undeclared identifier",
                    EditorErrorFixes.CreateActionText(error), "The light bulb text was not translated.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }
    }
}
