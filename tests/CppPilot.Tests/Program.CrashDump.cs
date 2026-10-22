using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // A dump and its symbol folders, from the dialog or the command argument.
        private static void CrashDumpRequestsAreParsedAndValidated()
        {
            var parsed = CrashDumpRequest.Parse("\"C:\\dumps\\app.dmp\" | C:\\build\\bin\\ ; \"D:\\symbols\";C:\\build\\bin");
            AssertEqual(@"C:\dumps\app.dmp", parsed.DumpPath, "The dump path was not unquoted and trimmed.");
            Assert(parsed.SymbolFolders.SequenceEqual(new[] { @"C:\build\bin", @"D:\symbols" }),
                "Symbol folders were not split, unquoted, and deduplicated: " + string.Join(" | ", parsed.SymbolFolders));
            Assert(CrashDumpRequest.Parse(@"C:\dumps\app.dmp").SymbolFolders.Count == 0, "A dump without folders gained folders.");
            Assert(CrashDumpRequest.SplitFolders("C:\\a\r\n\r\nC:\\b\nC:\\A").SequenceEqual(new[] { @"C:\a", @"C:\b" }),
                "Folders on separate lines were not read.");

            bool File(string path) => path == @"C:\dumps\app.dmp" || path == @"C:\dumps\notes.txt";
            bool Folder(string path) => path == @"C:\build\bin";
            Assert(new CrashDumpRequest(@"C:\dumps\app.dmp", new[] { @"C:\build\bin" }).Validate(File, Folder) == null,
                "A valid dump and folder were refused.");
            foreach (var invalid in new[]
            {
                new CrashDumpRequest(string.Empty, new string[0]),
                new CrashDumpRequest(@"dumps\app.dmp", new string[0]),
                new CrashDumpRequest(@"C:\dumps\missing.dmp", new string[0]),
                new CrashDumpRequest(@"C:\dumps\notes.txt", new string[0]),
                new CrashDumpRequest(@"C:\dumps\app.dmp", new[] { @"C:\missing" })
            })
            {
                var error = invalid.Validate(File, Folder);
                Assert(error != null && CppPilotLocalizer.Translations["fr"].ContainsKey(error.Split(':')[0]),
                    "An invalid request was accepted or its message is not translated: " + invalid.DumpPath);
            }
        }

        // The dump dialog is built in code: it must take the Visual Studio theme like the XAML dialogs.
        private static void CrashDumpDialogFollowsTheVisualStudioTheme()
        {
            RunOnStaThread(() =>
            {
                var dialog = new CrashDumpDialog(@"C:\dumpspp.dmp", new[] { @"C:uildin" }, () => null);
                Assert(dialog.ReadLocalValue(System.Windows.Controls.Control.BackgroundProperty).GetType().Name == "ResourceReferenceExpression",
                    "The dialog background does not follow the Visual Studio theme.");
                var buttons = FindVisualChildren<System.Windows.Controls.Button>(dialog.Content as System.Windows.DependencyObject).ToList();
                Assert(buttons.Count == 4 && buttons.All(button => button.Style != null && button.Style.TargetType == typeof(System.Windows.Controls.Button)),
                    "The dialog buttons do not use the CppPilot button styles.");
                var boxes = FindVisualChildren<System.Windows.Controls.TextBox>(dialog.Content as System.Windows.DependencyObject).ToList();
                Assert(boxes.Count == 2 && boxes.All(box => box.ReadLocalValue(System.Windows.Controls.Control.BackgroundProperty).GetType().Name == "ResourceReferenceExpression"),
                    "The dialog text boxes do not follow the Visual Studio theme.");
            });
        }

        private static IEnumerable<T> FindVisualChildren<T>(System.Windows.DependencyObject? parent) where T : System.Windows.DependencyObject
        {
            if (parent == null) yield break;
            foreach (var child in System.Windows.LogicalTreeHelper.GetChildren(parent).OfType<System.Windows.DependencyObject>())
            {
                if (child is T match) yield return match;
                foreach (var descendant in FindVisualChildren<T>(child)) yield return descendant;
            }
        }

        // Messages that carry a path are translated without changing the path.
        private static void CrashDumpMessagesAreTranslatedWithTheirPath()
        {
            var previous = CppPilotLocalizer.Language;
            try
            {
                CppPilotLocalizer.Configure(1033, "fr");
                AssertEqual(@"Un dossier de symboles n'existe pas: C:\missing",
                    CrashDumpRequest.Localize(@"A symbol folder does not exist: C:\missing"),
                    "A message with a path was not translated.");
                AssertEqual("Le fichier dump n'existe pas.", CrashDumpRequest.Localize("The crash dump file does not exist."),
                    "A message without a path was not translated.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033, previous);
            }
        }

        // An instance that ended during a dump session left its folders in the symbol path. Only
        // the same Visual Studio settings are restored, and never while that instance runs.
        private static void InterruptedCrashDumpSessionsAreRestoredSafely()
        {
            var backup = new CrashDumpSymbolBackup { Path = @"C:\old", State = "1", ProcessId = 41, RegistryRoot = @"Software\Microsoft\VisualStudio\18.0_abcExp" };
            Assert(CrashDumpRequest.ShouldRestoreInterruptedSession(backup, 99, @"software\microsoft\visualstudio\18.0_ABCExp", _ => false),
                "The symbol path of an ended instance with the same settings was not restored.");
            Assert(!CrashDumpRequest.ShouldRestoreInterruptedSession(backup, 99, backup.RegistryRoot!, id => id == 41),
                "The symbol path was restored while its dump session still runs.");
            Assert(!CrashDumpRequest.ShouldRestoreInterruptedSession(backup, 41, backup.RegistryRoot!, _ => false),
                "An instance restored its own running session at startup.");
            Assert(!CrashDumpRequest.ShouldRestoreInterruptedSession(backup, 99, @"Software\Microsoft\VisualStudio\16.0_def", _ => false),
                "Another Visual Studio version received this version's symbol path.");

            var directory = CreateTestDirectory();
            try
            {
                var store = new CppPilotPreferencesStore(Path.Combine(directory, "preferences.json"));
                store.SetTelemetryConsent(true);
                store.SetCrashDumpSymbolFolders(new[] { @"C:\build\bin", @"D:\pdb" });
                store.SetCrashDumpSymbolBackup(backup);
                var reloaded = new CppPilotPreferencesStore(Path.Combine(directory, "preferences.json"));
                Assert(reloaded.GetCrashDumpSymbolFolders().SequenceEqual(new[] { @"C:\build\bin", @"D:\pdb" }),
                    "The symbol folders were not remembered.");
                var saved = reloaded.GetCrashDumpSymbolBackup();
                Assert(saved != null && saved.Path == @"C:\old" && saved.State == "1" && saved.ProcessId == 41 && saved.RegistryRoot == backup.RegistryRoot,
                    "The symbol settings backup was not saved.");
                reloaded.ClearCrashDumpSymbolBackup();
                Assert(new CppPilotPreferencesStore(Path.Combine(directory, "preferences.json")).GetCrashDumpSymbolBackup() == null
                        && reloaded.GetTelemetryConsent() == "Enabled",
                    "Clearing the backup kept it or lost other preferences.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        // The dump folders come first and enabled; the user's entries keep their own state.
        private static void CrashDumpSymbolFoldersKeepTheExistingSettings()
        {
            var combined = CrashDumpRequest.CombineSymbolSettings(
                new[] { @"C:\build\bin", @"D:\pdb" },
                @"srv*C:\cache*https://msdl.microsoft.com/download/symbols;d:\PDB;C:\old",
                "101");
            AssertEqual(@"C:\build\bin;D:\pdb;srv*C:\cache*https://msdl.microsoft.com/download/symbols;C:\old", combined.Path,
                "The symbol path was not combined without duplicates.");
            AssertEqual("1111", combined.State, "The enabled state of the user's symbol paths was lost.");

            var disabled = CrashDumpRequest.CombineSymbolSettings(new[] { @"C:\x" }, @"C:\a;C:\b", "01");
            AssertEqual("101", disabled.State, "A disabled user symbol path was enabled.");
            var empty = CrashDumpRequest.CombineSymbolSettings(new[] { @"C:\x" }, string.Empty, string.Empty);
            Assert(empty.Path == @"C:\x" && empty.State == "1", "An empty symbol path was not handled.");
        }
    }
}
