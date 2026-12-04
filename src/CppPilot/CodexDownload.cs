using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    internal sealed class CodexDownloadFile
    {
        public CodexDownloadFile(string asset, string sha256, long size)
        {
            Asset = asset;
            Sha256 = sha256;
            Size = size;
        }

        // The release asset: OpenAI's complete Codex package as a .tar.gz archive, with
        // bin\codex.exe, its code-mode host, ripgrep, and the Windows sandbox helpers.
        public string Asset { get; }
        public string Sha256 { get; }
        public long Size { get; }
    }

    // CppPilot Cloud users without Codex get the official Codex CLI from OpenAI's GitHub
    // release, after they agree. The version and the SHA-256 of each archive are fixed here and
    // tested with CppPilot: an archive that does not match is rejected, and no installer runs.
    internal static class CodexDownload
    {
        internal const string Version = "0.174.0";
        private const string ReleaseUrl =
            "https://github.com/openai/codex/releases/download/rust-v" + Version + "/";
        private const long MaximumEntryBytes = 1L << 30;

        // The complete package: the single executables lack the code-mode host Codex runs
        // shell commands through, and ripgrep.
        private static readonly CodexDownloadFile X64Package = new CodexDownloadFile(
            "codex-package-x86_64-pc-windows-msvc.tar.gz",
            "046e192bf216ee99937a2fbfec376446a1aa3fc4983099e5f7b2f037c76b7bee",
            197_700_000);

        private static readonly CodexDownloadFile Arm64Package = new CodexDownloadFile(
            "codex-package-aarch64-pc-windows-msvc.tar.gz",
            "14be25935b91298592df93b5396a534f4881abf9afea99fde44280fcd4ae909a",
            182_600_000);

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };

        internal static CodexDownloadFile Package =>
            RuntimeInformation.OSArchitecture == Architecture.Arm64 ? Arm64Package : X64Package;

        internal static long DownloadBytes => Package.Size;

        internal static string GetRootDirectory(string localApplicationData) =>
            Path.Combine(localApplicationData, "CppPilot", "codex");

        internal static string GetExecutable(string localApplicationData) =>
            Path.Combine(GetRootDirectory(localApplicationData), Version, "bin", "codex.exe");

        internal static string Executable =>
            GetExecutable(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

        // Whether downloading would give CppPilot a newer Codex than the one it uses: not when
        // the user chose that Codex in AI CLI Settings, nor when its version is unknown.
        internal static bool IsNewerThan(CodexInstallationInfo installation, System.Version? installedVersion) =>
            installedVersion != null
            && !string.Equals(installation.Source, CodexCli.ExecutableEnvironmentVariable, StringComparison.Ordinal)
            && installedVersion < CodexCli.ParseVersion(Version);

        // Downloads into a temporary folder that becomes the version folder only once every file
        // is verified, so that an interrupted download never leaves a partial Codex behind.
        internal static async Task<string> DownloadAsync(IProgress<string>? progress, CancellationToken cancellationToken)
        {
            var root = GetRootDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            var target = Path.Combine(root, Version);
            var staging = Path.Combine(root, ".download-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                var package = Package;
                var archive = Path.Combine(root, ".download-" + Guid.NewGuid().ToString("N") + ".tar.gz");
                try
                {
                    await DownloadFileAsync(ReleaseUrl + package.Asset, archive, package,
                        bytes => progress?.Report(CppPilotLocalizer.Format(
                            "Downloading Codex {0}: {1}%", Version,
                            (int)Math.Min(100, bytes * 100 / package.Size))),
                        cancellationToken).ConfigureAwait(false);
                    using (var stream = File.OpenRead(archive))
                    {
                        ExtractPackage(stream, staging);
                    }
                }
                finally
                {
                    File.Delete(archive);
                }
                if (!File.Exists(Path.Combine(staging, "bin", "codex.exe")))
                {
                    throw new InvalidOperationException("The Codex archive is not valid.");
                }
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, true);
                }
                Directory.Move(staging, target);
                RemoveOtherVersions(root);
                return Path.Combine(target, "bin", "codex.exe");
            }
            finally
            {
                if (Directory.Exists(staging))
                {
                    TryDelete(staging);
                }
            }
        }

        private static async Task DownloadFileAsync(
            string url,
            string path,
            CodexDownloadFile file,
            Action<long> reportBytes,
            CancellationToken cancellationToken)
        {
            using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException("CppPilot could not download Codex from GitHub.");
                }
                using (var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var target = File.Create(path))
                using (var sha = SHA256.Create())
                {
                    var buffer = new byte[81920];
                    var total = 0L;
                    var lastReport = 0L;
                    int read;
                    while ((read = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken)
                        .ConfigureAwait(false)) > 0)
                    {
                        sha.TransformBlock(buffer, 0, read, null, 0);
                        await target.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                        total += read;
                        if (total > file.Size * 2)
                        {
                            throw new InvalidOperationException("The downloaded Codex file is larger than expected.");
                        }
                        if (total - lastReport >= 5_000_000)
                        {
                            lastReport = total;
                            reportBytes(total);
                        }
                    }
                    sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    if (!string.Equals(ToHex(sha.Hash), file.Sha256, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            "The downloaded Codex file does not match its expected checksum. CppPilot did not use it.");
                    }
                }
            }
        }

        // Extracts a gzip-compressed tar into a folder. Directories and regular files are
        // created there; any other entry, and any name that is absolute or leaves the folder,
        // rejects the archive.
        internal static void ExtractPackage(Stream archive, string destination)
        {
            var root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var files = 0;
            using (var gzip = new GZipStream(archive, CompressionMode.Decompress))
            {
                var header = new byte[512];
                string? longName = null;
                while (true)
                {
                    if (!ReadExactly(gzip, header))
                    {
                        throw new InvalidOperationException("The Codex archive is not valid.");
                    }
                    if (header.All(value => value == 0))
                    {
                        break;
                    }
                    var size = ParseOctal(header, 124, 12);
                    if (size < 0 || size > MaximumEntryBytes)
                    {
                        throw new InvalidOperationException("The Codex archive is not valid.");
                    }
                    var type = (char)header[156];
                    var padding = (512 - size % 512) % 512;
                    if (type == 'L')
                    {
                        var nameBytes = new byte[size];
                        if (!ReadExactly(gzip, nameBytes))
                        {
                            throw new InvalidOperationException("The Codex archive is not valid.");
                        }
                        longName = Encoding.UTF8.GetString(nameBytes).TrimEnd('\0');
                        Copy(gzip, Stream.Null, padding);
                        continue;
                    }
                    if (type == 'x' || type == 'g')
                    {
                        Copy(gzip, Stream.Null, size + padding);
                        continue;
                    }

                    var name = longName ?? ReadName(header);
                    longName = null;
                    var path = ResolveEntry(root, name);
                    if (type == '5')
                    {
                        Directory.CreateDirectory(path);
                    }
                    else if (type == '0' || type == '\0')
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        using (var output = File.Create(path))
                        {
                            Copy(gzip, output, size);
                        }
                        files++;
                    }
                    else
                    {
                        throw new InvalidOperationException("The Codex archive is not valid.");
                    }
                    Copy(gzip, Stream.Null, padding);
                }
            }
            if (files == 0)
            {
                throw new InvalidOperationException("The Codex archive is not valid.");
            }
        }

        // The ustar name, with its prefix when the name is longer than 100 characters.
        private static string ReadName(byte[] header)
        {
            string Field(int offset, int length)
            {
                var end = Array.IndexOf(header, (byte)0, offset, length);
                return Encoding.UTF8.GetString(header, offset, (end < 0 ? offset + length : end) - offset);
            }

            var name = Field(0, 100);
            var prefix = Encoding.ASCII.GetString(header, 257, 6).StartsWith("ustar", StringComparison.Ordinal)
                ? Field(345, 155)
                : string.Empty;
            return prefix.Length == 0 ? name : prefix + "/" + name;
        }

        private static string ResolveEntry(string root, string name)
        {
            var relative = name.Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar);
            if (relative.Length == 0 || Path.IsPathRooted(relative) || relative.IndexOf(':') >= 0)
            {
                throw new InvalidOperationException("The Codex archive is not valid.");
            }
            var path = Path.GetFullPath(Path.Combine(root, relative));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The Codex archive is not valid.");
            }
            return path;
        }

        private static long ParseOctal(byte[] header, int offset, int length)
        {
            var text = Encoding.ASCII.GetString(header, offset, length).Trim('\0', ' ');
            if (text.Length == 0 || text.Any(character => character < '0' || character > '7'))
            {
                return -1;
            }
            return Convert.ToInt64(text, 8);
        }

        private static bool ReadExactly(Stream stream, byte[] buffer)
        {
            var offset = 0;
            while (offset < buffer.Length)
            {
                var read = stream.Read(buffer, offset, buffer.Length - offset);
                if (read == 0)
                {
                    return false;
                }
                offset += read;
            }
            return true;
        }

        private static void Copy(Stream source, Stream target, long count)
        {
            var buffer = new byte[81920];
            while (count > 0)
            {
                var read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
                if (read == 0)
                {
                    throw new InvalidOperationException("The Codex archive is not valid.");
                }
                target.Write(buffer, 0, read);
                count -= read;
            }
        }

        private static void RemoveOtherVersions(string root)
        {
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                if (!string.Equals(Path.GetFileName(directory), Version, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(directory);
                }
            }
        }

        // A Codex still running from an older folder keeps its files locked: it is removed later.
        private static void TryDelete(string directory)
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                CppPilotLog.Info("CppPilot could not remove an earlier Codex download yet.");
            }
        }

        private static string ToHex(byte[] bytes)
        {
            var text = new StringBuilder(bytes.Length * 2);
            foreach (var value in bytes)
            {
                text.Append(value.ToString("x2"));
            }
            return text.ToString();
        }
    }
}
