using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Rycia.PackageExporter
{
    internal static class PrefabActivation
    {
        internal const string Hint = "Enable the root GameObject in the exported copy only. Drop a prefab such as Assets/Avatar.prefab " +
            "or a folder such as Assets/Avatars to match included prefabs recursively. Child objects keep their own active states. " +
            "Runs after Force Repack and works with path rewrites.";

        // Patch only the root's serialized flag. Instantiating and saving a new prefab here
        // could invoke scripts and change local IDs, overrides or nested prefab links.
        internal static string Apply(string path, string edited, bool flattened)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!root) throw new IOException("Force Active cannot load " + path);
            if (root.activeSelf && edited == null) return null;
            var yaml = edited ?? File.ReadAllText(path);
            var failure = new IOException("Force Active could not identify the root of " + path +
                ". Check the prefab and use Force Text serialization.");
            if (!yaml.StartsWith("%YAML", StringComparison.Ordinal)) throw failure;
            bool variant = !flattened && PrefabUtility.GetPrefabAssetType(root) == PrefabAssetType.Variant;
            var target = variant ? PrefabUtility.GetCorrespondingObjectFromSource(root) : root;
            if (!target || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target, out var guid, out long id) || id == 0)
                throw failure;
            var headers = Regex.Matches(yaml, @"(?m)^--- !u!(?<type>\d+) &(?<id>-?\d+)(?: stripped)?\r?$");
            for (int i = 0; i < headers.Count; i++)
            {
                var header = headers[i];
                if (variant ? header.Groups["type"].Value != "1001" :
                    header.Groups["type"].Value != "1" || header.Groups["id"].Value != id.ToString()) continue;
                int start = header.Index, end = i + 1 < headers.Count ? headers[i + 1].Index : yaml.Length;
                var block = yaml.Substring(start, end - start);
                if (!variant)
                {
                    var flag = Regex.Match(block, @"(?m)^  m_IsActive: ([01])\r?$");
                    if (!flag.Success) throw failure;
                    return SetFlag(yaml, start + flag.Groups[1].Index);
                }
                // A variant can inherit an inactive root with no m_IsActive override at all.
                // Match the direct parent and its root file ID, never a child's override.
                if (!Regex.IsMatch(block, @"(?m)^    m_TransformParent: \{fileID: 0\}\r?$") ||
                    !Regex.IsMatch(block, @"(?m)^  m_SourcePrefab: \{fileID: -?\d+, guid: " + guid + @",")) continue;
                var reference = "{fileID: " + id + ", guid: " + guid + ", type: 3}";
                var property = Regex.Match(block, @"(?m)^    - target: " + Regex.Escape(reference) +
                    @"\r?\n      propertyPath: m_IsActive\r?\n      value: ([01])\r?$");
                if (property.Success) return SetFlag(yaml, start + property.Groups[1].Index);
                var list = Regex.Match(block, @"(?m)^    m_Modifications:(?: \[\])?(\r?\n)");
                if (!list.Success) throw failure;
                var nl = list.Groups[1].Value;
                var replacement = "    m_Modifications:" + nl + "    - target: " + reference + nl +
                    "      propertyPath: m_IsActive" + nl + "      value: 1" + nl + "      objectReference: {fileID: 0}" + nl;
                return yaml.Remove(start + list.Index, list.Length).Insert(start + list.Index, replacement);
            }
            throw failure;
        }

        static string SetFlag(string yaml, int index) =>
            yaml[index] == '1' ? yaml : yaml.Remove(index, 1).Insert(index, "1");
    }
}
