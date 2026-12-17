using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Rycia.PackageExporter
{
    // Only the latest complete VRChat asset-bundle report in this editor's log.
    // Parsing runs off the editor thread and never writes a second copy of the log.
    internal sealed class PackageBuildReport
    {
        internal struct Entry { public long bytes; public double percent; }
        internal readonly Dictionary<string, Entry> assets = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        internal string compressed, error;
        private const string NoReport = "No complete VRChat build report is in this editor log! Build an avatar or world, then click \"Read log\".";
        private static readonly Regex Row = new Regex(
            @"^\s*(\d+(?:[.,]\d+)?)\s*([kmgt]?i?b|bytes?)\s+(\d+(?:[.,]\d+)?)\s*%\s+((?:Assets|Packages)[\\/].+?)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        internal static PackageBuildReport Read(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    // A long-running editor may have accumulated gigabytes of unrelated messages.
                    const int limit = 64 * 1024 * 1024;
                    if (stream.Length > limit) stream.Seek(-limit, SeekOrigin.End);
                    using (var reader = new StreamReader(stream)) return Parse(reader);
                }
            }
            catch (Exception e) { return new PackageBuildReport { error = "Cannot read the current editor log. " + e.Message }; }
        }

        internal static PackageBuildReport Parse(TextReader input)
        {
            PackageBuildReport latest = null, pending = null;
            var listing = false;
            string line;
            while ((line = input.ReadLine()) != null)
            {
                if (!listing && (line.IndexOf(".vrca", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf(".vrcw", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (line.IndexOf("avtr", StringComparison.OrdinalIgnoreCase) >= 0 &&
                     line.IndexOf(".prefab.unity3d", StringComparison.OrdinalIgnoreCase) >= 0)))
                {
                    pending = new PackageBuildReport();
                    continue;
                }
                if (pending == null) continue;
                if (!listing)
                {
                    var text = line.TrimStart();
                    if ((text.StartsWith("Compressed Size", StringComparison.OrdinalIgnoreCase) ||
                        text.StartsWith("Total Compressed Size", StringComparison.OrdinalIgnoreCase)) && text.Contains(":"))
                        pending.compressed = text.Substring(text.IndexOf(':') + 1).Trim();
                    if (!string.IsNullOrEmpty(pending.compressed) && text.StartsWith("Used Assets", StringComparison.OrdinalIgnoreCase)
                        && text.IndexOf("uncompressed size", StringComparison.OrdinalIgnoreCase) >= 0) listing = true;
                    continue;
                }
                if (line.TrimStart().StartsWith("-------", StringComparison.Ordinal))
                {
                    latest = pending;
                    pending = null;
                    listing = false;
                    continue;
                }
                var match = Row.Match(line);
                if (!match.Success) continue;
                if (!double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var size) ||
                    !double.TryParse(match.Groups[3].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var share)) continue;
                var exponent = Math.Max(0, "bkmgt".IndexOf(char.ToLowerInvariant(match.Groups[2].Value[0])));
                var asset = match.Groups[4].Value.Replace('\\', '/');
                pending.assets.TryGetValue(asset, out var entry);
                entry.bytes += (long)Math.Round(size * Math.Pow(1024, exponent));
                entry.percent += share;
                pending.assets[asset] = entry;
            }
            return latest ?? new PackageBuildReport { error = NoReport };
        }
    }
}
