using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

namespace Rycia.PackageExporter
{
    internal static class PackageArchive
    {
        // Some editor importers can leave additional entries in Unity's package staging area.
        // Validate Unity's output against our GUID whitelist before any file reaches the destination.
        // Archive entries are streamed, never extracted onto the project or filesystem.
        public static string Prepare(string archive, string[] paths, out int removed, ExportLayout layout = null)
        {
            var expected = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var path in paths)
            {
                var guid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
                if (string.IsNullOrEmpty(guid)) throw new IOException("Asset disappeared before archive validation: " + path);
                expected.Add(guid, path);
            }
            removed = paths.Length == 0 ? 0 : Scan(archive, expected, null);
            if (removed == 0 && (layout == null || (!layout.Rewritten && layout.empty.Count == 0 && layout.prefabCopies.Count == 0))) return archive;
            var filtered = archive + ".verified";
            using (var file = new FileStream(filtered, FileMode.CreateNew, FileAccess.Write))
            using (var output = new GZipStream(file, CompressionLevel.Optimal))
            {
                if (paths.Length > 0) Scan(archive, expected, output, layout);
                if (layout != null)
                    foreach (var folder in layout.empty)
                    {
                        var id = AssetDatabase.AssetPathToGUID(folder, AssetPathToGUIDOptions.OnlyExistingAssets);
                        var meta = File.ReadAllText(folder + ".meta");
                        if (!Regex.IsMatch(id, "^[a-f0-9]{32}$") || !Regex.IsMatch(meta, @"(?m)^guid:\s*" + id + @"\s*$") ||
                            !Regex.IsMatch(meta, @"(?m)^folderAsset:\s*yes\s*$")) throw new IOException("Invalid folder metadata: " + folder);
                        Entry(output, id + "/asset.meta", meta);
                        Entry(output, id + "/pathname", layout.Output(folder));
                    }
                output.Write(new byte[1024], 0, 1024);
            }
            return filtered;
        }

        // Generated entries use short GUID-based tar names. Unicode paths live in the UTF-8 payload.
        internal static void Entry(Stream output, string name, string text)
        {
            using (var bytes = new MemoryStream(new UTF8Encoding(false).GetBytes(text))) Entry(output, name, bytes);
        }

        internal static void Entry(Stream output, string name, Stream data)
        {
            var header = new byte[512];
            void Put(int offset, string value) { Encoding.ASCII.GetBytes(value).CopyTo(header, offset); }
            var size = data.Length - data.Position;
            if (size < 0 || size > 8589934591L || name.Length > 99) throw new IOException("Invalid archive entry size or name.");
            Put(0, name);
            Put(100, "0000644"); Put(108, "0000000"); Put(116, "0000000");
            Put(124, Convert.ToString(size, 8).PadLeft(11, '0'));
            Put(136, "00000000000"); Put(148, "        "); Put(156, "0");
            Put(257, "ustar"); Put(263, "00");
            Put(148, Convert.ToString(header.Sum(b => (int)b), 8).PadLeft(6, '0') + "\0 ");
            output.Write(header, 0, header.Length);
            data.CopyTo(output);
            output.Write(new byte[512], 0, (int)((512 - size % 512) % 512));
        }

