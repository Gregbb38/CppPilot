using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void ClaudePermissionRequestsUseHostControl()
        {
            var arguments = ClaudeCli.CreateArguments(
                allowEdits: true,
                model: "sonnet",
                sessionId: null,
                persistSession: true,
                additionalDirectories: null,
                allowCommands: true,
                requestPermissions: true);
            Assert(arguments.Contains("--input-format stream-json")
                    && arguments.Contains("--permission-prompt-tool stdio")
                    && arguments.Contains("--permission-mode manual"),
                "Claude host-reviewed permissions lost their bidirectional control protocol.");
            Assert(!arguments.Contains(" Bash PowerShell"),
                "Claude host-reviewed permissions still pre-approved unrestricted command tools.");

            var initialize = ClaudeCli.CreateInitializeRequest();
            AssertEqual("control_request", initialize.Value<string>("type") ?? string.Empty,
                "Claude's SDK initialization lost its control request envelope.");
            AssertEqual("initialize",
                initialize["request"]?.Value<string>("subtype") ?? string.Empty,
                "Claude's SDK permission channel is not initialized before the prompt.");

            var readOnly = ClaudeCli.CreateArguments(
                allowEdits: false,
                model: null,
                sessionId: null,
                persistSession: false,
                requestPermissions: true);
            Assert(readOnly.Contains("--permission-mode manual")
                    && readOnly.Contains("--disallowedTools Edit Write NotebookEdit"),
                "Claude read-only requests cannot ask for commands while keeping edits denied.");
        }

        private static void ClaudePermissionScopeIsExact()
        {
            var first = ClaudeCli.CreatePermissionOperationKey(
                "PowerShell",
                Newtonsoft.Json.Linq.JObject.Parse("{\"command\":\"Get-Process\"}"));
            var same = ClaudeCli.CreatePermissionOperationKey(
                "PowerShell",
                Newtonsoft.Json.Linq.JObject.Parse("{\"command\":\"Get-Process\"}"));
            var different = ClaudeCli.CreatePermissionOperationKey(
                "PowerShell",
                Newtonsoft.Json.Linq.JObject.Parse("{\"command\":\"Remove-Item file.txt\"}"));
            AssertEqual(first, same,
                "An identical Claude permission request changed scope.");
            Assert(!string.Equals(first, different, StringComparison.Ordinal),
                "Different PowerShell commands shared one Claude permission scope.");

            var allowed = ClaudeCli.CreatePermissionResponse(
                "request-1",
                Newtonsoft.Json.Linq.JObject.Parse("{\"command\":\"Get-Process\"}"),
                AgentPermissionDecision.AllowForOperation);
            var denied = ClaudeCli.CreatePermissionResponse(
                "request-2",
                Newtonsoft.Json.Linq.JObject.Parse("{\"command\":\"Remove-Item file.txt\"}"),
                AgentPermissionDecision.Deny);
            AssertEqual("allow",
                allowed["response"]?["response"]?.Value<string>("behavior") ?? string.Empty,
                "Claude did not receive an allow control response.");
            AssertEqual("deny",
                denied["response"]?["response"]?.Value<string>("behavior") ?? string.Empty,
                "Claude did not receive a deny control response.");
        }

        private static void ReadOnlyGitPermissionsAreGroupedSafely()
        {
            var first = "git show HEAD -- Applications/SoftwareSuite/CommonTools.cpp; "
                + "git status --porcelain --ignored=no -uall | Select-Object -First 30";
            var second = "git diff --cached --stat; git log -1 --oneline";
            Assert(AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", first, out var firstScope, out var displayName),
                "A compound read-only Git inspection was not recognized.");
            Assert(AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", second, out var secondScope, out _),
                "A second read-only Git inspection was not recognized.");
            AssertEqual(firstScope, secondScope,
                "Read-only Git inspections did not share one safe permission scope.");
            AssertEqual("read-only project inspection", displayName,
                "The read-only Git permission has the wrong display name.");
            Assert(!AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", "git reset --hard", out _, out _),
                "A mutating Git command received the read-only Git scope.");
            Assert(!AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", "git diff; Remove-Item source.cpp", out _, out _),
                "A read-only Git command hid an additional mutating command.");
            Assert(!AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", "git diff > changes.txt", out _, out _),
                "A Git command with output redirection received the reusable scope.");
            Assert(!AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", "git diff --output=changes.txt", out _, out _),
                "A Git command writing an output file received the reusable scope.");
            Assert(!AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", "git diff --ext-diff", out _, out _),
                "A Git command capable of running an external diff received the reusable scope.");
            Assert(!AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", "git status && Remove-Item source.cpp", out _, out _),
                "A chained shell command received the read-only Git scope.");
            Assert(!AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", "git branch -D feature", out _, out _),
                "A branch deletion received the read-only Git scope.");
            Assert(!AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Claude", "git status; 'unterminated", out _, out _),
                "An unterminated command received the read-only Git scope.");

            CppPilotLocalizer.Configure(1033);
            var request = new AgentPermissionRequest(
                "Claude", "use PowerShell", first, "exact", @"C:\repo",
                persistentScopeKey: firstScope,
                persistentScopeDisplay: displayName);
            AssertEqual(
                "Always allow read-only project inspection when working in this repository",
                CppPilotCommands.CreatePersistentPermissionLabel(
                    request, isGitRepositoryScope: true),
                "The reusable Git permission label describes the wrong scope.");
        }

        private static void ShellToolPermissionScopesAreGeneric()
        {
            Assert(AgentPermissionScope.TryCreateShellToolScope(
                    "Claude", "PowerShell", out var firstPowerShell, out var powerShellDisplay),
                "Claude PowerShell did not receive a reusable tool scope.");
            Assert(AgentPermissionScope.TryCreateShellToolScope(
                    "Claude", "powershell", out var secondPowerShell, out _),
                "PowerShell tool matching became case-sensitive.");
            AssertEqual(firstPowerShell, secondPowerShell,
                "PowerShell requests do not share one generic tool scope.");
            AssertEqual("PowerShell commands", powerShellDisplay,
                "The PowerShell permission has the wrong display name.");
            Assert(AgentPermissionScope.TryCreateShellToolScope(
                    "Claude", "Bash", out var bashScope, out var bashDisplay),
                "Claude Bash did not receive a reusable tool scope.");
            Assert(!string.Equals(firstPowerShell, bashScope, StringComparison.Ordinal),
                "PowerShell and Bash unexpectedly share one permission.");
            AssertEqual("Bash commands", bashDisplay,
                "The Bash permission has the wrong display name.");
            Assert(!AgentPermissionScope.TryCreateShellToolScope(
                    "Claude", "Edit", out _, out _),
                "A non-shell Claude tool received a shell permission.");
            Assert(AgentPermissionScope.TryCreateShellToolScope(
                    "Codex", "PowerShell", out var codexScope, out _)
                    && !string.Equals(firstPowerShell, codexScope, StringComparison.Ordinal),
                "Claude and Codex shared a generic shell permission.");
            Assert(AgentPermissionScope.TryCreateNamedToolScope(
                    "Claude", "Read", out var firstRead, out var readDisplay),
                "Claude Read did not receive a reusable named-tool scope.");
            Assert(AgentPermissionScope.TryCreateNamedToolScope(
                    "Claude", "read", out var secondRead, out _),
                "Named-tool matching became case-sensitive.");
            AssertEqual(firstRead, secondRead,
                "Calls to the same named tool did not share one scope.");
            AssertEqual("Read", readDisplay,
                "The named-tool permission has the wrong display name.");
            Assert(AgentPermissionScope.TryCreateNamedToolScope(
                    "Claude", "Glob", out var globScope, out _)
                    && !string.Equals(firstRead, globScope, StringComparison.Ordinal),
                "Different Claude tools unexpectedly share one permission.");
            Assert(!AgentPermissionScope.TryCreateNamedToolScope(
                    "Claude", "Edit", out _, out _)
                    && !AgentPermissionScope.TryCreateNamedToolScope(
                        "Claude", "PowerShell", out _, out _),
                "A specially scoped tool fell back to the generic named-tool scope.");
            Assert(!AgentPermissionScope.TryCreateNamedToolScope(
                    "Claude", "unsafe tool; Remove-Item", out _, out _),
                "An invalid tool name received a reusable permission scope.");

            CppPilotLocalizer.Configure(1033);
            var request = new AgentPermissionRequest(
                "Claude", "use PowerShell", "Remove-Item file.txt", "exact", @"C:\repo",
                persistentScopeKey: firstPowerShell,
                persistentScopeDisplay: powerShellDisplay);
            AssertEqual(
                "Always allow PowerShell commands when working in this repository",
                CppPilotCommands.CreatePersistentPermissionLabel(
                    request, isGitRepositoryScope: true),
                "The generic PowerShell permission label hides its broad scope.");
            var readRequest = new AgentPermissionRequest(
                "Claude", "use Read", "first.cpp", "exact", @"C:\repo",
                persistentScopeKey: firstRead,
                persistentScopeDisplay: readDisplay);
            AssertEqual(
                "Always allow Read when working in this repository",
                CppPilotCommands.CreatePersistentPermissionLabel(
                    readRequest, isGitRepositoryScope: true),
                "The named-tool permission label describes the wrong scope.");
        }

        private static void ProjectFilePermissionsAreGroupedSafely()
        {
            var directory = CreateTestDirectory();
            var repository = Path.Combine(directory, "repo");
            var source = Path.Combine(repository, "src");
            Directory.CreateDirectory(Path.Combine(repository, ".git"));
            Directory.CreateDirectory(source);
            try
            {
                var listingCommand = "Get-ChildItem EchoDataPatch3.diff,drawOverlay.diff,"
                    + "patch-08.diff,patch.diff,presetConverter.diff,"
                    + "Patches\\SetAlphaBitmapFreeze\\* | "
                    + "Select-Object Name,Length,LastWriteTime";
                Assert(AgentPermissionScope.TryCreateReadOnlyProjectFileScope(
                        "Claude", listingCommand, source,
                        out var listingScope, out var listingDisplay),
                    "The reported Get-ChildItem metadata request was not recognized.");
                Assert(AgentPermissionScope.TryCreateReadOnlyGitScope(
                        "Claude", "git status --short",
                        out var gitScope, out _),
                    "The comparison Git inspection was not recognized.");
                AssertEqual(gitScope, listingScope,
                    "Safe Git and project-file inspections did not share one scope.");
                AssertEqual("read-only project inspection", listingDisplay,
                    "The project-file inspection has the wrong display name.");
                Assert(AgentPermissionScope.TryCreateReadOnlyProjectFileScope(
                        "Claude", "Get-ChildItem Patches -Recurse | Select-Object FullName",
                        source, out _, out _),
                    "A recursive listing inside the repository was not recognized.");
                Assert(!AgentPermissionScope.TryCreateReadOnlyProjectFileScope(
                        "Claude", "Get-ChildItem ..\\..\\outside\\*",
                        source, out _, out _),
                    "A listing outside the repository received the reusable scope.");
                Assert(!AgentPermissionScope.TryCreateReadOnlyProjectFileScope(
                        "Claude", "Get-ChildItem HKLM:\\Software",
                        source, out _, out _),
                    "A PowerShell provider listing received the project scope.");
                Assert(!AgentPermissionScope.TryCreateReadOnlyProjectFileScope(
                        "Claude", "Get-ChildItem .; Remove-Item first.cpp",
                        source, out _, out _),
                    "A mutating command was hidden behind a safe project listing.");

                Assert(AgentPermissionScope.TryCreateProjectFileScope(
                        "Claude", "Edit", Path.Combine(source, "first.cpp"), source,
                        out var editScope, out var displayName),
                    "A Claude edit inside the repository did not receive a project scope.");
                Assert(AgentPermissionScope.TryCreateProjectFileScope(
                        "Claude", "Write", Path.Combine(source, "second.cpp"), source,
                        out var writeScope, out _),
                    "A Claude write inside the repository did not receive a project scope.");
                AssertEqual(editScope, writeScope,
                    "Claude Edit and Write did not share the project file-change scope.");
                AssertEqual("file changes", displayName,
                    "The file-change permission has the wrong display name.");
                Assert(!AgentPermissionScope.TryCreateProjectFileScope(
                        "Claude", "Edit", Path.Combine(directory, "outside.cpp"), source,
                        out _, out _),
                    "A file edit outside the repository received the project scope.");
                Assert(!AgentPermissionScope.TryCreateProjectFileScope(
                        "Claude", "PowerShell", Path.Combine(source, "first.cpp"), source,
                        out _, out _),
                    "A command tool was mistaken for a file-change tool.");
                Assert(!AgentPermissionScope.TryCreateProjectFileScope(
                        "Claude", "Edit", string.Empty, source, out _, out _),
                    "A malformed file edit received the project scope.");

                var store = new CppPilotPreferencesStore(
                    Path.Combine(directory, "preferences.json"));
                store.RememberAgentPermission(new AgentPermissionRequest(
                    "Claude", "use Edit", "first", "exact:first", source,
                    persistentScopeKey: editScope,
                    persistentScopeDisplay: displayName));
                Assert(store.IsAgentPermissionGranted(new AgentPermissionRequest(
                        "Claude", "use Write", "second", "exact:second", source,
                        persistentScopeKey: writeScope,
                        persistentScopeDisplay: displayName)),
                    "A remembered project file-change permission was not reused.");
                Assert(!store.IsAgentPermissionGranted(new AgentPermissionRequest(
                        "Codex", "change files", "second", "exact:second", source,
                        persistentScopeKey: "Codex:project-files",
                        persistentScopeDisplay: displayName)),
                    "Claude's project file permission leaked to Codex.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void AgentPermissionChoicesAreStable()
        {
            AssertEqual(
                AgentPermissionDecision.AllowOnce.ToString(),
                AgentPermissionInfoBar.ResolveAction(
                    "Allow once",
                    "Allow once",
                    "Allow for this operation",
                    "Always allow for this project",
                    "Deny").ToString(),
                "The one-time permission action was not recognized.");
            AssertEqual(
                AgentPermissionDecision.AllowForOperation.ToString(),
                AgentPermissionInfoBar.ResolveAction(
                    "Allow for this operation",
                    "Allow once",
                    "Allow for this operation",
                    "Always allow for this project",
                    "Deny").ToString(),
                "The operation-scoped permission action was not recognized.");
            AssertEqual(
                AgentPermissionDecision.AlwaysAllowForProject.ToString(),
                AgentPermissionInfoBar.ResolveAction(
                    "Always allow for this project",
                    "Allow once",
                    "Allow for this operation",
                    "Always allow for this project",
                    "Deny").ToString(),
                "The persistent project permission action was not recognized.");
            AssertEqual(
                AgentPermissionDecision.Deny.ToString(),
                AgentPermissionInfoBar.ResolveAction(
                    "unexpected",
                    "Allow once",
                    "Allow for this operation",
                    "Always allow for this project",
                    "Deny").ToString(),
                "An unknown permission action did not fail closed.");
        }

        private static void PersistentAgentPermissionsAreExactAndProjectScoped()
        {
            var directory = CreateTestDirectory();
            var repository = Path.Combine(directory, "repo");
            var nested = Path.Combine(repository, "src", "feature");
            var otherProject = Path.Combine(directory, "other");
            Directory.CreateDirectory(Path.Combine(repository, ".git"));
            Directory.CreateDirectory(nested);
            Directory.CreateDirectory(otherProject);
            try
            {
                var store = new CppPilotPreferencesStore(
                    Path.Combine(directory, "preferences.json"));
                var request = new AgentPermissionRequest(
                    "Claude",
                    "use PowerShell",
                    "{\"command\":\"Get-Process\"}",
                    "Claude:PowerShell:Get-Process",
                    nested,
                    summary: "Get-Process");
                store.RememberAgentPermission(request);

                Assert(store.IsAgentPermissionGranted(request),
                    "An exact persistent permission was not restored.");
                Assert(!File.ReadAllText(Path.Combine(directory, "preferences.json"))
                        .Contains("Get-Process"),
                    "A persistent permission stored the raw command instead of its fingerprint.");
                AssertEqual(repository,
                    store.GetPersistentPermissions().Single().ProjectPath,
                    "A persistent permission was not scoped to the Git project root.");
                Assert(CppPilotPreferencesStore.IsPermissionScopeGitRepository(nested),
                    "A Git repository permission scope was presented as a plain folder.");
                Assert(!CppPilotPreferencesStore.IsPermissionScopeGitRepository(otherProject),
                    "A plain dump folder was presented as a Git repository.");
                Assert(!store.IsAgentPermissionGranted(new AgentPermissionRequest(
                        "Claude", "use PowerShell", request.Details,
                        "Claude:PowerShell:Get-Service", nested)),
                    "A different exact request reused a persistent permission.");
                Assert(!store.IsAgentPermissionGranted(new AgentPermissionRequest(
                        "Codex", "run a command", request.Details,
                        request.OperationKey, nested)),
                    "Claude and Codex shared a persistent permission.");
                Assert(!store.IsAgentPermissionGranted(new AgentPermissionRequest(
                        "Claude", "use PowerShell", request.Details,
                        request.OperationKey, otherProject)),
                    "A persistent permission escaped its project.");

                var grant = store.GetPersistentPermissions().Single();
                store.RevokeAgentPermission(grant);
                Assert(!store.IsAgentPermissionGranted(request),
                    "Revoking a persistent permission did not take effect.");
                store.RememberAgentPermission(request);
                store.ClearAgentPermissions();
                AssertEqual("0", store.GetPersistentPermissions().Count.ToString(),
                    "Revoking every persistent permission did not clear the store.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ExecutablePermissionScopesIgnoreArguments()
        {
            const string executable = @"C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe";
            Assert(AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "& '" + executable + "' -z first.dmp -c \".ecxr; !analyze -v; q\"",
                    out var firstScope,
                    out var displayName),
                "CppPilot could not identify a quoted debugger executable.");
            Assert(AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "& '" + executable + "' -z second.dmp -c \"kp; q\"",
                    out var secondScope,
                    out _),
                "CppPilot could not identify the same executable with different arguments.");
            AssertEqual(firstScope, secondScope,
                "Executable permission scope still depends on command arguments.");
            AssertEqual("cdb.exe", displayName,
                "The persistent permission does not show the executable name.");
            var dumpScript = "$d='C:\\dumps'; & '" + executable
                + "' -z \"$d\\PbpApp1.DMP\" -y \"srv*C:\\symcache*https://msdl.microsoft.com/download/symbols\""
                + " -c \".ecxr; !analyze -v; q\" 2>&1 | Select-Object -First 120";
            Assert(AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    dumpScript,
                    out var dumpScriptScope,
                    out var dumpScriptDisplayName),
                "CppPilot could not identify cdb.exe inside the generated dump-analysis script.");
            var secondDumpScript = "$d='C:\\other'; & '" + executable
                + "' -z \"$d\\other.DMP\" -c \"kp; q\" 2>&1 | Select-Object -First 40";
            Assert(AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    secondDumpScript,
                    out var secondDumpScriptScope,
                    out _),
                "CppPilot could not identify a second safe dump-analysis script.");
            AssertEqual(dumpScriptScope, secondDumpScriptScope,
                "A safe dump script's permission scope still depends on executable arguments.");
            Assert(!string.Equals(firstScope, dumpScriptScope, StringComparison.Ordinal),
                "A compound dump script was confused with a direct executable invocation.");
            AssertEqual("cdb.exe", dumpScriptDisplayName,
                "The generated dump-analysis script shows the wrong executable name.");
            var variableDumpScript = "$cdb = '" + executable
                + "'; $d = 'C:\\dumps'; foreach ($f in @('PbpApp.DMP','PbpApp (4).DMP')) {"
                + " & $cdb -z \"$d\\$f\" -y \"srv*C:\\symcache*https://msdl.microsoft.com/download/symbols\""
                + " -c \".ecxr; !analyze -v; q\" 2>&1 | Select-String 'NotMatched' }";
            Assert(AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    variableDumpScript,
                    out var variableDumpScope,
                    out var variableDumpDisplayName),
                "CppPilot could not resolve a literal executable assigned to a PowerShell variable.");
            var secondVariableDumpScript = "$cdb = '" + executable
                + "'; $d = 'C:\\other'; foreach ($f in @('other.DMP')) {"
                + " & $cdb -z \"$d\\$f\" -c \"kp; q\" 2>&1 | Select-String 'ERROR' }";
            Assert(AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    secondVariableDumpScript,
                    out var secondVariableDumpScope,
                    out _),
                "CppPilot could not resolve a second safe variable-based invocation.");
            AssertEqual(variableDumpScope, secondVariableDumpScope,
                "A safe variable-based script's scope still depends on executable arguments.");
            AssertEqual("cdb.exe", variableDumpDisplayName,
                "A PowerShell variable invocation shows the wrong executable name.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "$cdb = Get-DebuggerPath; & $cdb -z dump.dmp",
                    out _,
                    out _),
                "A dynamically assigned executable variable was granted a persistent scope.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "$cdb = '" + executable + "'; $cdb = Get-DebuggerPath; & $cdb -z dump.dmp",
                    out _,
                    out _),
                "A reassigned executable variable was granted a persistent scope.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "& '" + executable + "' -z dump.dmp; Remove-Item -Recurse C:\\work",
                    out _,
                    out _),
                "An executable permission could authorize an additional mutating cmdlet.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "& '" + executable + "' -z dump.dmp; Start-Process evil.exe",
                    out _,
                    out _),
                "An executable permission could authorize a process launched by a cmdlet.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "& '" + executable + "' -z $(Remove-Item C:\\work)",
                    out _,
                    out _),
                "An executable permission could authorize a dynamic command substitution.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "$x = Remove-Item C:\\work; & '" + executable + "' -z dump.dmp",
                    out _,
                    out _),
                "An executable permission could authorize a command in an assignment.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "$env:PATH = 'C:\\untrusted'; & '" + executable + "' -z dump.dmp",
                    out _,
                    out _),
                "An executable permission could authorize an environment mutation.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "& '" + executable + "' -z dump.dmp > analysis.txt",
                    out _,
                    out _),
                "An executable permission could authorize an untracked output redirection.");
            CppPilotLocalizer.Configure(1033);
            var executableRequest = new AgentPermissionRequest(
                "Claude", "use PowerShell", "details", "exact", @"C:\dumps",
                persistentScopeKey: firstScope,
                persistentScopeDisplay: displayName);
            AssertEqual(
                "Always allow cdb.exe when working in this folder",
                CppPilotCommands.CreatePersistentPermissionLabel(
                    executableRequest,
                    isGitRepositoryScope: false),
                "The executable-wide permission label describes the wrong scope.");
            var exactRequest = new AgentPermissionRequest(
                "Claude", "use PowerShell", "details", "exact", @"C:\dumps");
            AssertEqual(
                "Remember this exact request in this working folder",
                CppPilotCommands.CreatePersistentPermissionLabel(
                    exactRequest,
                    isGitRepositoryScope: false),
                "The exact-request fallback is presented as executable-wide permission.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "& '" + executable + "' -z dump.dmp; & 'C:\\Windows\\System32\\whoami.exe'",
                    out _,
                    out _),
                "A command invoking multiple executables was granted a single-executable permission.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "Get-ChildItem '" + executable + "'; Get-Command cdb,windbg -ErrorAction SilentlyContinue",
                    out _,
                    out _),
                "A command that only mentions cdb.exe was mistaken for a cdb.exe invocation.");
            Assert(!AgentPermissionScope.TryCreateExecutableScope(
                    "Claude",
                    "Get-Content dump.txt",
                    out _,
                    out _),
                "A PowerShell cmdlet was mistaken for an executable-wide permission.");

            var directory = CreateTestDirectory();
            try
            {
                var store = new CppPilotPreferencesStore(
                    Path.Combine(directory, "preferences.json"));
                store.RememberAgentPermission(new AgentPermissionRequest(
                    "Claude", "use PowerShell", "first", "exact:first", directory,
                    persistentScopeKey: firstScope,
                    persistentScopeDisplay: displayName));
                Assert(store.IsAgentPermissionGranted(new AgentPermissionRequest(
                        "Claude", "use PowerShell", "second", "exact:second", directory,
                        persistentScopeKey: secondScope,
                        persistentScopeDisplay: displayName)),
                    "A remembered executable was not reused with different arguments.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void AgentPermissionDetailsActionDoesNotGrantAccess()
        {
            Assert(AgentPermissionInfoBar.IsDetailsAction("View details", "View details"),
                "The permission details action was not recognized.");
            Assert(!AgentPermissionInfoBar.IsDetailsAction("Allow once", "View details"),
                "An approval action was confused with permission details.");
            AssertEqual(
                AgentPermissionDecision.Deny.ToString(),
                AgentPermissionInfoBar.ResolveAction(
                    "View details",
                    "Allow once",
                    "Allow until this request ends",
                    "Always allow for this project",
                    "Deny").ToString(),
                "A details action could grant access if it bypassed its dedicated handler.");
        }

        private static void AgentPermissionDetailsRemainCompleteAndInMemory()
        {
            var exactCommand = "powershell -Command \"" + new string('x', 900) + "\"";
            var request = new AgentPermissionRequest(
                "Claude",
                "use PowerShell",
                exactCommand,
                "exact-key",
                @"C:\work\repo",
                "Required to inspect the dump");
            var history = new[]
            {
                new AgentPermissionHistoryEntry(
                    request,
                    AgentPermissionDecision.Deny,
                    DateTime.UtcNow)
            };
            var content = AgentPermissionDetailsWindow.FormatContent(request, history);
            Assert(content.Contains(exactCommand)
                    && content.Contains(@"C:\work\repo")
                    && content.Contains("Required to inspect the dump"),
                "Permission details hid part of the exact request, directory, or reason.");
            Assert(typeof(AgentPermissionHistoryEntry).GetProperties()
                    .All(property => property.Name != "FilePath"),
                "Permission history unexpectedly exposes a persistence path.");
        }

        private static void AgentPermissionHistoryIsMemoryBounded()
        {
            var history = new AgentPermissionHistory(capacity: 2);
            for (var index = 1; index <= 3; index++)
            {
                history.Add(new AgentPermissionHistoryEntry(
                    new AgentPermissionRequest(
                        "Codex",
                        "run a command",
                        "command-" + index),
                    AgentPermissionDecision.AllowOnce,
                    DateTime.UtcNow.AddSeconds(index)));
            }
            var snapshot = history.Snapshot();
            AssertEqual("2", snapshot.Count.ToString(),
                "Permission history exceeded its in-memory capacity.");
            AssertEqual("command-2", snapshot[0].Request.Details,
                "Permission history did not evict its oldest entry.");
            AssertEqual("command-3", snapshot[1].Request.Details,
                "Permission history lost its newest entry.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        [SuppressMessage(
            "Usage",
            "VSTHRD003:Avoid awaiting foreign Tasks",
            Justification = "The test intentionally coordinates externally completed Tasks.")]
        private static void AgentPermissionQueueSerializesAndRecoversFromCancellation()
        {
            var queue = new AgentPermissionRequestQueue();
            var releaseFirst = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var firstEntered = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var executionOrder = new List<string>();
            var first = queue.EnqueueAsync(async () =>
            {
                executionOrder.Add("first-start");
                firstEntered.TrySetResult(true);
                await releaseFirst.Task;
                executionOrder.Add("first-end");
                return 1;
            }, CancellationToken.None);
            firstEntered.Task.GetAwaiter().GetResult();

            var cancelledSource = new CancellationTokenSource();
            var cancelledEntered = false;
            var cancelled = queue.EnqueueAsync(() =>
            {
                cancelledEntered = true;
                return Task.FromResult(2);
            }, cancelledSource.Token);
            cancelledSource.Cancel();
            try
            {
                cancelled.GetAwaiter().GetResult();
                throw new InvalidOperationException("A queued permission ignored cancellation.");
            }
            catch (OperationCanceledException)
            {
            }
            Assert(!cancelledEntered,
                "A cancelled permission request entered the protected UI section.");

            var thirdEntered = false;
            var third = queue.EnqueueAsync(() =>
            {
                thirdEntered = true;
                executionOrder.Add("third");
                return Task.FromResult(3);
            }, CancellationToken.None);
            Assert(!thirdEntered,
                "Two permission prompts entered the UI section concurrently.");
            releaseFirst.TrySetResult(true);
            AssertEqual("1", first.GetAwaiter().GetResult().ToString(),
                "The first queued permission returned the wrong result.");
            AssertEqual("3", third.GetAwaiter().GetResult().ToString(),
                "The permission queue did not recover after a cancelled waiter.");
            Assert(executionOrder.SequenceEqual(new[] { "first-start", "first-end", "third" }),
                "Permission requests were not serialized in arrival order.");
        }
    }
}
