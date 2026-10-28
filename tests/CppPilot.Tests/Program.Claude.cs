using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void ClaudeJsonEventsProduceResponseAndSession()
        {
            var output = new StringBuilder();
            string? sessionId = null;
            ClaudeCli.ProcessEvent(
                "{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"claude-session\",\"model\":\"sonnet\"}",
                output,
                null,
                ref sessionId);
            ClaudeCli.ProcessEvent(
                "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"result\":\"Claude response\",\"session_id\":\"claude-session\"}",
                output,
                null,
                ref sessionId);
            AssertEqual("claude-session", sessionId ?? string.Empty,
                "Claude's session identifier was not captured.");
            AssertEqual("Claude response", output.ToString(),
                "Claude's final response was not captured.");
        }

        private static void ClaudeToolEventsReportProgress()
        {
            var output = new StringBuilder();
            string? sessionId = null;
            var progress = new List<string>();
            ClaudeCli.ProcessEvent(
                "{\"type\":\"assistant\",\"session_id\":\"tool-session\","
                    + "\"message\":{\"content\":["
                    + "{\"type\":\"tool_use\",\"name\":\"Bash\",\"input\":{\"command\":\"git status --short\\n git diff\"}},"
                    + "{\"type\":\"tool_use\",\"name\":\"Read\",\"input\":{\"file_path\":\"src/code.cpp\"}},"
                    + "{\"type\":\"tool_use\",\"name\":\"Grep\",\"input\":{\"pattern\":\"GetValue\",\"path\":\"src\"}},"
                    + "{\"type\":\"tool_use\",\"name\":\"Write\",\"input\":{\"file_path\":\"src/new.cpp\",\"content\":\"private file contents\"}}]}}",
                output,
                new ImmediateProgress<string>(progress.Add),
                ref sessionId);
            AssertEqual("tool-session", sessionId ?? string.Empty,
                "Claude tool events did not preserve the session identifier.");
            Assert(progress.Any(item => item.Contains("Bash: git status --short git diff")),
                "Claude shell activity did not show the command on one line.");
            Assert(progress.Any(item => item.Contains("Read: src/code.cpp")),
                "Claude file reads did not show their path.");
            Assert(progress.Any(item => item.Contains("Grep: GetValue in src")),
                "Claude searches did not show their pattern and path.");
            Assert(progress.Any(item => item.Contains("Write: src/new.cpp"))
                && progress.All(item => !item.Contains("private file contents")),
                "Claude write activity exposed file contents or hid its path.");
            var longActivity = ClaudeCli.DescribeToolUse(
                Newtonsoft.Json.Linq.JObject.Parse(
                    "{\"name\":\"Bash\",\"input\":{\"command\":\""
                        + new string('x', 300) + "\"}}"));
            Assert(longActivity.Length < 220 && longActivity.EndsWith("..."),
                "Claude command activity was not bounded.");
            AssertEqual(string.Empty, output.ToString(),
                "An intermediate Claude tool event leaked into the final answer.");
        }

        private static void MalformedClaudeEventsAreIgnored()
        {
            var output = new StringBuilder("existing");
            string? sessionId = "existing-session";
            ClaudeCli.ProcessEvent("not-json", output, null, ref sessionId);
            AssertEqual("existing", output.ToString(),
                "Malformed Claude output corrupted an existing response.");
            AssertEqual("existing-session", sessionId ?? string.Empty,
                "Malformed Claude output corrupted the active session.");
        }

        private static void ClaudeOutputIsBounded()
        {
            var output = new StringBuilder();
            string? sessionId = null;
            var oversized = new string('x', ClaudeCli.MaximumOutputCharacters + 100);
            ClaudeCli.ProcessEvent(
                "{\"type\":\"result\",\"is_error\":false,\"result\":"
                    + Newtonsoft.Json.JsonConvert.ToString(oversized) + "}",
                output,
                null,
                ref sessionId);
            AssertEqual(
                ClaudeCli.MaximumOutputCharacters.ToString(),
                output.Length.ToString(),
                "Claude output was not bounded before reaching Visual Studio.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void ClaudeErrorOutputIsBounded()
        {
            var oversized = new string('e', ClaudeCli.MaximumErrorCharacters + 4096);
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(oversized)))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                var captured = ClaudeCli.ReadBoundedAsync(
                        reader,
                        ClaudeCli.MaximumErrorCharacters)
                    .GetAwaiter()
                    .GetResult();
                AssertEqual(
                    ClaudeCli.MaximumErrorCharacters.ToString(),
                    captured.Length.ToString(),
                    "Claude's standard error output was retained without a memory bound.");
            }
        }

        private static void CompatibleClaudeHelpIsAccepted()
        {
            var result = ClaudeCompatibility.Evaluate(
                "-p, --print --input-format text --output-format <format> text json stream-json "
                    + "--resume <session> --model <model> --permission-mode <mode> dontAsk acceptEdits manual "
                    + "--permission-prompts none --permission-prompt-tool stdio --add-dir <path> --no-session-persistence "
                    + "--allowedTools <tools> --disallowedTools <tools>");
            Assert(result.IsSupported,
                "A Claude CLI exposing every required capability was rejected.");
        }

        private static void ClaudeCompatibilityAcceptsCapabilityEquivalentVersions()
        {
            var contract = "-p, --print --input-format text --output-format text json stream-json "
                + "--resume --model --permission-mode dontAsk acceptEdits manual "
                + "--permission-prompts none --permission-prompt-tool stdio --add-dir --no-session-persistence "
                + "--allowed-tools --disallowed-tools";
            foreach (var help in new[]
            {
                contract,
                "Claude Code future\r\n" + contract + " --new-capability"
            })
            {
                Assert(ClaudeCompatibility.Evaluate(help).IsSupported,
                    "A capability-equivalent Claude CLI version was rejected.");
            }

            Assert(!ClaudeCompatibility.Evaluate(
                    contract.Replace(" --permission-prompt-tool stdio", string.Empty))
                    .IsSupported,
                "A Claude version without the host permission tool was accepted.");
        }

        private static void MissingClaudeCapabilitiesAreReported()
        {
            var result = ClaudeCompatibility.Evaluate("--print --output-format json");
            Assert(!result.IsSupported,
                "An incomplete Claude CLI was accepted.");
            Assert(result.MissingCapabilities.Contains("streaming JSON output")
                    && result.MissingCapabilities.Contains("chat resume")
                    && result.MissingCapabilities.Contains("permission modes"),
                "Claude compatibility did not report all missing capabilities.");
        }

        private static void ClaudeCommandFilesUseTheWindowsCommandProcessor()
        {
            var startInfo = ClaudeCli.CreateStartInfo(
                @"C:\Program Files\Claude\claude.cmd",
                "--version");
            AssertEqual(
                Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe",
                startInfo.FileName,
                "Claude .cmd launch did not use the Windows command processor.");
            Assert(startInfo.Arguments.Contains("claude.cmd")
                    && startInfo.Arguments.Contains("--version"),
                "Claude .cmd launch lost its executable or arguments.");
        }

        private static void ClaudeCommandProfilesCoverEveryRequestMode()
        {
            var analysis = ClaudeCli.CreateArguments(
                false,
                null,
                null,
                persistSession: false);
            Assert(analysis.StartsWith(
                        "-p --input-format text --output-format stream-json --verbose",
                        StringComparison.Ordinal)
                    && analysis.Contains("--permission-mode dontAsk")
                    && analysis.Contains("--disallowedTools Edit Write NotebookEdit")
                    && analysis.Contains("--no-session-persistence"),
                "Claude analysis, explanation, warning, crash, or review requests lost their read-only profile.");

            var fix = ClaudeCli.CreateArguments(
                true,
                null,
                null,
                persistSession: false);
            Assert(fix.Contains("--permission-mode acceptEdits")
                    && fix.Contains("--no-session-persistence")
                    && !fix.Contains("--resume"),
                "Claude fix requests lost their ephemeral edit profile.");

            var newChat = ClaudeCli.CreateArguments(
                true,
                "sonnet",
                null,
                persistSession: true,
                additionalDirectories: new[] { @"C:\Images\CppPilot chat" },
                allowCommands: true);
            Assert(newChat.Contains("--permission-mode acceptEdits")
                    && newChat.Contains("--model \"sonnet\"")
                    && newChat.Contains("--add-dir \"C:\\Images\\CppPilot chat\"")
                    && newChat.Contains(" Bash PowerShell")
                    && !newChat.Contains("--resume")
                    && !newChat.Contains("--no-session-persistence"),
                "A new Claude chat lost its persistent edit, command, model, or attachment profile.");

            var resumedChat = ClaudeCli.CreateArguments(
                true,
                "sonnet",
                "session-123",
                persistSession: true,
                allowCommands: true);
            Assert(resumedChat.Contains("--resume \"session-123\"")
                    && resumedChat.Contains("--model \"sonnet\"")
                    && resumedChat.Contains("--permission-prompts none")
                    && resumedChat.Contains(" Bash PowerShell")
                    && !resumedChat.Contains("--no-session-persistence"),
                "A resumed Claude chat lost its session, command, model, or non-interactive permission profile.");

            Assert(!analysis.Contains(" Bash PowerShell")
                    && !fix.Contains(" Bash PowerShell"),
                "An automated Claude workflow unexpectedly gained unrestricted command tools.");
        }

        private static void ClaudeArgumentsEnforceReadOnlyAnalysis()
        {
            var arguments = ClaudeCli.CreateArguments(
                false,
                null,
                null,
                persistSession: false);
            Assert(arguments.Contains("--input-format text")
                    && arguments.Contains("--output-format stream-json")
                    && arguments.Contains("--permission-prompts none")
                    && arguments.Contains("--permission-mode dontAsk"),
                "Claude analysis arguments lost their structured non-interactive mode.");
            Assert(arguments.Contains("--disallowedTools Edit Write NotebookEdit"),
                "Claude analysis no longer denies file-editing tools.");
            Assert(arguments.Contains("Bash(git diff:*)")
                    && arguments.Contains("Bash(git status:*)"),
                "Claude analysis no longer allows read-only Git inspection.");
            Assert(!arguments.Contains("--resume") && !arguments.Contains("--model"),
                "Claude default analysis unexpectedly overrides a model or session.");
            Assert(arguments.Contains("--no-session-persistence"),
                "A one-shot Claude analysis unexpectedly persists a resumable session.");
        }

        private static void ClaudeArgumentsEnableEditsAndResume()
        {
            var arguments = ClaudeCli.CreateArguments(true, "sonnet", "session-123");
            Assert(arguments.Contains("--permission-mode acceptEdits"),
                "Claude fixes do not use the edit permission mode.");
            Assert(arguments.Contains("--permission-prompts none"),
                "Claude's unattended edit mode can still request interactive permission.");
            Assert(arguments.Contains("--model \"sonnet\""),
                "Claude's selected model was not quoted and forwarded.");
            Assert(arguments.Contains("--resume \"session-123\""),
                "Claude's chat session was not quoted and resumed.");
            Assert(!arguments.Contains("--disallowedTools Edit"),
                "Claude fixes still deny their editing tool.");
            Assert(!arguments.Contains("--no-session-persistence"),
                "A resumed Claude chat was incorrectly made ephemeral.");
        }

        private static void ClaudeChatArgumentsExposeAttachmentDirectories()
        {
            var arguments = ClaudeCli.CreateArguments(
                true,
                null,
                null,
                persistSession: true,
                additionalDirectories: new[]
                {
                    @"C:\Users\Test User\AppData\Local\CppPilot\chat-images"
                },
                allowCommands: true);
            Assert(arguments.Contains(
                    "--add-dir \"C:\\Users\\Test User\\AppData\\Local\\CppPilot\\chat-images\"")
                    && arguments.Contains(" Bash PowerShell"),
                "Claude chat did not receive its external attachment directory or command tools.");
        }

        private static void ClaudeDetectionCacheCanBeInvalidated()
        {
            var directory = CreateTestDirectory();
            var first = Path.Combine(directory, "first", "claude.cmd");
            var second = Path.Combine(directory, "second", "claude.cmd");
            Directory.CreateDirectory(Path.GetDirectoryName(first)!);
            Directory.CreateDirectory(Path.GetDirectoryName(second)!);
            File.WriteAllText(first, "@echo off\r\n");
            File.WriteAllText(second, "@echo off\r\n");
            var previous = Environment.GetEnvironmentVariable(
                ClaudeCli.ExecutableEnvironmentVariable,
                EnvironmentVariableTarget.Process);
            try
            {
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    first,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                AssertEqual(first, ClaudeCli.FindInstalledExecutable() ?? string.Empty,
                    "Claude did not prioritize its configured executable.");
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    second,
                    EnvironmentVariableTarget.Process);
                AssertEqual(first, ClaudeCli.FindInstalledExecutable() ?? string.Empty,
                    "Claude installation detection did not use its cache.");
                ClaudeCli.ClearCache();
                AssertEqual(second, ClaudeCli.FindInstalledExecutable() ?? string.Empty,
                    "Claude cache invalidation did not expose the new executable.");
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    previous,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                DeleteTestDirectory(directory);
            }
        }

        private static void ClaudeNativeWindowsInstallIsDetected()
        {
            var directory = CreateTestDirectory();
            try
            {
                var nativeExecutable = Path.Combine(
                    directory,
                    ".local",
                    "bin",
                    "claude.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(nativeExecutable)!);
                File.WriteAllText(nativeExecutable, string.Empty);

                AssertEqual(
                    nativeExecutable,
                    ClaudeCli.FindKnownInstalledExecutable(
                        directory,
                        Path.Combine(directory, "LocalAppData"),
                        Path.Combine(directory, "AppData")) ?? string.Empty,
                    "Claude's native Windows installation was not detected outside PATH.");

                File.Delete(nativeExecutable);
                var wingetExecutable = Path.Combine(
                    directory,
                    "LocalAppData",
                    "Microsoft",
                    "WinGet",
                    "Links",
                    "claude.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(wingetExecutable)!);
                File.WriteAllText(wingetExecutable, string.Empty);
                AssertEqual(
                    wingetExecutable,
                    ClaudeCli.FindKnownInstalledExecutable(
                        directory,
                        Path.Combine(directory, "LocalAppData"),
                        Path.Combine(directory, "AppData")) ?? string.Empty,
                    "Claude's WinGet link was not detected outside Visual Studio's PATH.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void ClaudeInstalledAfterVisualStudioStartedIsDetected()
        {
            var directory = CreateTestDirectory();
            try
            {
                var processDirectory = Path.Combine(directory, "process");
                var npmDirectory = Path.Combine(directory, "npm");
                Directory.CreateDirectory(processDirectory);
                Directory.CreateDirectory(npmDirectory);
                var executable = Path.Combine(npmDirectory, "claude.cmd");
                File.WriteAllText(executable, "@echo off\r\n");

                var path = ClaudeCli.MergePaths(
                    processDirectory,
                    npmDirectory + Path.PathSeparator + processDirectory + "\\",
                    null);
                AssertEqual(processDirectory + Path.PathSeparator + npmDirectory, path,
                    "The user and machine PATH were not added once after Visual Studio's PATH.");
                AssertEqual(executable, ClaudeCli.FindOnPath(path) ?? string.Empty,
                    "A Claude installed on the user PATH after Visual Studio started was not detected.");
                AssertEqual(string.Empty, ClaudeCli.FindOnPath(processDirectory) ?? string.Empty,
                    "Claude was detected in a folder that does not contain it.");
                Assert(ClaudeCli.CreateStartInfo(executable, "--version").EnvironmentVariables["PATH"]
                        == ClaudeCli.CurrentPath,
                    "Claude did not start with the user and machine PATH, which show Node.js for claude.cmd.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void ClaudeAuthenticationErrorsAreActionable()
        {
            var message = ClaudeCli.CreateActionableError("Error: not logged in");
            Assert(message.Contains("Run claude in a terminal"),
                "Claude authentication failures did not include sign-in guidance.");
            AssertEqual("ordinary failure", ClaudeCli.CreateActionableError("ordinary failure"),
                "A non-authentication Claude error was rewritten unexpectedly.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void ClaudeCommandFileExecutesAndResumesAJsonSession()
        {
            var directory = Path.Combine(CreateTestDirectory(), "Claude CLI Test");
            Directory.CreateDirectory(directory);
            var executable = Path.Combine(directory, "claude.cmd");
            var previous = Environment.GetEnvironmentVariable(
                ClaudeCli.ExecutableEnvironmentVariable,
                EnvironmentVariableTarget.Process);
            try
            {
                File.WriteAllText(
                    executable,
                    "@echo off\r\n"
                        + "if \"%~1\"==\"--help\" (\r\n"
                        + "  echo --print --input-format text --output-format text json stream-json --resume --model --permission-mode dontAsk acceptEdits manual --permission-prompts none --permission-prompt-tool stdio --add-dir --no-session-persistence --allowedTools --disallowedTools\r\n"
                        + "  exit /b 0\r\n"
                        + ")\r\n"
                        + "set /p CPPPILOT_PROMPT=\r\n"
                        + "echo {\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"fake-session\",\"model\":\"sonnet\"}\r\n"
                        + "echo {\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"result\":\"fake response\",\"session_id\":\"fake-session\"}\r\n");
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    executable,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                var turn = ClaudeCli.ExecuteAsync(
                        "test prompt",
                        allowEdits: false,
                        "empty",
                        directory,
                        model: null,
                        sessionId: "previous-session",
                        progress: null,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                AssertEqual("fake response", turn.Response,
                    "Claude stream-json output was not returned by the process integration.");
                AssertEqual("fake-session", turn.SessionId,
                    "Claude's resumed process session was not captured.");
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    previous,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                DeleteTestDirectoryWithRetry(Path.GetDirectoryName(directory)!);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void ClaudeHostPermissionRoundTripExecutes()
        {
            var directory = Path.Combine(CreateTestDirectory(), "Claude Permission Test");
            Directory.CreateDirectory(directory);
            var executable = Path.Combine(directory, "claude.cmd");
            var previous = Environment.GetEnvironmentVariable(
                ClaudeCli.ExecutableEnvironmentVariable,
                EnvironmentVariableTarget.Process);
            var observed = new List<AgentPermissionRequest>();
            var handlerCalls = 0;
            try
            {
                File.WriteAllText(
                    executable,
                    "@echo off\r\n"
                        + "if \"%~1\"==\"--help\" (\r\n"
                        + "  echo --print --input-format text --output-format text json stream-json --resume --model --permission-mode dontAsk acceptEdits manual --permission-prompts none --permission-prompt-tool stdio --add-dir --no-session-persistence --allowedTools --disallowedTools\r\n"
                        + "  exit /b 0\r\n"
                        + ")\r\n"
                        + "set /p CPPPILOT_INITIALIZE=\r\n"
                        + "echo {\"type\":\"control_response\",\"response\":{\"subtype\":\"success\",\"request_id\":\"cpppilot-initialize\",\"response\":{}}}\r\n"
                        + "set /p CPPPILOT_PROMPT=\r\n"
                        + "echo {\"type\":\"control_request\",\"request_id\":\"permission-1\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"PowerShell\",\"description\":\"inspect changes\",\"input\":{\"command\":\"git status --short\"}}}\r\n"
                        + "set /p CPPPILOT_PERMISSION=\r\n"
                        + "echo {\"type\":\"control_request\",\"request_id\":\"permission-2\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"PowerShell\",\"description\":\"inspect commit\",\"input\":{\"command\":\"git show --stat HEAD\"}}}\r\n"
                        + "set /p CPPPILOT_PERMISSION_SECOND=\r\n"
                        + "echo {\"type\":\"control_request\",\"request_id\":\"permission-3\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"Read\",\"description\":\"read first\",\"input\":{\"file_path\":\"src/first.cpp\"}}}\r\n"
                        + "set /p CPPPILOT_PERMISSION_THIRD=\r\n"
                        + "echo {\"type\":\"control_request\",\"request_id\":\"permission-4\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"Read\",\"description\":\"read second\",\"input\":{\"file_path\":\"src/second.cpp\"}}}\r\n"
                        + "set /p CPPPILOT_PERMISSION_FOURTH=\r\n"
                        + "echo {\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"result\":\"permission round trip complete\",\"session_id\":\"permission-session\"}\r\n");
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    executable,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                var turn = ClaudeCli.ExecuteAsync(
                        "inspect",
                        allowEdits: true,
                        "empty",
                        directory,
                        model: null,
                        sessionId: null,
                        progress: null,
                        CancellationToken.None,
                        permissionRequested: (request, _) =>
                        {
                            handlerCalls++;
                            observed.Add(request);
                            return Task.FromResult(AgentPermissionDecision.AllowForOperation);
                        })
                    .GetAwaiter()
                    .GetResult();
                AssertEqual("permission round trip complete", turn.Response,
                    "Claude did not continue after the host permission response.");
                AssertEqual("2", handlerCalls.ToString(),
                    "Claude did not reuse permissions separately for PowerShell and Read.");
                Assert(observed.Count == 2
                        && observed[0].Provider == "Claude"
                        && observed[0].Details.Contains("git status")
                        && observed[0].Summary == "git status --short"
                        && observed[0].WorkingDirectory == directory
                        && observed[0].Reason == "inspect changes"
                        && observed[1].Action == "use Read"
                        && observed[1].Summary == "src/first.cpp"
                        && observed[1].Reason == "read first",
                    "Claude's host permission request lost protocol context.");
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    previous,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                DeleteTestDirectoryWithRetry(Path.GetDirectoryName(directory)!);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void ClaudePermissionHandlerFailureTerminatesPromptly()
        {
            var directory = Path.Combine(CreateTestDirectory(), "Claude Handler Failure Test");
            Directory.CreateDirectory(directory);
            var executable = Path.Combine(directory, "claude.cmd");
            var previous = Environment.GetEnvironmentVariable(
                ClaudeCli.ExecutableEnvironmentVariable,
                EnvironmentVariableTarget.Process);
            try
            {
                File.WriteAllText(
                    executable,
                    "@echo off\r\n"
                        + "if \"%~1\"==\"--help\" (\r\n"
                        + "  echo --print --input-format text --output-format text json stream-json --resume --model --permission-mode dontAsk acceptEdits manual --permission-prompts none --permission-prompt-tool stdio --add-dir --no-session-persistence --allowedTools --disallowedTools\r\n"
                        + "  exit /b 0\r\n"
                        + ")\r\n"
                        + "set /p CPPPILOT_INITIALIZE=\r\n"
                        + "echo {\"type\":\"control_response\",\"response\":{\"subtype\":\"success\",\"request_id\":\"cpppilot-initialize\",\"response\":{}}}\r\n"
                        + "set /p CPPPILOT_PROMPT=\r\n"
                        + "echo {\"type\":\"control_request\",\"request_id\":\"permission-failure\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"PowerShell\",\"input\":{\"command\":\"Get-Process\"}}}\r\n"
                        + "set /p CPPPILOT_PERMISSION=\r\n");
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    executable,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    ClaudeCli.ExecuteAsync(
                            "inspect",
                            allowEdits: true,
                            "empty",
                            directory,
                            model: null,
                            sessionId: null,
                            progress: null,
                            CancellationToken.None,
                            permissionRequested: (_, __) =>
                                Task.FromException<AgentPermissionDecision>(
                                    new InvalidOperationException("permission UI failed")))
                        .GetAwaiter()
                        .GetResult();
                    throw new InvalidOperationException(
                        "A failed permission handler left Claude running.");
                }
                catch (InvalidOperationException exception)
                {
                    Assert(exception.Message.Contains("permission UI failed"),
                        "Claude hid the permission-handler failure.");
                }
                finally
                {
                    stopwatch.Stop();
                }
                Assert(stopwatch.Elapsed < TimeSpan.FromSeconds(5),
                    "Claude remained blocked after its permission handler failed.");
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    previous,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                DeleteTestDirectoryWithRetry(Path.GetDirectoryName(directory)!);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void MalformedClaudePermissionProtocolIsActionable()
        {
            var directory = Path.Combine(CreateTestDirectory(), "Claude Protocol Test");
            Directory.CreateDirectory(directory);
            var executable = Path.Combine(directory, "claude.cmd");
            var previous = Environment.GetEnvironmentVariable(
                ClaudeCli.ExecutableEnvironmentVariable,
                EnvironmentVariableTarget.Process);
            try
            {
                File.WriteAllText(
                    executable,
                    "@echo off\r\n"
                        + "if \"%~1\"==\"--help\" (\r\n"
                        + "  echo --print --input-format text --output-format text json stream-json --resume --model --permission-mode dontAsk acceptEdits manual --permission-prompts none --permission-prompt-tool stdio --add-dir --no-session-persistence --allowedTools --disallowedTools\r\n"
                        + "  exit /b 0\r\n"
                        + ")\r\n"
                        + "set /p CPPPILOT_INITIALIZE=\r\n"
                        + "echo {\"type\":\"control_response\",\"response\":{\"subtype\":\"success\",\"request_id\":\"cpppilot-initialize\",\"response\":{}}}\r\n"
                        + "set /p CPPPILOT_PROMPT=\r\n"
                        + "echo {\"type\":\"control_request\",\"request\":{\"subtype\":\"can_use_tool\",\"tool_name\":\"PowerShell\"}}\r\n");
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    executable,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                try
                {
                    ClaudeCli.ExecuteAsync(
                            "inspect",
                            allowEdits: true,
                            "empty",
                            directory,
                            model: null,
                            sessionId: null,
                            progress: null,
                            CancellationToken.None,
                            permissionRequested: (_, __) =>
                                Task.FromResult(AgentPermissionDecision.AllowOnce))
                        .GetAwaiter()
                        .GetResult();
                    throw new InvalidOperationException(
                        "A malformed Claude permission request was accepted.");
                }
                catch (InvalidOperationException exception)
                {
                    Assert(exception.Message.Contains("Update Claude Code and CppPilot"),
                        "A Claude protocol mismatch did not provide update guidance.");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable,
                    previous,
                    EnvironmentVariableTarget.Process);
                ClaudeCli.ClearCache();
                DeleteTestDirectoryWithRetry(Path.GetDirectoryName(directory)!);
            }
        }

        private static void DeleteTestDirectoryWithRetry(string path)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    Directory.Delete(path, true);
                    return;
                }
                catch (Exception exception) when (
                    attempt < 9
                    && (exception is IOException
                        || exception is UnauthorizedAccessException))
                {
                    Thread.Sleep(100);
                }
            }
        }
    }
}