        private static int Scan(string archive, Dictionary<string, string> expected, Stream output, ExportLayout layout = null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var removed = 0;
            var buffer = new byte[65536];
            using (var file = File.OpenRead(archive))
            using (var input = new GZipStream(file, CompressionMode.Decompress))
            {
                var header = new byte[512];
                while (true)
                {
                    ReadExactly(input, header, header.Length);
                    if (header.All(b => b == 0)) break;
                    var size = Octal(header, 124, 12);
                    var checksum = Octal(header, 148, 8);
                    long actualChecksum = 0;
                    for (var i = 0; i < header.Length; i++) actualChecksum += i >= 148 && i < 156 ? 32 : header[i];
                    if (checksum != actualChecksum) throw new IOException("Unity produced a corrupt package header.");
                    var name = Field(header, 0, 100).TrimEnd('/');
                    var prefix = Field(header, 345, 155);
                    if (prefix.Length > 0) name = prefix + "/" + name;
                    var slash = name.IndexOf('/');
                    var guid = slash < 0 ? name : name.Substring(0, slash);
                    var leaf = slash < 0 ? "" : name.Substring(slash + 1);
                    var allowed = expected.TryGetValue(guid, out var expectedPath) &&
                        (leaf == "asset" || leaf == "asset.meta" || leaf == "pathname" || leaf == "preview.png" || leaf == "");
                    if (allowed && header[156] != 0 && header[156] != '0' && !(leaf == "" && header[156] == '5'))
                        throw new IOException("Unsupported package entry type: " + name);
                    if (allowed && !seen.Add(name)) throw new IOException("Duplicate entry in Unity's package: " + name);
                    if (!allowed) removed++;
                    var rewrite = allowed && output != null && leaf == "pathname" && layout != null && layout.Output(expectedPath) != expectedPath;
                    var repack = allowed && output != null && layout != null && layout.prefabCopies.ContainsKey(expectedPath) &&
                        (leaf == "asset" || leaf == "preview.png");
                    if (repack && leaf == "asset")
                    {
                        var replacement = layout.prefabCopies[expectedPath];
                        if (string.IsNullOrEmpty(replacement)) throw new IOException("Missing export copy of prefab: " + expectedPath);
                        Entry(output, name, replacement);
                    }
                    var copy = allowed && output != null && !rewrite && !repack;
                    if (copy) output.Write(header, 0, header.Length);
                    var inspect = allowed && (leaf == "pathname" || leaf == "asset.meta");
                    if (inspect && size > 16 * 1024 * 1024) throw new IOException("Unexpectedly large package metadata: " + name);
                    using (var metadata = inspect ? new MemoryStream() : null)
                    {
                        long remaining = size;
                        while (remaining > 0)
                        {
                            var count = (int)Math.Min(remaining, buffer.Length);
                            ReadExactly(input, buffer, count);
                            if (copy) output.Write(buffer, 0, count);
                            metadata?.Write(buffer, 0, count);
                            remaining -= count;
                        }
                        if (inspect)
                        {
                            var text = Encoding.UTF8.GetString(metadata.ToArray()).Trim('\uFEFF', '\0', '\r', '\n');
                            if (leaf == "pathname" && text != expectedPath) throw new IOException("Package path/GUID mismatch: " + text + "; expected " + expectedPath);
                            if (rewrite) Entry(output, name, layout.Output(expectedPath));
                            if (leaf == "asset.meta")
                            {
                                var match = Regex.Match(text, @"(?m)^guid:\s*([0-9a-fA-F]{32})\s*$");
                                if (!match.Success || !match.Groups[1].Value.Equals(guid, StringComparison.OrdinalIgnoreCase))
                                    throw new IOException("Package metadata GUID mismatch: " + expectedPath);
                            }
                        }
                    }
                    var padding = (int)((512 - size % 512) % 512);
                    ReadExactly(input, buffer, padding);
                    if (copy) output.Write(buffer, 0, padding);
                }
            }
            foreach (var asset in expected)
                foreach (var leaf in new[] { "asset", "asset.meta", "pathname" })
                    if (!seen.Contains(asset.Key + "/" + leaf)) throw new IOException("Unity omitted " + leaf + " for " + asset.Value + ". No export was published.");
            return removed;
        }
        private static string Field(byte[] data, int offset, int length)
        {
            return Encoding.UTF8.GetString(data, offset, length).TrimEnd('\0', ' ');
        }
        private static long Octal(byte[] data, int offset, int length)
        {
            var field = Field(data, offset, length).Trim();
            try { return field.Length == 0 ? 0 : Convert.ToInt64(field, 8); }
            catch (Exception e) { throw new IOException("Invalid package header number.", e); }
        }
        private static void ReadExactly(Stream stream, byte[] buffer, int count)
        {
            var position = 0;
            while (position < count)
            {
                var read = stream.Read(buffer, position, count - position);
                if (read == 0) throw new EndOfStreamException("Unity produced a truncated package.");
                position += read;
            }
        }
    }
}
