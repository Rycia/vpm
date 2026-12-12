using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;

namespace Rycia.PackageExporter
{
    internal sealed partial class DependencyResolver
    {
        private Dictionary<string, string> scriptNames;
        // Preserve literals before stripping comments (paths and URLs can contain slashes).
        private static readonly Regex Tokens = new Regex(
            @"@""(?:""""|[^""])*""|""(?:\\.|[^""\\\r\n])*""|'(?:\\.|[^'\\\r\n])*'|//[^\r\n]*|/\*[\s\S]*?\*/");
        private static readonly Regex TypeUse = new Regex(
            @"\b([A-Za-z_]\w*)\b\s*(?=\.|<|\[|\?|[A-Za-z_]\w*\s*[=;,)({])|(?:\bnew\s+|\btypeof\s*\(\s*|[<:]\s*)([A-Za-z_]\w*)\b");

        private void InspectScript(string path, HashSet<string> paths, DependencyInfo info)
        {
            if (!File.Exists(path)) return;
            InspectScriptSource(path, File.ReadAllText(path), paths, info);
        }

        internal void InspectScriptSource(string path, string source, HashSet<string> paths, DependencyInfo info)
        {
            var folder = Path.GetDirectoryName(path)?.Replace('\\', '/');
            var code = Tokens.Replace(source, token =>
            {
                var value = token.Value;
                if (value.StartsWith("/") || value.StartsWith("'")) return " ";
                var literal = value.StartsWith("@") ? value.Substring(2, value.Length - 3)
                    : value.Substring(1, value.Length - 2).Replace(@"\\", "/");
                literal = literal.Replace('\\', '/');
                if (literal.Length == 0 || literal.IndexOfAny(new[] { '\n', '\r', '*', '?', ':', '"', '<', '>', '|' }) >= 0) return " ";
                var prefix = source.Substring(Math.Max(0, token.Index - 100), Math.Min(100, token.Index));
                if (Regex.IsMatch(prefix, @"\bResources\s*\.\s*Load(?:All|Async)?(?:<[^>]+>)?\s*\(\s*$"))
                {
                    var suffix = "/Resources/" + literal;
                    foreach (var candidate in ProjectPaths)
                    {
                        var noExtension = candidate.Substring(0, candidate.Length - Path.GetExtension(candidate).Length);
                        if (noExtension.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
                            (prefix.Contains("LoadAll") && candidate.IndexOf(suffix + "/", StringComparison.OrdinalIgnoreCase) >= 0))
                            Add(paths, candidate, path);
                    }
                }
                else if (Regex.IsMatch(literal, "^[a-fA-F0-9]{32}$") && prefix.Contains("GUIDToAssetPath"))
                    AddGuid(literal, path, paths, info);
                else if (Path.HasExtension(literal) && !literal.StartsWith("/"))
                {
                    bool absolute = literal.StartsWith("Assets/") || literal.StartsWith("Packages/");
                    if (!absolute && !Regex.IsMatch(prefix, @"\b(?:Path\s*\.\s*Combine|LoadAssetAtPath)\b[^;]*$")) return " ";
                    var candidate = NormalizeAssetPath(absolute ? literal : folder + "/" + literal);
                    if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(candidate, AssetPathToGUIDOptions.OnlyExistingAssets)))
                    {
                        Add(paths, candidate, path);
                        info.reasons[candidate] = "Asset path in script";
                    }
                }
                return " ";
            });

            // A helper may have no serialized MonoScript reference. Require a unique project
            // filename and a matching declaration, and ignore mentions in comments and strings.
            if (scriptNames == null)
                scriptNames = ProjectPaths.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                    .GroupBy(p => Path.GetFileNameWithoutExtension(p)).Where(g => g.Count() == 1)
                    .ToDictionary(g => g.Key, g => g.First());
            var checkedNames = new HashSet<string>();
            foreach (Match match in TypeUse.Matches(code))
            {
                var name = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                if (!checkedNames.Add(name) || !scriptNames.TryGetValue(name, out var candidate) ||
                    candidate == path || !File.Exists(candidate)) continue;
                if (!Regex.IsMatch(Tokens.Replace(File.ReadAllText(candidate), " "), @"\b(?:class|struct|enum|interface|record)\s+" + name + @"\b")) continue;
                Add(paths, candidate, path);
                info.reasons[candidate] = "Probable helper type in script (name match)";
            }
        }
    }
}
