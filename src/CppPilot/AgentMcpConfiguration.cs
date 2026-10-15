using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    // A shared subset of Claude's MCP JSON format, translated into Codex TOML overrides.
    // The CLI owns connections, authentication, tool discovery, and execution.
    internal static class AgentMcpConfiguration
    {
        private const int MaximumFileBytes = 64 * 1024;
        private static readonly Regex ServerName = new Regex(
            @"^[A-Za-z0-9_-]{1,64}$", RegexOptions.CultureInvariant);

        internal static JObject Load(string path)
        {
            try
            {
                if (!Path.IsPathRooted(path)
                    || !string.Equals(path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(path)
                    || new FileInfo(path).Length > MaximumFileBytes)
                {
                    throw new ArgumentException("Choose an existing MCP JSON file of at most 64 KB using its absolute path.");
                }
                JObject root;
                using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(path))))
                {
                    reader.DateParseHandling = DateParseHandling.None;
                    root = JObject.Load(reader, new JsonLoadSettings
                    {
                        DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                    });
                    if (reader.Read())
                    {
                        throw new ArgumentException("The MCP file must contain a single JSON object.");
                    }
                }
                if (root.Properties().Count() != 1 || !(root["mcpServers"] is JObject servers))
                {
                    throw new ArgumentException("The MCP file must contain an mcpServers object.");
                }
                foreach (var server in servers.Properties())
                {
                    ValidateServer(server);
                }
                return root;
            }
            catch (JsonException)
            {
                // Parser messages can include credentials from the file. Never surface them.
                throw new ArgumentException("The MCP file contains invalid JSON.");
            }
            catch (Exception exception) when (exception is IOException
                || exception is UnauthorizedAccessException || exception is NotSupportedException)
            {
                throw new ArgumentException("CppPilot could not read the MCP configuration file.");
            }
        }

        private static void ValidateServer(JProperty server)
        {
            if (!ServerName.IsMatch(server.Name) || !(server.Value is JObject settings))
            {
                throw new ArgumentException("MCP server names must use letters, digits, underscores, or hyphens (1 to 64 characters).");
            }
            var http = settings["url"] != null;
            var supported = http ? new[] { "type", "url", "headers" }
                : new[] { "type", "command", "args", "env" };
            if ((http && settings["type"] == null)
                || settings.Properties().Any(property => !supported.Contains(property.Name))
                || (settings["type"] != null
                    && (settings["type"]!.Type != JTokenType.String
                        || !string.Equals((string?)settings["type"], http ? "http" : "stdio", StringComparison.Ordinal))))
            {
                throw new ArgumentException("MCP servers support stdio (command, args, env) or HTTP (url, headers) only.");
            }
            var required = settings[http ? "url" : "command"];
            if (required?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)required))
            {
                throw new ArgumentException("Each MCP server requires a non-empty command or HTTP URL.");
            }
            if (http && (!Uri.TryCreate((string?)required, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
            {
                throw new ArgumentException("MCP server URLs must use HTTP or HTTPS.");
            }
            if (settings["args"] != null && (!(settings["args"] is JArray args)
                || args.Any(argument => argument.Type != JTokenType.String)))
            {
                throw new ArgumentException("MCP args must be an array of strings.");
            }
            foreach (var key in new[] { "env", "headers" })
            {
                if (settings[key] != null && (!(settings[key] is JObject map)
                    || map.Properties().Any(property => property.Value.Type != JTokenType.String)))
                {
                    throw new ArgumentException("MCP env and headers must be objects with string values.");
                }
            }
        }

        internal static string CreateCodexArguments(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }
            var servers = (JObject)Load(path!)["mcpServers"]!;
            var arguments = new StringBuilder();
            foreach (var server in servers.Properties())
            {
                var fields = ((JObject)server.Value).Properties()
                    .Where(property => property.Name != "type")
                    .Select(property => TomlString(property.Name == "headers" ? "http_headers" : property.Name)
                        + " = " + ToToml(property.Value));
                if (server.Name == VisualStudioMcpProtocol.ServerName)
                {
                    // Codex would otherwise ask its own MCP approval, which CppPilot cannot show and
                    // declines. The integrated tools are read-only except build_project, which
                    // Visual Studio approves itself.
                    fields = fields.Concat(new[] { TomlString("default_tools_approval_mode") + " = " + TomlString("approve") });
                }
                arguments.Append(" -c ").Append(QuoteWindowsArgument(
                    "mcp_servers." + server.Name + "={" + string.Join(", ", fields) + "}"));
            }
            if (arguments.Length > 28000)
            {
                throw new ArgumentException("The MCP configuration is too large for the Codex command line. Use fewer servers or the CLI configuration.");
            }
            return arguments.ToString();
        }

        // External servers keep the provider's own approvals; only the integrated server is trusted.
        internal static bool ContainsIntegratedServer(string? path)
        {
            return !string.IsNullOrWhiteSpace(path)
                && Load(path!)["mcpServers"]?[VisualStudioMcpProtocol.ServerName] != null;
        }

        internal static string CreateClaudeArguments(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }
            Load(path!);
            // A file path keeps secrets out of command lines and works with claude.cmd.
            if (path!.IndexOfAny(new[] { '"', '%', '!', '\r', '\n' }) >= 0)
            {
                throw new ArgumentException("The MCP file path cannot contain quotes, percent signs, exclamation marks, or newlines.");
            }
            return " --mcp-config " + QuoteWindowsArgument(path);
        }

        private static string ToToml(JToken value)
        {
            if (value is JObject map)
            {
                return "{" + string.Join(", ", map.Properties().Select(property =>
                    TomlString(property.Name) + " = " + ToToml(property.Value))) + "}";
            }
            if (value is JArray array)
            {
                return "[" + string.Join(", ", array.Select(ToToml)) + "]";
            }
            return TomlString(value.Value<string>()!);
        }

        private static string TomlString(string value)
        {
            return JsonConvert.ToString(value);
        }

        // CommandLineToArgvW quoting, including backslashes before quotes and at the end.
        internal static string QuoteWindowsArgument(string value)
        {
            var quoted = new StringBuilder("\"");
            var backslashes = 0;
            foreach (var character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }
                quoted.Append('\\', character == '"' ? backslashes * 2 + 1 : backslashes);
                quoted.Append(character);
                backslashes = 0;
            }
            return quoted.Append('\\', backslashes * 2).Append('"').ToString();
        }
    }
}
