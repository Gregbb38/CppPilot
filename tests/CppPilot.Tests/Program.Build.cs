using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void CppSourcePathRecognitionIsConservative()
        {
            Assert(CppSourceFiles.IsSourcePath(@"C:\src\Widget.CPP"),
                "A C++ source file was not recognized.");
            Assert(CppSourceFiles.IsSourcePath(@"C:\src\Widget.ixx"),
                "A C++ module interface was not recognized.");
            Assert(!CppSourceFiles.IsSourcePath(@"C:\src\Program.cs"),
                "A C# source file was incorrectly recognized as C++.");
            Assert(!CppSourceFiles.IsSourcePath(string.Empty),
                "An empty path was incorrectly recognized as C++.");
        }

        private static void NavigableMsvcWarningIsParsed()
        {
            var warning = BuildDiagnostics.ParseNavigableWarnings(
                @"1>C:\src\Widget.cpp(42,7): warning C4100: 'value': unreferenced formal parameter")
                .Single();
            AssertEqual("C4100", warning.Code, "The warning code was not parsed.");
            AssertEqual("42", warning.Line.ToString(), "The warning line was not parsed.");
            AssertEqual("7", warning.Column.ToString(), "The warning column was not parsed.");
        }

        private static void LatestBuildSectionIsPreferred()
        {
            var output = "C:\\src\\Old.cpp(1): error C2143: old failure\n"
                + "========== Build: 0 succeeded, 1 failed ==========\n"
                + "C:\\src\\New.cpp(9): error C2065: new failure\n"
                + "========== Build: 0 succeeded, 1 failed ==========";
            var diagnostics = BuildDiagnostics.ParseNavigable(output);
            AssertEqual("1", diagnostics.Count.ToString(),
                "Diagnostics from an older build were retained.");
            AssertEqual("C2065", diagnostics.Single().Code,
                "The latest build diagnostic was not selected.");
        }

        private static void NonNavigableBuildErrorsRemainFixable()
        {
            var diagnostics = BuildDiagnostics.ParseErrors(
                "C:\\src\\Widget.cpp(42,7): error C2065: undeclared identifier\n"
                    + "LINK : fatal error LNK1104: cannot open file 'missing.lib' "
                    + "[C:\\src\\Renderer.vcxproj]");

            AssertEqual("2", diagnostics.Count.ToString(),
                "The shared error page dropped a non-navigable build error.");
            var linker = diagnostics.Single(diagnostic => diagnostic.Code == "LNK1104");
            AssertEqual("C:\\src\\Renderer.vcxproj", linker.FilePath,
                "A non-navigable linker error lost its owning project path.");
        }

        private static void VisualStudioErrorListDiagnosticIsNormalized()
        {
            var workspace = Path.Combine(Path.GetTempPath(), "cpppilot-selection-test");
            Assert(VisualStudioErrorListSelection.TryCreateDiagnostic(
                    Path.Combine("src", "Widget.cpp"),
                    zeroBasedLine: 41,
                    zeroBasedColumn: 6,
                    "'value': undeclared identifier",
                    workspace,
                    out var diagnostic),
                "A selected C++ Error List diagnostic was rejected.");
            Assert(diagnostic != null, "The selected diagnostic was not created.");
            AssertEqual("VS", diagnostic!.Code,
                "A code-less Error List diagnostic received a fabricated compiler code.");
            AssertEqual("42", diagnostic.Line.ToString(),
                "The zero-based Error List line was not normalized.");
            AssertEqual("7", diagnostic.Column.ToString(),
                "The zero-based Error List column was not normalized.");
            Assert(Path.IsPathRooted(diagnostic.FilePath),
                "The selected diagnostic path was not resolved against the workspace.");
            var enriched = VisualStudioErrorListSelection.EnrichFromBuildOutput(
                diagnostic,
                diagnostic.FilePath + "(42,7): error C2065: 'value': undeclared identifier");
            AssertEqual("C2065", enriched.Code,
                "The Error List selection was not enriched from Visual Studio's Build output.");
            Assert(!VisualStudioErrorListSelection.TryCreateDiagnostic(
                    "notes.txt",
                    0,
                    0,
                    "message",
                    workspace,
                    out _),
                "A non-C++ Error List item was accepted.");
        }

        private static void ErrorListEnrichmentReusesOneParseOfTheBuildOutput()
        {
            var workspace = Path.Combine(Path.GetTempPath(), "cpppilot-selection-test");
            var output = new System.Text.StringBuilder();
            var diagnostics = new List<BuildDiagnostic>();
            for (var index = 1; index <= 200; index++)
            {
                var file = Path.Combine(workspace, "File" + index + ".cpp");
                output.AppendLine(file + "(" + index + ",3): error C2065: 'name" + index + "': undeclared identifier");
                output.AppendLine(file + "(" + index + ",4): warning C4100: 'flag" + index + "': unreferenced parameter");
                Assert(VisualStudioErrorListSelection.TryCreateDiagnostic(file, index - 1, 2,
                    "'name" + index + "': undeclared identifier", workspace, out var diagnostic) && diagnostic != null,
                    "A generated Error List diagnostic was rejected.");
                diagnostics.Add(diagnostic!);
            }
            var candidates = VisualStudioErrorListSelection.ParseEnrichmentCandidates(output.ToString());
            AssertEqual("400", candidates.Count.ToString(), "The Build output errors and warnings were not all parsed.");
            foreach (var diagnostic in diagnostics)
            {
                var enriched = VisualStudioErrorListSelection.EnrichFromBuildOutput(diagnostic, candidates);
                AssertEqual("C2065", enriched.Code, "A pre-parsed Build output did not enrich its Error List diagnostic.");
                AssertEqual(VisualStudioErrorListSelection.EnrichFromBuildOutput(diagnostic, output.ToString()).Code,
                    enriched.Code, "Pre-parsed and on-demand enrichment disagree.");
            }
        }

        // Real MSVC output: linker diagnostics name a binary without a line, and the Error List
        // gives no code. CppPilot must still show LNK2019/LNK1120 and never open a binary.
        private static void LinkerErrorsKeepTheirCodesAndCannotOpenBinaries()
        {
            const string project = @"D:\work\projects\LinkerFailure";
            const string unresolved = "symbole externe non résolu \"int __cdecl DoubleValue(int)\" (?DoubleValue@@YAHH@Z) référencé dans la fonction main";
            foreach (var output in new[]
            {
                "1>main.obj : error LNK2019: " + unresolved + "\r\n"
                    + @"1>D:\work\bin\LinkerFailure.exe : fatal error LNK1120: 1 externes non résolus" + "\r\n"
                    + @"1>D:\work\projects\Other\widget.cpp(4,2): error C2065: 'x': identificateur non déclaré",
                "main.obj : error LNK2019: " + unresolved + @" [D:\work\projects\LinkerFailure\LinkerFailure.vcxproj]" + "\n"
                    + @"D:\work\bin\LinkerFailure.exe : fatal error LNK1120: 1 externes non résolus [D:\work\projects\LinkerFailure\LinkerFailure.vcxproj]"
            })
            {
                var fileLevel = BuildDiagnostics.ParseFileLevelDiagnostics(output);
                AssertEqual("LNK2019,LNK1120", string.Join(",", fileLevel.Select(diagnostic => diagnostic.Code)),
                    "Linker diagnostics were not read from the Build output, or a navigable error was read twice.");
                AssertEqual(unresolved, fileLevel[0].Message, "The MSBuild project suffix stayed in the linker message.");
                var candidates = VisualStudioErrorListSelection.ParseEnrichmentCandidates(output);
                Assert(VisualStudioErrorListSelection.TryCreateDiagnosticCore(project + @"\main.obj", 0, 0, unresolved,
                        project, requireSupportedPath: false, out var link) && link != null,
                    "The Error List linker diagnostic was rejected.");
                AssertEqual("VS", link!.Code, "The Error List started providing codes; revisit the enrichment.");
                var enriched = VisualStudioErrorListSelection.EnrichFromBuildOutput(link, candidates);
                AssertEqual("LNK2019", enriched.Code, "The linker error kept a placeholder code.");
                AssertEqual(project + @"\main.obj", enriched.FilePath, "Enrichment replaced the full Error List path with a bare file name.");
                Assert(VisualStudioErrorListSelection.TryCreateDiagnosticCore(@"D:\work\bin\LinkerFailure.exe", 0, 0,
                        "1 externes non résolus", project, requireSupportedPath: false, out var total) && total != null,
                    "The Error List LNK1120 diagnostic was rejected.");
                var enrichedTotal = VisualStudioErrorListSelection.EnrichFromBuildOutput(total!, candidates);
                AssertEqual("LNK1120", enrichedTotal.Code, "LNK1120 kept a placeholder code.");

                var choices = CppPilotCommands.DeduplicateAndClassifyErrors(new[]
                {
                    new VisualStudioDiagnosticChoice(enrichedTotal, "LinkerFailure"),
                    new VisualStudioDiagnosticChoice(enriched, "LinkerFailure")
                });
                Assert(!choices.Single(choice => choice.Diagnostic.Code == "LNK1120").IsLikelyRootCause
                        && choices.Single(choice => choice.Diagnostic.Code == "LNK2019").IsLikelyRootCause,
                    "Fix all would start with the LNK1120 count instead of the unresolved symbol.");
                AssertEqual("LNK2019,LNK1120", string.Join(",", choices.Select(choice => choice.Diagnostic.Code)),
                    "The LNK1120 count is listed before the unresolved symbol.");
                Assert(choices.All(choice => !choice.CanOpenLocation),
                    "Open location was offered for a linker binary.");
            }
            Assert(new VisualStudioDiagnosticChoice(new BuildDiagnostic(@"D:\work\src\widget.cpp", 4, 2, "C2065", "x", "x"), "Library")
                    .CanOpenLocation,
                "Open location was disabled for a source file.");
        }

        private static void ErrorListNormalizationClampsAndBoundsInput()
        {
            var longMessage = "error C2143: " + new string('x', 5_000);
            Assert(VisualStudioErrorListSelection.TryCreateDiagnostic(
                    "quoted.cpp",
                    zeroBasedLine: -12,
                    zeroBasedColumn: -4,
                    longMessage,
                    string.Empty,
                    out var diagnostic),
                "A valid selected compiler diagnostic was rejected.");
            Assert(diagnostic != null, "The bounded Error List diagnostic was not created.");
            AssertEqual("C2143", diagnostic!.Code,
                "The compiler code embedded in the Error List message was not retained.");
            AssertEqual("1", diagnostic.Line.ToString(),
                "A negative Error List line was not clamped to the first line.");
            AssertEqual("1", diagnostic.Column.ToString(),
                "A negative Error List column was not clamped to the first column.");
            AssertEqual("4000", diagnostic.Message.Length.ToString(),
                "An oversized Error List message was not bounded before prompting Codex.");
        }

        private static void ErrorListContextPreservesVisualStudioScope()
        {
            var diagnostic = new BuildDiagnostic(
                "C:\\src\\Widget.cpp",
                42,
                7,
                "C2065",
                "undeclared identifier",
                "C:\\src\\Widget.cpp(42,7): error C2065: undeclared identifier");
            var context = VisualStudioErrorListSelection.CreateContext(
                diagnostic,
                "Rendering",
                "Debug|x64");

            Assert(context.Contains("Source: Visual Studio Error List"),
                "The selected diagnostic lost its Visual Studio source.");
            Assert(context.Contains("Project: Rendering"),
                "The selected diagnostic lost its owning project.");
            Assert(context.Contains("Configuration: Debug|x64"),
                "The selected diagnostic lost its active build configuration.");
            Assert(context.Contains(diagnostic.RawLine),
                "The selected diagnostic itself was omitted from the Codex context.");

            var unknown = VisualStudioErrorListSelection.CreateContext(
                diagnostic,
                string.Empty,
                string.Empty);
            Assert(unknown.Contains("Project: Unknown")
                    && unknown.Contains("Configuration: Unknown"),
                "Missing Visual Studio scope was not represented safely.");
        }

        private static void MsBuildDiagnosticCanBeOfferedForDirectFix()
        {
            var targetsPath = Path.Combine(
                "C:\\Program Files\\Microsoft Visual Studio",
                "MSBuild",
                "Microsoft.CppCommon.targets");
            Assert(VisualStudioErrorListSelection.TryCreateDiagnostic(
                    targetsPath,
                    zeroBasedLine: 154,
                    zeroBasedColumn: 4,
                    "The command '%windir%\\Sysnative\\xcopy ...' exited with code 1.",
                    "D:\\Sources\\SampleSoftwareSuite",
                    out var selected),
                "An MSBuild project diagnostic could not be offered for correction.");
            Assert(selected != null, "The selected MSBuild diagnostic was not created.");

            var enriched = VisualStudioErrorListSelection.EnrichFromBuildOutput(
                selected!,
                targetsPath
                    + "(155,5): error MSB3073: The command '%windir%\\Sysnative\\xcopy ...' "
                    + "exited with code 1. [D:\\Sources\\SampleConverter.vcxproj]");
            AssertEqual("MSB3073", enriched.Code,
                "The selected project error was not enriched with its MSBuild code.");
            Assert(!VisualStudioErrorListSelection.IsSupportedDiagnosticPath(
                    "C:\\temp\\unrelated.txt"),
                "An unrelated non-build document became eligible for direct correction.");
        }

        private static void ErrorListCommandRemainsIntegrated()
        {
            Assert(VisualStudioErrorListSelection.ShouldEnableCommand(
                    hasOpenSolution: true,
                    operationActive: false),
                "The Error List command is disabled despite an open solution.");
            Assert(!VisualStudioErrorListSelection.ShouldEnableCommand(
                    hasOpenSolution: true,
                    operationActive: true),
                "The Error List command stayed enabled during another operation.");
            var root = FindRepositoryRoot();
            var commands = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "Commands.vsct"));
            Assert(commands.Descendants().Any(element =>
                    element.Name.LocalName == "Button"
                    && (element.Attribute("id")?.Value ?? string.Empty)
                        == "FixSelectedDiagnosticCommand"),
                "The selected-diagnostic command is missing from CppPilot.");
            var button = commands.Descendants().Single(element =>
                element.Name.LocalName == "Button"
                && (element.Attribute("id")?.Value ?? string.Empty)
                    == "FixSelectedDiagnosticCommand");
            AssertEqual("Fix with CppPilot", button.Descendants().Single(element =>
                    element.Name.LocalName == "ButtonText").Value,
                "The Error List toolbar still presents an explanation action.");
            var buttonParent = button.Elements().Single(element =>
                element.Name.LocalName == "Parent");
            AssertEqual(
                "IDG_VS_ERRORLIST_BUILDGROUP",
                buttonParent.Attribute("id")?.Value ?? string.Empty,
                "Fix with CppPilot is not hosted directly by the Error List toolbar.");
            Assert((buttonParent.Attribute("guid")?.Value ?? string.Empty)
                    == "guidSHLMainMenu",
                "Fix with CppPilot is still owned by CppPilot's Extensions menu.");
            var placements = commands.Descendants().Where(element =>
                element.Name.LocalName == "CommandPlacement"
                && (element.Attribute("id")?.Value ?? string.Empty)
                    == "FixSelectedDiagnosticCommand")
                .ToArray();
            Assert(placements.Any(placement => placement.Elements().Any(element =>
                    element.Name.LocalName == "Parent"
                    && (element.Attribute("id")?.Value ?? string.Empty)
                        == "IDG_VS_ERRORLIST")),
                "The CppPilot command is no longer integrated into the Error List context menu.");
            Assert(!placements.Any(placement => placement.Elements().Any(element =>
                    element.Name.LocalName == "Parent"
                    && (element.Attribute("id")?.Value ?? string.Empty)
                        == "BuildCheckCommandsGroup")),
                "Fix with CppPilot leaked back into the Extensions menu.");
            var orchestration = ReadCommandSource(root);
            Assert(orchestration.Contains(
                    "RunOperationAsync(OpenErrorFixPickerAsync)"),
                "The Error List action no longer opens the error picker.");
            Assert(orchestration.Contains(
                    "ShowToolWindowAsync(\"CppPilot Build Check\")"),
                "The Error List action no longer shares the existing Build Check surface.");
            Assert(orchestration.Contains("FixDiagnosticRequested =")
                    && orchestration.Contains("FixSelectedDiagnosticAsync(choice)"),
                "An error-row Fix button is not connected to the scoped fix workflow.");
            Assert(orchestration.Contains("await FixBuildAsync();"),
                "The chosen diagnostic is not passed to the direct fix pipeline.");
            Assert(orchestration.Contains("ReadVerifiedErrorChoicesAsync(")
                    && orchestration.Contains("ApplyVerificationStates("),
                "A verification rebuild no longer reloads the shared error page.");
            Assert(orchestration.Contains("view.ShowErrorFixChoices(")
                    && orchestration.Contains("rebuildScope: latestRebuildScope"),
                "The existing Build Check routes do not use the shared error-fix page.");
            Assert(!orchestration.Contains("ConfirmFixAllErrors")
                    && !orchestration.Contains("FixAllErrorsConfirmationDialog"),
                "Fix all still displays a confirmation popup.");
            Assert(orchestration.Contains("FixAllProgressivelyAsync(")
                    && orchestration.Contains("maximumPasses = 8")
                    && orchestration.Contains("maximumBatchSize = 8")
                    && orchestration.Contains("SelectFixAllBatch("),
                "Fix all no longer corrects independent errors in bounded batches.");
            Assert(orchestration.Contains("CreateFixContextFingerprint(")
                    && orchestration.Contains("RefreshChangedFixContextAsync("),
                "CppPilot no longer protects fixes from stale diagnostics or source files.");
            Assert(orchestration.Contains("WaitForErrorListToStabilizeAsync("),
                "CppPilot no longer waits for the Error List to settle after rebuilding.");
            Assert(orchestration.Contains("foreach (var target in targets)")
                    && orchestration.Contains("buildService.CaptureTarget(project.Value)")
                    && orchestration.Contains("await buildService.BuildAsync(target, cancellationToken)"),
                "Fix all no longer rebuilds each captured project through the shared build service.");
            var buildCheckRoutes = orchestration.Split(
                    new[] { "await AnalyzeBuildOutputAsync(" },
                    StringSplitOptions.None)
                .Length - 1;
            AssertEqual("3", buildCheckRoutes.ToString(),
                "The three error-oriented Build Check commands no longer share one pipeline.");
            var toolWindow = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            var errorList = toolWindow.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "ErrorSelectionList"));
            Assert(errorList.Descendants().Any(element =>
                    element.Name.LocalName == "Button"
                    && (element.Attribute("Content")?.Value ?? string.Empty)
                        .Contains("FixButtonLabel")
                    && (element.Attribute("IsEnabled")?.Value ?? string.Empty)
                        .Contains("CanFix")),
                "The CppPilot error picker does not expose a Fix button per error.");
            Assert(errorList.Descendants().Any(element =>
                    element.Name.LocalName == "TextBlock"
                    && (element.Attribute("Text")?.Value ?? string.Empty)
                        .Contains("StatusLabel")),
                "The error picker does not show the lifecycle state of each diagnostic.");
            Assert(errorList.Descendants().Count(element =>
                    element.Name.LocalName == "Setter"
                    && (element.Attribute("Value")?.Value ?? string.Empty)
                        == "#2EA043") >= 2,
                "Resolved diagnostics do not have both a prominent badge and side accent.");
            Assert(errorList.Descendants().Any(element =>
                    element.Name.LocalName == "DataTrigger"
                    && (element.Attribute("Value")?.Value ?? string.Empty)
                        == "True"
                    && (element.Attribute("Binding")?.Value ?? string.Empty)
                        .Contains("IsResolved")
                    && element.Descendants().Any(setter =>
                        setter.Name.LocalName == "Setter"
                        && (setter.Attribute("Property")?.Value ?? string.Empty)
                            == "Visibility"
                        && (setter.Attribute("Value")?.Value ?? string.Empty)
                            == "Collapsed")),
                "The redundant row Fix button remains visible after resolution.");
            Assert(errorList.Descendants().Any(element =>
                    element.Name.LocalName == "Button"
                    && (element.Attribute("Content")?.Value ?? string.Empty)
                        .Contains("OpenLocationLabel")
                    && element.Attributes().Any(attribute =>
                        attribute.Name.LocalName == "IsEnabled"
                        && attribute.Value.Contains("CanOpenLocation"))),
                "The error picker does not expose a guarded Open location action.");

        }

        private static VisualStudioDiagnosticChoice WarningChoice(string file, int line, string code, string message)
            => new VisualStudioDiagnosticChoice(
                new BuildDiagnostic("C:\\src\\" + file, line, 5, code, message, file + "(" + line + ",5): warning " + code + ": " + message),
                "WarningBuild",
                isWarning: true);

        // Incremental builds only recompile changed files: a warning that vanished from an untouched
        // file was not fixed, and only a changed file can prove a fix.
        private static void WarningVerificationOnlyTrustsChangedFiles()
        {
            var fixedWarning = WarningChoice("warnings.cpp", 5, "C4244", "conversion from 'double' to 'int'");
            var unfixed = WarningChoice("other.cpp", 9, "C4100", "'flag': unreferenced parameter");
            var untouched = WarningChoice("third.cpp", 3, "C4189", "'value': local variable is initialized but not referenced");
            var unchangedAttempt = WarningChoice("fourth.cpp", 7, "C4456", "declaration hides previous local declaration");
            var previous = new[] { fixedWarning, unfixed, untouched, unchangedAttempt };
            var attempted = new[] { fixedWarning, unfixed, unchangedAttempt };
            // The edit moved the unfixed warning two lines down and introduced a new one.
            var current = new[]
            {
                WarningChoice("other.cpp", 11, "C4100", "'flag': unreferenced parameter"),
                WarningChoice("warnings.cpp", 8, "C4267", "conversion from 'size_t' to 'int'")
            };
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "C:\\src\\warnings.cpp", "C:\\SRC\\other.cpp" };
            var states = CppPilotCommands.ApplyWarningVerificationStates(previous, current, attempted, changed);
            DiagnosticFixState State(string file, string code) => states.Single(choice =>
                choice.Diagnostic.FilePath.EndsWith(file, StringComparison.Ordinal) && choice.Diagnostic.Code == code).FixState;
            AssertEqual(DiagnosticFixState.Resolved.ToString(), State("warnings.cpp", "C4244").ToString(),
                "A warning gone from its changed file was not resolved.");
            AssertEqual(DiagnosticFixState.StillPresent.ToString(), State("other.cpp", "C4100").ToString(),
                "A warning that only moved after the edit was reported as fixed.");
            AssertEqual(DiagnosticFixState.Ready.ToString(), State("third.cpp", "C4189").ToString(),
                "A warning of an unchanged, not recompiled file was considered fixed.");
            AssertEqual(DiagnosticFixState.NotVerified.ToString(), State("fourth.cpp", "C4456").ToString(),
                "An attempt that changed nothing was reported as verified.");
            var added = states.Single(choice => choice.Diagnostic.Code == "C4267");
            Assert(added.FixState == DiagnosticFixState.New && added.IsWarning && added.CanFix,
                "A warning introduced by the fix was not shown as a new warning.");
            Assert(states.All(choice => choice.IsWarning) && added.StatusLabel == CppPilotLocalizer.Text("New warning"),
                "Warning cards lost their warning kind.");

            var prompt = AgentPrompts.CreateFixWarningsPrompt(new[] { fixedWarning.Diagnostic, unfixed.Diagnostic });
            Assert(prompt.Contains("SELECTED WARNINGS:") && prompt.Contains(fixedWarning.Diagnostic.RawLine)
                    && prompt.Contains(unfixed.Diagnostic.RawLine) && prompt.Contains("#pragma warning(disable)"),
                "Fix all warnings does not send every warning with the no-suppression rule.");
            Assert(AgentPrompts.CreateFixWarningsPrompt(new[] { fixedWarning.Diagnostic }).Contains("SELECTED WARNING:\n"),
                "A single warning fix changed its prompt.");
        }

        private static void ErrorVerificationStatesAreTracked()
        {
            var resolved = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\root.cpp",
                    10,
                    2,
                    "C2065",
                    "root failure",
                    "root raw line"),
                "FirstProject",
                isLikelyRootCause: true);
            var secondary = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\secondary.cpp",
                    20,
                    3,
                    "C2143",
                    "secondary failure",
                    "secondary raw line"),
                "FirstProject",
                isLikelyRootCause: false);
            var newError = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\new.cpp",
                    30,
                    4,
                    "C2440",
                    "new failure",
                    "new raw line"),
                "FirstProject");

            var states = CppPilotCommands.ApplyVerificationStates(
                new[] { resolved, secondary },
                new[] { secondary, newError },
                new[] { resolved });

            Assert(states.Single(choice => choice.Diagnostic.Code == "C2065").FixState
                    == DiagnosticFixState.Resolved,
                "A diagnostic removed by verification is not shown as resolved.");
            Assert(states.Single(choice => choice.Diagnostic.Code == "C2143").FixState
                    == DiagnosticFixState.Ready,
                "An unattempted remaining diagnostic received a misleading failure state.");
            Assert(states.Single(choice => choice.Diagnostic.Code == "C2440").FixState
                    == DiagnosticFixState.New,
                "A diagnostic introduced after the fix is not identified as new.");

            var stillPresent = CppPilotCommands.ApplyVerificationStates(
                new[] { resolved },
                new[] { resolved },
                new[] { resolved });
            Assert(stillPresent.Single().FixState == DiagnosticFixState.StillPresent,
                "An attempted diagnostic that survives the rebuild is not marked as still present.");
            var sameCodeAtAnotherLine = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\root.cpp",
                    40,
                    2,
                    "C2065",
                    "root failure",
                    "another occurrence"),
                "FirstProject");
            Assert(!CppPilotCommands.IsSameDiagnosticOccurrence(
                    resolved.Diagnostic,
                    sameCodeAtAnotherLine.Diagnostic),
                "Two occurrences of the same compiler code in one file share an unsafe identity.");
            AssertEqual(
                CppPilotCommands.CreateDiagnosticSignature(
                    new[] { resolved, secondary }),
                CppPilotCommands.CreateDiagnosticSignature(
                    new[] { secondary, resolved }),
                "Diagnostic progress detection depends on Error List ordering.");
        }

        private static void ErrorChoicesAreDeduplicatedAndPrioritized()
        {
            var first = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\first.cpp",
                    10,
                    2,
                    "C2065",
                    "first failure",
                    "first raw line"),
                "FirstProject");
            var duplicate = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\first.cpp",
                    10,
                    2,
                    "C2065",
                    "first failure",
                    "duplicate raw line"),
                "FirstProject");
            var secondary = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\first.cpp",
                    20,
                    3,
                    "C2143",
                    "secondary failure",
                    "secondary raw line"),
                "FirstProject");
            var anotherFile = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\second.cpp",
                    25,
                    3,
                    "C2039",
                    "independent failure",
                    "independent raw line"),
                "FirstProject");
            var otherProject = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\third.cpp",
                    30,
                    4,
                    "LNK2019",
                    "link failure",
                    "link raw line"),
                "SecondProject");

            var choices = CppPilotCommands.DeduplicateAndClassifyErrors(
                new[] { first, duplicate, secondary, anotherFile, otherProject });

            AssertEqual("4", choices.Count.ToString(),
                "Equivalent Build and IntelliSense diagnostics were not deduplicated.");
            Assert(choices[0].IsLikelyRootCause,
                "The first error in a file is not selected as an independent root.");
            Assert(!choices[1].IsLikelyRootCause,
                "A later error in the same file is treated as independent.");
            Assert(choices[2].IsLikelyRootCause,
                "A different file in the same project is not treated independently.");
            Assert(choices[3].IsLikelyRootCause,
                "The first error in another project is not treated independently.");

            var batch = CppPilotCommands.SelectFixAllBatch(choices, 2);
            AssertEqual("2", batch.Count.ToString(),
                "Fix all does not respect its diagnostic batch size.");
            Assert(batch.Select(choice => choice.Diagnostic.FilePath)
                    .Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2,
                "Fix all spends one batch on multiple cascading errors from the same file.");
        }

        private static void FixAllBatchSkipsCompletedDiagnostics()
        {
            var resolvedRoot = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\resolved.cpp", 4, 2, "C2065", "resolved", "resolved raw"),
                "Technical",
                isLikelyRootCause: true,
                fixState: DiagnosticFixState.Resolved);
            var fixingRoot = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\fixing.cpp", 5, 2, "C2143", "fixing", "fixing raw"),
                "Technical",
                isLikelyRootCause: true,
                fixState: DiagnosticFixState.Fixing);
            var actionableSecondary = new VisualStudioDiagnosticChoice(
                new BuildDiagnostic(
                    "C:\\src\\secondary.cpp", 6, 2, "C2440", "secondary", "secondary raw"),
                "Technical",
                isLikelyRootCause: false);

            var batch = CppPilotCommands.SelectFixAllBatch(
                new[] { resolvedRoot, fixingRoot, actionableSecondary },
                maximumBatchSize: 8);

            AssertEqual("1", batch.Count.ToString(),
                "Fix all included completed or already-running diagnostics.");
            Assert(ReferenceEquals(actionableSecondary, batch[0]),
                "Fix all did not fall back to an actionable secondary diagnostic.");
            AssertEqual("0", CppPilotCommands.SelectFixAllBatch(
                    new[] { actionableSecondary }, maximumBatchSize: 0).Count.ToString(),
                "Fix all ignored a zero batch limit.");
        }

        private static void VerificationKeepsProjectsIsolated()
        {
            var diagnostic = new BuildDiagnostic(
                "C:\\src\\shared.cpp", 10, 3, "C2065", "missing symbol", "raw");
            var firstProject = new VisualStudioDiagnosticChoice(diagnostic, "FirstProject");
            var sameOccurrenceOtherProject = new VisualStudioDiagnosticChoice(
                diagnostic,
                "SecondProject");

            var states = CppPilotCommands.ApplyVerificationStates(
                new[] { firstProject },
                new[] { sameOccurrenceOtherProject },
                new[] { firstProject });

            Assert(states.Single(choice => choice.ProjectName == "FirstProject").FixState
                    == DiagnosticFixState.Resolved,
                "Verification matched an error reported by a different project.");
            Assert(states.Single(choice => choice.ProjectName == "SecondProject").FixState
                    == DiagnosticFixState.New,
                "Verification did not identify the other project's diagnostic as new.");
        }

        private static void ErrorFixPickerShowsEveryDiagnostic()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                var choices = new[]
                {
                    new VisualStudioDiagnosticChoice(
                        new BuildDiagnostic(
                            "C:\\src\\first.cpp",
                            10,
                            2,
                            "C2065",
                            "first failure",
                            "first raw line"),
                        "Libraries\\Technical\\Technical.vcxproj"),
                    new VisualStudioDiagnosticChoice(
                        new BuildDiagnostic(
                            "C:\\build\\Microsoft.CppCommon.targets",
                            155,
                            5,
                            "MSB3073",
                            "second failure",
                            "second raw line"),
                        "SecondProject")
                };

                control.ShowErrorFixChoices(
                    choices,
                    rebuildScope: "Projects: FirstProject, SecondProject",
                    canRebuildAgain: true);

                Assert(control.ErrorSelectionPanel.Visibility
                        == System.Windows.Visibility.Visible,
                    "The error picker is not visible when Visual Studio reports errors.");
                AssertEqual("3", System.Windows.Controls.Grid.GetRow(
                        control.ErrorSelectionPanel).ToString(),
                    "The error actions are placed below the detailed analysis.");
                AssertEqual("4", System.Windows.Controls.Grid.GetRow(
                        control.ResultDocumentPanel).ToString(),
                    "The detailed analysis still occupies the space above error actions.");
                AssertEqual("2", control.ErrorSelectionList.Items.Count.ToString(),
                    "The error picker did not show one choice per diagnostic.");
                AssertEqual("Build errors found", control.OperationTitleText.Text,
                    "The Error List picker does not use the existing Build Check state language.");
                Assert(control.OperationMetadataText.Text.Contains("Visual Studio Error List"),
                    "The Build Check surface does not identify the Error List source.");
                Assert(control.FixAllErrorsButton.Visibility
                        == System.Windows.Visibility.Visible,
                    "The shared error page does not expose the existing global fix action.");
                AssertEqual("Fix all errors", control.FixAllErrorsButton.Content?.ToString()
                        ?? string.Empty,
                    "The global Build Fix action is not clearly distinguished from row fixes.");
                Assert(control.FixBuildErrorsButton.Visibility
                        == System.Windows.Visibility.Collapsed,
                    "The error picker duplicates Fix all in the lower action bar.");
                Assert(control.BuildFixScopeText.Text.Contains(
                        "Projects: FirstProject, SecondProject"),
                    "The error page does not state which projects verification will rebuild.");
                var firstChoice = (VisualStudioDiagnosticChoice)
                    control.ErrorSelectionList.Items[0];
                AssertEqual("Project: Technical", firstChoice.ProjectLabel,
                    "The error card exposes a vcxproj path instead of its project name.");
                Assert(control.RebuildAgainButton.Visibility
                        == System.Windows.Visibility.Visible,
                    "The error page cannot rebuild again when diagnostics remain.");

                control.ShowErrorFixProgress(
                    choices,
                    "Fixing C2065 with Codex...",
                    "Correction in progress.",
                    "Project: Technical");
                control.SetOperationActive(true);
                Assert(control.OperationMetadataText.Text.StartsWith(
                        "Running",
                        StringComparison.Ordinal),
                    "An active diagnostic correction is presented as completed.");
                Assert(control.PageScrollViewer.IsEnabled,
                    "The page scrollbar is disabled while a diagnostic is being fixed.");
                Assert(!control.ErrorSelectionPanel.IsEnabled,
                    "Diagnostic actions remain enabled during a fix operation.");
                control.SetOperationActive(false);

                control.ShowErrorFixChoices(new[]
                {
                    choices[0].WithState(DiagnosticFixState.Resolved)
                });
                AssertEqual("\u2713 Resolved",
                    choices[0].WithState(DiagnosticFixState.Resolved).StatusLabel,
                    "The resolved state does not expose a clear success marker.");
                AssertEqual("Build succeeded", control.OperationTitleText.Text,
                    "A resolved-only result still looks like a failing build.");
                Assert(control.FixAllErrorsButton.Visibility
                        == System.Windows.Visibility.Collapsed,
                    "Fix all remains available when every displayed diagnostic is resolved.");
            });
        }
    }
}
