using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        private enum ProjectAnalysisKind
        {
            Solution,
            Project,
            Performance
        }

        private Task AnalyzeSolutionAsync() => AnalyzeProjectConfigurationAsync(ProjectAnalysisKind.Solution);

        private Task AnalyzeSelectedProjectAsync() => AnalyzeProjectConfigurationAsync(ProjectAnalysisKind.Project);

        private Task AnalyzeBuildPerformanceAsync() => AnalyzeProjectConfigurationAsync(ProjectAnalysisKind.Performance);

        // Deterministic checks of the solution and project files, with the settings Visual Studio
        // evaluated, then the selected AI CLI confirms and explains them as review findings.
        private async Task AnalyzeProjectConfigurationAsync(ProjectAnalysisKind kind)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                // The projects to analyze: the selected one, the ones selected in Solution
                // Explorer for build performance, otherwise the whole solution. Read before the
                // tool window opens, since it then becomes the active window.
                var selectedPaths = new List<string>();
                var hasSelectedProject = false;
                if (kind == ProjectAnalysisKind.Project)
                {
                    hasSelectedProject = TryGetSelectedProject(dte, out var selected) && IsCppProject(selected);
                    if (hasSelectedProject)
                    {
                        selectedPaths.Add(selected!.FullName);
                    }
                }
                else if (kind == ProjectAnalysisKind.Performance)
                {
                    selectedPaths.AddRange(GetSolutionExplorerCppProjects(dte));
                }

                // Opened before the checks below, so that their messages are shown translated.
                var view = await ShowToolWindowAsync("CppPilot Review");
                ClearFixState();
                var solutionPath = HasOpenSolution(dte) ? dte.Solution.FullName : string.Empty;
                if (buildService.GetStatus().IsFolderWorkspace || !File.Exists(solutionPath))
                {
                    throw new InvalidOperationException(
                        "Project analysis reads a Visual Studio solution (.sln or .slnx). Open a solution to analyze its projects.");
                }
                if (kind == ProjectAnalysisKind.Project && !hasSelectedProject)
                {
                    throw new InvalidOperationException("Select a C++ project in Solution Explorer.");
                }

                var workingDirectory = GetWorkingDirectory(dte);
                latestWorkingDirectory = workingDirectory;
                var scopeLabel = kind == ProjectAnalysisKind.Performance ? "Build performance and modernization"
                    : kind == ProjectAnalysisKind.Project ? "Project" : "Solution";
                var target = selectedPaths.Count == 0 ? Path.GetFileName(solutionPath)
                    : string.Join(", ", selectedPaths.Select(path => Path.GetFileNameWithoutExtension(path)));
                var title = "Project analysis | " + CppPilotLocalizer.Format("Scope: {0}", CppPilotLocalizer.Text(scopeLabel))
                    + " | " + CppPilotLocalizer.Format("File: {0}", target);
                view.ShowReviewing(title);

                var evaluated = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
                foreach (var project in EnumerateCppProjects(dte.Solution.Projects).Take(ProjectAnalysisWorkspace.MaximumProjects))
                {
                    CurrentOperationToken.ThrowIfCancellationRequested();
                    var values = ReadEvaluatedProjectConfigurations(project);
                    if (values != null)
                    {
                        evaluated[project.FullName] = values;
                    }
                    // Large solutions take a while; keep Visual Studio responsive between projects.
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(alwaysYield: true, CurrentOperationToken);
                }
                var mappings = solutionPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
                    ? ReadSolutionMappings(dte, Path.GetDirectoryName(solutionPath) ?? string.Empty)
                    : new List<(string, string, string, bool)>();

                var token = CurrentOperationToken;
                var (solution, projects) = await Task.Run(
                    () => ProjectAnalysisWorkspace.Load(solutionPath, evaluated, mappings), token);
                var analyzed = selectedPaths.Count == 0
                    ? projects
                    : projects.Where(project => selectedPaths.Contains(project.File.Path, StringComparer.OrdinalIgnoreCase)).ToList();
                if (analyzed.Count == 0)
                {
                    throw new InvalidOperationException("The solution has no C++ project (.vcxproj) to analyze.");
                }

                List<ProjectAnalysisFinding> findings;
                string scope;
                if (kind == ProjectAnalysisKind.Performance)
                {
                    findings = analyzed.SelectMany(ProjectAnalysisChecks.AnalyzePerformance).OrderBy(finding => finding.Priority).ToList();
                    scope = selectedPaths.Count == 0
                        ? "the solution " + Path.GetFileName(solutionPath)
                        : "the projects " + string.Join(", ", analyzed.Select(project => project.Name));
                }
                else if (kind == ProjectAnalysisKind.Project)
                {
                    findings = ProjectAnalysisChecks.AnalyzeSolutionProject(solution, projects, analyzed[0]);
                    scope = "the project " + analyzed[0].Name + " in the solution " + Path.GetFileName(solutionPath);
                }
                else
                {
                    findings = ProjectAnalysisChecks.AnalyzeSolution(solution, projects);
                    scope = "the solution " + Path.GetFileName(solutionPath);
                }
                CppPilotLog.Info("Project analysis: " + findings.Count + " candidate findings in " + analyzed.Count + " projects, "
                    + evaluated.Count + " with evaluated settings. Candidates: "
                    + string.Join("; ", findings.Select(finding => "[P" + finding.Priority + "] " + finding.Title
                        + " @ " + Path.GetFileName(finding.Location.Path) + ":" + finding.Location.Line)));

                var progress = CreateOperationProgress(view);
                var review = await agentCli.AnalyzeProjectConfigurationAsync(
                    scope,
                    kind == ProjectAnalysisKind.Performance,
                    string.Join("\n", findings.Select(finding => finding.ToMarkdown(workingDirectory))),
                    ProjectAnalysisChecks.DescribeSettings(workingDirectory, analyzed),
                    CppPilotLocalizer.Language,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var hasFindings = ReviewFindings.HasFindings(review);
                latestReviewFindings = hasFindings ? review : null;
                latestReviewedPatch = null;
                latestReviewScope = hasFindings ? "C++ project configuration of " + scope : null;
                view.ShowReviewResult(title, review, canFix: hasFindings);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        // C++ projects selected in Solution Explorer, when the command comes from its context menu.
        private static List<string> GetSolutionExplorerCppProjects(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var result = new List<string>();
            try
            {
                // Visual Studio 2022 and later report Solution Explorer as a plain tool window.
                var active = dte.ActiveWindow;
                var isSolutionExplorer = active != null && (active.Type == vsWindowType.vsWindowTypeSolutionExplorer
                    || string.Equals(active.ObjectKind, EnvDTE.Constants.vsWindowKindSolutionExplorer, StringComparison.OrdinalIgnoreCase));
                if (!isSolutionExplorer || dte.SelectedItems == null)
                {
                    return result;
                }
                for (var index = 1; index <= dte.SelectedItems.Count; index++)
                {
                    var project = dte.SelectedItems.Item(index).Project;
                    if (project != null && IsCppProject(project) && !string.IsNullOrEmpty(project.FullName))
                    {
                        result.Add(project.FullName);
                    }
                }
            }
            catch (COMException)
            {
                result.Clear();
            }
            return result;
        }

        private static IEnumerable<Project> EnumerateCppProjects(Projects projects)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var result = new List<Project>();
            for (var index = 1; index <= projects.Count; index++)
            {
                AddCppProjects(projects.Item(index), result, 0);
            }
            return result;
        }

        private static void AddCppProjects(Project? project, List<Project> result, int depth)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (project == null || depth > 16)
            {
                return;
            }
            try
            {
                if (project.Kind == ProjectKinds.vsProjectKindSolutionFolder)
                {
                    var items = project.ProjectItems;
                    for (var index = 1; items != null && index <= items.Count; index++)
                    {
                        AddCppProjects(items.Item(index)?.SubProject, result, depth + 1);
                    }
                }
                else if (IsCppProject(project) && (project.FullName ?? string.Empty).EndsWith(".vcxproj", StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(project);
                }
            }
            catch (COMException)
            {
                // An unloaded project: its file is still analyzed, without evaluated values.
            }
        }

        // Every configuration's values, as the property pages compute them. The VC project model
        // is late-bound because its assembly version differs between Visual Studio versions.
        private static Dictionary<string, Dictionary<string, string>>? ReadEvaluatedProjectConfigurations(Project project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var model = project.Object;
                if (model == null)
                {
                    return null;
                }
                dynamic configurations = ((dynamic)model).Configurations;
                for (var index = 1; index <= (int)configurations.Count; index++)
                {
                    dynamic configuration = configurations.Item(index);
                    dynamic rules = configuration.Rules;
                    var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var rule in ProjectAnalysisProject.EvaluatedSettings.GroupBy(setting => setting.Rule))
                    {
                        dynamic storage;
                        try
                        {
                            storage = rules.Item(rule.Key);
                        }
                        catch (Exception exception) when (!(exception is OperationCanceledException))
                        {
                            continue;
                        }
                        foreach (var setting in rule)
                        {
                            try
                            {
                                var value = (string?)storage.GetEvaluatedPropertyValue(setting.Property);
                                if (value != null)
                                {
                                    values[ProjectAnalysisProject.Key(setting.Rule, setting.Property)] = value;
                                }
                            }
                            catch (Exception exception) when (!(exception is OperationCanceledException))
                            {
                                // A property missing from this rule or Visual Studio version: the
                                // project system throws its own ProjectException.
                            }
                        }
                    }
                    result[(string)configuration.Name] = values;
                }
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                // The files are still analyzed, with the values they contain.
                CppPilotLog.Info("Evaluated settings unavailable for " + Path.GetFileName(project.FullName) + ": " + exception.Message);
            }
            return result.Count == 0 ? null : result;
        }

        // The project configuration each solution configuration builds, as Visual Studio applies it.
        private static List<(string, string, string, bool)> ReadSolutionMappings(DTE2 dte, string solutionDirectory)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var result = new List<(string, string, string, bool)>();
            try
            {
                var configurations = dte.Solution.SolutionBuild.SolutionConfigurations;
                for (var index = 1; index <= configurations.Count; index++)
                {
                    if (!(configurations.Item(index) is SolutionConfiguration2 configuration))
                    {
                        continue;
                    }
                    var name = configuration.Name + "|" + configuration.PlatformName;
                    var contexts = configuration.SolutionContexts;
                    for (var contextIndex = 1; contextIndex <= contexts.Count; contextIndex++)
                    {
                        var context = contexts.Item(contextIndex);
                        var path = Path.GetFullPath(Path.Combine(solutionDirectory, context.ProjectName));
                        result.Add((path, name, context.ConfigurationName + "|" + context.PlatformName, context.ShouldBuild));
                    }
                }
            }
            catch (Exception exception) when (exception is COMException || exception is ArgumentException
                || exception is NotSupportedException || exception is PathTooLongException)
            {
                CppPilotLog.Info("Solution configuration mappings unavailable: " + exception.Message);
            }
            return result;
        }
    }
}
