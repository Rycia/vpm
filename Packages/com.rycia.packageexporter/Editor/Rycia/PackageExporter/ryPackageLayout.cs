using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Rycia.PackageExporter
{
    [Serializable]
    internal sealed class ExportRewrite
    {
        public bool enabled = true;
        public AssetReference source = new AssetReference();
        public string destination = "Assets/";
    }

    // All keys used by selection, dependencies and the AssetDatabase are original paths.
    internal sealed class ExportLayout
    {
        private readonly List<KeyValuePair<string, string>> mappings = new List<KeyValuePair<string, string>>();
        public readonly List<string> errors = new List<string>();
        public readonly List<string> empty = new List<string>();
        public readonly Dictionary<string, string> prefabCopies = new Dictionary<string, string>();
        public readonly HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool Rewritten { get { return mappings.Count != 0; } }

        public string Output(string original)
        {
            foreach (var entry in mappings)
                if (AssetPaths.Under(original, entry.Key))
                    return entry.Value + original.Substring(entry.Key.Length);
            return original;
        }

        private static IEnumerable<string> Parents(string path)
        {
            for (int slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/'))
            {
                path = path.Substring(0, slash);
                yield return path;
            }
        }

        internal static bool SafeDestination(string value)
        {
            if (value == "Assets") return true;
            if (!value.StartsWith("Assets/", StringComparison.Ordinal) || AssetPaths.Under(value, "Assets/RyciaCommissionSetup") ||
                AssetPaths.Under(value, "Assets/_RyciaPackageImporter")) return false;
            foreach (var segment in value.Split('/').Skip(1))
                if (segment.Length == 0 || segment != segment.Trim() || segment.EndsWith(".") ||
                    segment.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || segment.Any(char.IsControl) ||
                    segment.IndexOfAny("<>:\"|?*\\".ToCharArray()) >= 0 || ShaderGuard.IsCacheName(segment) ||
                    Regex.IsMatch(segment, @"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)", RegexOptions.IgnoreCase))
                    return false;
            return true;
        }

        public void Build(PackageConfiguration config, Evaluation evaluation)
        {
            foreach (var rule in config.rewrites.Where(r => r.enabled))
            {
                var from = rule.source.Resolve();
                var to = (rule.destination ?? "").Replace('\\', '/').TrimEnd('/');
                if (string.IsNullOrEmpty(from) || !from.StartsWith("Assets/") || !AssetDatabase.IsValidFolder(from))
                    errors.Add("Rewrite paths - choose an existing source folder under Assets.");
                else if (!SafeDestination(to))
                    errors.Add("Rewrite paths - choose a valid destination under Assets outside protected shader folders: " + to);
                else if (mappings.Any(p => p.Key.Equals(from, StringComparison.OrdinalIgnoreCase)))
                    errors.Add("Rewrite paths - only one active destination per source folder: " + from);
                else mappings.Add(new KeyValuePair<string, string>(from, to));
            }
            mappings.Sort((a, b) => b.Key.Length.CompareTo(a.Key.Length));

            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in evaluation.ExportPaths)
            {
                var output = Output(path);
                if (files.TryGetValue(output, out var first))
                    errors.Add("Both " + first + " and " + path + " would export to " + output);
                else files.Add(output, path);
                folders.UnionWith(Parents(output));
            }
            // Explicit inclusion is the only way a folder without exported children gets a record.
            var explicitFolders = config.rules.Where(r => r.enabled && r.type == RuleType.IncludeFolders)
                .SelectMany(r => r.references).Select(r => r.Resolve()).Where(p => !string.IsNullOrEmpty(p) && p != "Assets")
                .Distinct().OrderByDescending(p => p.Length);
            foreach (var path in explicitFolders)
            {
                if (!evaluation.assets.TryGetValue(path, out var asset) || !asset.included || !AssetDatabase.IsValidFolder(path)) continue;
                var output = Output(path);
                if (output == "Assets" || folders.Contains(output)) continue;
                if (empty.Any(p => Output(p).Equals(output, StringComparison.OrdinalIgnoreCase)))
                { errors.Add("Two empty folders would export to " + output); continue; }
                empty.Add(path);
                folders.UnionWith(Parents(output));
            }
            foreach (var path in empty) folders.Add(Output(path));
            foreach (var file in files.Keys)
                if (folders.Contains(file)) errors.Add("The export uses this path as both a file and a folder: " + file);
        }
    }

    public sealed partial class ryPackageExporter
    {
        private void ShowExport(string file)
        {
            if (!File.Exists(file))
            {
                EditorUtility.DisplayDialog("Last Export Unavailable", "The exported file was moved or removed!\n" + file, "OK");
                return;
            }
            var relative = FileUtil.GetProjectRelativePath(file.Replace('\\', '/'));
            if (!string.IsNullOrEmpty(relative) && relative.StartsWith("Assets/"))
            {
                if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(relative)))
                    AssetDatabase.ImportAsset(relative, ImportAssetOptions.ForceSynchronousImport);
                var asset = AssetDatabase.LoadMainAssetAtPath(relative);
                if (asset != null)
                {
                    EditorUtility.FocusProjectWindow();
                    Selection.activeObject = asset;
                    EditorGUIUtility.PingObject(asset);
                    return;
                }
            }
            EditorUtility.RevealInFinder(file);
        }

        private void DrawRewrites(PackageConfiguration config)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Rewrite Export Paths", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Applied once after selection and dependencies. The most specific source folder wins. Project files stay in place.", EditorStyles.wordWrappedMiniLabel);
            foreach (var rewrite in config.rewrites.ToArray())
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    Undo.RecordObject(Settings, "Edit Package Path Rewrite");
                    EditorGUI.BeginChangeCheck();
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        rewrite.enabled = EditorGUILayout.ToggleLeft("Rewrite Folder & Contents", rewrite.enabled, EditorStyles.boldLabel);
                        if (GUILayout.Button("Remove", GUILayout.Width(70))) Later(() => config.rewrites.Remove(rewrite));
                    }
                    using (new EditorGUI.DisabledScope(!rewrite.enabled))
                    {
                        const string hint = "Drag an existing folder here, e.g. \"Assets/CoolStuffHere\". Rules and references always use this original location.";
                        GUILayout.Label(new GUIContent("From (project folder)", hint), EditorStyles.miniLabel);
                        ReferenceField(rewrite.source, true, hint);
                        var tip = "Enter \"Assets\" for the project root or a full output folder, e.g. \"Assets/YourName/ReallycoolSkin\". Child paths are preserved.";
                        GUILayout.Label(new GUIContent("To (folder inside the package)", tip), EditorStyles.miniLabel);
                        rewrite.destination = EditorGUILayout.TextField(rewrite.destination);
                        FieldTooltip(tip);
                    }
                    if (EditorGUI.EndChangeCheck()) { Settings.Persist(); Dirty(); }
                }
            }
            if (GUILayout.Button(new GUIContent("+ Rewrite Folder Paths", "Remap a folder recursively in the exported archive only.")))
                Later(() => config.rewrites.Add(new ExportRewrite()));
        }
    }
}
