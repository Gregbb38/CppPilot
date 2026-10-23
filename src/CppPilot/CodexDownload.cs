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
        public CodexDownloadFile(string asset, string fileName, string sha256, long size)
        {
            Asset = asset;
            FileName = fileName;
            Sha256 = sha256;
            Size = size;
        }

        // The release asset: a .tar.gz archive holding one executable.
        public string Asset { get; }

        // The name Codex expects next to codex.exe.
        public string FileName { get; }
        public string Sha256 { get; }
        public long Size { get; }
    }

    // CppPilot Cloud users without Codex get the official Codex CLI from OpenAI's GitHub
    // release, after they agree. The version and the SHA-256 of each archive are fixed here and
    // tested with CppPilot: an archive that does not match is rejected, and no installer runs.
    internal static class CodexDownload
    {
        internal const string Version = "0.164.0";
        private const string ReleaseUrl =
            "https://github.com/openai/codex/releases/download/rust-v" + Version + "/";
        private const long MaximumEntryBytes = 1L << 30;

        private static readonly CodexDownloadFile[] X64Files =
        {
            new CodexDownloadFile("codex-x86_64-pc-windows-msvc.exe.tar.gz", "codex.exe",
                "90cf31818ddd8b29f956ad1df5f99af86c19296186be9a117d07b02b2c9bf0e8", 117_000_000),
            new CodexDownloadFile("codex-windows-sandbox-setup-x86_64-pc-windows-msvc.exe.tar.gz",
                "codex-windows-sandbox-setup.exe",
                "76e0c6f2e7568347f2259c5c4dc66e11d651b19ed86cb076e9668ee86b115b6c", 7_300_000),
            new CodexDownloadFile("codex-command-runner-x86_64-pc-windows-msvc.exe.tar.gz",
                "codex-command-runner.exe",
                "39e7ee1e2d5e696c16da309a5e539c814a6d1071b445e4af9b33483614554e3a", 3_200_000)
        };

        private static readonly CodexDownloadFile[] Arm64Files =
        {
            new CodexDownloadFile("codex-aarch64-pc-windows-msvc.exe.tar.gz", "codex.exe",
                "72242e993435790e7c91c4f8ae7037d9809b185c030ca4e3d4f0e049e47992e1", 107_100_000),
            new CodexDownloadFile("codex-windows-sandbox-setup-aarch64-pc-windows-msvc.exe.tar.gz",
                "codex-windows-sandbox-setup.exe",
                "297f6e1b89594b27d1206c1ebef5f1483ea77a2ae57e4c6ae51e556ff01c2fde", 6_800_000),
            new CodexDownloadFile("codex-command-runner-aarch64-pc-windows-msvc.exe.tar.gz",
                "codex-command-runner.exe",
                "eb076b8a7b42e9cbffd40db01f5d78bfff28caea36de6498ef2ae292c8995079", 2_900_000)
        };

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };

        internal static IReadOnlyList<CodexDownloadFile> Files =>
            RuntimeInformation.OSArchitecture == Architecture.Arm64 ? Arm64Files : X64Files;

        internal static long DownloadBytes => Files.Sum(file => file.Size);

        internal static string GetRootDirectory(string localApplicationData) =>
            Path.Combine(localApplicationData, "CppPilot", "codex");

        internal static string GetExecutable(string localApplicationData) =>
            Path.Combine(GetRootDirectory(localApplicationData), Version, "codex.exe");

        internal static string Executable =>
            GetExecutable(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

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
                var done = 0L;
                foreach (var file in Files)
                {
                    var archive = Path.Combine(staging, file.Asset);
                    await DownloadFileAsync(ReleaseUrl + file.Asset, archive, file,
                        bytes => progress?.Report(CppPilotLocalizer.Format(
                            "Downloading Codex {0}: {1}%", Version,
                            (int)Math.Min(100, (done + bytes) * 100 / DownloadBytes))),
                        cancellationToken).ConfigureAwait(false);
                    done += file.Size;
                    using (var stream = File.OpenRead(archive))
                    {
                        ExtractSingleFile(stream, Path.Combine(staging, file.FileName));
                    }
                    File.Delete(archive);
                }
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, true);
                }
                Directory.Move(staging, target);
                RemoveOtherVersions(root);
                return Path.Combine(target, "codex.exe");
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

        // Each release archive is a gzip-compressed tar holding one executable. Only regular
        // file entries are read; their names are ignored, so an archive cannot write elsewhere.
        internal static void ExtractSingleFile(Stream archive, string destination)
        {
            using (var gzip = new GZipStream(archive, CompressionMode.Decompress))
            {
                var header = new byte[512];
                while (ReadExactly(gzip, header))
                {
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
                    if (type == '0' || type == '\0')
                    {
                        using (var output = File.Create(destination))
                        {
                            Copy(gzip, output, size);
                        }
                        return;
                    }
                    // Extended headers (pax, GNU long names) precede the file: skip them.
                    Copy(gzip, Stream.Null, size);
                    Copy(gzip, Stream.Null, (512 - size % 512) % 512);
                }
            }
            throw new InvalidOperationException("The Codex archive is not valid.");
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
