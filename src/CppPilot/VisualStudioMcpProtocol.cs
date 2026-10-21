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
                ("document_text", "Read the text of an open document as the editor shows it, including unsaved changes. Defaults to the active document; path must be an open document. Optional 1-based startLine and endLine; at most 2000 lines per call."),
                ("errors_list", "Read up to 200 entries from Visual Studio's Error List."),
                ("build_status", "Read the current build state and last build failure count (null until a build has completed)."),
                ("build_output", "Read the last 32000 characters of the Build output pane."),
                ("debugger_status", "Read the debugger mode without changing execution."),
                ("debugger_context", "Read a bounded call stack and locals snapshot while paused; does not evaluate arbitrary expressions."),
                ("open_location", "Open a file in the Visual Studio editor at a 1-based line and column, to show the user a location. Use it only when the user wants to see code in the editor. Does not change files; solution, project, and binary files are refused."),
                ("build_project", "Request approval in Visual Studio, then start building one project by its exact unique name. Never builds the whole solution. Poll build_status for completion.")
            })
            {
                var build = item.Item1 == "build_project";
                tools.Add(new JObject
                {
                    ["name"] = item.Item1,
                    ["description"] = item.Item2,
                    ["inputSchema"] = InputSchema(item.Item1),
                    ["annotations"] = new JObject
                    {
                        // open_location changes the editor, not files.
                        ["readOnlyHint"] = !build && item.Item1 != "open_location", ["destructiveHint"] = build,
                        ["idempotentHint"] = !build, ["openWorldHint"] = false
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
