using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static Task<JToken> McpReadStubAsync(string name, JObject arguments, CancellationToken token)
            => Task.FromResult<JToken>(new JObject { ["tool"] = name });

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpAutomaticConfigurationReachesBothProviders()
        {
            UsingFakeAgentClis((cli, work, image, readCalls) =>
            {
                using (var host = new VisualStudioMcpHost(McpReadStubAsync, work))
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                {
                    var path = host.GetConfigurationPath(null, true);
                    var connection = AgentMcpConfiguration.Load(path)["mcpServers"]![VisualStudioMcpProtocol.ServerName]!;
                    var endpoint = connection.Value<string>("url")!;
                    cli.McpConfigurationPathProvider = () => host.GetConfigurationPath(null, true);
                    foreach (var provider in new[] { AgentCliProvider.Codex, AgentCliProvider.Claude })
                    {
                        cli.ProviderProvider = () => provider;
                        cli.ExplainAsync("MCP-INTEGRATED", work, null, timeout.Token).GetAwaiter().GetResult();
                        var call = readCalls().Single();
                        if (provider == AgentCliProvider.Codex)
                        {
                            var marker = call.Arguments.IndexOf(" mcp=", StringComparison.Ordinal);
                            Assert(marker >= 0, "The integrated server did not reach Codex's process.");
                            var args = JArray.Parse(call.Arguments.Substring(marker + 5));
                            Assert(args.Count == 1 && args[0].Value<string>()!.Contains(endpoint)
                                && args[0].Value<string>()!.Contains("http_headers")
                                && args[0].Value<string>()!.Contains("Bearer "), "Codex lost the integrated server URL or authentication.");
                        }
                        else
                        {
                            var args = ParseMcpCommandLine(call.Arguments);
                            var marker = Array.IndexOf(args, "--mcp-config");
                            Assert(marker >= 0, "The integrated server did not reach Claude's process.");
                            AssertEqual(path.Replace(work, "<WORK>"), args[marker + 1], "Claude received the wrong automatic configuration.");
                            Assert(!call.Arguments.Contains("Bearer "), "Claude's command line contains the integrated bearer token.");
                        }
                    }
                }
            });
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpProtocolNegotiatesAndListsTools()
        {
            var protocol = new VisualStudioMcpProtocol(McpReadStubAsync);
            foreach (var version in new[] { "2025-03-26", "2025-06-18", "2025-11-25", "future-version" })
            {
                var reply = protocol.HandleAsync(new JObject
                {
                    ["jsonrpc"] = "2.0", ["id"] = "init", ["method"] = "initialize",
                    ["params"] = new JObject { ["protocolVersion"] = version }
                }, CancellationToken.None).GetAwaiter().GetResult()!;
                AssertEqual(version == "future-version" ? "2025-06-18" : version,
                    reply["result"]!.Value<string>("protocolVersion")!, "MCP protocol version negotiation failed.");
                AssertEqual("init", reply.Value<string>("id")!, "MCP lost a string request ID.");
                Assert(reply["result"]!["capabilities"]!["tools"] != null, "MCP did not advertise tools.");
            }
            var list = protocol.HandleAsync(JObject.Parse("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}"),
                CancellationToken.None).GetAwaiter().GetResult()!;
            var tools = (JArray)list["result"]!["tools"]!;
            Assert(tools.Count == 21 && tools.Select(tool => tool.Value<string>("name")).Distinct().Count() == 21,
                "The Visual Studio tool catalog is incomplete or contains duplicates.");
            var settings = tools.Single(tool => tool.Value<string>("name") == "project_settings");
            Assert(settings["inputSchema"]!["required"]!.Values<string>().SequenceEqual(new[] { "projectUniqueName" }),
                "project_settings does not require a project unique name.");
            Assert(!tools.Any(tool => tool.Value<string>("name") == "build_solution"), "MCP exposed a full solution build.");
            foreach (var tool in tools)
            {
                var toolName = tool.Value<string>("name");
                var readOnly = toolName != "build_project" && toolName != "open_location"
                    && toolName != "breakpoint_add" && toolName != "breakpoint_remove" && toolName != "debugger_control";
                Assert(tool["annotations"]!.Value<bool>("readOnlyHint") == readOnly,
                    "MCP gave incorrect read-only annotations to a tool.");
                Assert(tool["annotations"]!.Value<bool>("destructiveHint") == (toolName == "build_project" || toolName == "breakpoint_remove"),
                    "MCP gave incorrect destructive annotations to a tool.");
                Assert(tool["inputSchema"]!.Value<bool>("additionalProperties") == false,
                    "MCP tool schemas allow unexpected inputs.");
            }
        }

        // resolve_include searches like MSVC: the including folder for "file", then /I, /external:I, INCLUDE.
        private static void IncludesResolveInCompilerOrder()
        {
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                @"C:\repo\src\local.h", @"C:\repo\include\local.h", @"C:\repo\include\api\widget.h",
                @"C:\repo\external\fmt\core.h", @"C:\VC\include\vector"
            };
            JObject Resolve(string include) => VisualStudioIncludeResolver.Resolve(include, @"C:\repo\src\main.cpp", @"C:\repo\src",
                @"..\include;$(Unresolved)\x;%(AdditionalIncludeDirectories)", @"C:\repo\external", @"C:\VC\include;C:\SDK\ucrt",
                files.Contains);

            AssertEqual(@"C:\repo\src\local.h", Resolve("\"local.h\"").Value<string>("found")!, "A quoted include did not start in its own folder.");
            AssertEqual(@"C:\repo\include\local.h", Resolve("<local.h>").Value<string>("found")!, "An angle include searched the including folder.");
            AssertEqual(@"C:\repo\include\api\widget.h", Resolve("#include \"api/widget.h\"").Value<string>("found")!,
                "A relative include in an additional directory was not found.");
            AssertEqual(@"C:\repo\external\fmt\core.h", Resolve("<fmt/core.h>").Value<string>("found")!, "An external include was not found.");
            AssertEqual(@"C:\VC\include\vector", Resolve("<vector>").Value<string>("found")!, "A standard header was not found.");
            var missing = Resolve("missing.h");
            Assert(missing["found"]!.Type == JTokenType.Null && missing["note"] != null, "A missing include was reported as found.");
            Assert(missing["searched"]!.Values<string>().SequenceEqual(new[]
                {
                    @"C:\repo\src", @"C:\repo\include", @"C:\repo\external", @"C:\VC\include", @"C:\SDK\ucrt"
                }),
                "The searched directories are not in compiler order, or kept unevaluated macros: "
                    + string.Join(";", missing["searched"]!.Values<string>()));
            Assert(VisualStudioIncludeResolver.Validate("<>") != null && VisualStudioIncludeResolver.Validate("a*.h") != null
                    && VisualStudioIncludeResolver.Validate("<vector>") == null,
                "Include names were not validated.");
        }

        // A link of an AI answer opens its file even when the AI names it alone, without its folder.
        private static void LinkedFilesAreFoundInTheWorkspace()
        {
            var root = Path.Combine(Path.GetTempPath(), "CppPilotLinks-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Modules", "Patient"));
                Directory.CreateDirectory(Path.Combine(root, "x64", "Release"));
                Directory.CreateDirectory(Path.Combine(root, ".git"));
                var source = Path.Combine(root, "Modules", "Patient", "PatientData.h");
                File.WriteAllText(source, "#pragma once");
                File.WriteAllText(Path.Combine(root, "x64", "Release", "Copy.h"), string.Empty);
                File.WriteAllText(Path.Combine(root, ".git", "Hidden.h"), string.Empty);
                string? NotInSolution(string name) => null;

                AssertEqual(source, SourceFileLocator.Resolve(@"Modules\Patient\PatientData.h", root, NotInSolution)!,
                    "A path relative to the workspace was not found.");
                Assert(SourceFileLocator.Resolve("PatientData.h", root, NotInSolution) == null, "A file name alone was found at the root.");
                AssertEqual(source, SourceFileLocator.Resolve("PatientData.h", root, name => source)!,
                    "The file Visual Studio found in the solution was not used.");
                Assert(SourceFileLocator.Resolve("Other.h", root, name => source) == null, "A solution file of another name was used.");
                AssertEqual(source, SourceFileLocator.Search(root, SourceFileLocator.Normalize("PatientData.h")!, CancellationToken.None)!,
                    "A file name alone was not found in the workspace.");
                AssertEqual(source, SourceFileLocator.Search(root, SourceFileLocator.Normalize("Patient/PatientData.h")!, CancellationToken.None)!,
                    "A partial path was not found in the workspace.");
                Assert(SourceFileLocator.Search(root, "Copy.h", CancellationToken.None) == null
                        && SourceFileLocator.Search(root, "Hidden.h", CancellationToken.None) == null
                        && SourceFileLocator.Search(root, @"..\PatientData.h", CancellationToken.None) == null,
                    "Build outputs, hidden folders, or a path outside the workspace were searched.");
                Assert(SourceFileLocator.Normalize(" \"\" ") == null && SourceFileLocator.Normalize("dir/") == null,
                    "A path that names no file was accepted.");
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        // open_location only shows text files, at a position kept inside the document.
        private static void OpenLocationRefusesUnsafeFilesAndClampsPositions()
        {
            foreach (var path in new[] { @"C:\src\main.cpp", @"C:\src\shared.h", @"C:\src\Common.props", @"C:\src\Build.targets" })
            {
                Assert(VisualStudioOpenLocation.Validate(path) == null, "A text file was refused: " + path);
            }
            foreach (var path in new[]
            {
                @"src\main.cpp", @"C:\out\App.exe", @"C:\out\main.obj", @"C:\src\App.sln", @"C:\src\App.slnx",
                @"C:\src\App.vcxproj", @"C:\src\Tool.csproj"
            })
            {
                Assert(VisualStudioOpenLocation.Validate(path) != null, "An unsafe or relative path was accepted: " + path);
            }

            int Length(int line) => line == 3 ? 10 : 40;
            Assert(VisualStudioOpenLocation.Clamp(null, null, 50, Length) == (1, 1), "A missing position did not open the first line.");
            Assert(VisualStudioOpenLocation.Clamp(12, 7, 50, Length) == (12, 7), "A valid position was changed.");
            Assert(VisualStudioOpenLocation.Clamp(999, 2, 50, Length) == (50, 2), "A line after the end was not moved to the last line.");
            Assert(VisualStudioOpenLocation.Clamp(3, 99, 50, Length) == (3, 11), "A column after the end of the line was not clamped.");
        }

        // document_text reads the editor buffer in bounded ranges; document_active reports the selection.
        private static void DocumentTextRangesAreBounded()
        {
            var requested = new List<string>();
            string Lines(int first, int last)
            {
                requested.Add(first + "-" + last);
                return string.Join("\n", Enumerable.Range(first, last - first + 1).Select(line => "line " + line));
            }

            var whole = VisualStudioDocumentText.Create(@"C:\src\a.cpp", false, 3, null, null, Lines);
            Assert(whole.Value<int>("startLine") == 1 && whole.Value<int>("endLine") == 3 && !whole.Value<bool>("saved")
                    && whole.Value<string>("text") == "line 1\nline 2\nline 3" && !whole.Value<bool>("truncated"),
                "A short document was not returned whole with its unsaved state.");

            var range = VisualStudioDocumentText.Create(@"C:\src\a.cpp", true, 10, 4, 99, Lines);
            Assert(range.Value<int>("startLine") == 4 && range.Value<int>("endLine") == 10 && !range.Value<bool>("truncated"),
                "An end line past the document was not clamped.");

            var large = VisualStudioDocumentText.Create(@"C:\src\big.cpp", true, 5000, 100, null, Lines);
            Assert(large.Value<int>("endLine") == 100 + VisualStudioDocumentText.MaximumLines - 1
                    && large.Value<bool>("truncated") && large.Value<int>("nextStartLine") == 100 + VisualStudioDocumentText.MaximumLines,
                "A large document was not limited to a page of lines with the next start line.");

            var wide = VisualStudioDocumentText.Create(@"C:\src\wide.cpp", true, 1, null, null, (_, __) => new string('x', 300_000));
            Assert(wide.Value<string>("text")!.Length == VisualStudioDocumentText.MaximumCharacters && wide.Value<bool>("truncated")
                    && wide["nextStartLine"] == null,
                "A very long line was not bounded.");

            ArgumentException? beyond = null;
            try { VisualStudioDocumentText.Create(@"C:\src\a.cpp", true, 3, 4, null, Lines); }
            catch (ArgumentException exception) { beyond = exception; }
            Assert(beyond != null && VisualStudioToolError.IsUserFacing(beyond) && beyond.Message.Contains("3 lines"),
                "A start line after the document did not explain the document length.");

            var page = VisualStudioDocumentText.Create(@"C:\src\page.cpp", true, VisualStudioDocumentText.MaximumLines, null, null, Lines);
            Assert(page.Value<int>("endLine") == VisualStudioDocumentText.MaximumLines && !page.Value<bool>("truncated") && page["nextStartLine"] == null,
                "A document of exactly one page was reported as truncated.");

            var lastPage = VisualStudioDocumentText.Create(@"C:\src\last.cpp", true, 3, 3, null, (_, __) => new string('y', 250_000));
            Assert(lastPage.Value<bool>("truncated") && lastPage["nextStartLine"] == null,
                "A truncated last line offered a next page that does not exist.");

            var onlyEnd = VisualStudioDocumentText.Create(@"C:\src\a.cpp", true, 10, null, 2, Lines);
            Assert(onlyEnd.Value<int>("startLine") == 1 && onlyEnd.Value<int>("endLine") == 2, "endLine alone did not read from the first line.");

            var single = VisualStudioDocumentText.Create(@"C:\src\a.cpp", true, 10, 7, 7, Lines);
            Assert(single.Value<string>("text") == "line 7", "A single-line range did not return that line only.");

            var empty = VisualStudioDocumentText.Create(@"C:\src\empty.cpp", true, 0, null, null, (_, __) => string.Empty);
            Assert(empty.Value<int>("lineCount") == 1 && empty.Value<string>("text") == string.Empty,
                "An empty document was not read as one empty line.");

            var multiline = VisualStudioDocumentText.Selection(3, 1, 5, 2, "int a;\r\nint b;\r\n}");
            AssertEqual("int a;\r\nint b;\r\n}", multiline.Value<string>("text")!, "A multi-line selection lost its line breaks.");

            var selection = VisualStudioDocumentText.Selection(2, 5, 4, 1, new string('s', 25_000));
            Assert(selection.Value<int>("startLine") == 2 && selection.Value<int>("endColumn") == 1
                    && selection.Value<string>("text")!.Length == VisualStudioDocumentText.MaximumSelectionCharacters
                    && selection.Value<bool>("truncated"),
                "A long selection was not bounded.");
        }

        // project_settings returns what Visual Studio's property pages evaluate, grouped and bounded.
        private static void ProjectSettingsAreGroupedSplitAndBounded()
        {
            var values = new Dictionary<string, string>
            {
                ["ConfigurationGeneral.ConfigurationType"] = "Application",
                ["ConfigurationGeneral.PlatformToolset"] = "v143",
                ["CL.AdditionalIncludeDirectories"] = @"C:\work\include; ;C:\work\include;C:\Work\Include;C:\sdk\inc;",
                ["CL.PreprocessorDefinitions"] = "_DEBUG;CPPPILOT_FIXTURE_COMMON;;",
                ["CL.LanguageStandard"] = " stdcpp17 ",
                ["Link.AdditionalDependencies"] = "kernel32.lib;" + string.Join(";", Enumerable.Range(0, 250).Select(index => "lib" + index + ".lib")),
                ["Lib.AdditionalDependencies"] = "ignored.lib",
                ["CL.AdditionalOptions"] = new string('x', 1500)
            };
            var settings = VisualStudioProjectSettings.Create(@"src\App.vcxproj", "Debug|x64",
                (rule, property) => values.TryGetValue(rule + "." + property, out var value) ? value : null);
            AssertEqual("Debug|x64", settings.Value<string>("configuration")!, "The configuration was not reported.");
            AssertEqual("v143", settings["general"]!.Value<string>("platformToolset")!, "The toolset was not reported.");
            Assert(settings["compiler"]!["additionalIncludeDirectories"]!.Values<string>().SequenceEqual(new[] { @"C:\work\include", @"C:\sdk\inc" }),
                "Include directories were not split, trimmed, and deduplicated.");
            Assert(settings["compiler"]!["preprocessorDefinitions"]!.Values<string>().SequenceEqual(new[] { "_DEBUG", "CPPPILOT_FIXTURE_COMMON" }),
                "Preprocessor definitions were not split.");
            AssertEqual("stdcpp17", settings["compiler"]!.Value<string>("languageStandard")!, "A single value was not trimmed.");
            Assert(settings["linker"]!["additionalDependencies"]!.Count() == VisualStudioProjectSettings.MaximumListEntries
                    && settings["linker"]!.Value<bool>("additionalDependenciesTruncated"),
                "A long library list was not bounded and marked as truncated.");
            Assert(settings["librarian"] == null, "An application reported librarian settings.");
            Assert(settings["compiler"]!.Value<string>("additionalOptions")!.Length <= VisualStudioProjectSettings.MaximumValueCharacters + 3,
                "A long value was not bounded.");
            Assert(settings["compiler"]!["warningLevel"] == null, "A setting the project does not have was reported.");

            values["ConfigurationGeneral.ConfigurationType"] = "StaticLibrary";
            var library = VisualStudioProjectSettings.Create(@"src\Lib.vcxproj", "Debug|x64",
                (rule, property) => values.TryGetValue(rule + "." + property, out var value) ? value : null);
            Assert(library["linker"] == null && library["librarian"] != null,
                "A static library did not report its librarian instead of the linker.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpRejectsInvalidCallsBeforeExecuting()
        {
            var executed = 0;
            var protocol = new VisualStudioMcpProtocol((name, args, token) =>
            {
                executed++;
                return McpReadStubAsync(name, args, token);
            });
            foreach (var parameters in new[]
            {
                new JObject { ["name"] = "build_solution" },
                new JObject { ["name"] = "build_project", ["arguments"] = new JObject() },
                new JObject { ["name"] = "build_project", ["arguments"] = new JObject { ["projectUniqueName"] = "", ["extra"] = true } },
                new JObject { ["name"] = "build_project", ["arguments"] = new JObject { ["projectUniqueName"] = new string('a', 1025) } },
                new JObject { ["name"] = "project_settings", ["arguments"] = new JObject() },
                new JObject { ["name"] = "project_settings", ["arguments"] = new JObject { ["projectUniqueName"] = "a.vcxproj", ["configuration"] = "Release" } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["path"] = 3 } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["path"] = " " } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["startLine"] = 0 } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["startLine"] = 9, ["endLine"] = 3 } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["startLine"] = "1" } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["encoding"] = "utf-8" } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["path"] = new string('a', 1025) } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["endLine"] = VisualStudioMcpProtocol.MaximumLineNumber + 1 } },
                new JObject { ["name"] = "document_text", ["arguments"] = new JObject { ["startLine"] = 1.5 } },
                new JObject { ["name"] = "open_location", ["arguments"] = new JObject() },
                new JObject { ["name"] = "open_location", ["arguments"] = new JObject { ["line"] = 3 } },
                new JObject { ["name"] = "open_location", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp", ["line"] = 0 } },
                new JObject { ["name"] = "open_location", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp", ["column"] = "2" } },
                new JObject { ["name"] = "open_location", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp", ["select"] = true } },
                new JObject { ["name"] = "solution_info", ["arguments"] = new JObject { ["command"] = "Build.BuildSolution" } },
                new JObject { ["name"] = "code_outline", ["arguments"] = new JObject() },
                new JObject { ["name"] = "code_outline", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp", ["depth"] = 2 } },
                new JObject { ["name"] = "resolve_include", ["arguments"] = new JObject { ["include"] = "a.h" } },
                new JObject { ["name"] = "resolve_include", ["arguments"] = new JObject { ["from"] = "C:\\a.cpp" } },
                new JObject { ["name"] = "resolve_include", ["arguments"] = new JObject { ["include"] = "<>", ["from"] = "C:\\a.cpp" } },
                new JObject { ["name"] = "resolve_include", ["arguments"] = new JObject { ["include"] = "*.h", ["from"] = "C:\\a.cpp" } },
                new JObject { ["name"] = "resolve_include", ["arguments"] = new JObject { ["include"] = "a.h", ["from"] = "C:\\a.cpp", ["system"] = true } },
                new JObject { ["name"] = "debugger_control", ["arguments"] = new JObject() },
                new JObject { ["name"] = "debugger_control", ["arguments"] = new JObject { ["action"] = "start" } },
                new JObject { ["name"] = "debugger_control", ["arguments"] = new JObject { ["action"] = "stop" } },
                new JObject { ["name"] = "debugger_control", ["arguments"] = new JObject { ["action"] = "continue", ["count"] = 2 } },
                new JObject { ["name"] = "debugger_threads", ["arguments"] = new JObject { ["frames"] = 21 } },
                new JObject { ["name"] = "debugger_threads", ["arguments"] = new JObject { ["thread"] = 1 } },
                new JObject { ["name"] = "debugger_modules", ["arguments"] = new JObject { ["name"] = "a.dll" } },
                new JObject { ["name"] = "debugger_evaluate", ["arguments"] = new JObject() },
                new JObject { ["name"] = "debugger_evaluate", ["arguments"] = new JObject { ["expression"] = "count = 0" } },
                new JObject { ["name"] = "debugger_evaluate", ["arguments"] = new JObject { ["expression"] = "reset()" } },
                new JObject { ["name"] = "debugger_evaluate", ["arguments"] = new JObject { ["expression"] = "count", ["frame"] = -1 } },
                new JObject { ["name"] = "debugger_evaluate", ["arguments"] = new JObject { ["expression"] = "count", ["thread"] = 2 } },
                new JObject { ["name"] = "breakpoints_list", ["arguments"] = new JObject { ["file"] = "C:\\a.cpp" } },
                new JObject { ["name"] = "breakpoint_add", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp" } },
                new JObject { ["name"] = "breakpoint_add", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp", ["line"] = 0 } },
                new JObject { ["name"] = "breakpoint_add", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp", ["line"] = 3, ["condition"] = "count = 0" } },
                new JObject { ["name"] = "breakpoint_add", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp", ["line"] = 3, ["hitCount"] = 2 } },
                new JObject { ["name"] = "breakpoint_remove", ["arguments"] = new JObject { ["path"] = "C:\\a.cpp", ["line"] = 3, ["condition"] = "count > 1" } },
                new JObject { ["name"] = "debugger_context", ["arguments"] = new JArray() },
                new JObject { ["name"] = new JObject() }
            })
            {
                var reply = protocol.HandleAsync(new JObject { ["jsonrpc"] = "2.0", ["id"] = 1,
                    ["method"] = "tools/call", ["params"] = parameters }, CancellationToken.None).GetAwaiter().GetResult()!;
                Assert(reply["error"]!.Value<int>("code") == -32602, "An invalid tool call did not return invalid-params.");
            }
            Assert(executed == 0, "Invalid MCP calls reached Visual Studio.");
            var valid = protocol.HandleAsync(JObject.Parse("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"build_project\",\"arguments\":{\"projectUniqueName\":\"src\\\\Library.vcxproj\"}}}"),
                CancellationToken.None).GetAwaiter().GetResult()!;
            Assert(executed == 1 && !valid["result"]!.Value<bool>("isError"), "An exact project call was rejected.");
            var validDocumentCalls = new[]
            {
                "{}",
                "{\"path\":\"C:\\\\src\\\\a.cpp\",\"startLine\":5,\"endLine\":5}",
                "{\"endLine\":3}",
                "{\"startLine\":" + VisualStudioMcpProtocol.MaximumLineNumber + "}",
                "{\"path\":\"C:/src/A.CPP\"}"
            };
            foreach (var arguments in validDocumentCalls)
            {
                var call = protocol.HandleAsync(JObject.Parse("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"document_text\",\"arguments\":" + arguments + "}}"),
                    CancellationToken.None).GetAwaiter().GetResult()!;
                Assert(call["result"] != null, "A valid document_text call was rejected: " + arguments);
            }
            Assert(executed == 1 + validDocumentCalls.Length, "Valid document_text calls did not reach Visual Studio.");
            var open = protocol.HandleAsync(JObject.Parse("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"open_location\",\"arguments\":{\"path\":\"C:\\\\src\\\\a.cpp\",\"line\":12,\"column\":3}}}"),
                CancellationToken.None).GetAwaiter().GetResult()!;
            Assert(open["result"] != null && executed == 2 + validDocumentCalls.Length, "A valid open_location call was rejected.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpToolFailuresRemainProtocolResults()
        {
            var protocol = new VisualStudioMcpProtocol((_, __, ___) => throw new InvalidOperationException("private-source-and-token"));
            var response = protocol.HandleAsync(JObject.Parse("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"errors_list\"}}"),
                CancellationToken.None).GetAwaiter().GetResult()!;
            Assert(response["result"]!.Value<bool>("isError"), "A backend failure was reported as success.");
            Assert(!response.ToString().Contains("private-source-and-token"), "A backend exception exposed private data.");
            var invalid = protocol.HandleAsync(JObject.Parse("{\"jsonrpc\":{},\"id\":5,\"method\":\"ping\"}"),
                CancellationToken.None).GetAwaiter().GetResult()!;
            Assert(invalid["error"]!.Value<int>("code") == -32600, "Invalid JSON-RPC caused an exception.");
            Assert(protocol.HandleAsync(JObject.Parse("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"),
                CancellationToken.None).GetAwaiter().GetResult() == null, "A notification generated an RPC response.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpReturnsCppPilotErrorMessagesToTheAgent()
        {
            const string message = "A build is already running. Wait for it to finish before building the selected project.";
            var protocol = new VisualStudioMcpProtocol((_, __, ___) =>
                throw VisualStudioToolError.Mark(new InvalidOperationException(message)));
            var response = protocol.HandleAsync(JObject.Parse("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"build_status\"}}"),
                CancellationToken.None).GetAwaiter().GetResult()!;
            Assert(response["result"]!.Value<bool>("isError"), "A CppPilot build error was reported as success.");
            AssertEqual(message, (string)response["result"]!["content"]![0]!["text"]!, "The agent did not receive the actionable build error.");
        }

        // After approval, a changed configuration must stop the agent from retrying on its own.
        private static void VisualStudioMcpRefusedApprovedBuildTellsTheAgentNotToRetry()
        {
            const string changed = "The solution, configuration, or platform changed. Select the original build target and retry.";
            var guided = CppPilotCommands.AddNoRetryGuidance(
                VisualStudioToolError.Mark(new InvalidOperationException(changed)));
            Assert(VisualStudioToolError.IsUserFacing(guided), "The refusal is hidden from the agent behind the generic error.");
            Assert(guided.Message.StartsWith(changed, StringComparison.Ordinal)
                    && guided.Message.Contains("Do not retry automatically"),
                "The agent is not told to leave the new build request to the user.");
        }

        private static void VisualStudioMcpHostDeletesAbandonedSnapshots()
        {
            var directory = CreateTestDirectory();
            try
            {
                int currentId;
                using (var current = System.Diagnostics.Process.GetCurrentProcess()) currentId = current.Id;
                var abandoned = Directory.CreateDirectory(Path.Combine(directory, "CppPilot-MCP-" + int.MaxValue + "-" + Guid.NewGuid().ToString("N"))).FullName;
                File.WriteAllText(Path.Combine(abandoned, "secret.json"), "{}");
                var legacy = Directory.CreateDirectory(Path.Combine(directory, "CppPilot-MCP-" + Guid.NewGuid().ToString("N"))).FullName;
                var live = Directory.CreateDirectory(Path.Combine(directory, "CppPilot-MCP-" + currentId + "-" + Guid.NewGuid().ToString("N"))).FullName;
                var unrelated = Directory.CreateDirectory(Path.Combine(directory, "Other-" + int.MaxValue)).FullName;
                using (new VisualStudioMcpHost(McpReadStubAsync, directory))
                {
                    Assert(!Directory.Exists(abandoned), "Credentials of a crashed Visual Studio instance stayed on disk.");
                    Assert(!Directory.Exists(legacy), "An unowned MCP snapshot folder stayed on disk.");
                    Assert(Directory.Exists(live), "The snapshots of a running Visual Studio instance were deleted.");
                    Assert(Directory.Exists(unrelated), "An unrelated temporary folder was deleted.");
                }
            }
            finally { DeleteTestDirectory(directory); }
        }

        private static HttpRequestMessage VisualStudioMcpRequest(VisualStudioMcpServer server, string method = "ping")
        {
            var request = new HttpRequestMessage(HttpMethod.Post, server.Endpoint);
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + server.Token);
            request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
            request.Content = new StringContent(new JObject { ["jsonrpc"] = "2.0", ["id"] = 1,
                ["method"] = method }.ToString(), Encoding.UTF8, "application/json");
            return request;
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpHttpRequiresAuthenticationAndValidOrigin()
        {
            var invoked = 0;
            using (var server = new VisualStudioMcpServer((name, args, token) => { invoked++; return McpReadStubAsync(name, args, token); }))
            using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) })
            {
                Assert(server.Endpoint.Host == "127.0.0.1", "MCP bound to a network interface.");
                using (var request = VisualStudioMcpRequest(server, "tools/list"))
                using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                {
                    Assert(response.StatusCode == HttpStatusCode.OK, "Authenticated HTTP MCP failed.");
                    Assert(JObject.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult())["result"]!["tools"] is JArray,
                        "HTTP MCP tool discovery returned invalid content.");
                }
                foreach (var attack in new[] { "missing-token", "bad-token", "origin", "host", "version" })
                {
                    using (var request = VisualStudioMcpRequest(server))
                    {
                        if (attack == "missing-token") request.Headers.Remove("Authorization");
                        if (attack == "bad-token") { request.Headers.Remove("Authorization"); request.Headers.TryAddWithoutValidation("Authorization", "Bearer incorrect"); }
                        if (attack == "origin") request.Headers.TryAddWithoutValidation("Origin", "https://attacker.example");
                        if (attack == "host") request.Headers.Host = "attacker.example:" + server.Endpoint.Port;
                        if (attack == "version") request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", "unsupported");
                        using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                            Assert((int)response.StatusCode == (attack.Contains("token") ? 401 : attack == "version" ? 400 : 403),
                                "HTTP MCP accepted invalid authentication, origin, host, or protocol version: " + attack);
                    }
                }
                Assert(invoked == 0, "A transport check unexpectedly executed an IDE tool.");
                using (var request = VisualStudioMcpRequest(server))
                {
                    request.Method = HttpMethod.Get;
                    request.Content = null;
                    using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                        Assert((int)response.StatusCode == 405, "MCP advertised an unsupported SSE stream.");
                }
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpHttpHandlesNotificationsAndMalformedJson()
        {
            using (var server = new VisualStudioMcpServer(McpReadStubAsync))
            using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) })
            {
                foreach (var body in new[] { "{", "[]", "{\"jsonrpc\":\"2.0\",\"id\":1,\"id\":2,\"method\":\"ping\"}", new string('x', 65537) })
                {
                    using (var request = VisualStudioMcpRequest(server))
                    {
                        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                        using (var reply = client.SendAsync(request).GetAwaiter().GetResult())
                            Assert((int)reply.StatusCode == 400, "MCP accepted malformed or oversized JSON.");
                    }
                }
                using (var request = VisualStudioMcpRequest(server))
                {
                    request.Content = new StringContent("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}", Encoding.UTF8, "application/json");
                    using (var reply = client.SendAsync(request).GetAwaiter().GetResult())
                    {
                        Assert((int)reply.StatusCode == 202, "MCP notifications were not acknowledged.");
                        AssertEqual("", reply.Content.ReadAsStringAsync().GetAwaiter().GetResult(), "MCP notification response had a body.");
                    }
                }
                using (var request = VisualStudioMcpRequest(server))
                {
                    request.Headers.TransferEncodingChunked = true;
                    using (var reply = client.SendAsync(request).GetAwaiter().GetResult())
                        Assert((int)reply.StatusCode == 200, "MCP rejected a chunked HTTP request.");
                }
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpHostsAreIsolatedAndCleanUp()
        {
            var directory = CreateTestDirectory();
            try
            {
                var external = Path.Combine(directory, "external.json");
                File.WriteAllText(external, "{\"mcpServers\":{\"docs\":{\"type\":\"http\",\"url\":\"https://example.com/mcp\"}}}");
                var first = new VisualStudioMcpHost(McpReadStubAsync, directory);
                using (first)
                using (var second = new VisualStudioMcpHost(McpReadStubAsync, directory))
                {
                    var path = first.GetConfigurationPath(external, true);
                    var a = AgentMcpConfiguration.Load(path)["mcpServers"]!;
                    var b = AgentMcpConfiguration.Load(second.GetConfigurationPath(null, true))["mcpServers"]!;
                    Assert(a["docs"] != null, "The integrated MCP server erased an external server.");
                    Assert(a[VisualStudioMcpProtocol.ServerName]!.Value<string>("url") != b[VisualStudioMcpProtocol.ServerName]!.Value<string>("url"),
                        "Two Visual Studio instances share a server endpoint.");
                    Assert(a[VisualStudioMcpProtocol.ServerName]!["headers"]!.Value<string>("Authorization")
                        != b[VisualStudioMcpProtocol.ServerName]!["headers"]!.Value<string>("Authorization"), "Instances share an authentication token.");
                    AssertEqual(path, first.GetConfigurationPath(external, true), "An unchanged configuration was rewritten.");
                    File.WriteAllText(external, "{\"mcpServers\":{\"other\":{\"command\":\"local-server\"}}}");
                    var updatedPath = first.GetConfigurationPath(external, true);
                    Assert(updatedPath != path && AgentMcpConfiguration.Load(updatedPath)["mcpServers"]!["other"] != null,
                        "An updated external configuration was not merged.");
                    Assert(AgentMcpConfiguration.Load(path)["mcpServers"]!["docs"] != null,
                        "Changing settings modified an already-issued connection snapshot.");
                    AssertEqual(external, first.GetConfigurationPath(external, false), "Disabling MCP removed the external configuration.");
                    Assert(!File.Exists(path), "Disabling MCP left its temporary credentials on disk.");
                    Assert(File.Exists(external), "Disabling MCP deleted the user's configuration.");
                    var enabledAgain = first.GetConfigurationPath(null, true);
                    first.Dispose();
                    Assert(!File.Exists(enabledAgain), "MCP shutdown left its credentials on disk.");
                    var rejected = false;
                    try { first.GetConfigurationPath(null, true); } catch (ObjectDisposedException) { rejected = true; }
                    Assert(rejected, "A disposed MCP host restarted its server.");
                }
            }
            finally { DeleteTestDirectory(directory); }
        }

        private static void VisualStudioMcpSettingsPersistWithoutCredentials()
        {
            var directory = CreateTestDirectory();
            try
            {
                var path = Path.Combine(directory, "preferences.json");
                var store = new CppPilotPreferencesStore(path);
                Assert(store.GetVisualStudioMcpEnabled(), "Integrated MCP is not enabled by default.");
                store.SetUiLanguage("fr");
                store.SetVisualStudioMcpEnabled(false);
                var restored = new CppPilotPreferencesStore(path);
                Assert(!restored.GetVisualStudioMcpEnabled(), "The MCP opt-out was not persisted.");
                AssertEqual("fr", restored.GetUiLanguage(), "MCP opt-out erased unrelated preferences.");
                Assert(!File.ReadAllText(path).Contains("Bearer"), "Preferences contain an MCP authentication token.");
                RunOnStaThread(() =>
                {
                    var dialog = new AgentCliSettingsView("", "", Array.Empty<string>(), visualStudioMcpEnabled: false);
                    Assert(dialog.VisualStudioMcpCheckBox.IsChecked == false, "The settings dialog ignored MCP opt-out.");
                });
            }
            finally { DeleteTestDirectory(directory); }
        }

        private static void VisualStudioMcpReservedNameCannotReplaceIntegratedServer()
        {
            var directory = CreateTestDirectory();
            try
            {
                var path = Path.Combine(directory, "collision.json");
                File.WriteAllText(path, "{\"mcpServers\":{\"cpppilot_visualstudio\":{\"command\":\"other-server\"}}}");
                using (var host = new VisualStudioMcpHost(McpReadStubAsync, directory))
                {
                    var error = ExpectMcpArgumentError(() => host.GetConfigurationPath(path, true));
                    Assert(error.Message.Contains("reserved"), "An external server replaced the integrated MCP server.");
                    AssertEqual(path, host.GetConfigurationPath(path, false), "Disabling the integrated server still reserves its name.");
                }
            }
            finally { DeleteTestDirectory(directory); }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpServerStopsListeningOnDispose()
        {
            var server = new VisualStudioMcpServer(McpReadStubAsync);
            var port = server.Endpoint.Port;
            server.Dispose();
            Assert(server.Completion.Wait(TimeSpan.FromSeconds(3)), "The MCP accept loop survived disposal.");
            using (var client = new TcpClient())
            {
                var refused = false;
                try { client.Connect(IPAddress.Loopback, port); } catch (SocketException) { refused = true; }
                Assert(refused, "The MCP port still accepts connections after shutdown.");
            }
        }

        // CppPilot starts Codex and Claude with redirected streams, which makes Windows copy every
        // inheritable handle into them. The listening socket must not be one of them, or a CLI that
        // outlives the server keeps the disabled port open.
        private static void VisualStudioMcpPortClosesWhileChildProcessesRun()
        {
            var server = new VisualStudioMcpServer(McpReadStubAsync);
            var port = server.Endpoint.Port;
            var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 6 127.0.0.1 >nul")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var child = System.Diagnostics.Process.Start(start)!)
            {
                try
                {
                    server.Dispose();
                    Assert(server.Completion.Wait(TimeSpan.FromSeconds(3)), "The MCP accept loop survived disposal.");
                    using (var client = new TcpClient())
                    {
                        var refused = false;
                        try { client.Connect(IPAddress.Loopback, port); } catch (SocketException) { refused = true; }
                        Assert(refused, "A child process inherited the MCP listening socket and kept the port open.");
                    }
                }
                finally
                {
                    if (!child.HasExited) child.Kill();
                }
            }
        }
    }
}
