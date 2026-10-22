using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static string ProjectAnalysisFixture => Path.Combine(FindRepositoryRoot(), "tests", "manual", "ProjectAnalysis");

        private static (SolutionFile Solution, List<ProjectAnalysisProject> Projects) LoadProjectAnalysisFixture()
        {
            var path = Path.Combine(ProjectAnalysisFixture, "ProjectAnalysis.sln");
            var solution = SolutionFile.Parse(path, File.ReadAllText(path));
            var projects = solution.Projects
                .Where(project => project.IsCppProject && File.Exists(project.FullPath))
                .Select(project => new ProjectAnalysisProject(VcxprojFile.Parse(project.FullPath, File.ReadAllText(project.FullPath))))
                .ToList();
            return (solution, projects);
        }

        private static ProjectAnalysisFinding AssertFinding(IEnumerable<ProjectAnalysisFinding> findings, string title, string fileName, int line, int priority)
        {
            var finding = findings.FirstOrDefault(candidate => candidate.Title == title
                && string.Equals(Path.GetFileName(candidate.Location.Path), fileName, StringComparison.OrdinalIgnoreCase)
                && candidate.Location.Line == line);
            Assert(finding != null, "Missing finding '" + title + "' at " + fileName + ":" + line + ". Found: "
                + string.Join(" | ", findings.Select(candidate => candidate.Title + " @ " + Path.GetFileName(candidate.Location.Path) + ":" + candidate.Location.Line)));
            AssertEqual(priority, finding!.Priority, "Wrong priority for '" + title + "'.");
            return finding;
        }

        // Projects, configurations and their mappings, each with its line in the .sln file.
        private static void SolutionFilesAreParsedWithLines()
        {
            var (solution, _) = LoadProjectAnalysisFixture();
            Assert(solution.Projects.Select(project => project.Name).SequenceEqual(new[] { "App", "Core", "Tools" }),
                "Solution projects were not read: " + string.Join(", ", solution.Projects.Select(project => project.Name)));
            Assert(solution.Configurations.SequenceEqual(new[] { "Debug|x64", "Release|x64" }), "Solution configurations were not read.");
            var tools = solution.Projects[2];
            AssertEqual(10, tools.Line, "The project line is wrong.");
            AssertEqual(Path.Combine(ProjectAnalysisFixture, "Tools", "Tools.vcxproj"), tools.FullPath, "The project path was not resolved.");
            AssertEqual("Debug|x64", tools.Mappings["Release|x64"].ProjectConfiguration, "The Release mapping of Tools was not read.");
            Assert(!tools.Mappings["Release|x64"].Build, "Tools is not built in Release, but was read as built.");
            Assert(tools.Mappings["Debug|x64"].Build, "Tools is built in Debug, but was read as not built.");
            AssertEqual(28, tools.Mappings["Release|x64"].Line, "The mapping line is wrong.");

            var folders = SolutionFile.Parse(@"C:\work\Folders.sln", string.Join("\r\n",
                "Project(\"{2150E333-8FDC-42A3-9474-1A3956D46DE8}\") = \"Libraries\", \"Libraries\", \"{AAAAAAAA-0000-0000-0000-000000000001}\"",
                "EndProject",
                "Project(\"{8BC9CEB8-8B4A-11D0-8D11-00A0C91BC942}\") = \"Lib\", \"src\\Lib\\Lib.vcxproj\", \"{aaaaaaaa-0000-0000-0000-000000000002}\"",
                "\tProjectSection(ProjectDependencies) = postProject",
                "\t\t{AAAAAAAA-0000-0000-0000-000000000003} = {AAAAAAAA-0000-0000-0000-000000000003}",
                "\tEndProjectSection",
                "EndProject"));
            Assert(folders.Projects[0].IsFolder && !folders.Projects[0].IsCppProject, "A solution folder was read as a project.");
            AssertEqual("{AAAAAAAA-0000-0000-0000-000000000002}", folders.Projects[1].Guid, "Project GUIDs were not normalized.");
            AssertEqual(@"C:\work\src\Lib\Lib.vcxproj", folders.Projects[1].FullPath, "A nested project path was not resolved.");
            Assert(folders.Projects[1].Dependencies.SequenceEqual(new[] { "{AAAAAAAA-0000-0000-0000-000000000003}" }), "Project dependencies were not read.");
        }

        // Written values keep the configuration their condition selects and their line.
        private static void ProjectFilesAreParsedWithConditions()
        {
            var path = Path.Combine(ProjectAnalysisFixture, "App", "App.vcxproj");
            var app = VcxprojFile.Parse(path, File.ReadAllText(path));
            Assert(app.Configurations.SequenceEqual(new[] { "Debug|x64", "Release|x64" }), "Project configurations were not read.");
            AssertEqual("{3F8A1C20-1111-4A6B-9C11-0A1B2C3D4E01}", app.ProjectGuid, "The project GUID was not read.");
            AssertEqual(4, app.SourceFileCount, "Source files were not counted.");
            AssertEqual(2, app.ProjectReferences.Count, "Project references were not read.");
            var includes = app.ItemDefinitions.Single(entry => entry.Name == "AdditionalIncludeDirectories" && entry.Configuration == "Debug|x64");
            AssertEqual("ClCompile", includes.Group, "The tool of an item definition was not read.");
            AssertEqual(39, includes.Line, "The line of an item definition is wrong.");
            var project = new ProjectAnalysisProject(app);
            AssertEqual("stdcpp20", project.Value("Release|x64", "CL", "LanguageStandard"), "The Release value was not selected.");
            AssertEqual("Application", project.Value("Debug|x64", "ConfigurationGeneral", "ConfigurationType"), "An unconditional property was not read.");
            Assert(project.Value("Debug|x64", "CL", "MultiProcessorCompilation") == null, "A property the file does not set has a value.");

            var conditions = VcxprojFile.Parse(@"C:\work\Conditions.vcxproj",
                "<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">"
                + "<PropertyGroup Condition=\"'$(Platform)'=='x64'\"><OutDir>bin64\\</OutDir></PropertyGroup>"
                + "<PropertyGroup Condition=\"'$(Configuration)'=='Debug'\"><OutDir>debug\\</OutDir></PropertyGroup>"
                + "<ItemGroup><ClCompile Include=\"a.cpp\"><ExcludedFromBuild Condition=\"'$(Configuration)|$(Platform)'=='Release|Win32'\">true</ExcludedFromBuild></ClCompile></ItemGroup>"
                + "</Project>");
            Assert(conditions.Properties.Select(entry => entry.Configuration).SequenceEqual(new[] { "*|x64", "Debug" }),
                "Platform-only and configuration-only conditions were not read.");
            AssertEqual("Release|Win32", conditions.FileSettings.Single().Configuration, "A file setting condition was not read.");
            var conditional = new ProjectAnalysisProject(conditions);
            AssertEqual("debug\\", conditional.Value("Debug|x64", "ConfigurationGeneral", "OutDir"), "The last matching entry does not win.");
            AssertEqual("bin64\\", conditional.Value("Release|x64", "ConfigurationGeneral", "OutDir"), "A platform condition was not applied.");
            Assert(conditional.Value("Release|Win32", "ConfigurationGeneral", "OutDir") == null, "A condition was applied to another platform.");

            var broken = VcxprojFile.Parse(@"C:\work\Broken.vcxproj", "<Project><PropertyGroup>");
            Assert(broken.Configurations.Count == 0 && broken.Properties.Count == 0, "A malformed project file produced entries.");
        }

        // The fixture's deliberate defects are found, at the line to fix, without false positives.
        private static void ProjectAnalysisFindsTheFixtureDefects()
        {
            var (solution, projects) = LoadProjectAnalysisFixture();
            var findings = ProjectAnalysisChecks.AnalyzeSolution(solution, projects);
            AssertFinding(findings, "Solution configuration builds another project configuration", "ProjectAnalysis.sln", 28, 1);
            AssertFinding(findings, "Project not built in a solution configuration", "ProjectAnalysis.sln", 28, 2);
            AssertFinding(findings, "Linked projects use different runtime libraries", "Core.vcxproj", 48, 1);
            AssertFinding(findings, "Projects use different character sets", "Core.vcxproj", 23, 3);
            AssertFinding(findings, "Two projects share an intermediate directory", "Tools.vcxproj", 33, 1);
            AssertFinding(findings, "Project reference outside the solution", "App.vcxproj", 68, 2);
            AssertFinding(findings, "AdditionalIncludeDirectories replaces inherited values", "App.vcxproj", 39, 2);
            AssertFinding(findings, "Absolute path in the project", "App.vcxproj", 39, 2);
            AssertFinding(findings, "Release build defines _DEBUG", "App.vcxproj", 51, 2);
            AssertFinding(findings, "File compiled with its own RuntimeLibrary", "Tools.vcxproj", 52, 1);
            AssertFinding(findings, "LanguageStandard differs between configurations", "App.vcxproj", 49, 2);
            foreach (var unexpected in new[] { "Project missing from a solution configuration", "Two projects build the same output file",
                "Two projects share the same GUID", "Project file not found", "Release build uses the debug runtime", "Debug build defines NDEBUG",
                "Precompiled header used but never created" })
            {
                Assert(findings.All(finding => finding.Title != unexpected), "False positive: " + unexpected);
            }
            Assert(findings.Select(finding => finding.Priority).SequenceEqual(findings.Select(finding => finding.Priority).OrderBy(priority => priority)),
                "Findings are not ranked by priority.");
            Assert(findings.All(finding => finding.Category == "solution" || finding.Category == "project"),
                "The solution analysis returned performance findings.");
        }

        private static void ProjectAnalysisFindsPerformanceAndModernization()
        {
            var (_, projects) = LoadProjectAnalysisFixture();
            var app = ProjectAnalysisChecks.AnalyzePerformance(projects.Single(project => project.Name == "App"));
            AssertFinding(app, "Parallel compilation is off", "App.vcxproj", 4, 2);
            Assert(app.All(finding => finding.Title != "Conformance mode is off" && finding.Title != "C++14 language standard"),
                "Modern settings were reported as old.");
            var tools = ProjectAnalysisChecks.AnalyzePerformance(projects.Single(project => project.Name == "Tools"));
            AssertFinding(tools, "Whole program optimization in a Debug build", "Tools.vcxproj", 36, 2);
            AssertFinding(tools, "Incremental linking is off in a Debug build", "Tools.vcxproj", 37, 2);
            AssertFinding(tools, "Conformance mode is off", "Tools.vcxproj", 42, 3);
            Assert(tools.All(finding => finding.Title != "Parallel compilation is off"), "A two-file project was asked to use /MP.");
            var core = ProjectAnalysisChecks.AnalyzePerformance(projects.Single(project => project.Name == "Core"));
            AssertFinding(core, "Multi-byte character set", "Core.vcxproj", 23, 3);
            Assert(core.Count(finding => finding.Title == "Multi-byte character set") == 1, "A finding was repeated for each configuration.");
        }

        // Values Visual Studio evaluated (property sheets, defaults) win over the project file;
        // a finding on an inherited value points at the project configurations.
        private static void ProjectAnalysisUsesEvaluatedValues()
        {
            var path = Path.Combine(ProjectAnalysisFixture, "Core", "Core.vcxproj");
            var file = VcxprojFile.Parse(path, File.ReadAllText(path));
            var evaluated = new Dictionary<string, Dictionary<string, string>>
            {
                ["Release|x64"] = new Dictionary<string, string>
                {
                    [ProjectAnalysisProject.Key("CL", "RuntimeLibrary")] = "MultiThreadedDebugDLL",
                    [ProjectAnalysisProject.Key("ConfigurationGeneral", "WindowsTargetPlatformVersion")] = "8.1",
                    [ProjectAnalysisProject.Key("ConfigurationGeneral", "PlatformToolset")] = "v141",
                    [ProjectAnalysisProject.Key("CL", "ConformanceMode")] = string.Empty
                }
            };
            var project = new ProjectAnalysisProject(file, evaluated);
            Assert(project.HasEvaluatedValues, "Evaluated values were not kept.");
            AssertEqual("MultiThreadedDebugDLL", project.Value("Release|x64", "CL", "RuntimeLibrary"), "The evaluated value does not win.");
            AssertEqual("MultiThreadedDebugDLL", project.Value("Debug|x64", "CL", "RuntimeLibrary"), "Written values are no longer used.");
            AssertFinding(ProjectAnalysisChecks.AnalyzeProject(project), "Release build uses the debug runtime", "Core.vcxproj", 48, 1);
            var performance = ProjectAnalysisChecks.AnalyzePerformance(project);
            AssertFinding(performance, "Windows 8.1 SDK", "Core.vcxproj", 17, 2);
            AssertFinding(performance, "Old platform toolset", "Core.vcxproj", 22, 3);
            Assert(performance.All(finding => finding.Title != "Conformance mode is off"),
                "An empty evaluated value hid the value written in the project file.");
            var settings = ProjectAnalysisChecks.DescribeSettings(ProjectAnalysisFixture, new[] { project });
            Assert(settings.Contains(@"Core (Core\Core.vcxproj, evaluated by Visual Studio, 1 source files)")
                && settings.Contains("Release|x64: ConfigurationType=StaticLibrary; PlatformToolset=v141;")
                && settings.Contains("Debug|x64: ConfigurationType=StaticLibrary; PlatformToolset=v142;")
                && settings.Contains("RuntimeLibrary=MultiThreadedDebugDLL;"),
                "The settings summary is incomplete:\n" + settings);
            Assert(ProjectAnalysisChecks.DescribeSettings(ProjectAnalysisFixture, Enumerable.Repeat(project, 50), 500).EndsWith("[settings truncated]"),
                "A long settings summary was not bounded.");
        }

        // A .slnx file lists only its projects; Visual Studio supplies the configuration mappings.
        private static void ProjectAnalysisReadsSlnxWithVisualStudioMappings()
        {
            var directory = CreateTestDirectory();
            try
            {
                foreach (var name in new[] { "App", "Core", "Tools" })
                {
                    Directory.CreateDirectory(Path.Combine(directory, name));
                    var source = Path.Combine(ProjectAnalysisFixture, name, name + ".vcxproj");
                    File.Copy(source, Path.Combine(directory, name, name + ".vcxproj"));
                }
                var path = Path.Combine(directory, "ProjectAnalysis.slnx");
                File.WriteAllText(path, string.Join("\n",
                    "<Solution>",
                    "  <Folder Name=\"/Libraries/\">",
                    "    <Project Path=\"Core/Core.vcxproj\" />",
                    "  </Folder>",
                    "  <Project Path=\"App/App.vcxproj\" />",
                    "  <Project Path=\"Tools/Tools.vcxproj\" Id=\"3f8a1c20-3333-4a6b-9c11-0a1b2c3d4e03\" />",
                    "</Solution>"));
                var mappings = new List<(string, string, string, bool)>();
                foreach (var name in new[] { "App", "Core", "Tools" })
                {
                    var project = Path.Combine(directory, name, name + ".vcxproj");
                    mappings.Add((project, "Debug|x64", "Debug|x64", true));
                    mappings.Add((project, "Release|x64", name == "Tools" ? "Debug|x64" : "Release|x64", name != "Tools"));
                }
                var (solution, projects) = ProjectAnalysisWorkspace.Load(path,
                    new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(), mappings);
                Assert(solution.IsXml && solution.Projects.Select(project => project.Name).SequenceEqual(new[] { "Core", "App", "Tools" }),
                    "The .slnx projects were not read.");
                AssertEqual("{3F8A1C20-3333-4A6B-9C11-0A1B2C3D4E03}", solution.Projects[2].Guid, "The .slnx project ID was not read.");
                Assert(solution.Configurations.SequenceEqual(new[] { "Debug|x64", "Release|x64" }), "Visual Studio mappings were not added.");
                AssertEqual(3, projects.Count, "The .slnx projects were not loaded.");
                var findings = ProjectAnalysisChecks.AnalyzeSolution(solution, projects);
                AssertFinding(findings, "Solution configuration builds another project configuration", "ProjectAnalysis.slnx", 6, 1);
                AssertFinding(findings, "Two projects share an intermediate directory", "Tools.vcxproj", 33, 1);
                Assert(findings.All(finding => finding.Title != "Two projects share the same GUID"),
                    "Projects without an ID were reported as sharing a GUID.");

                var app = projects.Single(project => project.Name == "App");
                var appFindings = ProjectAnalysisChecks.AnalyzeSolutionProject(solution, projects, app);
                Assert(appFindings.Any(finding => finding.Title == "Linked projects use different runtime libraries")
                    && appFindings.Any(finding => finding.Title == "Release build defines _DEBUG")
                    && appFindings.All(finding => finding.Title != "Two projects share an intermediate directory"),
                    "A project analysis does not keep exactly the findings that concern the project.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ProjectAnalysisPromptKeepsDataSeparate()
        {
            var prompt = AgentPrompts.CreateProjectAnalysisPrompt("the solution Fixture.sln", true, string.Empty, "App (App\\App.vcxproj)\n", "fr");
            Assert(prompt.IndexOf("French", StringComparison.Ordinal) < prompt.IndexOf("\n\n", StringComparison.Ordinal),
                "The language instruction is not before the data.");
            Assert(prompt.Contains("build throughput") && prompt.Contains("CANDIDATE FINDINGS:\n(none)")
                && prompt.EndsWith("SETTINGS BY PROJECT AND CONFIGURATION:\nApp (App\\App.vcxproj)\n")
                && prompt.Contains("[[relative/path/to/file|line|column]]") && prompt.Contains("Do not modify files"),
                "The performance analysis prompt is incomplete:\n" + prompt);
            var consistency = AgentPrompts.CreateProjectAnalysisPrompt("the solution Fixture.sln", false, "- [P1] X — [[a|1|1]]: y", "s", "en");
            Assert(consistency.Contains("runtime libraries") && !consistency.Contains("build throughput") && consistency.Contains("- [P1] X"),
                "The consistency analysis prompt is incomplete.");
        }

        // Findings are shown on the existing review cards.
        private static void ProjectAnalysisFindingsUseReviewCards()
        {
            var finding = new ProjectAnalysisFinding(1, "solution", "Two projects share an intermediate directory", "Core and Tools both use obj.",
                new ProjectFileLocation(Path.Combine(ProjectAnalysisFixture, "Tools", "Tools.vcxproj"), 33));
            var markdown = finding.ToMarkdown(ProjectAnalysisFixture);
            AssertEqual(@"- [P1] Two projects share an intermediate directory — [[Tools\Tools.vcxproj|33|1]]: Core and Tools both use obj.", markdown,
                "The finding was not written as a review bullet.");
            Assert(ReviewFindings.TryParse(markdown, out var card) && card != null, "The review parser rejected the finding.");
            AssertEqual("P1", card!.Priority, "The priority was not parsed.");
            AssertEqual("Two projects share an intermediate directory", card.Title, "The title was not parsed.");
            AssertEqual(@"[[Tools\Tools.vcxproj|33|1]]", card.Location, "The location was not parsed.");
            AssertEqual(@"D:\elsewhere\a.vcxproj", ProjectAnalysisProject.RelativeTo(@"C:\work", @"D:\elsewhere\a.vcxproj"),
                "A path outside the solution folder was changed.");
            Assert(ProjectAnalysisProject.AppliesTo(null, "Debug|x64") && ProjectAnalysisProject.AppliesTo("debug", "Debug|x64")
                && ProjectAnalysisProject.AppliesTo("*|x64", "Release|x64") && !ProjectAnalysisProject.AppliesTo("*|Win32", "Release|x64")
                && !ProjectAnalysisProject.AppliesTo("Release", "Debug|x64") && !ProjectAnalysisProject.AppliesTo("Debug|Win32", "Debug|x64"),
                "Configuration conditions are not matched correctly.");
        }
    }
}
