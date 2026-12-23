using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Rycia.PackageExporter
{
    internal sealed class FilenamePreview
    {
        public string directory, filename, warning, error;
        public string FullPath { get { return Path.Combine(directory, filename); } }
    }

    internal static class PackageFilename
    {
        internal const string ImporterSuffix = " (Rycia's Package Importer)";
        internal static string ImporterName(string filename) =>
            Path.GetFileNameWithoutExtension(filename) + ImporterSuffix + ".unitypackage";

        internal static string StandardName(string filename)
        {
            var stem = Path.GetFileNameWithoutExtension(filename);
            return stem.EndsWith(ImporterSuffix, StringComparison.OrdinalIgnoreCase)
                ? stem.Substring(0, stem.Length - ImporterSuffix.Length) + ".unitypackage" : filename;
        }

        public static FilenamePreview Resolve(PackageConfiguration config, DateTime date)
        {
            var result = new FilenamePreview();
            result.directory = EffectiveDirectory(config.directory, out result.warning);
            try { result.filename = ResolveName(config.filename, result.directory, date, config.subrelease, bothFormats: config.BothFormats); }
            catch (Exception e) { result.error = e.Message; result.filename = config.filename; }
            return result;
        }
        public static string EffectiveDirectory(string configured, out string warning)
        {
            warning = null;
            if (string.IsNullOrWhiteSpace(configured)) return Path.GetFullPath(Application.dataPath);
            try
            {
                var path = Path.GetFullPath(configured);
                if (!Directory.Exists(path)) throw new IOException("Directory does not exist or is unavailable.");
                // Enumeration detects inaccessible directories without writing probe files while drawing previews.
                using (var enumerator = Directory.EnumerateFileSystemEntries(path).GetEnumerator()) enumerator.MoveNext();
                if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0 && new DirectoryInfo(path).Root.FullName == path)
                    throw new IOException("The destination is read-only.");
                return path;
            }
            catch (Exception e)
            {
                warning = "Using Assets because '" + configured + "' is unavailable: " + e.Message;
                return Path.GetFullPath(Application.dataPath);
            }
        }

        public static string ResolveName(string template, string directory, DateTime date, bool subrelease = false, string existingName = null, bool bothFormats = false)
        {
            if (string.IsNullOrWhiteSpace(template)) throw new ArgumentException("Enter a package filename.");
            if (template.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase)) template = template.Substring(0, template.Length - 13);
            var preview = new StringBuilder();
            var pattern = new StringBuilder("^");
            var versionUsed = false;
            var position = 0;
            foreach (Match match in Regex.Matches(template, "<([^<>]+)>"))
            {
                var literal = template.Substring(position, match.Index - position);
                preview.Append(literal); pattern.Append(Regex.Escape(literal));
                var token = match.Groups[1].Value;
                if (token == "version")
                {
                    preview.Append("<version>");
                    pattern.Append(versionUsed ? @"\k<release>" : @"(?<release>v(?<major>[0-9]+)(?:\.(?<minor>[0-9]+))?)");
                    versionUsed = true;
                }
                else
                {
                    var datePattern = new StringBuilder();
                    preview.Append(ResolveDate(token, date, datePattern));
                    pattern.Append(datePattern);
                }
                position = match.Index + match.Length;
            }
            var end = template.Substring(position);
            preview.Append(end); pattern.Append(Regex.Escape(end)); pattern.Append(@"\.unitypackage$");
            var filename = preview.ToString();
            Validate(filename.Replace("<version>", "v1"));
            var regex = new Regex(pattern.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (existingName != null)
            {
                if (!regex.IsMatch(existingName) || Path.GetFileName(existingName) != existingName)
                    throw new ArgumentException("Choose an existing build that matches this configuration's filename template.");
                Validate(Path.GetFileNameWithoutExtension(existingName));
                return existingName;
            }
            if (versionUsed)
            {
                long major = 0, minor = 0;
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    var match = regex.Match(Path.GetFileName(file));
                    if (!match.Success && bothFormats && file.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase))
                        match = regex.Match(StandardName(Path.GetFileName(file)));
                    if (!match.Success) continue;
                    long part = 0;
                    if (!long.TryParse(match.Groups["major"].Value, out var number) ||
                        (match.Groups["minor"].Success && !long.TryParse(match.Groups["minor"].Value, out part)))
                        throw new ArgumentException("An existing version number is too large.");
                    if (number > major) { major = number; minor = part; }
                    else if (number == major) minor = Math.Max(minor, part);
                }
                var release = subrelease
                    ? Math.Max(major, 1).ToString(CultureInfo.InvariantCulture) + "." + checked(minor + 1).ToString(CultureInfo.InvariantCulture)
                    : checked(major + 1).ToString(CultureInfo.InvariantCulture);
                filename = filename.Replace("<version>", "v" + release);
            }
            Validate(filename);
            return filename + ".unitypackage";
        }

        private static string ResolveDate(string token, DateTime date, StringBuilder pattern)
        {
            var output = new StringBuilder();
            var componentSeen = false;
            for (var i = 0; i < token.Length;)
            {
                var remaining = token.Substring(i).ToLowerInvariant();
                string part = null;
                foreach (var candidate in new[] { "yyyy", "yy", "mm", "dd", "m", "d" })
                    if (remaining.StartsWith(candidate, StringComparison.Ordinal)) { part = candidate; break; }
                if (part != null)
                {
                    componentSeen = true;
                    if (part == "yyyy") { output.Append(date.Year.ToString("D4")); pattern.Append("[0-9]{4}"); }
                    else if (part == "yy") { output.Append((date.Year % 100).ToString("D2")); pattern.Append("[0-9]{2}"); }
                    else if (part == "mm" || part == "m") { output.Append(date.Month.ToString("D2")); pattern.Append("(?:0[1-9]|1[0-2])"); }
                    else { output.Append(date.Day.ToString("D2")); pattern.Append("(?:0[1-9]|[12][0-9]|3[01])"); }
                    i += part.Length;
                }
                else
                {
                    var c = token[i++];
                    if (!"/-_. :\\".Contains(c.ToString())) throw new ArgumentException("Unsupported placeholder <" + token + ">. Use <version> or date components yyyy, yy, mm and dd.");
                    if (c == '/' || c == '\\' || c == ':') c = '-';
                    output.Append(c); pattern.Append(Regex.Escape(c.ToString()));
                }
            }
            if (!componentSeen) throw new ArgumentException("Unsupported placeholder <" + token + ">.");
            return output.ToString();
        }
        private static void Validate(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.EndsWith(".") || name.EndsWith(" ") || name.Length > 200 ||
                Regex.IsMatch(name, "[<>:\"/\\\\|?*\\x00-\\x1f]") || Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)", RegexOptions.IgnoreCase))
                throw new ArgumentException("Invalid filename. Remove unsupported placeholders, reserved names, trailing spaces, dots, or the filename characters \"< > : \" / \\ | ? *\".");
        }
    }
}
