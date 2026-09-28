using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    internal enum AgentPermissionDecision
    {
        Deny,
        AllowOnce,
        AllowForOperation,
        AlwaysAllowForProject
    }

    internal sealed class AgentPermissionRequest
    {
        public AgentPermissionRequest(
            string provider,
            string action,
            string details,
            string? operationKey = null,
            string? workingDirectory = null,
            string? reason = null,
            string? summary = null,
            string? operationScopeKey = null,
            string? persistentScopeKey = null,
            string? persistentScopeDisplay = null)
        {
            Provider = string.IsNullOrWhiteSpace(provider) ? "AI CLI" : provider.Trim();
            Action = string.IsNullOrWhiteSpace(action) ? "perform an action" : action.Trim();
            Details = details?.Trim() ?? string.Empty;
            OperationKey = string.IsNullOrWhiteSpace(operationKey)
                ? Provider + ":" + Action
                : operationKey!.Trim();
            WorkingDirectory = workingDirectory?.Trim() ?? string.Empty;
            Reason = reason?.Trim() ?? string.Empty;
            Summary = string.IsNullOrWhiteSpace(summary) ? Details : summary!.Trim();
            OperationScopeKey = string.IsNullOrWhiteSpace(operationScopeKey)
                ? OperationKey
                : operationScopeKey!.Trim();
            PersistentScopeKey = string.IsNullOrWhiteSpace(persistentScopeKey)
                ? OperationKey
                : persistentScopeKey!.Trim();
            PersistentScopeDisplay = string.IsNullOrWhiteSpace(persistentScopeDisplay)
                ? Action
                : persistentScopeDisplay!.Trim();
        }

        public string Provider { get; }

        public string Action { get; }

        public string Details { get; }

        public string OperationKey { get; }

        public string WorkingDirectory { get; }

        public string Reason { get; }

        public string Summary { get; }

        public string OperationScopeKey { get; }

        public string PersistentScopeKey { get; }

        public string PersistentScopeDisplay { get; }

        public bool HasExecutablePersistentScope =>
            PersistentScopeKey.IndexOf(":executable:", StringComparison.Ordinal) >= 0;

        public bool HasReusablePersistentScope =>
            HasExecutablePersistentScope
            || PersistentScopeKey.IndexOf(":shell-tool:", StringComparison.Ordinal) >= 0
            || PersistentScopeKey.IndexOf(":named-tool:", StringComparison.Ordinal) >= 0
            || PersistentScopeKey.IndexOf(":read-only-project", StringComparison.Ordinal) >= 0
            || PersistentScopeKey.IndexOf(":project-files", StringComparison.Ordinal) >= 0;
    }

    internal static class AgentPermissionScope
    {
        internal static bool TryCreateShellToolScope(
            string provider,
            string toolName,
            out string scopeKey,
            out string displayName)
        {
            scopeKey = string.Empty;
            displayName = string.Empty;
            if (!string.Equals(toolName, "PowerShell", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(toolName, "Bash", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            var normalizedTool = toolName.ToLowerInvariant();
            scopeKey = provider.Trim() + ":shell-tool:" + normalizedTool;
            displayName = string.Equals(toolName, "PowerShell", StringComparison.OrdinalIgnoreCase)
                ? "PowerShell commands"
                : "Bash commands";
            return true;
        }

        internal static bool TryCreateNamedToolScope(
            string provider,
            string toolName,
            out string scopeKey,
            out string displayName)
        {
            scopeKey = string.Empty;
            displayName = string.Empty;
            var normalized = toolName?.Trim() ?? string.Empty;
            if (normalized.Length == 0
                || normalized.Length > 64
                || IsFileChangeTool(normalized)
                || string.Equals(normalized, "PowerShell", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, "Bash", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            for (var index = 0; index < normalized.Length; index++)
            {
                var character = normalized[index];
                if (!char.IsLetterOrDigit(character)
                    && character != '-'
                    && character != '_')
                {
                    return false;
                }
            }
            scopeKey = provider.Trim() + ":named-tool:" + normalized.ToLowerInvariant();
            displayName = normalized;
            return true;
        }

        internal static bool TryCreateReadOnlyGitScope(
            string provider,
            string command,
            out string scopeKey,
            out string displayName)
        {
            scopeKey = string.Empty;
            displayName = string.Empty;
            if (string.IsNullOrWhiteSpace(command)
                || command.IndexOf("$(", StringComparison.Ordinal) >= 0)
            {
                return false;
            }

            var sawGit = false;
            foreach (var segment in SplitCommandSegments(command))
            {
                if (string.Equals(segment, "\0", StringComparison.Ordinal))
                {
                    return false;
                }
                var index = 0;
                var target = ReadToken(segment, ref index);
                if (target.Length == 0)
                {
                    continue;
                }
                if (string.Equals(target, "git", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(target, "git.exe", StringComparison.OrdinalIgnoreCase))
                {
                    var subcommand = ReadToken(segment, ref index);
                    if (!IsReadOnlyGitSubcommand(subcommand))
                    {
                        return false;
                    }
                    var arguments = segment.Substring(index);
                    if (arguments.IndexOf("--output", StringComparison.OrdinalIgnoreCase) >= 0
                        || arguments.IndexOf("--ext-diff", StringComparison.OrdinalIgnoreCase) >= 0
                        || arguments.IndexOf("--textconv", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return false;
                    }
                    sawGit = true;
                    continue;
                }
                if (!IsSafeOutputCommand(target))
                {
                    return false;
                }
            }

            if (!sawGit)
            {
                return false;
            }
            scopeKey = provider.Trim() + ":read-only-project";
            displayName = "read-only project inspection";
            return true;
        }

        internal static bool TryCreateReadOnlyProjectFileScope(
            string provider,
            string command,
            string workingDirectory,
            out string scopeKey,
            out string displayName)
        {
            scopeKey = string.Empty;
            displayName = string.Empty;
            if (string.IsNullOrWhiteSpace(command)
                || string.IsNullOrWhiteSpace(workingDirectory)
                || command.IndexOf("$(", StringComparison.Ordinal) >= 0)
            {
                return false;
            }

            var projectPath = CppPilotPreferencesStore.ResolvePermissionProjectPath(
                workingDirectory);
            if (projectPath.Length == 0)
            {
                return false;
            }
            var sawFileInspection = false;
            foreach (var segment in SplitCommandSegments(command))
            {
                if (string.Equals(segment, "\0", StringComparison.Ordinal))
                {
                    return false;
                }
                var index = 0;
                var target = ReadToken(segment, ref index);
                if (IsSafeOutputCommand(target))
                {
                    continue;
                }
                if (!string.Equals(target, "Get-ChildItem", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(target, "Get-Item", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                if (!AreSafeProjectFileArguments(
                    segment.Substring(index), workingDirectory, projectPath))
                {
                    return false;
                }
                sawFileInspection = true;
            }

            if (!sawFileInspection)
            {
                return false;
            }
            scopeKey = provider.Trim() + ":read-only-project";
            displayName = "read-only project inspection";
            return true;
        }

        private static bool AreSafeProjectFileArguments(
            string arguments,
            string workingDirectory,
            string projectPath)
        {
            var index = 0;
            var expectNonPathValue = false;
            var sawPath = false;
            while (index < arguments.Length)
            {
                var token = ReadToken(arguments, ref index);
                if (token.Length == 0)
                {
                    break;
                }
                if (expectNonPathValue)
                {
                    expectNonPathValue = false;
                    continue;
                }
                if (token[0] == '-')
                {
                    if (!IsSafeFileInspectionOption(token, out expectNonPathValue))
                    {
                        return false;
                    }
                    continue;
                }
                foreach (var path in token.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!IsPathInsideProject(path, workingDirectory, projectPath))
                    {
                        return false;
                    }
                    sawPath = true;
                }
            }
            return sawPath && !expectNonPathValue;
        }

        private static bool IsSafeFileInspectionOption(
            string option,
            out bool expectsValue)
        {
            expectsValue = false;
            switch (option.ToLowerInvariant())
            {
                case "-directory":
                case "-file":
                case "-force":
                case "-hidden":
                case "-name":
                case "-readonly":
                case "-recurse":
                case "-system":
                    return true;
                case "-erroraction":
                case "-exclude":
                case "-filter":
                case "-include":
                    expectsValue = true;
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsPathInsideProject(
            string path,
            string workingDirectory,
            string projectPath)
        {
            try
            {
                var candidate = path.Trim();
                if (candidate.Length == 0
                    || candidate.IndexOf('$') >= 0
                    || candidate.IndexOf(':') >= 0 && !Path.IsPathRooted(candidate))
                {
                    return false;
                }
                var wildcardIndex = candidate.IndexOfAny(new[] { '*', '?' });
                if (wildcardIndex >= 0)
                {
                    candidate = candidate.Substring(0, wildcardIndex).TrimEnd('\\', '/');
                    if (candidate.Length == 0)
                    {
                        candidate = workingDirectory;
                    }
                }
                var fullPath = Path.GetFullPath(Path.IsPathRooted(candidate)
                    ? candidate
                    : Path.Combine(workingDirectory, candidate));
                var normalizedProject = Path.GetFullPath(projectPath)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return string.Equals(fullPath, normalizedProject, StringComparison.OrdinalIgnoreCase)
                    || fullPath.StartsWith(
                        normalizedProject + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is IOException
                || exception is NotSupportedException
                || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        internal static bool TryCreateProjectFileScope(
            string provider,
            string toolName,
            string filePath,
            string workingDirectory,
            out string scopeKey,
            out string displayName)
        {
            scopeKey = string.Empty;
            displayName = string.Empty;
            if (!IsFileChangeTool(toolName)
                || string.IsNullOrWhiteSpace(filePath)
                || string.IsNullOrWhiteSpace(workingDirectory))
            {
                return false;
            }

            try
            {
                var projectPath = CppPilotPreferencesStore.ResolvePermissionProjectPath(
                    workingDirectory);
                if (projectPath.Length == 0)
                {
                    return false;
                }
                var candidate = Path.GetFullPath(Path.IsPathRooted(filePath)
                    ? filePath
                    : Path.Combine(workingDirectory, filePath));
                var normalizedProject = Path.GetFullPath(projectPath)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var projectPrefix = normalizedProject + Path.DirectorySeparatorChar;
                if (!string.Equals(candidate, normalizedProject, StringComparison.OrdinalIgnoreCase)
                    && !candidate.StartsWith(projectPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                scopeKey = provider.Trim() + ":project-files";
                displayName = "file changes";
                return true;
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is IOException
                || exception is NotSupportedException
                || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool IsFileChangeTool(string toolName)
        {
            return string.Equals(toolName, "Edit", StringComparison.OrdinalIgnoreCase)
                || string.Equals(toolName, "Write", StringComparison.OrdinalIgnoreCase)
                || string.Equals(toolName, "NotebookEdit", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsReadOnlyGitSubcommand(string value)
        {
            switch (value.ToLowerInvariant())
            {
                case "diff":
                case "log":
                case "ls-files":
                case "rev-parse":
                case "show":
                case "status":
                    return true;
                default:
                    return false;
            }
        }

        private static IEnumerable<string> SplitCommandSegments(string command)
        {
            var start = 0;
            char quote = '\0';
            for (var index = 0; index <= command.Length; index++)
            {
                var character = index < command.Length ? command[index] : '\0';
                if (quote != '\0')
                {
                    if (character == quote)
                    {
                        if (quote == '\'' && index + 1 < command.Length
                            && command[index + 1] == '\'')
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                    }
                    else if (character == '`' && quote == '"' && index + 1 < command.Length)
                    {
                        index++;
                    }
                    continue;
                }
                if (character == '\'' || character == '"')
                {
                    quote = character;
                    continue;
                }
                if (character == '&'
                    && !(index > 0 && command[index - 1] == '>'))
                {
                    yield return "\0";
                    yield break;
                }
                if (character == '<'
                    || (character == '>'
                        && (index + 1 >= command.Length || command[index + 1] != '&'))
                    || character == '{'
                    || character == '}'
                    || character == '('
                    || character == ')')
                {
                    yield return "\0";
                    yield break;
                }
                if (index == command.Length
                    || character == ';'
                    || character == '|'
                    || character == '\r'
                    || character == '\n')
                {
                    var segment = command.Substring(start, index - start).Trim();
                    if (segment.Length > 0)
                    {
                        yield return segment;
                    }
                    start = index + 1;
                }
            }
            if (quote != '\0')
            {
                yield return "\0";
            }
        }

        internal static bool TryCreateExecutableScope(
            string provider,
            string command,
            out string scopeKey,
            out string displayName)
        {
            scopeKey = string.Empty;
            displayName = string.Empty;
            if (!TryExtractSingleExecutable(command, out var executable))
            {
                return false;
            }

            if (!TryCreateSafeCommandShape(command, executable, out var commandShape))
            {
                return false;
            }

            var normalized = executable.Trim().Replace('/', '\\').ToLowerInvariant();
            scopeKey = provider.Trim() + ":executable:" + normalized + commandShape;
            displayName = Path.GetFileName(executable.Trim().TrimEnd('\\'));
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = executable;
            }
            return true;
        }

        private static bool TryCreateSafeCommandShape(
            string command,
            string executable,
            out string commandShape)
        {
            commandShape = string.Empty;
            var executableVariables = FindLiteralExecutableVariables(command);
            var companions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sawExecutableInvocation = false;
            var firstTargetIndex = 0;
            var firstTarget = ReadInvocationTarget(
                command,
                ref firstTargetIndex,
                executableVariables);
            if (string.Equals(firstTarget, executable, StringComparison.OrdinalIgnoreCase))
            {
                sawExecutableInvocation = true;
            }
            char quote = '\0';

            for (var index = 0; index < command.Length; index++)
            {
                var character = command[index];
                if (quote != '\0')
                {
                    if (quote == '"' && character == '$'
                        && index + 1 < command.Length && command[index + 1] == '(')
                    {
                        return false;
                    }
                    if (character == quote)
                    {
                        if (quote == '\''
                            && index + 1 < command.Length
                            && command[index + 1] == '\'')
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                        continue;
                    }
                    if (character == '`' && quote == '"' && index + 1 < command.Length)
                    {
                        index++;
                    }
                    continue;
                }

                if (character == '\'' || character == '"')
                {
                    quote = character;
                    continue;
                }
                if (character == '$'
                    && index + 1 < command.Length
                    && command[index + 1] == '(')
                {
                    return false;
                }
                if (character == '$'
                    && TryClassifyVariableAssignment(
                        command,
                        index,
                        out var safeAssignment)
                    && !safeAssignment)
                {
                    return false;
                }
                if (character == '<'
                    || (character == '>'
                        && (index + 1 >= command.Length || command[index + 1] != '&')))
                {
                    return false;
                }

                if (character == '&')
                {
                    if ((index > 0 && command[index - 1] == '>')
                        || (index + 1 < command.Length && command[index + 1] == '&'))
                    {
                        continue;
                    }
                    var callTargetIndex = index + 1;
                    var callTarget = ReadInvocationTarget(
                        command,
                        ref callTargetIndex,
                        executableVariables);
                    if (callTarget.Length == 0
                        || !string.Equals(
                            callTarget,
                            executable,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                    sawExecutableInvocation = true;
                    continue;
                }

                if (index != 0
                    && character != ';'
                    && character != '|'
                    && character != '{'
                    && character != '}'
                    && character != '('
                    && character != '\r'
                    && character != '\n')
                {
                    continue;
                }

                var targetIndex = index == 0 ? 0 : index + 1;
                SkipWhitespace(command, ref targetIndex);
                if (targetIndex >= command.Length
                    || command[targetIndex] == '&'
                    || command[targetIndex] == '$'
                    || command[targetIndex] == '\''
                    || command[targetIndex] == '"')
                {
                    continue;
                }
                var target = ReadToken(command, ref targetIndex);
                if (target.Length == 0 || IsPowerShellControlWord(target))
                {
                    continue;
                }
                if (string.Equals(target, executable, StringComparison.OrdinalIgnoreCase))
                {
                    sawExecutableInvocation = true;
                    continue;
                }
                if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    || !IsSafeOutputCommand(target))
                {
                    return false;
                }
                companions.Add(target.ToLowerInvariant());
            }

            if (!sawExecutableInvocation)
            {
                return false;
            }
            if (companions.Count > 0)
            {
                var ordered = new List<string>(companions);
                ordered.Sort(StringComparer.Ordinal);
                commandShape = ":output:" + string.Join(",", ordered);
            }
            return true;
        }

        private static bool IsPowerShellControlWord(string value)
        {
            switch (value.ToLowerInvariant())
            {
                case "begin":
                case "catch":
                case "do":
                case "else":
                case "elseif":
                case "end":
                case "finally":
                case "for":
                case "foreach":
                case "if":
                case "process":
                case "switch":
                case "try":
                case "while":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsSafeOutputCommand(string value)
        {
            return string.Equals(value, "Select-Object", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "Select-String", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "Out-String", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryClassifyVariableAssignment(
            string command,
            int startIndex,
            out bool isSafe)
        {
            isSafe = false;
            var index = startIndex;
            var variableName = ReadVariableName(command, ref index);
            if (variableName.Length == 0)
            {
                return false;
            }
            SkipWhitespace(command, ref index);
            if (index >= command.Length || command[index] != '=')
            {
                return false;
            }
            index++;
            SkipWhitespace(command, ref index);
            isSafe = variableName.IndexOf(':') < 0
                && index < command.Length
                && (command[index] == '\'' || command[index] == '"');
            return true;
        }

        private static bool TryExtractSingleExecutable(string command, out string executable)
        {
            executable = string.Empty;
            if (string.IsNullOrWhiteSpace(command))
            {
                return false;
            }

            var text = command.Trim();
            var executables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var executableVariables = FindLiteralExecutableVariables(text);
            var firstIndex = 0;
            var firstToken = ReadToken(text, ref firstIndex);
            AddExecutable(firstToken, executables);

            char quote = '\0';
            for (var index = 0; index < text.Length; index++)
            {
                var character = text[index];
                if (quote != '\0')
                {
                    if (character == quote)
                    {
                        if (quote == '\''
                            && index + 1 < text.Length
                            && text[index + 1] == '\'')
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                        continue;
                    }
                    if ((character == '`' || character == '\\')
                        && quote == '"'
                        && index + 1 < text.Length)
                    {
                        index++;
                    }
                    continue;
                }
                if (character == '\'' || character == '"')
                {
                    quote = character;
                    continue;
                }
                if (character == ';' || character == '|')
                {
                    var nextTokenIndex = index + 1;
                    AddExecutable(
                        ReadInvocationTarget(text, ref nextTokenIndex, executableVariables),
                        executables);
                    continue;
                }
                if (character != '&'
                    || (index + 1 < text.Length && text[index + 1] == '&'))
                {
                    continue;
                }

                var tokenIndex = index + 1;
                SkipWhitespace(text, ref tokenIndex);
                AddExecutable(
                    ReadInvocationTarget(text, ref tokenIndex, executableVariables),
                    executables);
            }

            if (executables.Count != 1)
            {
                return false;
            }
            foreach (var candidate in executables)
            {
                executable = candidate;
                break;
            }
            return true;
        }

        private static IDictionary<string, string> FindLiteralExecutableVariables(string command)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var assigned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            char quote = '\0';
            for (var index = 0; index < command.Length; index++)
            {
                var character = command[index];
                if (quote != '\0')
                {
                    if (character == quote)
                    {
                        if (quote == '\''
                            && index + 1 < command.Length
                            && command[index + 1] == '\'')
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                    }
                    else if ((character == '`' || character == '\\')
                        && quote == '"'
                        && index + 1 < command.Length)
                    {
                        index++;
                    }
                    continue;
                }
                if (character == '\'' || character == '"')
                {
                    quote = character;
                    continue;
                }
                if (character != '$'
                    || !TryReadVariableAssignment(
                        command,
                        index,
                        out var variableName,
                        out var literalValue))
                {
                    continue;
                }

                if (!assigned.Add(variableName))
                {
                    values.Remove(variableName);
                    continue;
                }
                if (literalValue.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    values[variableName] = literalValue;
                }
            }
            return values;
        }

        private static bool TryReadVariableAssignment(
            string command,
            int startIndex,
            out string variableName,
            out string literalValue)
        {
            variableName = string.Empty;
            literalValue = string.Empty;
            var index = startIndex;
            variableName = ReadVariableName(command, ref index);
            if (variableName.Length == 0)
            {
                return false;
            }
            SkipWhitespace(command, ref index);
            if (index >= command.Length || command[index] != '=')
            {
                return false;
            }
            index++;
            SkipWhitespace(command, ref index);
            if (index >= command.Length || (command[index] != '\'' && command[index] != '"'))
            {
                return true;
            }

            var quote = command[index++];
            var value = new StringBuilder();
            while (index < command.Length)
            {
                var character = command[index++];
                if (character == quote)
                {
                    if (quote == '\'' && index < command.Length && command[index] == '\'')
                    {
                        value.Append('\'');
                        index++;
                        continue;
                    }
                    literalValue = value.ToString();
                    if (quote == '"' && literalValue.IndexOf('$') >= 0)
                    {
                        literalValue = string.Empty;
                    }
                    return true;
                }
                if (character == '`' && quote == '"' && index < command.Length)
                {
                    value.Append(command[index++]);
                    continue;
                }
                value.Append(character);
            }
            literalValue = string.Empty;
            return true;
        }

        private static string ReadInvocationTarget(
            string value,
            ref int index,
            IDictionary<string, string> executableVariables)
        {
            SkipWhitespace(value, ref index);
            if (index < value.Length && value[index] == '$')
            {
                var variableName = ReadVariableName(value, ref index);
                return executableVariables.TryGetValue(variableName, out var executable)
                    ? executable
                    : string.Empty;
            }
            return ReadToken(value, ref index);
        }

        private static string ReadVariableName(string value, ref int index)
        {
            if (index >= value.Length || value[index] != '$')
            {
                return string.Empty;
            }
            index++;
            var start = index;
            while (index < value.Length
                && (char.IsLetterOrDigit(value[index])
                    || value[index] == '_'
                    || value[index] == ':'))
            {
                index++;
            }
            return value.Substring(start, index - start);
        }

        private static void AddExecutable(string token, ISet<string> executables)
        {
            var candidate = token.Trim();
            if (candidate.Length > 0
                && candidate.IndexOf('=') < 0
                && candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                executables.Add(candidate);
            }
        }

        private static string ReadToken(string value, ref int index)
        {
            SkipWhitespace(value, ref index);
            if (index >= value.Length || value[index] == '$')
            {
                return string.Empty;
            }
            var token = new StringBuilder();
            var quote = value[index] == '\'' || value[index] == '"'
                ? value[index++]
                : '\0';
            while (index < value.Length)
            {
                var character = value[index++];
                if (quote != '\0')
                {
                    if (character == quote)
                    {
                        break;
                    }
                    token.Append(character);
                    continue;
                }
                if (char.IsWhiteSpace(character)
                    || character == ';'
                    || character == '|'
                    || character == '&')
                {
                    break;
                }
                token.Append(character);
            }
            return token.ToString();
        }

        private static void SkipWhitespace(string value, ref int index)
        {
            while (index < value.Length && char.IsWhiteSpace(value[index]))
            {
                index++;
            }
        }
    }

    internal sealed class AgentPermissionHistoryEntry
    {
        public AgentPermissionHistoryEntry(
            AgentPermissionRequest request,
            AgentPermissionDecision decision,
            DateTime decidedAtUtc)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            Decision = decision;
            DecidedAtUtc = decidedAtUtc;
        }

        public AgentPermissionRequest Request { get; }

        public AgentPermissionDecision Decision { get; }

        public DateTime DecidedAtUtc { get; }

        public string FormatTimestamp() => DecidedAtUtc.ToLocalTime().ToString(
            "HH:mm:ss",
            CultureInfo.CurrentCulture);
    }

    internal sealed class AgentPermissionHistory
    {
        private readonly int capacity;
        private readonly List<AgentPermissionHistoryEntry> entries =
            new List<AgentPermissionHistoryEntry>();

        public AgentPermissionHistory(int capacity = 50)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }
            this.capacity = capacity;
        }

        public void Add(AgentPermissionHistoryEntry entry)
        {
            entries.Add(entry ?? throw new ArgumentNullException(nameof(entry)));
            while (entries.Count > capacity)
            {
                entries.RemoveAt(0);
            }
        }

        public IReadOnlyList<AgentPermissionHistoryEntry> Snapshot() => entries.ToArray();
    }

    internal sealed class AgentPermissionRequestQueue
    {
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

        public async Task<T> EnqueueAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
        {
            if (operation == null)
            {
                throw new ArgumentNullException(nameof(operation));
            }
            await gate.WaitAsync(cancellationToken);
            try
            {
                return await operation();
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
