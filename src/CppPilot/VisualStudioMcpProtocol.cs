using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    internal sealed class VisualStudioMcpProtocol
    {
        internal const string ServerName = "cpppilot_visualstudio";
        private readonly Func<string, JObject, CancellationToken, Task<JToken>> execute;
        internal VisualStudioMcpProtocol(Func<string, JObject, CancellationToken, Task<JToken>> execute)
        {
            this.execute = execute;
        }

        internal static bool SupportsVersion(string version) => version == "2025-03-26"
            || version == "2025-06-18" || version == "2025-11-25";

        internal static JArray Tools()
        {
            var tools = new JArray();
            foreach (var item in new[]
            {
                ("solution_info", "Read the solution and active configuration in this Visual Studio instance."),
                ("project_list", "List projects in the open solution, including their unique names."),
                ("project_settings", "Read the evaluated settings of one C++ project (.vcxproj) in its active configuration: include directories, preprocessor definitions, C/C++ standard, toolset, warnings, runtime, and linked libraries, including values inherited from property sheets. Use an exact unique name from project_list."),
                ("document_active", "Read the active editor document: path, cursor location, whether it has unsaved changes, and the selected text."),
                ("code_outline", "List the namespaces, classes, structs, enums, functions, and variables of a C++ file of the solution, with their 1-based start and end lines, as Visual Studio's code model (IntelliSense) reads them. path is the absolute path of a file in a project. Up to 500 elements."),
                ("resolve_include", "Find the file an #include names, as the compiler searches it for the including file's project and the active configuration: for \"file\", the including file's folder first, then the additional include directories, the external include directories, and the VC++ include path. include is the name as written, such as \"widget.h\" or <vector>; from is the absolute path of the including file; projectUniqueName is needed only when from is not in a project. Returns the file found, or null, and the directories searched in order."),
                ("document_text", "Read the text of an open document as the editor shows it, including unsaved changes. Defaults to the active document; path must be an open document. Optional 1-based startLine and endLine; at most 2000 lines per call."),
                ("errors_list", "Read up to 200 entries from Visual Studio's Error List."),
                ("build_status", "Read the current build state and last build failure count (null until a build has completed)."),
                ("build_output", "Read the last 32000 characters of the Build output pane."),
                ("debugger_status", "Read the debugger mode without changing execution."),
                ("debugger_context", "Read a bounded call stack and locals snapshot while paused; does not evaluate arbitrary expressions."),
                ("debugger_evaluate", "While the debugger is paused, evaluate a C++ expression that only reads values: a variable, a member, an array element, a dereference, a cast, or a comparison, with an optional format specifier such as ,x or ,10. Assignments, increments, function calls, new, and delete are refused. frame is the 0-based index in the current thread's call stack, as debugger_context lists it; 0 is the current frame. Returns the value, its type, and up to 50 members."),
                ("debugger_control", "Request approval in Visual Studio, then continue, step over, step into, or step out of the paused program, or break into the running one. action is continue, step_over, step_into, step_out, or break. Waits up to 30 seconds for the program to pause again and returns the new location; never starts or stops debugging."),
                ("debugger_threads", "While the debugger is paused, list the threads of the program, up to 100, with their current function, whether each is the current or a frozen thread, and the top frames of each call stack (frames, default 5, at most 20). Use it for hangs and deadlocks."),
                ("debugger_modules", "List the modules (EXE and DLL) loaded by the programs being debugged, up to 300, with their path, version, whether their symbols (.pdb) are loaded, the symbol file, and the debugger's symbol message. Use it when breakpoints are not hit or call stacks lack function names."),
                ("breakpoints_list", "List the breakpoints set in Visual Studio, up to 200, with their file, line, condition, and hit count."),
                ("breakpoint_add", "Request approval in Visual Studio, then set a breakpoint at a 1-based line of a source file, with an optional condition that only reads values. Does not start debugging: tell the user to start or continue debugging."),
                ("breakpoint_remove", "Request approval in Visual Studio, then remove the breakpoints at a 1-based line of a file."),
                ("open_location", "Open a file in the Visual Studio editor at a 1-based line and column, to show the user a location. Use it only when the user wants to see code in the editor. Does not change files; solution, project, and binary files are refused."),
                ("build_project", "Request approval in Visual Studio, then start building one project by its exact unique name. Never builds the whole solution. Poll build_status for completion.")
            })
            {
                var build = item.Item1 == "build_project";
                var changesBreakpoints = item.Item1 == "breakpoint_add" || item.Item1 == "breakpoint_remove"
                    || item.Item1 == "debugger_control";
                tools.Add(new JObject
                {
                    ["name"] = item.Item1,
                    ["description"] = item.Item2,
                    ["inputSchema"] = InputSchema(item.Item1),
                    ["annotations"] = new JObject
                    {
                        // open_location changes the editor, not files; breakpoints change the debugging session.
                        ["readOnlyHint"] = !build && !changesBreakpoints && item.Item1 != "open_location",
                        ["destructiveHint"] = build || item.Item1 == "breakpoint_remove",
                        ["idempotentHint"] = !build && item.Item1 != "debugger_control", ["openWorldHint"] = false
                    }
                });
            }
            return tools;
        }

        private static bool TakesProject(string? tool) => tool == "build_project" || tool == "project_settings";

        internal const int MaximumLineNumber = 10_000_000;

        private static JObject InputSchema(string tool)
        {
            var properties = new JObject();
            var required = new JArray();
            if (TakesProject(tool))
            {
                properties["projectUniqueName"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024 };
                required.Add("projectUniqueName");
            }
            else if (tool == "document_text")
            {
                properties["path"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024 };
                properties["startLine"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaximumLineNumber };
                properties["endLine"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaximumLineNumber };
            }
            else if (tool == "open_location")
            {
                properties["path"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024 };
                properties["line"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaximumLineNumber };
                properties["column"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaximumLineNumber };
                required.Add("path");
            }
            else if (tool == "code_outline")
            {
                properties["path"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024 };
                required.Add("path");
            }
            else if (tool == "resolve_include")
            {
                properties["include"] = new JObject
                {
                    ["type"] = "string", ["minLength"] = 1, ["maxLength"] = VisualStudioIncludeResolver.MaximumIncludeLength
                };
                properties["from"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024 };
                properties["projectUniqueName"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024 };
                required.Add("include");
                required.Add("from");
            }
            else if (tool == "debugger_control")
            {
                properties["action"] = new JObject { ["type"] = "string", ["enum"] = new JArray(VisualStudioDebuggerService.ControlActions) };
                required.Add("action");
            }
            else if (tool == "debugger_threads")
            {
                properties["frames"] = new JObject
                {
                    ["type"] = "integer", ["minimum"] = 0, ["maximum"] = VisualStudioDebuggerService.MaximumThreadFrames
                };
            }
            else if (tool == "debugger_evaluate")
            {
                properties["expression"] = new JObject
                {
                    ["type"] = "string", ["minLength"] = 1, ["maxLength"] = VisualStudioDebuggerExpressions.MaximumExpressionLength
                };
                properties["frame"] = new JObject
                {
                    ["type"] = "integer", ["minimum"] = 0, ["maximum"] = VisualStudioDebuggerExpressions.MaximumFrame
                };
                required.Add("expression");
            }
            else if (tool == "breakpoint_add" || tool == "breakpoint_remove")
            {
                properties["path"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024 };
                properties["line"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaximumLineNumber };
                required.Add("path");
                required.Add("line");
                if (tool == "breakpoint_add")
                {
                    properties["condition"] = new JObject
                    {
                        ["type"] = "string", ["minLength"] = 1, ["maxLength"] = VisualStudioDebuggerExpressions.MaximumExpressionLength
                    };
                }
            }
            return new JObject
            {
                ["type"] = "object", ["additionalProperties"] = false,
                ["properties"] = properties, ["required"] = required
            };
        }

        // Rejects arguments outside the tool's schema before anything reaches Visual Studio.
        internal static string? ValidateArguments(string tool, JObject arguments)
        {
            if (TakesProject(tool))
            {
                var project = arguments["projectUniqueName"];
                return arguments.Count != 1 || project?.Type != JTokenType.String
                    || string.IsNullOrWhiteSpace((string?)project) || ((string)project!).Length > 1024
                    ? "An exact projectUniqueName is required." : null;
            }
            if (tool == "document_text")
            {
                foreach (var property in arguments.Properties())
                {
                    var valid = property.Name == "path"
                        ? property.Value.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string?)property.Value)
                            && ((string)property.Value!).Length <= 1024
                        : (property.Name == "startLine" || property.Name == "endLine")
                            && property.Value.Type == JTokenType.Integer
                            && (long)property.Value >= 1 && (long)property.Value <= MaximumLineNumber;
                    if (!valid) return "document_text accepts an open document path and 1-based startLine and endLine.";
                }
                var start = arguments["startLine"];
                var end = arguments["endLine"];
                return start != null && end != null && (long)end < (long)start ? "endLine must not be before startLine." : null;
            }
            if (tool == "open_location")
            {
                var path = arguments["path"];
                if (path?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)path) || ((string)path!).Length > 1024)
                    return "open_location requires the absolute path of a file.";
                foreach (var property in arguments.Properties())
                {
                    if (property.Name == "path") continue;
                    if ((property.Name != "line" && property.Name != "column") || property.Value.Type != JTokenType.Integer
                        || (long)property.Value < 1 || (long)property.Value > MaximumLineNumber)
                        return "open_location accepts a path and a 1-based line and column.";
                }
                return null;
            }
            if (tool == "code_outline")
            {
                var path = arguments["path"];
                return arguments.Count != 1 || path?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)path)
                    || ((string)path!).Length > 1024 ? "code_outline requires the absolute path of a file." : null;
            }
            if (tool == "resolve_include")
            {
                foreach (var property in arguments.Properties())
                {
                    var valid = (property.Name == "include" || property.Name == "from" || property.Name == "projectUniqueName")
                        && property.Value.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string?)property.Value)
                        && ((string)property.Value!).Length <= 1024;
                    if (!valid) return "resolve_include accepts an include, the absolute path it is included from, and a projectUniqueName.";
                }
                if (arguments["from"] == null) return "from, the absolute path of the including file, is required.";
                return VisualStudioIncludeResolver.Validate((string?)arguments["include"]);
            }
            if (tool == "debugger_control")
            {
                var action = arguments["action"];
                return arguments.Count != 1 || action?.Type != JTokenType.String
                    || Array.IndexOf(VisualStudioDebuggerService.ControlActions, (string?)action) < 0
                    ? "debugger_control requires an action: " + string.Join(", ", VisualStudioDebuggerService.ControlActions) + "." : null;
            }
            if (tool == "debugger_threads")
            {
                var frames = arguments["frames"];
                return arguments.Count > (frames == null ? 0 : 1) || (frames != null && (frames.Type != JTokenType.Integer
                    || (long)frames < 0 || (long)frames > VisualStudioDebuggerService.MaximumThreadFrames))
                    ? "debugger_threads accepts a number of frames from 0 to " + VisualStudioDebuggerService.MaximumThreadFrames + "." : null;
            }
            if (tool == "debugger_evaluate")
            {
                foreach (var property in arguments.Properties())
                {
                    var valid = property.Name == "expression"
                        ? property.Value.Type == JTokenType.String
                        : property.Name == "frame" && property.Value.Type == JTokenType.Integer
                            && (long)property.Value >= 0 && (long)property.Value <= VisualStudioDebuggerExpressions.MaximumFrame;
                    if (!valid) return "debugger_evaluate accepts an expression and a 0-based frame.";
                }
                return arguments["expression"] == null ? "expression is required."
                    : VisualStudioDebuggerExpressions.Validate((string?)arguments["expression"]);
            }
            if (tool == "breakpoint_add" || tool == "breakpoint_remove")
            {
                var path = arguments["path"];
                var line = arguments["line"];
                if (path?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)path) || ((string)path!).Length > 1024
                    || line?.Type != JTokenType.Integer || (long)line < 1 || (long)line > MaximumLineNumber)
                    return tool + " requires the absolute path of a file and a 1-based line.";
                foreach (var property in arguments.Properties())
                {
                    if (property.Name == "path" || property.Name == "line") continue;
                    if (tool != "breakpoint_add" || property.Name != "condition" || property.Value.Type != JTokenType.String)
                        return tool == "breakpoint_add"
                            ? "breakpoint_add accepts a path, a 1-based line, and a condition."
                            : "breakpoint_remove accepts a path and a 1-based line.";
                    var refused = VisualStudioDebuggerExpressions.Validate((string?)property.Value);
                    if (refused != null) return "condition: " + refused;
                }
                return null;
            }
            return arguments.Count != 0 ? "This tool accepts no arguments." : null;
        }

        internal async Task<JObject?> HandleAsync(JObject request, CancellationToken cancellationToken)
        {
            var id = request["id"];
            if (request["jsonrpc"]?.Type != JTokenType.String || (string?)request["jsonrpc"] != "2.0" || request["method"]?.Type != JTokenType.String
                || (id != null && id.Type != JTokenType.String && id.Type != JTokenType.Integer))
                return Error(id, -32600, "Invalid JSON-RPC request.");
            var method = request.Value<string>("method");
            if (id == null)
                return method!.StartsWith("notifications/", StringComparison.Ordinal) ? null
                    : Error(null, -32600, "Requests require an ID.");
            if (request["params"] != null && !(request["params"] is JObject))
                return Error(id, -32602, "Parameters must be an object.");
            var parameters = request["params"] as JObject ?? new JObject();
            JToken result;
            switch (method)
            {
                case "initialize":
                    if (parameters["protocolVersion"]?.Type != JTokenType.String)
                        return Error(id, -32602, "A protocolVersion string is required.");
                    var version = parameters.Value<string>("protocolVersion") ?? "";
                    result = new JObject
                    {
                        ["protocolVersion"] = SupportsVersion(version) ? version : "2025-06-18",
                        ["capabilities"] = new JObject { ["tools"] = new JObject { ["listChanged"] = false } },
                        ["serverInfo"] = new JObject { ["name"] = ServerName, ["version"] = "1.0.0" },
                        ["instructions"] = "These tools operate on the Visual Studio instance hosting CppPilot. Use project_list before build_project or project_settings. Read project_settings rather than guessing include directories, definitions, or libraries from .vcxproj files. Files on disk may differ from the editor: when document_active reports unsaved changes or a selection, read document_text. Builds require approval; never build the entire solution through another tool."
                    };
                    break;
                case "ping": result = new JObject(); break;
                case "tools/list": result = new JObject { ["tools"] = Tools() }; break;
                case "tools/call":
                    var name = parameters["name"]?.Type == JTokenType.String ? (string?)parameters["name"] : null;
                    if (!Tools().Any(tool => tool.Value<string>("name") == name))
                        return Error(id, -32602, "Unknown tool.");
                    if (parameters["arguments"] != null && !(parameters["arguments"] is JObject))
                        return Error(id, -32602, "Tool arguments must be an object.");
                    var arguments = parameters["arguments"] as JObject ?? new JObject();
                    var invalid = ValidateArguments(name!, arguments);
                    if (invalid != null) return Error(id, -32602, invalid);
                    try
                    {
                        var value = await execute(name!, arguments, cancellationToken).ConfigureAwait(false);
                        result = ToolResult(value.ToString(Formatting.None), false);
                    }
                    catch (OperationCanceledException) { result = ToolResult("The operation was cancelled.", true); }
                    catch (Exception exception) when (VisualStudioToolError.IsUserFacing(exception))
                    {
                        result = ToolResult(exception.Message, true);
                    }
                    catch (Exception)
                    {
                        // COM and user input errors may contain sensitive source or paths.
                        result = ToolResult("Visual Studio could not complete this tool. Check the solution, debugger state, and requested project.", true);
                    }
                    break;
                default: return Error(id, -32601, "Method not found.");
            }
            return new JObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = result };
        }

        private static JObject ToolResult(string text, bool error) => new JObject
        {
            ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }), ["isError"] = error
        };
        internal static JObject Error(JToken? id, int code, string message) => new JObject
        {
            ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone() ?? JValue.CreateNull(),
            ["error"] = new JObject { ["code"] = code, ["message"] = message }
        };
    }
}
