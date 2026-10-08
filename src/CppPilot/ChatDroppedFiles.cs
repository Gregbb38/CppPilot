using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace CppPilot
{
    internal static class ChatDroppedFiles
    {
        private static readonly string[] ProjectFormats =
        {
            "CF_VSSTGPROJECTITEMS", "CF_VSREFPROJECTITEMS"
        };

        internal static bool HasFileData(IDataObject data)
        {
            return data.GetDataPresent(DataFormats.FileDrop)
                || ProjectFormats.Any(format => data.GetDataPresent(format, false));
        }

        internal static IReadOnlyList<string> GetPaths(
            IDataObject data, Func<string, string?> resolveProjectItem)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (data.GetDataPresent(DataFormats.FileDrop)
                    && data.GetData(DataFormats.FileDrop) is string[] files)
                {
                    foreach (var file in files.Where(File.Exists))
                    {
                        paths.Add(file);
                    }
                }

                foreach (var format in ProjectFormats)
                {
                    if (!data.GetDataPresent(format, false))
                    {
                        continue;
                    }

                    // VS project formats contain a DROPFILES header followed by
                    // project reference strings, rather than Windows file paths.
                    var payload = data.GetData(format, false);
                    var bytes = payload is MemoryStream stream
                        ? stream.ToArray()
                        : payload as byte[];
                    if (bytes == null || bytes.Length < 20)
                    {
                        continue;
                    }

                    var offset = BitConverter.ToUInt32(bytes, 0);
                    var unicode = BitConverter.ToUInt32(bytes, 16) != 0;
                    if (offset < 20 || offset >= bytes.Length
                        || (unicode && (bytes.Length - offset) % 2 != 0))
                    {
                        continue;
                    }

                    var encoding = unicode ? Encoding.Unicode : Encoding.Default;
                    var references = encoding.GetString(bytes, (int)offset, bytes.Length - (int)offset)
                        .Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var reference in references)
                    {
                        var path = resolveProjectItem(reference);
                        if (path != null && File.Exists(path))
                        {
                            paths.Add(path);
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is COMException
                || exception is IOException || exception is ArgumentException)
            {
                CppPilotLog.Error("CppPilot could not read dropped files.", exception);
            }

            return paths.ToArray();
        }
    }
}
