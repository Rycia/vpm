using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rycia.PackageExporter
{
    internal sealed partial class DependencyResolver
    {
        // Read the effective hierarchy, including inactive objects. Raw variant YAML and
        // AssetDatabase dependencies also include the base and the data it overrides.
        internal static DependencyInfo EditedPrefab(string path, ExportLayout layout, string stagedYaml, HashSet<Transform> removed, bool flatten)
        {
            var rule = flatten ? "Force Repack" : "Remove EditorOnly";
            var info = new DependencyInfo();
            var paths = new HashSet<string>();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!source) layout.errors.Add(rule + " could not load " + path);
            else
            {
                foreach (var transform in source.GetComponentsInChildren<Transform>(true))
                {
                    if (removed != null && removed.Contains(transform)) continue;
                    // Native prefab links are dependencies even when no component refers to the source.
                    if (!flatten)
                    {
                        var parent = PrefabUtility.GetCorrespondingObjectFromSource(transform.gameObject);
                        if (parent) Add(paths, AssetDatabase.GetAssetPath(parent), path);
                    }
                    foreach (var component in transform.GetComponents<Component>())
                    {
                        if (component == null)
                        {
                            layout.errors.Add(rule + " could not preserve a missing script on " + transform.name + " in \"" + path + "\" Prefabs cannot save with missing scripts. Remove the missing script reference and try again.");
                            continue;
                        }
                        InspectObject(component, path, paths, info, unpacked: true);
                    }
                }
            }
            // Unity can serialize references (including managed fields and inherited overrides)
            // that were not exposed by the component iterator. Only scan the edited copy.
            if (stagedYaml != null) InspectRepackedReferences(path, stagedYaml, paths, info, rule);
            info.paths.AddRange(paths.OrderBy(p => p, StringComparer.Ordinal));
            return info;
        }

        internal static void InspectRepackedReferences(string path, string yaml, HashSet<string> paths, DependencyInfo info, string rule = "Force Repack")
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Regex.Matches(yaml, @"\bguid:\s*([0-9a-fA-F]{32})\b"))
            {
                var guid = match.Groups[1].Value;
                if (!seen.Add(guid)) continue;
                var count = paths.Count;
                AddGuid(guid, path, paths, info);
                if (paths.Count > count)
                {
                    var child = AssetDatabase.GUIDToAssetPath(guid);
                    info.reasons[child] = "Serialized in the edited prefab";
                    info.warnings.Add(rule + " found an additional reference in \"" + path + "\"\n" + child);
                }
            }
        }
    }

    internal static class PrefabRepack
    {
        public const string Hint = "\"Force Repack\" unpacks included prefabs completely and saves them as original prefabs in the export. " +
            "Drag prefabs or folders here. A variant no longer pulls in its parent or assets used only by that parent. " +
            "Other rules still include files they select. Child variants stay linked when their parent is also selected for repacking.";

        public const string EditorOnlyHint = "Drop a prefab (Assets/Avatar.prefab) or folder (Assets/Avatars) to match included prefabs recursively. " +
            "Remove children tagged EditorOnly and their entire subtrees, even when inactive. Variant and nested prefab links stay intact unless Force Repack applies. " +
            "A tagged root blocks export. Source files and assets selected by other rules are unchanged.";

        public static HashSet<Transform> EditorOnlyObjects(string path, ExportLayout layout)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!root || root.CompareTag("EditorOnly"))
            {
                layout.errors.Add(!root ? "Remove EditorOnly cannot load " + path :
                    "Remove EditorOnly found an EditorOnly root in " + path + ". Exclude the prefab or change the rule target.");
                return null;
            }
            var removed = new HashSet<Transform>();
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child != root.transform && (removed.Contains(child.parent) || child.CompareTag("EditorOnly")))
                    removed.Add(child);
            return removed.Count > 0 ? removed : null;
        }

        public static bool KeepVariant(string path, HashSet<string> selected, ResolvedAsset asset)
        {
            // Only an independently included ancestor can keep a variant linked. Matching a
            // parent by folder alone must never bring a private source into the export.
            var current = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var seen = new HashSet<int>();
            while (current && seen.Add(current.GetInstanceID()) && PrefabUtility.GetPrefabAssetType(current) == PrefabAssetType.Variant)
            {
                current = PrefabUtility.GetCorrespondingObjectFromSource(current);
                if (!current) break;
                var parent = AssetDatabase.GetAssetPath(current);
                if (!selected.Contains(parent)) continue;
                asset.notes.Add("\"Force Repack\" preserves this variant's link to \"" + parent + "\".");
                return true;
            }
            return false;
        }

        public static bool IsPrefab(string path) => !string.IsNullOrEmpty(path) &&
            path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);

        public static bool Valid(string path) => !string.IsNullOrEmpty(path) &&
            (IsPrefab(path) || AssetPaths.Under(path, "Assets") && AssetDatabase.IsValidFolder(path));

        public static string[] Targets(bool enabled, List<AssetReference> targets, string label, ExportLayout layout)
        {
            if (!enabled) return Array.Empty<string>();
            var paths = new List<string>();
            foreach (var reference in targets)
            {
                var path = reference.Resolve();
                if (!Valid(path) || string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)))
                    layout.errors.Add(label + " - missing prefab or folder: \"" + reference.path + "\"");
                else paths.Add(path);
            }
            if (paths.Count == 0) layout.errors.Add(label + " - drag a prefab or folder into the rule, or disable it.");
            return paths.Distinct().ToArray();
        }

        public static string Build(string path, HashSet<Transform> removed, bool flatten)
        {
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var rule = flatten ? "Force Repack" : "Remove EditorOnly";
            if (!original) throw new IOException(rule + " cannot open " + path);
            var scene = flatten ? EditorSceneManager.NewPreviewScene() : default;
            GameObject instance = null;
            string folder = null, temp = null;
            try
            {
                var id = AssetDatabase.CreateFolder("Assets", "__RyciaRepack_" + Guid.NewGuid().ToString("N"));
                folder = AssetDatabase.GUIDToAssetPath(id);
                if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/__RyciaRepack_", StringComparison.Ordinal))
                    throw new IOException("Could not create temporary prefab staging folder.");
                temp = folder + "/" + Path.GetFileName(path);
                if (flatten)
                {
                    instance = (GameObject)PrefabUtility.InstantiatePrefab(original, scene);
                    if (!instance) throw new IOException("Could not instantiate " + path);
                    PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    instance.name = original.name;
                }
                else
                {
                    // Edit an exact copy in isolation. Unity records inherited deletions as
                    // removal overrides and keeps the variant and nested instance IDs.
                    File.Copy(path, temp);
                    AssetDatabase.ImportAsset(temp, ImportAssetOptions.ForceSynchronousImport);
                    instance = PrefabUtility.LoadPrefabContents(temp);
                }
                if (removed != null)
                    foreach (var child in instance.GetComponentsInChildren<Transform>(true))
                        if (child && child != instance.transform && child.CompareTag("EditorOnly"))
                            Object.DestroyImmediate(child.gameObject);
                var saved = PrefabUtility.SaveAsPrefabAsset(instance, temp, out var success);
                var expected = flatten ? PrefabAssetType.Regular : PrefabUtility.GetPrefabAssetType(original);
                if (!success || !saved || PrefabUtility.GetPrefabAssetType(saved) != expected)
                    throw new IOException("Unity did not preserve the expected prefab type.");
                var yaml = File.ReadAllText(temp);
                if (!yaml.StartsWith("%YAML", StringComparison.Ordinal) || flatten && Regex.IsMatch(yaml, @"(?m)^--- !u!1001 "))
                    throw new IOException("Use Force Text serialization and make sure all nested prefabs can be unpacked.");

                // Keep the original GUID in asset.meta. Restore local IDs as well, so child
                // variants, scene instances and references to individual components survive.
                var oldGuid = AssetDatabase.AssetPathToGUID(path);
                var newGuid = AssetDatabase.AssetPathToGUID(temp);
                var ids = new Dictionary<long, long>();
                var used = new HashSet<long>();
                void Pair(Object before, Object after)
                {
                    if (!before || !after || before.GetType() != after.GetType() ||
                        !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(before, out var originalGuid, out long oldId) ||
                        !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(after, out var savedGuid, out long newId) ||
                        originalGuid != oldGuid || savedGuid != newGuid || oldId == 0 || newId == 0 || !used.Add(oldId))
                        throw new IOException("Cannot preserve the object identifier for " + (before ? before.name : "a missing component") + ".");
                    if (!flatten && (oldId != newId || PrefabUtility.GetCorrespondingObjectFromSource(before) !=
                        PrefabUtility.GetCorrespondingObjectFromSource(after)))
                        throw new IOException("Unity changed the identifier or prefab link of " + before.name + ".");
                    ids.Add(newId, oldId);
                }
                void MatchHierarchy(Transform before, Transform after)
                {
                    if (before.name != after.name || (removed != null && after.CompareTag("EditorOnly")))
                        throw new IOException("Hierarchy changed while editing " + before.name);
                    Pair(before.gameObject, after.gameObject);
                    var a = before.GetComponents<Component>();
                    var b = after.GetComponents<Component>();
                    if (a.Length != b.Length) throw new IOException("Component count changed on " + before.name);
                    for (int i = 0; i < a.Length; i++) Pair(a[i], b[i]);
                    int next = 0;
                    for (int i = 0; i < before.childCount; i++)
                    {
                        var child = before.GetChild(i);
                        if (removed != null && removed.Contains(child)) continue;
                        if (next >= after.childCount) throw new IOException("Missing child on " + before.name);
                        MatchHierarchy(child, after.GetChild(next++));
                    }
                    if (next != after.childCount) throw new IOException("Unexpected child on " + before.name);
                }
                MatchHierarchy(original.transform, saved.transform);
                if (!flatten)
                {
                    if (yaml.Contains(newGuid)) throw new IOException("Unexpected reference to the temporary prefab.");
                    return yaml;
                }
                return RestoreIds(yaml, ids, oldGuid, newGuid);
            }
            catch (Exception ex) { throw new IOException(rule + " failed for " + path + ". " + ex.Message, ex); }
            finally
            {
                if (flatten) EditorSceneManager.ClosePreviewScene(scene);
                else if (instance) PrefabUtility.UnloadPrefabContents(instance);
                if (temp != null && File.Exists(temp)) AssetDatabase.DeleteAsset(temp);
                if (temp != null && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                    AssetDatabase.DeleteAsset(folder);
            }
        }

        internal static string RestoreIds(string yaml, Dictionary<long, long> ids, string original, string temporary)
        {
            var found = new HashSet<long>();
            var result = Regex.Replace(yaml,
                @"(?m)(?<prefix>^--- !u!\d+ &|\{fileID: )(?<id>-?\d+)(?<suffix>(?= *\r?$)|(?=\})|, guid: " + temporary + @")",
                match =>
                {
                    var id = long.Parse(match.Groups["id"].Value);
                    if (id == 0) return match.Value;
                    if (!ids.TryGetValue(id, out var old)) throw new IOException("Unknown local prefab reference " + id);
                    if (match.Value.StartsWith("---", StringComparison.Ordinal)) found.Add(id);
                    return match.Groups["prefix"].Value + old.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                        match.Groups["suffix"].Value.Replace(temporary, original);
                });
            if (found.Count != ids.Count || result.Contains(temporary)) throw new IOException("Incomplete prefab identifier mapping.");
            return result;
        }
    }

    public sealed partial class ryPackageExporter
    {
        private void DrawPrefabRule(string label, string hint, List<AssetReference> targets,
            bool current, Action<bool> setEnabled, Action hide)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var enabled = EditorGUILayout.ToggleLeft(new GUIContent(label, hint), current, EditorStyles.boldLabel);
                    if (enabled != current) Change(() => setEnabled(enabled));
                    if (GUILayout.Button("Remove", GUILayout.Width(100)))
                        Later(() =>
                        {
                            targets.Clear();
                            setEnabled(false);
                            hide();
                        });
                }
                using (new EditorGUI.DisabledScope(!current))
                {
                    foreach (var reference in targets.ToArray())
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            var path = reference.Resolve();
                            var item = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path);
                            var next = EditorGUILayout.ObjectField(item, typeof(Object), false);
                            FieldTooltip(hint);
                            if (next != item && next && PrefabRepack.Valid(AssetDatabase.GetAssetPath(next)))
                                Change(() => targets[targets.IndexOf(reference)] = AssetReference.FromPath(AssetDatabase.GetAssetPath(next)));
                            if (GUILayout.Button("−", GUILayout.Width(24))) Later(() => targets.Remove(reference));
                        }
                    }
                    var drop = GUILayoutUtility.GetRect(1, 42, GUILayout.ExpandWidth(true));
                    GUI.Box(drop, new GUIContent("Drop prefabs or folders with prefabs here!\nWorks recursively on folders.", hint));
                    var evt = Event.current;
                    if (current && drop.Contains(evt.mousePosition) && (evt.type == EventType.DragUpdated || evt.type == EventType.DragPerform))
                    {
                        var paths = DragAndDrop.objectReferences.Select(o => AssetDatabase.GetAssetPath(o)).Where(PrefabRepack.Valid).Distinct().ToArray();
                        if (paths.Length > 0)
                        {
                            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                            if (evt.type == EventType.DragPerform)
                            {
                                DragAndDrop.AcceptDrag();
                                Later(() =>
                                {
                                    foreach (var p in paths)
                                        if (!targets.Any(r => r.Resolve() == p)) targets.Add(AssetReference.FromPath(p));
                                });
                            }
                            evt.Use();
                        }
                    }
                }
            }
        }
    }
}
