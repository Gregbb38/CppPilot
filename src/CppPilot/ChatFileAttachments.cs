using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CppPilot
{
    internal static class ChatFileAttachments
    {
        public const int MaximumFiles = 10;
        public const long MaximumFileBytes = 512 * 1024;
        public const long MaximumTotalBytes = 1024 * 1024;
        private const int InspectionBytes = 8192;

        public static bool CanAttach(string path, out string reason)
        {
            reason = string.Empty;
            try
            {
                if (!File.Exists(path))
                {
                    reason = "The selected file no longer exists.";
                    return false;
                }

                var info = new FileInfo(path);
                if (info.Length > MaximumFileBytes)
                {
                    reason = "Text and code files must be 512 KB or smaller.";
                    return false;
                }

                var sampleLength = (int)Math.Min(info.Length, InspectionBytes);
                var sample = new byte[sampleLength];
                using (var stream = File.OpenRead(path))
                {
                    var offset = 0;
                    while (offset < sample.Length)
                    {
                        var read = stream.Read(sample, offset, sample.Length - offset);
                        if (read == 0) break;
                        offset += read;
                    }
                }

                if (!IsText(sample))
                {
                    reason = "CppPilot currently supports text and code files, not binary files.";
                    return false;
                }

                return true;
            }
            catch (Exception exception) when (
                exception is IOException
                || exception is UnauthorizedAccessException
                || exception is NotSupportedException)
            {
                reason = "CppPilot could not read the selected file.";
                return false;
            }
        }

        public static string AddToPrompt(
            string prompt,
            IReadOnlyList<string> filePaths,
            string workingDirectory)
        {
            if (filePaths == null || filePaths.Count == 0)
            {
                return prompt;
            }

            var paths = filePaths
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(Path.GetFullPath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (paths.Length > MaximumFiles)
            {
                throw new InvalidOperationException(
                    "CppPilot can attach at most 10 files to one message.");
            }

            long totalBytes = 0;
            var builder = new StringBuilder(prompt ?? string.Empty);
            builder.AppendLine();
            builder.AppendLine();
            builder.AppendLine("<cpppilot_attached_files>");
            builder.AppendLine(
                "The user explicitly attached the following text or code files. "
                + "Use their contents as context for this request.");
            for (var index = 0; index < paths.Length; index++)
            {
                var path = paths[index];
                if (!CanAttach(path, out var reason))
                {
                    throw new InvalidOperationException(
                        Path.GetFileName(path) + ": " + reason);
                }

                var bytes = File.ReadAllBytes(path);
                totalBytes += bytes.Length;
                if (totalBytes > MaximumTotalBytes)
                {
                    throw new InvalidOperationException(
                        "Attached text and code files must be 1 MB or smaller in total.");
                }

                var label = GetDisplayPath(path, workingDirectory)
                    .Replace('\r', ' ')
                    .Replace('\n', ' ');
                builder.AppendLine();
                builder.AppendLine(
                    "--- BEGIN ATTACHED FILE " + (index + 1) + ": " + label + " ---");
                builder.AppendLine(DecodeText(bytes));
                builder.AppendLine(
                    "--- END ATTACHED FILE " + (index + 1) + ": " + label + " ---");
            }

            builder.Append("</cpppilot_attached_files>");
            return builder.ToString();
        }

        private static bool IsText(byte[] bytes)
        {
            if (bytes.Length == 0 || HasUnicodeBom(bytes))
            {
                return true;
            }

            var controlCharacters = 0;
            foreach (var value in bytes)
            {
                if (value == 0)
                {
                    return false;
                }

                if (value < 9 || (value > 13 && value < 32))
                {
                    controlCharacters++;
                }
            }

            return controlCharacters <= Math.Max(1, bytes.Length / 20);
        }

        private static bool HasUnicodeBom(byte[] bytes)
        {
            return bytes.Length >= 2
                && ((bytes[0] == 0xff && bytes[1] == 0xfe)
                    || (bytes[0] == 0xfe && bytes[1] == 0xff))
                || bytes.Length >= 3
                    && bytes[0] == 0xef
                    && bytes[1] == 0xbb
                    && bytes[2] == 0xbf;
        }

        private static string DecodeText(byte[] bytes)
        {
            if (bytes.Length >= 2 && bytes[0] == 0xff && bytes[1] == 0xfe)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            var offset = bytes.Length >= 3
                && bytes[0] == 0xef
                && bytes[1] == 0xbb
                && bytes[2] == 0xbf
                    ? 3
                    : 0;
            try
            {
                return new UTF8Encoding(false, true).GetString(
                    bytes,
                    offset,
                    bytes.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        private static string GetDisplayPath(string path, string workingDirectory)
        {
            var root = Path.GetFullPath(workingDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var prefix = root + Path.DirectorySeparatorChar;
            return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? path.Substring(prefix.Length)
                : Path.GetFileName(path);
        }
    }
}
