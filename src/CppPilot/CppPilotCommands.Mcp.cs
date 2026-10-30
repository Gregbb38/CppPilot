using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        private async Task<JToken> ExecuteVisualStudioMcpToolAsync(string name, JObject arguments, CancellationToken token)
        {
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(token, package.DisposalToken, CurrentOperationToken))
            {
                await package.JoinableTaskFactory.SwitchToMainThreadAsync(linked.Token);
                toolWindowControl?.AppendActivity(CppPilotLocalizer.Format("Visual Studio MCP: {0}", name));
                CppPilotLog.Info("Visual Studio MCP tool called: " + name + ".");
                switch (name)
                {
                    case "solution_info":
                        var workspace = buildService.GetStatus();
                        var info = new JObject
                        {
                            ["isOpen"] = dte.Solution.IsOpen, ["path"] = dte.Solution.FullName,
                            ["configuration"] = workspace.ConfigurationName,
                            ["workspace"] = workspace.IsFolderWorkspace ? "folder" : "solution",
                            ["visualStudioVersion"] = dte.Version
                        };
                        if (workspace.IsFolderWorkspace) info["note"] = FolderWorkspaceNote;
                        return info;
                    case "project_list":
                        var projects = new JArray();
                        AppendMcpProjects(dte.Solution.Projects, projects, 0);
                        return projects;
                    case "document_active":
                        var document = dte.ActiveDocument;
                        if (document == null) return new JObject { ["isOpen"] = false };
                        var selection = document.Selection as TextSelection;
                        var active = new JObject
                        {
                            ["isOpen"] = true, ["path"] = document.FullName,
                            ["line"] = selection?.ActivePoint.Line ?? 0, ["column"] = selection?.ActivePoint.LineCharOffset ?? 0,
                            ["saved"] = document.Saved
                        };
                        if (selection != null && !selection.IsEmpty)
                        {
                            active["selection"] = VisualStudioDocumentText.Selection(
                                selection.TopPoint.Line, selection.TopPoint.LineCharOffset,
                                selection.BottomPoint.Line, selection.BottomPoint.LineCharOffset, selection.Text);
                        }
                        return active;
                    case "document_text":
                        return ReadMcpDocumentText(arguments.Value<string>("path"),
                            arguments.Value<int?>("startLine"), arguments.Value<int?>("endLine"));
                    case "errors_list":
                        var errors = new JArray();
                        var diagnostics = diagnosticsService.ReadSnapshot(200);
                        foreach (var item in diagnostics.Entries)
                        {
                            errors.Add(new JObject
                            {
                                ["description"] = BoundMcpText(item.Description, 2000), ["file"] = item.FilePath,
                                ["line"] = item.Line, ["column"] = item.Column,
                                ["project"] = item.ProjectName, ["severity"] = item.Severity.ToString()
                            });
                        }
                        return new JObject { ["items"] = errors, ["totalCount"] = diagnostics.TotalCount, ["truncated"] = diagnostics.Truncated };
                    case "build_status":
                        var status = buildService.GetStatus();
                        if (status.IsFolderWorkspace) return new JObject { ["state"] = "unknown", ["note"] = FolderWorkspaceNote };
                        return new JObject
                        {
                            ["state"] = status.StateName,
                            ["lastBuildFailures"] = status.LastBuildFailures
                        };
                    case "build_output":
                        var output = TryReadBuildOutput(dte);
                        return new JObject { ["text"] = output.Length > 32000 ? output.Substring(output.Length - 32000) : output,
                            ["truncated"] = output.Length > 32000 };
                    case "debugger_status": return new JObject { ["mode"] = debuggerService.GetMode().ToString() };
                    case "debugger_context":
                        var snapshot = debuggerService.ReadContext(currentDebuggerBreakReason);
                        if (!snapshot.Available) return new JObject { ["available"] = false, ["mode"] = snapshot.Mode.ToString() };
                        return new JObject { ["available"] = true, ["snapshot"] = snapshot.Context };
                    case "debugger_evaluate":
                        return debuggerService.Evaluate(arguments.Value<string>("expression")!, arguments.Value<int?>("frame") ?? 0);
                    case "debugger_control":
                        return await ControlMcpDebuggerAsync(arguments.Value<string>("action")!, linked.Token);
                    case "debugger_threads":
                        return debuggerService.ListThreads(arguments.Value<int?>("frames") ?? 5);
                    case "debugger_modules":
                        if (debuggerService.GetMode() == dbgDebugMode.dbgDesignMode)
                            return new JObject { ["modules"] = new JArray(), ["note"] = "No program is being debugged." };
                        return debugModules.List();
                    case "breakpoints_list":
                        var breakpoints = debuggerService.ListBreakpoints(200);
                        return new JObject { ["items"] = breakpoints, ["truncated"] = breakpoints.Count >= 200 };
                    case "breakpoint_add":
                    case "breakpoint_remove":
                        return await ChangeMcpBreakpointAsync(name == "breakpoint_add", arguments.Value<string>("path")!,
                            arguments.Value<int>("line"), arguments.Value<string>("condition"), linked.Token);
                    case "build_project":
                        return await StartMcpProjectBuildAsync(arguments.Value<string>("projectUniqueName")!, linked.Token);
                    case "project_settings":
                        return ReadMcpProjectSettings(arguments.Value<string>("projectUniqueName")!);
                    case "code_outline":
                        return ReadMcpCodeOutline(arguments.Value<string>("path")!);
                    case "resolve_include":
                        return ResolveMcpInclude(arguments.Value<string>("include")!, arguments.Value<string>("from")!,
                            arguments.Value<string>("projectUniqueName"));
                    case "open_location":
                        return OpenMcpLocation(arguments.Value<string>("path")!, arguments.Value<int?>("line"), arguments.Value<int?>("column"));
                    default: throw new ArgumentException("Unknown Visual Studio MCP tool.");
                }
            }
        }

        // "Allow until this request ends" approvals, valid only for the chat operation that granted them.
        private readonly HashSet<string> mcpOperationApprovals = new HashSet<string>(StringComparer.Ordinal);
        private CancellationTokenSource? mcpApprovalOperation;

        private const string FolderWorkspaceNote =
            "Open Folder workspace, for example CMake: Visual Studio does not report its projects or build state "
                + "to CppPilot, and build_project cannot build it. Ask the user to build with Build > Build All, "
                + "then read errors_list and build_output.";

        private async Task<JToken> StartMcpProjectBuildAsync(string uniqueName, CancellationToken token)
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            var target = buildService.CaptureTarget(uniqueName);
            var solutionPath = target.SolutionPath;
            var configuration = target.ConfigurationName;
            var workingDirectory = GetWorkingDirectory(dte);
            var key = "CppPilotMcp:build:" + solutionPath + ":" + configuration + "|" + target.PlatformName + ":" + uniqueName;
            // Do not ask for approval of a build that cannot start (debugger running, build active...).
            buildService.EnsureCanStart(target, requireDesignMode: true);
            if (!await RequestMcpApprovalAsync(key, "build a project", uniqueName + " (" + configuration + ")",
                    workingDirectory, CppPilotLocalizer.Text("The AI requested a targeted Visual Studio build."), uniqueName, token))
                return new JObject { ["started"] = false, ["reason"] = "Permission denied." };
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            try
            {
                buildService.StartBuild(target, token, requireDesignMode: true);
            }
            catch (InvalidOperationException exception) when (VisualStudioToolError.IsUserFacing(exception))
            {
                throw AddNoRetryGuidance(exception);
            }
            return new JObject { ["started"] = true, ["projectUniqueName"] = uniqueName, ["configuration"] = configuration };
        }

        // Asks the user in Visual Studio, unless they allowed the same change until the current request ends.
        private async Task<bool> RequestMcpApprovalAsync(string key, string action, string exactDetails,
            string workingDirectory, string reason, string details, CancellationToken token)
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            var operation = activeOperationCancellation;
            if (operation != null && ReferenceEquals(mcpApprovalOperation, operation) && mcpOperationApprovals.Contains(key)) return true;
            var decision = await RequestAgentPermissionAsync(new AgentPermissionRequest(
                "CppPilot MCP", action, exactDetails, key, workingDirectory, reason, details), token);
            if (decision == AgentPermissionDecision.Deny) return false;
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            if (decision == AgentPermissionDecision.AllowForOperation && operation != null
                && ReferenceEquals(activeOperationCancellation, operation))
            {
                if (!ReferenceEquals(mcpApprovalOperation, operation)) mcpOperationApprovals.Clear();
                mcpApprovalOperation = operation;
                mcpOperationApprovals.Add(key);
            }
            return true;
        }

        // Stepping changes where the program stops: the user approves it, once or until the request ends.
        private async Task<JToken> ControlMcpDebuggerAsync(string action, CancellationToken token)
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            // Refuses an action the debugger cannot take before asking the user.
            var mode = debuggerService.GetMode();
            if (mode == dbgDebugMode.dbgDesignMode || (action == "break") != (mode == dbgDebugMode.dbgRunMode))
                return await debuggerService.ControlAsync(action, (milliseconds, cancel) => Task.Delay(milliseconds, cancel), token);
            var key = "CppPilotMcp:debugger:" + dte.Solution.FullName;
            var label = action.Replace('_', ' ');
            if (!await RequestMcpApprovalAsync(key, "control the debugger", label, GetWorkingDirectory(dte),
                    CppPilotLocalizer.Text("The AI requested to step through the program."), label, token))
                return new JObject { ["action"] = action, ["done"] = false, ["reason"] = "Permission denied." };
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            var result = await debuggerService.ControlAsync(action, (milliseconds, cancel) => Task.Delay(milliseconds, cancel), token);
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            if (debuggerService.GetMode() == dbgDebugMode.dbgBreakMode) result["reason"] = currentDebuggerBreakReason.ToString();
            return result;
        }

        // Breakpoints change how the user's next debugging session stops: each change is approved.
        private async Task<JToken> ChangeMcpBreakpointAsync(bool add, string path, int line, string? condition, CancellationToken token)
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            var refused = VisualStudioOpenLocation.Validate(path);
            if (refused != null) throw VisualStudioToolError.Mark(new ArgumentException(refused));
            var fullPath = System.IO.Path.GetFullPath(path);
            if (!System.IO.File.Exists(fullPath))
                throw VisualStudioToolError.Mark(new ArgumentException("The file does not exist: " + fullPath));
            var location = fullPath + ":" + line;
            var key = "CppPilotMcp:breakpoints:" + dte.Solution.FullName;
            var details = add && !string.IsNullOrEmpty(condition) ? location + " when " + condition : location;
            if (!await RequestMcpApprovalAsync(key, add ? "set a breakpoint" : "remove a breakpoint", details,
                    GetWorkingDirectory(dte), CppPilotLocalizer.Text("The AI requested a breakpoint change."), details, token))
                return new JObject { ["changed"] = false, ["reason"] = "Permission denied." };
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
            if (add) return debuggerService.AddBreakpoint(fullPath, line, condition);
            return new JObject { ["removed"] = debuggerService.RemoveBreakpoints(fullPath, line), ["file"] = fullPath, ["line"] = line };
        }

        // The approved build no longer matches Visual Studio (configuration, solution, debugger...).
        // Agents tend to retry at once in the new context; that build must come from the user.
        internal static InvalidOperationException AddNoRetryGuidance(InvalidOperationException exception)
        {
            return VisualStudioToolError.Mark(new InvalidOperationException(exception.Message
                + " The approved build was not started. Do not retry automatically:"
                + " report this to the user, who must request the build again.", exception));
        }

        private static void AppendMcpProjects(Projects projects, JArray result, int depth)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (depth > 16) return;
            for (var index = 1; index <= projects.Count && result.Count < 200; index++)
                AppendMcpProject(projects.Item(index), result, depth);
        }
        private static void AppendMcpProject(Project project, JArray result, int depth)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (depth > 16 || result.Count >= 200) return;
            if (project.Kind == EnvDTE80.ProjectKinds.vsProjectKindSolutionFolder)
            {
                var items = project.ProjectItems;
                if (items == null) return;
                for (var index = 1; index <= items.Count && result.Count < 200; index++)
                {
                    var child = items.Item(index)?.SubProject;
                    if (child != null) AppendMcpProject(child, result, depth + 1);
                }
                return;
            }
            // Miscellaneous Files and Solution Items are Visual Studio containers, not buildable projects.
            if (string.Equals(project.Kind, EnvDTE.Constants.vsProjectKindMisc, StringComparison.OrdinalIgnoreCase)
                || string.Equals(project.Kind, EnvDTE.Constants.vsProjectKindSolutionItems, StringComparison.OrdinalIgnoreCase)) return;
            result.Add(new JObject { ["name"] = project.Name, ["uniqueName"] = project.UniqueName, ["kind"] = project.Kind });
        }
        private static string BoundMcpText(string text, int maximum) => text.Length <= maximum ? text : text.Substring(0, maximum);

        // Reads the settings Visual Studio's property pages show for the project configuration that
        // the active solution configuration builds. The VC project model is late-bound: its
        // assembly version differs between Visual Studio 2019 and later versions.
        private JObject ReadMcpProjectSettings(string uniqueName)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (buildService.GetStatus().IsFolderWorkspace)
                throw VisualStudioToolError.Mark(new InvalidOperationException(FolderWorkspaceNote));
            var project = FindMcpProject(dte.Solution.Projects, uniqueName, 0)
                ?? throw VisualStudioToolError.Mark(new ArgumentException("Use an exact unique project name from the current solution."));
            var read = CreateMcpRuleReader(project, uniqueName, out var configurationName);
            return VisualStudioProjectSettings.Create(uniqueName, configurationName, read);
        }

        // Reads evaluated rule properties of the project configuration that the active solution
        // configuration builds.
        private static Func<string, string, string?> CreateMcpRuleReader(Project project, string uniqueName, out string configurationName)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!uniqueName.EndsWith(".vcxproj", StringComparison.OrdinalIgnoreCase) || project.Object == null)
                throw VisualStudioToolError.Mark(new ArgumentException("Only C++ projects (.vcxproj) have these settings."));
            var active = project.ConfigurationManager?.ActiveConfiguration;
            configurationName = active == null ? string.Empty : active.ConfigurationName + "|" + active.PlatformName;
            dynamic? configuration = null;
            dynamic configurations = ((dynamic)project.Object).Configurations;
            for (var index = 1; index <= (int)configurations.Count; index++)
            {
                dynamic candidate = configurations.Item(index);
                if (string.Equals((string)candidate.Name, configurationName, StringComparison.OrdinalIgnoreCase)) configuration = candidate;
            }
            if (configuration == null)
                throw VisualStudioToolError.Mark(new InvalidOperationException(
                    "The project has no configuration matching the active solution configuration (" + configurationName + ")."));
            var rules = configuration.Rules;
            return (rule, property) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                try
                {
                    dynamic storage = rules.Item(rule);
                    return (string?)storage.GetEvaluatedPropertyValue(property);
                }
                catch (Exception exception) when (exception is COMException
                    || exception is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException || exception is ArgumentException)
                {
                    // Rules and properties missing from this project type or Visual Studio version.
                    return null;
                }
            };
        }

        private const int MaximumOutlineElements = 500;

        // The elements of one file as Visual Studio's code model reads them.
        private JObject ReadMcpCodeOutline(string path)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var refused = VisualStudioOpenLocation.Validate(path);
            if (refused != null) throw VisualStudioToolError.Mark(new ArgumentException(refused));
            var fullPath = System.IO.Path.GetFullPath(path);
            if (!System.IO.File.Exists(fullPath))
                throw VisualStudioToolError.Mark(new ArgumentException("The file does not exist: " + fullPath));
            var item = dte.Solution.FindProjectItem(fullPath)
                ?? throw VisualStudioToolError.Mark(new ArgumentException(
                    "The file is not in a project of the solution; code_outline reads files of the solution's projects."));
            var model = item.FileCodeModel
                ?? throw VisualStudioToolError.Mark(new InvalidOperationException(
                    "Visual Studio has no code model for this file. IntelliSense may still be loading: try again shortly."));
            var elements = new JArray();
            var truncated = false;
            AppendMcpCodeElements(model.CodeElements, elements, 0, ref truncated);
            return new JObject { ["path"] = fullPath, ["elements"] = elements, ["truncated"] = truncated };
        }

        private static void AppendMcpCodeElements(CodeElements items, JArray result, int depth, ref bool truncated)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            foreach (CodeElement element in items)
            {
                if (result.Count >= MaximumOutlineElements)
                {
                    truncated = true;
                    return;
                }
                var kind = element.Kind switch
                {
                    vsCMElement.vsCMElementNamespace => "namespace",
                    vsCMElement.vsCMElementClass => "class",
                    vsCMElement.vsCMElementStruct => "struct",
                    vsCMElement.vsCMElementUnion => "union",
                    vsCMElement.vsCMElementEnum => "enum",
                    vsCMElement.vsCMElementFunction => "function",
                    vsCMElement.vsCMElementVariable => "variable",
                    vsCMElement.vsCMElementTypeDef => "typedef",
                    _ => null
                };
                if (kind == null) continue;
                var entry = new JObject { ["kind"] = kind, ["name"] = BoundMcpText(element.Name ?? string.Empty, 500) };
                try
                {
                    entry["fullName"] = BoundMcpText(element.FullName ?? string.Empty, 500);
                    entry["line"] = element.StartPoint.Line;
                    entry["endLine"] = element.EndPoint.Line;
                }
                catch (Exception exception) when (exception is COMException || exception is NotImplementedException)
                {
                    // Elements IntelliSense knows without a location in this file.
                }
                if (depth > 0) entry["depth"] = depth;
                result.Add(entry);
                if (depth < 10 && (kind == "namespace" || kind == "class" || kind == "struct" || kind == "union"))
                {
                    AppendMcpCodeElements(element.Children, result, depth + 1, ref truncated);
                }
            }
        }

        // Resolves an #include with the evaluated directories of the including file's project.
        private JObject ResolveMcpInclude(string include, string from, string? uniqueName)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (buildService.GetStatus().IsFolderWorkspace)
                throw VisualStudioToolError.Mark(new InvalidOperationException(FolderWorkspaceNote));
            if (!System.IO.Path.IsPathRooted(from))
                throw VisualStudioToolError.Mark(new ArgumentException("from must be the absolute path of the including file."));
            var fromPath = System.IO.Path.GetFullPath(from);
            var project = uniqueName != null
                ? FindMcpProject(dte.Solution.Projects, uniqueName, 0)
                    ?? throw VisualStudioToolError.Mark(new ArgumentException("Use an exact unique project name from the current solution."))
                : dte.Solution.FindProjectItem(fromPath)?.ContainingProject
                    ?? throw VisualStudioToolError.Mark(new ArgumentException(
                        "from is not in a project of the solution: pass the projectUniqueName that compiles it."));
            var read = CreateMcpRuleReader(project, project.UniqueName, out var configurationName);
            var result = VisualStudioIncludeResolver.Resolve(include, fromPath,
                System.IO.Path.GetDirectoryName(project.FullName) ?? string.Empty,
                read("CL", "AdditionalIncludeDirectories"),
                read("ConfigurationDirectories", "ExternalIncludePath"),
                read("ConfigurationDirectories", "IncludePath"),
                System.IO.File.Exists);
            result["project"] = project.UniqueName;
            result["configuration"] = configurationName;
            return result;
        }

        // Reads the editor buffer, so unsaved changes are included. Only documents open in Visual
        // Studio can be read: this is not a general file reader.
        private JObject ReadMcpDocumentText(string? path, int? startLine, int? endLine)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Document? document = null;
            if (path == null)
            {
                document = dte.ActiveDocument;
            }
            else
            {
                string requested;
                try { requested = System.IO.Path.GetFullPath(path); }
                catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException
                    || exception is System.IO.PathTooLongException) { requested = path; }
                foreach (Document candidate in dte.Documents)
                {
                    if (string.Equals(candidate.FullName, requested, StringComparison.OrdinalIgnoreCase)) document = candidate;
                }
            }
            if (document == null)
                throw VisualStudioToolError.Mark(new ArgumentException(path == null
                    ? "No document is active in the editor."
                    : "path must be a document open in Visual Studio; read other files from disk."));
            if (!(document.Object("TextDocument") is TextDocument text))
                throw VisualStudioToolError.Mark(new ArgumentException("This document is not a text document."));
            return VisualStudioDocumentText.Create(document.FullName, document.Saved, text.EndPoint.Line, startLine, endLine,
                (first, last) =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    var start = text.StartPoint.CreateEditPoint();
                    start.MoveToLineAndOffset(first, 1);
                    var end = text.StartPoint.CreateEditPoint();
                    end.MoveToLineAndOffset(last, 1);
                    end.EndOfLine();
                    return start.GetText(end);
                });
        }

        // Shows a location in the text editor; the position is kept inside the document.
        private JObject OpenMcpLocation(string path, int? line, int? column)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var refused = VisualStudioOpenLocation.Validate(path);
            if (refused != null) throw VisualStudioToolError.Mark(new ArgumentException(refused));
            var fullPath = System.IO.Path.GetFullPath(path);
            if (!System.IO.File.Exists(fullPath))
                throw VisualStudioToolError.Mark(new ArgumentException("The file does not exist: " + fullPath));
            var window = dte.ItemOperations.OpenFile(fullPath, EnvDTE.Constants.vsViewKindTextView);
            window.Activate();
            var document = dte.ActiveDocument;
            if (!(document?.Object("TextDocument") is TextDocument text) || !(document.Selection is TextSelection selection))
                throw VisualStudioToolError.Mark(new ArgumentException("The file was opened, but not as a text document."));
            var position = VisualStudioOpenLocation.Clamp(line, column, text.EndPoint.Line, requestedLine =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                var point = text.StartPoint.CreateEditPoint();
                point.MoveToLineAndOffset(requestedLine, 1);
                return point.LineLength;
            });
            selection.MoveToLineAndOffset(position.Line, position.Column, Extend: false);
            return new JObject
            {
                ["opened"] = true, ["path"] = document.FullName,
                ["line"] = position.Line, ["column"] = position.Column
            };
        }

        private static Project? FindMcpProject(Projects projects, string uniqueName, int depth)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (depth > 16) return null;
            for (var index = 1; index <= projects.Count; index++)
            {
                var found = FindMcpProject(projects.Item(index), uniqueName, depth);
                if (found != null) return found;
            }
            return null;
        }

        private static Project? FindMcpProject(Project project, string uniqueName, int depth)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (depth > 16) return null;
            if (project.Kind == EnvDTE80.ProjectKinds.vsProjectKindSolutionFolder)
            {
                var items = project.ProjectItems;
                for (var index = 1; items != null && index <= items.Count; index++)
                {
                    var child = items.Item(index)?.SubProject;
                    var found = child == null ? null : FindMcpProject(child, uniqueName, depth + 1);
                    if (found != null) return found;
                }
                return null;
            }
            return string.Equals(project.UniqueName, uniqueName, StringComparison.Ordinal) ? project : null;
        }
    }
}
