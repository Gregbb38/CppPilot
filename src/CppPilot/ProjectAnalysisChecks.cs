using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CppPilot
{
    // One problem found by the deterministic checks, written as a review finding.
    internal sealed class ProjectAnalysisFinding
    {
        internal ProjectAnalysisFinding(int priority, string category, string title, string detail, ProjectFileLocation location,
            params string[] projects)
        {
            Priority = priority;
            Category = category;
            Title = title;
            Detail = detail;
            Location = location;
            Projects = projects;
        }

        internal int Priority { get; }
        // solution, project, performance or modernization.
        internal string Category { get; }
        internal string Title { get; }
        internal string Detail { get; }
        internal ProjectFileLocation Location { get; }
        // The projects a solution finding concerns, so that a project analysis includes it.
        internal IReadOnlyList<string> Projects { get; }

        internal string ToMarkdown(string rootDirectory)
        {
            return "- [P" + Priority + "] " + Title + " — [[" + ProjectAnalysisProject.RelativeTo(rootDirectory, Location.Path)
                + "|" + Location.Line + "|1]]: " + Detail;
        }
    }

    // A C++ project with the settings of each configuration: the values Visual Studio evaluated
    // (property sheets and defaults included) when available, otherwise the values written in
    // the project file.
    internal sealed class ProjectAnalysisProject
    {
        // The settings read through Visual Studio for every configuration: rule and property.
        internal static readonly (string Rule, string Property)[] EvaluatedSettings =
        {
            ("ConfigurationGeneral", "ConfigurationType"),
            ("ConfigurationGeneral", "PlatformToolset"),
            ("ConfigurationGeneral", "WindowsTargetPlatformVersion"),
            ("ConfigurationGeneral", "CharacterSet"),
            ("ConfigurationGeneral", "WholeProgramOptimization"),
            ("Link", "LinkIncremental"),
            ("ConfigurationGeneral", "TargetName"),
            ("ConfigurationGeneral", "TargetExt"),
            ("ConfigurationGeneral", "OutDir"),
            ("ConfigurationGeneral", "IntDir"),
            ("CL", "RuntimeLibrary"),
            ("CL", "LanguageStandard"),
            ("CL", "ConformanceMode"),
            ("CL", "WarningLevel"),
            ("CL", "TreatWarningAsError"),
            ("CL", "ExceptionHandling"),
            ("CL", "Optimization"),
            ("CL", "PrecompiledHeader"),
            ("CL", "PrecompiledHeaderFile"),
            ("CL", "MultiProcessorCompilation"),
            ("CL", "MinimalRebuild"),
            ("CL", "PreprocessorDefinitions")
        };

        private readonly Dictionary<string, Dictionary<string, string>> evaluated;

        internal ProjectAnalysisProject(VcxprojFile file, IDictionary<string, Dictionary<string, string>>? evaluated = null)
        {
            File = file;
            Name = System.IO.Path.GetFileNameWithoutExtension(file.Path);
            this.evaluated = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (evaluated != null)
            {
                foreach (var entry in evaluated)
                    this.evaluated[entry.Key] = new Dictionary<string, string>(entry.Value, StringComparer.OrdinalIgnoreCase);
            }
        }

        internal string Name { get; }
        internal VcxprojFile File { get; }
        internal string Directory => System.IO.Path.GetDirectoryName(File.Path) ?? string.Empty;
        internal bool HasEvaluatedValues => evaluated.Count > 0;

        internal static string Key(string rule, string property) => rule + "." + property;

        internal string? Value(string configuration, string rule, string property)
        {
            // Visual Studio returns an empty value for a property nothing sets, such as
            // LinkIncremental, whose default then depends on the configuration.
            if (evaluated.TryGetValue(configuration, out var values) && values.TryGetValue(Key(rule, property), out var value)
                && !string.IsNullOrWhiteSpace(value))
                return value;
            return Written(configuration, rule, property)?.Value;
        }

        // The last entry MSBuild would apply for this configuration, or null when the file does
        // not set the property (it then comes from a property sheet or a default).
        internal ProjectFileEntry? Written(string configuration, string rule, string property)
        {
            bool Matches(ProjectFileEntry entry) => string.Equals(entry.Name, property, StringComparison.OrdinalIgnoreCase)
                && AppliesTo(entry.Configuration, configuration);
            if (rule == "ConfigurationGeneral" || rule == "ConfigurationDirectories")
                return File.Properties.LastOrDefault(Matches);
            // A tool setting is item metadata, except a few such as LinkIncremental, which the
            // Link rule reads from a project property.
            var group = rule == "CL" ? "ClCompile" : rule;
            return File.ItemDefinitions.Where(entry => string.Equals(entry.Group, group, StringComparison.OrdinalIgnoreCase)).LastOrDefault(Matches)
                ?? File.Properties.LastOrDefault(Matches);
        }

        internal ProjectFileLocation Location(string configuration, string rule, string property)
        {
            return new ProjectFileLocation(File.Path, Written(configuration, rule, property)?.Line ?? File.ConfigurationsLine);
        }

        // "Debug|x64" matches entries for "Debug|x64", "Debug", "*|x64" and every configuration.
        internal static bool AppliesTo(string? entryConfiguration, string configuration)
        {
            if (entryConfiguration == null) return true;
            if (string.Equals(entryConfiguration, configuration, StringComparison.OrdinalIgnoreCase)) return true;
            var parts = configuration.Split('|');
            if (entryConfiguration.StartsWith("*|", StringComparison.Ordinal))
                return parts.Length == 2 && string.Equals(entryConfiguration.Substring(2), parts[1], StringComparison.OrdinalIgnoreCase);
            return entryConfiguration.IndexOf('|') < 0 && string.Equals(entryConfiguration, parts[0], StringComparison.OrdinalIgnoreCase);
        }

        internal static string RelativeTo(string rootDirectory, string path)
        {
            if (string.IsNullOrEmpty(rootDirectory)) return path;
            var root = rootDirectory.TrimEnd('\\', '/') + "\\";
            return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length) : path;
        }
    }

    // Deterministic checks of solution and project files. The AI explains and confirms them; it
    // does not have to find them.
    internal static class ProjectAnalysisChecks
    {
        private static readonly string[] InheritedLists =
        {
            "AdditionalIncludeDirectories", "PreprocessorDefinitions", "AdditionalDependencies",
            "AdditionalLibraryDirectories", "DisableSpecificWarnings", "ForcedIncludeFiles", "AdditionalOptions"
        };
        private static readonly string[] DirectoryProperties = { "IncludePath", "LibraryPath", "ExecutablePath", "ReferencePath", "ExternalIncludePath" };
        private static readonly string[] PathSettings = { "AdditionalIncludeDirectories", "AdditionalLibraryDirectories", "OutDir", "IntDir", "IncludePath", "LibraryPath", "ExternalIncludePath" };
        // Settings that normally match between Debug and Release, and between platforms.
        private static readonly (string Rule, string Property)[] SharedSettings =
        {
            ("ConfigurationGeneral", "PlatformToolset"), ("ConfigurationGeneral", "CharacterSet"),
            ("ConfigurationGeneral", "WindowsTargetPlatformVersion"), ("CL", "LanguageStandard"),
            ("CL", "ConformanceMode"), ("CL", "WarningLevel"), ("CL", "TreatWarningAsError"), ("CL", "ExceptionHandling")
        };
        private static readonly Regex AbsolutePath = new Regex(@"(?<![$\w])[A-Za-z]:[\\/]", RegexOptions.CultureInvariant);
        private static readonly Regex Macro = new Regex(@"\$\((?<name>[A-Za-z_][\w.]*)\)", RegexOptions.CultureInvariant);

        // Solution-wide consistency, then the project checks of every C++ project.
        internal static List<ProjectAnalysisFinding> AnalyzeSolution(SolutionFile solution, IReadOnlyList<ProjectAnalysisProject> projects)
        {
            var findings = new List<ProjectAnalysisFinding>();
            var solutionDirectory = Path.GetDirectoryName(solution.Path) ?? string.Empty;
            var byPath = projects.ToDictionary(project => project.File.Path, StringComparer.OrdinalIgnoreCase);
            var cppProjects = solution.Projects.Where(project => project.IsCppProject).ToList();

            foreach (var duplicate in solution.Projects.Where(project => !project.IsFolder && project.Guid.Length > 0).GroupBy(project => project.Guid).Where(group => group.Count() > 1))
            {
                var second = duplicate.Skip(1).First();
                findings.Add(new ProjectAnalysisFinding(1, "solution", "Two projects share the same GUID",
                    string.Join(" and ", duplicate.Select(project => project.Name)) + " use " + duplicate.Key
                    + ". Visual Studio and MSBuild identify projects by GUID, so configuration mappings and dependencies apply to the wrong project.",
                    new ProjectFileLocation(solution.Path, second.Line), duplicate.Select(project => project.Name).ToArray()));
            }

            foreach (var entry in cppProjects)
            {
                if (!byPath.TryGetValue(entry.FullPath, out var project))
                {
                    findings.Add(new ProjectAnalysisFinding(1, "solution", "Project file not found",
                        entry.Name + " points to " + entry.RelativePath + ", which cannot be read. The solution fails to load or build it.",
                        new ProjectFileLocation(solution.Path, entry.Line), entry.Name));
                    continue;
                }
                foreach (var configuration in solution.Configurations)
                {
                    if (!entry.Mappings.TryGetValue(configuration, out var mapping) || mapping.ProjectConfiguration.Length == 0)
                    {
                        findings.Add(new ProjectAnalysisFinding(1, "solution", "Project missing from a solution configuration",
                            "The solution configuration " + configuration + " has no project configuration for " + entry.Name
                            + ". Visual Studio picks one arbitrarily, or skips the project.",
                            new ProjectFileLocation(solution.Path, entry.Line), entry.Name));
                        continue;
                    }
                    if (project.File.Configurations.Count > 0
                        && !project.File.Configurations.Contains(mapping.ProjectConfiguration, StringComparer.OrdinalIgnoreCase))
                    {
                        findings.Add(new ProjectAnalysisFinding(1, "solution", "Solution maps to a configuration the project does not have",
                            configuration + " builds " + entry.Name + " as " + mapping.ProjectConfiguration
                            + ", which is not declared in the project. The build uses an unexpected configuration or fails.",
                            new ProjectFileLocation(solution.Path, mapping.Line), entry.Name));
                    }
                    else if (!string.Equals(NameOf(configuration), NameOf(mapping.ProjectConfiguration), StringComparison.OrdinalIgnoreCase))
                    {
                        findings.Add(new ProjectAnalysisFinding(1, "solution", "Solution configuration builds another project configuration",
                            configuration + " builds " + entry.Name + " as " + mapping.ProjectConfiguration
                            + ". A Release build that links Debug code (or the reverse) mixes runtimes and optimizations.",
                            new ProjectFileLocation(solution.Path, mapping.Line), entry.Name));
                    }
                    if (!mapping.Build)
                    {
                        findings.Add(new ProjectAnalysisFinding(2, "solution", "Project not built in a solution configuration",
                            entry.Name + " is not checked for build in " + configuration
                            + ". Building the solution keeps its old outputs, and projects that depend on it may link stale code.",
                            new ProjectFileLocation(solution.Path, mapping.Line), entry.Name));
                    }
                }
            }

            foreach (var configuration in solution.Configurations)
            {
                var built = cppProjects
                    .Where(entry => byPath.ContainsKey(entry.FullPath) && entry.Mappings.TryGetValue(configuration, out var mapping)
                        && mapping.Build && mapping.ProjectConfiguration.Length > 0)
                    .Select(entry => (Entry: entry, Project: byPath[entry.FullPath], Configuration: entry.Mappings[configuration].ProjectConfiguration))
                    .ToList();
                CheckRuntimeLibraries(solution, built, findings, configuration);
                CheckMajority(built, findings, configuration, "ConfigurationGeneral", "PlatformToolset", 2, "Projects use different toolsets",
                    "Objects from different compiler versions are linked together; mixing toolsets can cause link errors or ABI problems.");
                CheckMajority(built, findings, configuration, "ConfigurationGeneral", "CharacterSet", 3, "Projects use different character sets",
                    "TCHAR and Windows API macros mean different things across the solution, so shared headers and interfaces may not match.");
                CheckMajority(built, findings, configuration, "CL", "LanguageStandard", 3, "Projects use different C++ standards",
                    "Shared headers compile differently from one project to another, which hides errors and can break the ODR.");
                CheckMajority(built, findings, configuration, "ConfigurationGeneral", "WindowsTargetPlatformVersion", 3, "Projects use different Windows SDKs",
                    "Each project sees different Windows headers, so a type or macro shared across projects can differ.");
                CheckOutputCollisions(solutionDirectory, built, findings, configuration);
            }

            var solutionPaths = new HashSet<string>(cppProjects.Select(entry => entry.FullPath), StringComparer.OrdinalIgnoreCase);
            foreach (var project in projects)
            {
                foreach (var reference in project.File.ProjectReferences)
                {
                    var target = Combine(project.Directory, reference.Value);
                    if (target.Length > 0 && !solutionPaths.Contains(target))
                    {
                        findings.Add(new ProjectAnalysisFinding(2, "solution", "Project reference outside the solution",
                            project.Name + " references " + reference.Value
                            + ", which is not in the solution. The solution build does not build it first, so the link can use an old or missing library.",
                            new ProjectFileLocation(project.File.Path, reference.Line), project.Name));
                    }
                }
            }

            foreach (var project in projects)
                findings.AddRange(AnalyzeProject(project));
            return Deduplicate(findings);
        }

        // A project analysis: the project's own checks and the solution findings that concern it.
        internal static List<ProjectAnalysisFinding> AnalyzeSolutionProject(SolutionFile solution, IReadOnlyList<ProjectAnalysisProject> projects,
            ProjectAnalysisProject project)
        {
            return AnalyzeSolution(solution, projects)
                .Where(finding => string.Equals(finding.Location.Path, project.File.Path, StringComparison.OrdinalIgnoreCase)
                    || finding.Projects.Contains(project.Name, StringComparer.OrdinalIgnoreCase))
                .ToList();
        }

        // Settings written in one project that are probably accidental.
        internal static List<ProjectAnalysisFinding> AnalyzeProject(ProjectAnalysisProject project)
        {
            var findings = new List<ProjectAnalysisFinding>();
            var file = project.File;

            foreach (var entry in file.ItemDefinitions.Concat(file.FileSettings)
                .Where(entry => InheritedLists.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)
                    && entry.Value.Length > 0 && entry.Value.IndexOf("%(" + entry.Name + ")", StringComparison.OrdinalIgnoreCase) < 0))
            {
                findings.Add(new ProjectAnalysisFinding(2, "project", entry.Name + " replaces inherited values",
                    entry.Name + (entry.Item == null ? string.Empty : " of " + entry.Item) + Scope(entry)
                    + " does not end with %(" + entry.Name + "), so values from property sheets and defaults are dropped.",
                    new ProjectFileLocation(file.Path, entry.Line)));
            }
            foreach (var entry in file.Properties.Where(entry => DirectoryProperties.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)
                && entry.Value.Length > 0 && entry.Value.IndexOf("$(" + entry.Name + ")", StringComparison.OrdinalIgnoreCase) < 0))
            {
                findings.Add(new ProjectAnalysisFinding(1, "project", entry.Name + " replaces the Visual Studio directories",
                    entry.Name + Scope(entry) + " does not include $(" + entry.Name
                    + "), so the standard library and Windows SDK directories are removed.",
                    new ProjectFileLocation(file.Path, entry.Line)));
            }
            foreach (var entry in file.ItemDefinitions.Concat(file.Properties).Concat(file.FileSettings).Concat(file.Imports)
                .Where(entry => (entry.Name == "Import" || PathSettings.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
                    && AbsolutePath.IsMatch(entry.Value)))
            {
                findings.Add(new ProjectAnalysisFinding(2, "project", "Absolute path in the project",
                    (entry.Name == "Import" ? "The import " : entry.Name + Scope(entry) + " uses ") + AbsolutePath.Match(entry.Value).Value
                    + "... The project only builds on machines with the same layout; use $(SolutionDir), $(ProjectDir) or a property sheet.",
                    new ProjectFileLocation(file.Path, entry.Line)));
            }
            foreach (var entry in file.FileSettings.Where(entry => entry.Name == "RuntimeLibrary" || entry.Name == "LanguageStandard"
                || entry.Name == "ConformanceMode" || entry.Name == "ExceptionHandling" || entry.Name == "Optimization" || entry.Name == "WarningLevel"))
            {
                findings.Add(new ProjectAnalysisFinding(entry.Name == "RuntimeLibrary" ? 1 : 3, "project", "File compiled with its own " + entry.Name,
                    entry.Item + " sets " + entry.Name + " to " + entry.Value + Scope(entry)
                    + " while the rest of the project uses the project setting. Such overrides are easy to miss"
                    + (entry.Name == "RuntimeLibrary" ? " and mixing runtime libraries fails at link time (LNK2038)." : "."),
                    new ProjectFileLocation(file.Path, entry.Line)));
            }

            foreach (var configuration in file.Configurations)
            {
                var name = NameOf(configuration);
                var isRelease = name.IndexOf("Release", StringComparison.OrdinalIgnoreCase) >= 0;
                var isDebug = name.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0;
                var runtime = project.Value(configuration, "CL", "RuntimeLibrary");
                if (isRelease && runtime != null && runtime.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    findings.Add(new ProjectAnalysisFinding(1, "project", "Release build uses the debug runtime",
                        configuration + " links " + runtime + ". The debug CRT is slow and may not be redistributed.",
                        project.Location(configuration, "CL", "RuntimeLibrary")));
                }
                else if (isDebug && runtime != null && runtime.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    findings.Add(new ProjectAnalysisFinding(2, "project", "Debug build uses the release runtime",
                        configuration + " links " + runtime + ". Debug heap checks and iterator debugging are lost, and it cannot link with Debug libraries.",
                        project.Location(configuration, "CL", "RuntimeLibrary")));
                }
                var definitions = project.Value(configuration, "CL", "PreprocessorDefinitions") ?? string.Empty;
                if (isRelease && HasDefinition(definitions, "_DEBUG"))
                {
                    findings.Add(new ProjectAnalysisFinding(2, "project", "Release build defines _DEBUG",
                        configuration + " defines _DEBUG, which enables debug-only code and expects the debug runtime.",
                        project.Location(configuration, "CL", "PreprocessorDefinitions")));
                }
                if (isDebug && HasDefinition(definitions, "NDEBUG"))
                {
                    findings.Add(new ProjectAnalysisFinding(2, "project", "Debug build defines NDEBUG",
                        configuration + " defines NDEBUG, so assert() is disabled in the Debug build.",
                        project.Location(configuration, "CL", "PreprocessorDefinitions")));
                }
                var precompiled = project.Value(configuration, "CL", "PrecompiledHeader");
                if (string.Equals(precompiled, "Use", StringComparison.OrdinalIgnoreCase)
                    && !file.FileSettings.Any(entry => entry.Name == "PrecompiledHeader"
                        && string.Equals(entry.Value, "Create", StringComparison.OrdinalIgnoreCase)
                        && ProjectAnalysisProject.AppliesTo(entry.Configuration, configuration)))
                {
                    findings.Add(new ProjectAnalysisFinding(1, "project", "Precompiled header used but never created",
                        configuration + " compiles files with /Yu, but no file creates the precompiled header with /Yc. A clean build fails with C1083.",
                        project.Location(configuration, "CL", "PrecompiledHeader")));
                }
                var warningLevel = project.Value(configuration, "CL", "WarningLevel");
                if (warningLevel != null && (warningLevel == "TurnOffAllWarnings" || warningLevel == "Level1" || warningLevel == "Level2"))
                {
                    findings.Add(new ProjectAnalysisFinding(3, "project", "Low warning level",
                        configuration + " compiles with " + warningLevel + ". Warnings that point at real bugs (conversions, uninitialized variables) are hidden; use Level3 or Level4.",
                        project.Location(configuration, "CL", "WarningLevel")));
                }
            }

            // Debug and Release, or two platforms, that disagree on a setting that normally matches.
            foreach (var setting in SharedSettings)
            {
                var values = file.Configurations
                    .Select(configuration => (Configuration: configuration, Value: project.Value(configuration, setting.Rule, setting.Property)))
                    .Where(item => item.Value != null)
                    .ToList();
                var distinct = values.Select(item => Normalize(setting.Property, item.Value!)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                if (values.Count < 2 || distinct < 2) continue;
                var majority = values.GroupBy(item => Normalize(setting.Property, item.Value!), StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(group => group.Count()).First().Key;
                var odd = values.First(item => !string.Equals(Normalize(setting.Property, item.Value!), majority, StringComparison.OrdinalIgnoreCase));
                findings.Add(new ProjectAnalysisFinding(setting.Property == "PlatformToolset" || setting.Property == "LanguageStandard" ? 2 : 3,
                    "project", setting.Property + " differs between configurations",
                    string.Join(", ", values.Select(item => item.Configuration + " = " + item.Value))
                    + ". Code that builds in one configuration can fail or behave differently in the other.",
                    project.Location(odd.Configuration, setting.Rule, setting.Property)));
            }
            return findings;
        }

        // Settings that slow the build down, and settings left from older Visual Studio versions.
        internal static List<ProjectAnalysisFinding> AnalyzePerformance(ProjectAnalysisProject project)
        {
            var findings = new List<ProjectAnalysisFinding>();
            var file = project.File;
            var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string key, ProjectAnalysisFinding finding)
            {
                if (reported.Add(key)) findings.Add(finding);
            }

            foreach (var configuration in file.Configurations)
            {
                var name = NameOf(configuration);
                var isDebug = name.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0;
                var isRelease = name.IndexOf("Release", StringComparison.OrdinalIgnoreCase) >= 0;
                if (file.SourceFileCount >= 4 && !IsTrue(project.Value(configuration, "CL", "MultiProcessorCompilation")))
                {
                    Add("mp", new ProjectAnalysisFinding(2, "performance", "Parallel compilation is off",
                        "MultiProcessorCompilation (/MP) is not enabled in " + configuration + " and the project has " + file.SourceFileCount
                        + " source files. cl.exe compiles them one by one; /MP compiles them on all cores.",
                        project.Location(configuration, "CL", "MultiProcessorCompilation")));
                }
                var precompiled = project.Value(configuration, "CL", "PrecompiledHeader");
                if (file.SourceFileCount >= 10 && (precompiled == null || string.Equals(precompiled, "NotUsing", StringComparison.OrdinalIgnoreCase)))
                {
                    Add("pch", new ProjectAnalysisFinding(3, "performance", "No precompiled header",
                        "The project has " + file.SourceFileCount + " source files and " + configuration
                        + " does not use a precompiled header. Stable heavy headers (standard library, Windows, third-party) are parsed again for every file.",
                        project.Location(configuration, "CL", "PrecompiledHeader")));
                }
                if (isDebug && IsTrue(project.Value(configuration, "ConfigurationGeneral", "WholeProgramOptimization")))
                {
                    Add("wpo|" + configuration, new ProjectAnalysisFinding(2, "performance", "Whole program optimization in a Debug build",
                        configuration + " enables /GL and /LTCG. Every link redoes code generation, incremental linking is disabled, and debugging is harder.",
                        project.Location(configuration, "ConfigurationGeneral", "WholeProgramOptimization")));
                }
                var incremental = project.Value(configuration, "Link", "LinkIncremental");
                var type = project.Value(configuration, "ConfigurationGeneral", "ConfigurationType");
                if (isDebug && incremental != null && !IsTrue(incremental) && !string.Equals(type, "StaticLibrary", StringComparison.OrdinalIgnoreCase))
                {
                    Add("incremental|" + configuration, new ProjectAnalysisFinding(2, "performance", "Incremental linking is off in a Debug build",
                        configuration + " sets LinkIncremental to false, so each small change relinks the whole binary.",
                        project.Location(configuration, "Link", "LinkIncremental")));
                }
                if (isRelease && string.Equals(project.Value(configuration, "CL", "Optimization"), "Disabled", StringComparison.OrdinalIgnoreCase))
                {
                    Add("optimization|" + configuration, new ProjectAnalysisFinding(2, "performance", "Release build is not optimized",
                        configuration + " compiles with optimization disabled (/Od).",
                        project.Location(configuration, "CL", "Optimization")));
                }
                if (IsTrue(project.Value(configuration, "CL", "MinimalRebuild")))
                {
                    Add("gm", new ProjectAnalysisFinding(3, "modernization", "Minimal rebuild (/Gm) is deprecated",
                        "MinimalRebuild is enabled in " + configuration + ". /Gm is deprecated, ignored by recent compilers, and incompatible with /MP.",
                        project.Location(configuration, "CL", "MinimalRebuild")));
                }

                var toolset = project.Value(configuration, "ConfigurationGeneral", "PlatformToolset");
                var toolsetVersion = ToolsetVersion(toolset);
                if (toolsetVersion > 0 && toolsetVersion < 142)
                {
                    Add("toolset", new ProjectAnalysisFinding(toolsetVersion < 140 ? 2 : 3, "modernization", "Old platform toolset",
                        configuration + " builds with " + toolset + ". Newer toolsets (v142 and later) bring C++17/20 support, better diagnostics and faster builds; "
                        + (toolsetVersion < 140 ? "this toolset is not binary compatible with v140 and later." : "v140 and later stay binary compatible."),
                        project.Location(configuration, "ConfigurationGeneral", "PlatformToolset")));
                }
                var standard = project.Value(configuration, "CL", "LanguageStandard");
                if (string.IsNullOrEmpty(standard) || standard == "Default" || standard == "stdcpp14")
                {
                    Add("standard", new ProjectAnalysisFinding(3, "modernization", "C++14 language standard",
                        configuration + " compiles as C++14" + (string.IsNullOrEmpty(standard) ? " (the default)" : string.Empty)
                        + ". C++17 or C++20 bring std::optional, string_view, structured bindings and more.",
                        project.Location(configuration, "CL", "LanguageStandard")));
                }
                var conformance = project.Value(configuration, "CL", "ConformanceMode");
                if (conformance == null || !IsTrue(conformance))
                {
                    Add("conformance", new ProjectAnalysisFinding(3, "modernization", "Conformance mode is off",
                        configuration + " compiles without /permissive-, so non-standard code that other compilers reject is accepted.",
                        project.Location(configuration, "CL", "ConformanceMode")));
                }
                var sdk = project.Value(configuration, "ConfigurationGeneral", "WindowsTargetPlatformVersion");
                if (sdk != null && sdk.StartsWith("8.", StringComparison.Ordinal))
                {
                    Add("sdk", new ProjectAnalysisFinding(2, "modernization", "Windows 8.1 SDK",
                        configuration + " targets the Windows " + sdk + " SDK, which is no longer installed with recent Visual Studio versions.",
                        project.Location(configuration, "ConfigurationGeneral", "WindowsTargetPlatformVersion")));
                }
                if (string.Equals(project.Value(configuration, "ConfigurationGeneral", "CharacterSet"), "MultiByte", StringComparison.OrdinalIgnoreCase))
                {
                    Add("charset", new ProjectAnalysisFinding(3, "modernization", "Multi-byte character set",
                        configuration + " uses the multi-byte character set: Windows API calls use the ANSI code page and cannot handle every file name or text.",
                        project.Location(configuration, "ConfigurationGeneral", "CharacterSet")));
                }
            }
            return findings;
        }

        // The settings the AI receives with the findings: one line per project and configuration.
        internal static string DescribeSettings(string rootDirectory, IEnumerable<ProjectAnalysisProject> projects, int maximumCharacters = 20000)
        {
            var builder = new StringBuilder();
            foreach (var project in projects)
            {
                builder.Append(project.Name).Append(" (").Append(ProjectAnalysisProject.RelativeTo(rootDirectory, project.File.Path))
                    .Append(project.HasEvaluatedValues ? ", evaluated by Visual Studio" : ", as written in the project file")
                    .Append(", ").Append(project.File.SourceFileCount).Append(" source files)\n");
                foreach (var configuration in project.File.Configurations)
                {
                    builder.Append("  ").Append(configuration).Append(':');
                    foreach (var setting in ProjectAnalysisProject.EvaluatedSettings)
                    {
                        var value = project.Value(configuration, setting.Rule, setting.Property);
                        if (string.IsNullOrEmpty(value)) continue;
                        if (value!.Length > 300) value = value.Substring(0, 300) + "...";
                        builder.Append(' ').Append(setting.Property).Append('=').Append(value).Append(';');
                    }
                    builder.Append('\n');
                }
                if (builder.Length > maximumCharacters)
                {
                    builder.Length = maximumCharacters;
                    builder.Append("\n[settings truncated]");
                    break;
                }
            }
            return builder.ToString();
        }

        // Projects linked together must use the same C runtime (LNK2038).
        private static void CheckRuntimeLibraries(SolutionFile solution, List<(SolutionProject Entry, ProjectAnalysisProject Project, string Configuration)> built,
            List<ProjectAnalysisFinding> findings, string solutionConfiguration)
        {
            foreach (var consumer in built)
            {
                var runtime = consumer.Project.Value(consumer.Configuration, "CL", "RuntimeLibrary");
                if (runtime == null) continue;
                var referenced = consumer.Project.File.ProjectReferences
                    .Select(reference => Combine(consumer.Project.Directory, reference.Value))
                    .Concat(consumer.Entry.Dependencies.Select(guid => solution.Projects.FirstOrDefault(project => project.Guid == guid)?.FullPath ?? string.Empty));
                foreach (var path in referenced.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var library = built.FirstOrDefault(item => string.Equals(item.Project.File.Path, path, StringComparison.OrdinalIgnoreCase));
                    if (library.Project == null) continue;
                    var type = library.Project.Value(library.Configuration, "ConfigurationGeneral", "ConfigurationType");
                    if (!string.Equals(type, "StaticLibrary", StringComparison.OrdinalIgnoreCase)) continue;
                    var libraryRuntime = library.Project.Value(library.Configuration, "CL", "RuntimeLibrary");
                    if (libraryRuntime == null || string.Equals(runtime, libraryRuntime, StringComparison.OrdinalIgnoreCase)) continue;
                    findings.Add(new ProjectAnalysisFinding(1, "solution", "Linked projects use different runtime libraries",
                        "In " + solutionConfiguration + ", " + consumer.Project.Name + " uses " + runtime + " but links the static library "
                        + library.Project.Name + " built with " + libraryRuntime + ". The link fails with LNK2038 or mixes two C runtimes.",
                        library.Project.Location(library.Configuration, "CL", "RuntimeLibrary"), consumer.Project.Name, library.Project.Name));
                }
            }
        }

        private static void CheckMajority(List<(SolutionProject Entry, ProjectAnalysisProject Project, string Configuration)> built,
            List<ProjectAnalysisFinding> findings, string solutionConfiguration, string rule, string property, int priority, string title, string consequence)
        {
            var values = built
                .Select(item => (item.Project, item.Configuration, Value: item.Project.Value(item.Configuration, rule, property)))
                .Where(item => !string.IsNullOrEmpty(item.Value))
                .ToList();
            var groups = values.GroupBy(item => Normalize(property, item.Value!), StringComparer.OrdinalIgnoreCase).OrderByDescending(group => group.Count()).ToList();
            if (groups.Count < 2) return;
            foreach (var item in groups.Skip(1).SelectMany(group => group))
            {
                findings.Add(new ProjectAnalysisFinding(priority, "solution", title,
                    "In " + solutionConfiguration + ", " + item.Project.Name + " uses " + property + " " + item.Value + " while "
                    + string.Join(", ", groups[0].Select(other => other.Project.Name)) + " use " + groups[0].First().Value + ". " + consequence,
                    item.Project.Location(item.Configuration, rule, property), item.Project.Name));
            }
        }

        // Two projects writing the same binary, or sharing an intermediate directory, overwrite
        // each other's files depending on build order.
        private static void CheckOutputCollisions(string solutionDirectory, List<(SolutionProject Entry, ProjectAnalysisProject Project, string Configuration)> built,
            List<ProjectAnalysisFinding> findings, string solutionConfiguration)
        {
            var outputs = new Dictionary<string, ProjectAnalysisProject>(StringComparer.OrdinalIgnoreCase);
            var intermediates = new Dictionary<string, ProjectAnalysisProject>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in built)
            {
                var project = item.Project;
                var configuration = item.Configuration;
                var platform = configuration.Split('|').Last();
                var configurationName = NameOf(configuration);
                var targetName = Expand(project.Value(configuration, "ConfigurationGeneral", "TargetName") ?? "$(ProjectName)", solutionDirectory, project, configuration, null);
                var outDir = Expand(project.Value(configuration, "ConfigurationGeneral", "OutDir")
                    ?? (string.Equals(platform, "Win32", StringComparison.OrdinalIgnoreCase) ? "$(SolutionDir)$(Configuration)\\" : "$(SolutionDir)$(Platform)\\$(Configuration)\\"),
                    solutionDirectory, project, configuration, targetName);
                var intDir = Expand(project.Value(configuration, "ConfigurationGeneral", "IntDir")
                    ?? (string.Equals(platform, "Win32", StringComparison.OrdinalIgnoreCase) ? "$(Configuration)\\" : "$(Platform)\\$(Configuration)\\"),
                    solutionDirectory, project, configuration, targetName);
                var extension = project.Value(configuration, "ConfigurationGeneral", "TargetExt")
                    ?? DefaultExtension(project.Value(configuration, "ConfigurationGeneral", "ConfigurationType"));
                if (outDir != null && targetName != null && extension != null && !Macro.IsMatch(extension))
                {
                    var output = Combine(project.Directory, outDir + targetName + extension);
                    if (outputs.TryGetValue(output, out var other))
                    {
                        findings.Add(new ProjectAnalysisFinding(1, "solution", "Two projects build the same output file",
                            "In " + solutionConfiguration + ", " + other.Name + " and " + project.Name + " both write " + Path.GetFileName(output)
                            + " to the same folder. The last project built wins, and incremental builds rebuild or link the wrong binary.",
                            project.Location(configuration, "ConfigurationGeneral", "TargetName"), other.Name, project.Name));
                    }
                    else outputs[output] = project;
                }
                if (intDir != null)
                {
                    var intermediate = Combine(project.Directory, intDir).TrimEnd('\\', '/');
                    if (intermediates.TryGetValue(intermediate, out var other))
                    {
                        findings.Add(new ProjectAnalysisFinding(1, "solution", "Two projects share an intermediate directory",
                            "In " + solutionConfiguration + ", " + other.Name + " and " + project.Name + " both use " + intDir
                            + " for object files. They overwrite each other's .obj, .pdb and .tlog files, which causes random rebuilds and link errors.",
                            project.Location(configuration, "ConfigurationGeneral", "IntDir"), other.Name, project.Name));
                    }
                    else intermediates[intermediate] = project;
                }
            }
        }

        // Expands the usual macros of written values; null when another macro remains.
        private static string? Expand(string value, string solutionDirectory, ProjectAnalysisProject project, string configuration, string? targetName)
        {
            var parts = configuration.Split('|');
            var expanded = Macro.Replace(value, match =>
            {
                switch (match.Groups["name"].Value.ToLowerInvariant())
                {
                    case "solutiondir": return solutionDirectory.TrimEnd('\\') + "\\";
                    case "projectdir": return project.Directory.TrimEnd('\\') + "\\";
                    case "projectname": return project.Name;
                    case "configuration": return parts[0];
                    case "platform": return parts.Length > 1 ? parts[1] : string.Empty;
                    case "platformtarget": return parts.Length > 1 && parts[1] == "Win32" ? "x86" : parts.Length > 1 ? parts[1] : string.Empty;
                    case "targetname": return targetName ?? match.Value;
                    default: return match.Value;
                }
            });
            return Macro.IsMatch(expanded) ? null : expanded;
        }

        private static string? DefaultExtension(string? configurationType)
        {
            switch (configurationType)
            {
                case "Application": return ".exe";
                case "DynamicLibrary": return ".dll";
                case "StaticLibrary": return ".lib";
                default: return null;
            }
        }

        private static List<ProjectAnalysisFinding> Deduplicate(List<ProjectAnalysisFinding> findings)
        {
            return findings
                .GroupBy(finding => finding.Title + "|" + finding.Location.Path + "|" + finding.Location.Line, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(finding => finding.Priority)
                .ToList();
        }

        private static string Scope(ProjectFileEntry entry) => entry.Configuration == null ? string.Empty : " in " + entry.Configuration.Replace("*|", string.Empty);

        internal static string NameOf(string configuration) => configuration.Split('|')[0].Trim();

        private static bool IsTrue(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

        private static bool HasDefinition(string definitions, string name)
        {
            return definitions.Split(';').Any(entry => string.Equals(entry.Trim().Split('=')[0], name, StringComparison.Ordinal));
        }

        // Debug and Release legitimately differ by the "Debug" suffix of the runtime library.
        private static string Normalize(string property, string value)
        {
            return property == "RuntimeLibrary" ? value.Replace("Debug", string.Empty) : value.Trim();
        }

        private static int ToolsetVersion(string? toolset)
        {
            var match = Regex.Match(toolset ?? string.Empty, @"^v(?<version>\d{3})", RegexOptions.CultureInvariant);
            return match.Success ? int.Parse(match.Groups["version"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        }

        private static string Combine(string directory, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative)) return string.Empty;
            try { return Path.GetFullPath(Path.Combine(directory, relative.Trim())); }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
            {
                return string.Empty;
            }
        }
    }

    // A solution and its C++ projects read from disk, with what Visual Studio supplied.
    internal static class ProjectAnalysisWorkspace
    {
        internal const int MaximumProjects = 200;

        // evaluated: project path, then configuration, then "Rule.Property". mappings: for a
        // .slnx file, which only lists exceptions, the configuration each project builds.
        internal static (SolutionFile Solution, List<ProjectAnalysisProject> Projects) Load(
            string solutionPath,
            IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string>>> evaluated,
            IEnumerable<(string ProjectPath, string SolutionConfiguration, string ProjectConfiguration, bool Build)> mappings)
        {
            var text = File.ReadAllText(solutionPath);
            var solution = solutionPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
                ? SolutionFile.ParseSlnx(solutionPath, text)
                : SolutionFile.Parse(solutionPath, text);
            if (solution.IsXml)
            {
                foreach (var mapping in mappings)
                    solution.AddMapping(mapping.ProjectPath, mapping.SolutionConfiguration, mapping.ProjectConfiguration, mapping.Build);
            }
            var projects = new List<ProjectAnalysisProject>();
            foreach (var entry in solution.Projects.Where(entry => entry.IsCppProject && File.Exists(entry.FullPath)).Take(MaximumProjects))
            {
                evaluated.TryGetValue(entry.FullPath, out var values);
                projects.Add(new ProjectAnalysisProject(VcxprojFile.Parse(entry.FullPath, File.ReadAllText(entry.FullPath)), values));
            }
            return (solution, projects);
        }
    }
}
