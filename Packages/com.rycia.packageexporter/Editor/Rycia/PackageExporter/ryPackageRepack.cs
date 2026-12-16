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
        internal static DependencyInfo RepackedPrefab(string path, ExportLayout layout, string stagedYaml)
        {
            var info = new DependencyInfo();
            var paths = new HashSet<string>();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!source) layout.errors.Add("Force Repack could not load " + path);
            else
            {
                foreach (var transform in source.GetComponentsInChildren<Transform>(true))
                {
                    foreach (var component in transform.GetComponents<Component>())
                    {
                        if (component == null)
                        {
                            layout.errors.Add("Force Repack cannot preserve a missing script on " + transform.name + " in " + path);
                            continue;
                        }
                        InspectObject(component, path, paths, info, unpacked: true);
                    }
                }
            }
            // Unity can serialize references (including managed fields and inherited overrides)
            // that were not exposed by the component iterator. Only scan the unpacked copy.
            if (stagedYaml != null) InspectRepackedReferences(path, stagedYaml, paths, info);
            info.paths.AddRange(paths.OrderBy(p => p, StringComparer.Ordinal));
            return info;
        }

        internal static void InspectRepackedReferences(string path, string yaml, HashSet<string> paths, DependencyInfo info)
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
                    info.reasons[child] = "Serialized in the unpacked prefab";
                    info.warnings.Add("Force Repack found an additional reference in " + path + "\n" + child);
                }
            }
        }
    }

    internal static class PrefabRepack
    {
        public const string Hint = "Force Repack unpacks included prefabs completely and saves them as original prefabs in the export. " +
            "Drag prefabs or folders here. A variant no longer pulls in its parent or assets used only by that parent. " +
            "Other rules still include files they select. Child variants stay linked when their parent is also selected for repacking.";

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
                asset.notes.Add("Force Repack preserves this variant's link to " + parent);
                return true;
            }
            return false;
        }

        public static bool IsPrefab(string path) => !string.IsNullOrEmpty(path) &&
            path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);

        public static bool Valid(string path) => !string.IsNullOrEmpty(path) &&
            (IsPrefab(path) || AssetPaths.Under(path, "Assets") && AssetDatabase.IsValidFolder(path));

        public static string[] Targets(PackageConfiguration config, ExportLayout layout)
        {
            if (!config.showRepack || !config.forceRepack) return Array.Empty<string>();
            var paths = new List<string>();
            foreach (var reference in config.repackTargets)
            {
                var path = reference.Resolve();
                if (!Valid(path) || string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)))
                    layout.errors.Add("Force Repack - missing prefab or folder: " + reference.path);
                else paths.Add(path);
            }
            if (paths.Count == 0) layout.errors.Add("Force Repack - drag a prefab or folder into the rule, or disable it.");
            return paths.Distinct().ToArray();
        }

        public static string Build(string path)
        {
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!original) throw new IOException("Force Repack cannot open " + path);
            var scene = EditorSceneManager.NewPreviewScene();
            string folder = null, temp = null;
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(original, scene);
                if (!instance) throw new IOException("Could not instantiate " + path);
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                instance.name = original.name;
                var id = AssetDatabase.CreateFolder("Assets", "__RyciaRepack_" + Guid.NewGuid().ToString("N"));
                folder = AssetDatabase.GUIDToAssetPath(id);
                if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/__RyciaRepack_", StringComparison.Ordinal))
                    throw new IOException("Could not create temporary prefab staging folder.");
                temp = folder + "/" + Path.GetFileName(path);
                var saved = PrefabUtility.SaveAsPrefabAsset(instance, temp, out var success);
                if (!success || !saved || PrefabUtility.GetPrefabAssetType(saved) != PrefabAssetType.Regular)
                    throw new IOException("Unity did not produce a standalone prefab.");
                var yaml = File.ReadAllText(temp);
                if (!yaml.StartsWith("%YAML", StringComparison.Ordinal) || Regex.IsMatch(yaml, @"(?m)^--- !u!1001 "))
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
                    ids.Add(newId, oldId);
                }
                void MatchHierarchy(Transform before, Transform after)
                {
                    if (before.name != after.name || before.childCount != after.childCount)
                        throw new IOException("Hierarchy changed while unpacking " + before.name);
                    Pair(before.gameObject, after.gameObject);
                    var a = before.GetComponents<Component>();
                    var b = after.GetComponents<Component>();
                    if (a.Length != b.Length) throw new IOException("Component count changed on " + before.name);
                    for (int i = 0; i < a.Length; i++) Pair(a[i], b[i]);
                    for (int i = 0; i < before.childCount; i++) MatchHierarchy(before.GetChild(i), after.GetChild(i));
                }
                MatchHierarchy(original.transform, saved.transform);
                return RestoreIds(yaml, ids, oldGuid, newGuid);
            }
            catch (Exception ex) { throw new IOException("Force Repack failed for " + path + ". " + ex.Message, ex); }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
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
        private void DrawForceRepack(PackageConfiguration config)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var enabled = EditorGUILayout.ToggleLeft(new GUIContent("Force Repack", PrefabRepack.Hint), config.forceRepack, EditorStyles.boldLabel);
                    if (enabled != config.forceRepack) Change(() => config.forceRepack = enabled);
                    if (GUILayout.Button("Remove rule", GUILayout.Width(100)))
                        Later(() => { config.repackTargets.Clear(); config.showRepack = config.forceRepack = false; });
                }
                using (new EditorGUI.DisabledScope(!config.forceRepack))
                {
                    foreach (var reference in config.repackTargets.ToArray())
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            var path = reference.Resolve();
                            var item = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path);
                            var next = EditorGUILayout.ObjectField(item, typeof(Object), false);
                            FieldTooltip(PrefabRepack.Hint);
                            if (next != item && next && PrefabRepack.Valid(AssetDatabase.GetAssetPath(next)))
                                Change(() => config.repackTargets[config.repackTargets.IndexOf(reference)] = AssetReference.FromPath(AssetDatabase.GetAssetPath(next)));
                            if (GUILayout.Button("−", GUILayout.Width(24))) Later(() => config.repackTargets.Remove(reference));
                        }
                    }
                    var drop = GUILayoutUtility.GetRect(1, 42, GUILayout.ExpandWidth(true));
                    GUI.Box(drop, new GUIContent("Drop prefabs or folders here\nOnly affects included prefabs", PrefabRepack.Hint));
                    var evt = Event.current;
                    if (config.forceRepack && drop.Contains(evt.mousePosition) && (evt.type == EventType.DragUpdated || evt.type == EventType.DragPerform))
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
                                        if (!config.repackTargets.Any(r => r.Resolve() == p)) config.repackTargets.Add(AssetReference.FromPath(p));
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
