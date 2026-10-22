using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CppPilot
{
    // A place in a solution or project file, shown as a clickable location on a finding card.
    internal sealed class ProjectFileLocation
    {
        internal ProjectFileLocation(string path, int line)
        {
            Path = path;
            Line = Math.Max(1, line);
        }

        internal string Path { get; }
        internal int Line { get; }
    }

    // How a solution configuration builds one project.
    internal sealed class SolutionProjectMapping
    {
        internal string ProjectConfiguration { get; set; } = string.Empty;
        internal bool Build { get; set; }
        internal int Line { get; set; }
    }

    internal sealed class SolutionProject
    {
        internal const string SolutionFolderType = "{2150E333-8FDC-42A3-9474-1A3956D46DE8}";

        internal string Name { get; set; } = string.Empty;
        internal string RelativePath { get; set; } = string.Empty;
        internal string FullPath { get; set; } = string.Empty;
        internal string Guid { get; set; } = string.Empty;
        internal string TypeGuid { get; set; } = string.Empty;
        internal int Line { get; set; }
        internal Dictionary<string, SolutionProjectMapping> Mappings { get; } =
            new Dictionary<string, SolutionProjectMapping>(StringComparer.OrdinalIgnoreCase);
        internal List<string> Dependencies { get; } = new List<string>();

        internal bool IsCppProject => RelativePath.EndsWith(".vcxproj", StringComparison.OrdinalIgnoreCase);
        internal bool IsFolder => string.Equals(TypeGuid, SolutionFolderType, StringComparison.OrdinalIgnoreCase);
    }

    // The parts of a .sln file that decide what is built, in which configuration and order.
    internal sealed class SolutionFile
    {
        private static readonly Regex ProjectLine = new Regex(
            @"^Project\(""(?<type>\{[^}]+\})""\)\s*=\s*""(?<name>[^""]*)""\s*,\s*""(?<path>[^""]*)""\s*,\s*""(?<guid>\{[^}]+\})""",
            RegexOptions.CultureInvariant);
        private static readonly Regex DependencyLine = new Regex(@"^(?<guid>\{[^}]+\})\s*=\s*\{[^}]+\}$", RegexOptions.CultureInvariant);
        private static readonly Regex MappingLine = new Regex(
            @"^(?<guid>\{[^}]+\})\.(?<solution>[^.]+\|[^.]+)\.(?<kind>ActiveCfg|Build\.0)\s*=\s*(?<project>.+)$",
            RegexOptions.CultureInvariant);

        internal string Path { get; private set; } = string.Empty;
        internal List<SolutionProject> Projects { get; } = new List<SolutionProject>();
        internal List<string> Configurations { get; } = new List<string>();

        internal static SolutionFile Parse(string path, string text)
        {
            var solution = new SolutionFile { Path = path };
            var directory = System.IO.Path.GetDirectoryName(path) ?? string.Empty;
            var lines = text.Replace("\r\n", "\n").Split('\n');
            SolutionProject? current = null;
            var section = string.Empty;
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index].Trim();
                var project = ProjectLine.Match(line);
                if (project.Success)
                {
                    current = new SolutionProject
                    {
                        Name = project.Groups["name"].Value,
                        RelativePath = project.Groups["path"].Value,
                        Guid = project.Groups["guid"].Value.ToUpperInvariant(),
                        TypeGuid = project.Groups["type"].Value.ToUpperInvariant(),
                        Line = index + 1
                    };
                    current.FullPath = current.IsFolder ? string.Empty : Combine(directory, current.RelativePath);
                    solution.Projects.Add(current);
                    continue;
                }
                if (line.StartsWith("EndProject", StringComparison.Ordinal) && !line.StartsWith("EndProjectSection", StringComparison.Ordinal))
                {
                    current = null;
                    continue;
                }
                if (line.StartsWith("ProjectSection(", StringComparison.Ordinal) || line.StartsWith("GlobalSection(", StringComparison.Ordinal))
                {
                    section = line.Substring(line.IndexOf('(') + 1, Math.Max(0, line.IndexOf(')') - line.IndexOf('(') - 1));
                    continue;
                }
                if (line.StartsWith("EndProjectSection", StringComparison.Ordinal) || line.StartsWith("EndGlobalSection", StringComparison.Ordinal))
                {
                    section = string.Empty;
                    continue;
                }
                if (section == "ProjectDependencies" && current != null)
                {
                    var dependency = DependencyLine.Match(line);
                    if (dependency.Success) current.Dependencies.Add(dependency.Groups["guid"].Value.ToUpperInvariant());
                }
                else if (section == "SolutionConfigurationPlatforms")
                {
                    var equals = line.IndexOf('=');
                    if (equals > 0) solution.Configurations.Add(line.Substring(0, equals).Trim());
                }
                else if (section == "ProjectConfigurationPlatforms")
                {
                    var mapping = MappingLine.Match(line);
                    if (!mapping.Success) continue;
                    var owner = solution.Projects.FirstOrDefault(candidate =>
                        string.Equals(candidate.Guid, mapping.Groups["guid"].Value, StringComparison.OrdinalIgnoreCase));
                    if (owner == null) continue;
                    var key = mapping.Groups["solution"].Value.Trim();
                    if (!owner.Mappings.TryGetValue(key, out var entry))
                    {
                        entry = new SolutionProjectMapping { Line = index + 1 };
                        owner.Mappings[key] = entry;
                    }
                    if (mapping.Groups["kind"].Value == "ActiveCfg")
                    {
                        entry.ProjectConfiguration = mapping.Groups["project"].Value.Trim();
                        entry.Line = index + 1;
                    }
                    else
                    {
                        entry.Build = true;
                    }
                }
            }
            return solution;
        }

        // A .slnx file lists its projects but only the exceptions to the default configuration
        // mappings; the mappings are then added from Visual Studio with AddMapping.
        internal static SolutionFile ParseSlnx(string path, string text)
        {
            var solution = new SolutionFile { Path = path, IsXml = true };
            var directory = System.IO.Path.GetDirectoryName(path) ?? string.Empty;
            XDocument document;
            try
            {
                document = XDocument.Parse(text, LoadOptions.SetLineInfo);
            }
            catch (XmlException)
            {
                return solution;
            }
            foreach (var element in document.Descendants().Where(element => element.Name.LocalName == "Project"))
            {
                var relative = ((string?)element.Attribute("Path") ?? string.Empty).Replace('/', '\\');
                if (relative.Length == 0) continue;
                var id = (string?)element.Attribute("Id");
                solution.Projects.Add(new SolutionProject
                {
                    Name = System.IO.Path.GetFileNameWithoutExtension(relative),
                    RelativePath = relative,
                    FullPath = Combine(directory, relative),
                    Guid = id == null ? string.Empty : "{" + id.Trim('{', '}').ToUpperInvariant() + "}",
                    Line = ((IXmlLineInfo)element).HasLineInfo() ? ((IXmlLineInfo)element).LineNumber : 1
                });
            }
            return solution;
        }

        internal bool IsXml { get; private set; }

        internal void AddMapping(string projectPath, string solutionConfiguration, string projectConfiguration, bool build)
        {
            if (!Configurations.Contains(solutionConfiguration, StringComparer.OrdinalIgnoreCase)) Configurations.Add(solutionConfiguration);
            var project = Projects.FirstOrDefault(candidate => string.Equals(candidate.FullPath, projectPath, StringComparison.OrdinalIgnoreCase));
            if (project == null) return;
            project.Mappings[solutionConfiguration] = new SolutionProjectMapping
            {
                ProjectConfiguration = projectConfiguration,
                Build = build,
                Line = project.Line
            };
        }

        private static string Combine(string directory, string relative)
        {
            try { return System.IO.Path.GetFullPath(System.IO.Path.Combine(directory, relative)); }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
            {
                return System.IO.Path.Combine(directory, relative);
            }
        }
    }

    // A value written in a project file, with the configuration its condition selects.
    internal sealed class ProjectFileEntry
    {
        internal string Group { get; set; } = string.Empty;
        internal string Name { get; set; } = string.Empty;
        internal string Value { get; set; } = string.Empty;
        // "Debug|x64", or null when the entry applies to every configuration.
        internal string? Configuration { get; set; }
        internal string? Item { get; set; }
        internal int Line { get; set; }
    }

    // The parts of a .vcxproj file that the analysis reads, each with its line.
    internal sealed class VcxprojFile
    {
        private static readonly Regex ConditionConfiguration = new Regex(@"==\s*'(?<value>[^']+)'", RegexOptions.CultureInvariant);

        internal string Path { get; private set; } = string.Empty;
        internal string? ProjectGuid { get; private set; }
        internal List<string> Configurations { get; } = new List<string>();
        internal int ConfigurationsLine { get; private set; } = 1;
        // PropertyGroup children, such as PlatformToolset or OutDir.
        internal List<ProjectFileEntry> Properties { get; } = new List<ProjectFileEntry>();
        // ItemDefinitionGroup metadata, Group being the tool: ClCompile, Link, Lib...
        internal List<ProjectFileEntry> ItemDefinitions { get; } = new List<ProjectFileEntry>();
        // Metadata on one ClCompile item: settings that differ for a single file.
        internal List<ProjectFileEntry> FileSettings { get; } = new List<ProjectFileEntry>();
        internal List<ProjectFileEntry> Imports { get; } = new List<ProjectFileEntry>();
        internal List<ProjectFileEntry> ProjectReferences { get; } = new List<ProjectFileEntry>();
        internal int SourceFileCount { get; private set; }

        internal static VcxprojFile Parse(string path, string text)
        {
            var project = new VcxprojFile { Path = path };
            XDocument document;
            try
            {
                document = XDocument.Parse(text, LoadOptions.SetLineInfo);
            }
            catch (XmlException)
            {
                return project;
            }
            foreach (var element in document.Descendants())
            {
                var name = element.Name.LocalName;
                if (name == "ProjectConfiguration")
                {
                    var include = (string?)element.Attribute("Include");
                    if (!string.IsNullOrWhiteSpace(include))
                    {
                        if (project.Configurations.Count == 0) project.ConfigurationsLine = LineOf(element);
                        project.Configurations.Add(include!.Trim());
                    }
                }
                else if (name == "ProjectGuid")
                {
                    project.ProjectGuid = element.Value.Trim().ToUpperInvariant();
                }
                else if (name == "Import")
                {
                    project.Imports.Add(new ProjectFileEntry { Name = "Import", Value = (string?)element.Attribute("Project") ?? string.Empty, Configuration = ConfigurationOf(element), Line = LineOf(element) });
                }
                else if (name == "ProjectReference")
                {
                    project.ProjectReferences.Add(new ProjectFileEntry
                    {
                        Name = "ProjectReference",
                        Value = (string?)element.Attribute("Include") ?? string.Empty,
                        Item = element.Elements().FirstOrDefault(child => child.Name.LocalName == "Project")?.Value.Trim().ToUpperInvariant(),
                        Line = LineOf(element)
                    });
                }
                else if (name == "ClCompile" && element.Parent?.Name.LocalName == "ItemGroup")
                {
                    project.SourceFileCount++;
                    foreach (var metadata in element.Elements())
                    {
                        project.FileSettings.Add(new ProjectFileEntry
                        {
                            Group = "ClCompile",
                            Name = metadata.Name.LocalName,
                            Value = metadata.Value.Trim(),
                            Configuration = ConfigurationOf(metadata),
                            Item = (string?)element.Attribute("Include"),
                            Line = LineOf(metadata)
                        });
                    }
                }
                else if (element.Parent?.Name.LocalName == "PropertyGroup" && !element.HasElements)
                {
                    project.Properties.Add(new ProjectFileEntry
                    {
                        Group = (string?)element.Parent.Attribute("Label") ?? string.Empty,
                        Name = name,
                        Value = element.Value.Trim(),
                        Configuration = ConfigurationOf(element),
                        Line = LineOf(element)
                    });
                }
                else if (element.Parent?.Parent?.Name.LocalName == "ItemDefinitionGroup" && !element.HasElements)
                {
                    project.ItemDefinitions.Add(new ProjectFileEntry
                    {
                        Group = element.Parent.Name.LocalName,
                        Name = name,
                        Value = element.Value.Trim(),
                        Configuration = ConfigurationOf(element),
                        Line = LineOf(element)
                    });
                }
            }
            return project;
        }

        // The configuration selected by the nearest condition on the element or its groups: "Debug|x64",
        // "Debug", or "*|x64".
        private static string? ConfigurationOf(XElement element)
        {
            for (var current = element; current != null; current = current.Parent)
            {
                var condition = (string?)current.Attribute("Condition");
                if (condition == null) continue;
                var match = ConditionConfiguration.Match(condition);
                if (!match.Success) continue;
                if (condition.IndexOf("$(Configuration)", StringComparison.Ordinal) >= 0) return match.Groups["value"].Value.Trim();
                // A condition on the platform alone: "*|x64".
                if (condition.IndexOf("$(Platform)", StringComparison.Ordinal) >= 0) return "*|" + match.Groups["value"].Value.Trim();
            }
            return null;
        }

        private static int LineOf(XElement element) => ((IXmlLineInfo)element).HasLineInfo() ? ((IXmlLineInfo)element).LineNumber : 1;
    }
}
