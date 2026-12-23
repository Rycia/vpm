using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Rycia.PackageExporter
{
    // An unresolved override value (material, clip, script...) is never a cleanup candidate.
    // Require both a missing serialized target and an absent local ID in a loadable source.
    internal sealed class ObsoleteOverrides
    {
        private static readonly Regex Instance = new Regex(@"^--- !u!1001 &(-?\d+)$");
        private static readonly Regex Source = new Regex(@"^  m_SourcePrefab: \{fileID: 100100000, guid: ([0-9a-f]{32}), type: 3\}$");
        private static readonly Regex Reference = new Regex(@"^    - (target: )?\{fileID: (-?\d+), guid: ([0-9a-f]{32}), type: 3\}$");
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        internal readonly string path;
        private readonly string hash;
        private readonly List<(int start, int length, string replacement)> edits = new List<(int, int, string)>();
        private int properties, objects, components;
        internal int Count => properties + objects + components;

        private ObsoleteOverrides(string path)
        {
            this.path = path;
            hash = DependencyReport.Hash(path);
        }

        internal static ObsoleteOverrides Detect(string path, DependencyInfo info)
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !PrefabRepack.IsPrefab(path) ||
                !info.warnings.Any(w => w.Contains("missing object reference at m_Modification."))) return null;
            try { return Scan(path); }
            catch (Exception ex)
            {
                info.warnings.Add(path + ": could not verify obsolete overrides. " + ex.Message);
                return null;
            }
        }

        private static ObsoleteOverrides Scan(string path)
        {
            var plan = new ObsoleteOverrides(path);
            var text = Utf8.GetString(File.ReadAllBytes(path));
            if (!text.TrimStart('\uFEFF').StartsWith("%YAML", StringComparison.Ordinal)) return null;
            var lines = text.Split('\n');
            var hosts = new Dictionary<long, UnityEngine.Object>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset && !(asset is GameObject) && !(asset is Component) &&
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out _, out long id))
                    hosts[id] = asset;

            var sources = new Dictionary<string, HashSet<long>>();
            for (int i = 0; i < lines.Length; i++)
            {
                var header = Instance.Match(lines[i].TrimEnd('\r'));
                if (!header.Success || !hosts.TryGetValue(long.Parse(header.Groups[1].Value), out var host)) continue;
                int end = i + 1;
                string guid = null;
                while (end < lines.Length && !lines[end].StartsWith("--- ", StringComparison.Ordinal))
                {
                    var link = Source.Match(lines[end++].TrimEnd('\r'));
                    if (link.Success) guid = link.Groups[1].Value;
                }
                if (guid == null) continue;
                if (!sources.TryGetValue(guid, out var ids)) sources[guid] = ids = SourceIds(guid);
                if (ids == null) continue;
                using (var serialized = new SerializedObject(host))
                {
                    var source = serialized.FindProperty("m_SourcePrefab")?.objectReferenceValue;
                    if (!source || AssetDatabase.GetAssetPath(source) != AssetDatabase.GUIDToAssetPath(guid)) continue;
                    for (int line = i + 1; line < end; line++)
                    {
                        switch (lines[line].TrimEnd('\r'))
                        {
                            case "    m_Modifications:":
                                plan.properties += plan.ReadArray(serialized, "m_Modifications", lines, line, end, guid, ids); break;
                            case "    m_RemovedGameObjects:":
                                plan.objects += plan.ReadArray(serialized, "m_RemovedGameObjects", lines, line, end, guid, ids); break;
                            case "    m_RemovedComponents:":
                                plan.components += plan.ReadArray(serialized, "m_RemovedComponents", lines, line, end, guid, ids); break;
                        }
                    }
                }
                i = end - 1;
            }
            return plan.Count == 0 ? null : plan;
        }

        private static HashSet<long> SourceIds(string guid)
        {
            var source = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(source)) return null;
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (!root || PrefabUtility.IsPrefabAssetMissing(root) || EditorUtility.IsDirty(root)) return null;
            var ids = new HashSet<long>();
            foreach (var obj in root.GetComponentsInChildren<Transform>(true)
                .SelectMany(t => t.GetComponents<Component>().Cast<UnityEngine.Object>().Append(t.gameObject)))
            {
                if (!obj || EditorUtility.IsDirty(obj) || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string owner, out long id) ||
                    owner != guid || id == 0) return null;
                ids.Add(id);
            }
            return ids;
        }

        private int ReadArray(SerializedObject host, string key, string[] lines, int header, int end, string guid, HashSet<long> ids)
        {
            var array = host.FindProperty("m_Modification." + key);
            if (array == null || !array.isArray) return 0;
            bool modification = key == "m_Modifications";
            int size = modification ? 4 : 1, line = header + 1;
            var obsolete = new List<int>();
            for (int index = 0; index < array.arraySize; index++, line += size)
            {
                if (line + size > end) return 0;
                var match = Reference.Match(lines[line].TrimEnd('\r'));
                if (!match.Success || match.Groups[1].Success != modification) return 0;
                if (modification && (!lines[line + 1].StartsWith("      propertyPath: ", StringComparison.Ordinal) ||
                    !lines[line + 2].StartsWith("      value:", StringComparison.Ordinal) ||
                    !lines[line + 3].StartsWith("      objectReference: ", StringComparison.Ordinal))) return 0;
                if (match.Groups[3].Value != guid || !long.TryParse(match.Groups[2].Value, out long id) ||
                    id == 0 || ids.Contains(id)) continue;
                var target = array.GetArrayElementAtIndex(index);
                if (modification) target = target.FindPropertyRelative("target");
                if (target != null && target.propertyType == SerializedPropertyType.ObjectReference &&
                    target.objectReferenceValue == null && target.objectReferenceInstanceIDValue != 0) obsolete.Add(line);
            }
            // Unknown or multiline layouts are left intact, even if an earlier item looked stale.
            if (obsolete.Count == 0 || line >= end || !Regex.IsMatch(lines[line], @"^(    m_|  m_SourcePrefab:)")) return 0;
            if (obsolete.Count == array.arraySize)
                edits.Add((header, line - header, lines[header].TrimEnd('\r') + " []" + (lines[header].EndsWith("\r") ? "\r" : "")));
            else foreach (int start in obsolete) edits.Add((start, size, null));
            return obsolete.Count;
        }

        private void CheckWritable()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                PrefabStageUtility.GetCurrentPrefabStage()?.assetPath == path ||
                !AssetDatabase.IsOpenForEdit(path) || new FileInfo(path).IsReadOnly ||
                AssetDatabase.LoadAllAssetsAtPath(path).Any(o => o && EditorUtility.IsDirty(o)))
                throw new IOException("Save and close the prefab, ensure it is writable, then refresh the exporter in Edit Mode.");
            for (var item = path; !string.IsNullOrEmpty(item); item = Path.GetDirectoryName(item))
                if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Cleanup cannot edit linked paths.");
        }

        internal string Apply()
        {
            CheckWritable();
            var fresh = Scan(path);
            if (fresh == null || fresh.hash != hash || !fresh.edits.SequenceEqual(edits))
                throw new IOException("The prefab or its source changed. Refresh and review the overrides again.");
            var lines = Utf8.GetString(File.ReadAllBytes(path)).Split('\n').ToList();
            foreach (var edit in edits.OrderByDescending(e => e.start))
            {
                lines.RemoveRange(edit.start, edit.length);
                if (edit.replacement != null) lines.Insert(edit.start, edit.replacement);
            }
            var bytes = Utf8.GetBytes(string.Join("\n", lines));
            var backup = "Library/RyciaPackageExporter/Backups/Overrides-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") +
                "-" + Guid.NewGuid().ToString("N") + "/" + path;
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            var temp = backup + ".new";
            try
            {
                File.WriteAllBytes(temp, bytes);
                if (DependencyReport.Hash(path) != hash) throw new IOException("The prefab changed. Refresh and try again.");
                File.Replace(temp, path, backup);
                try
                {
                    Import();
                    if (DependencyReport.Hash(backup) != hash || !AssetDatabase.LoadAssetAtPath<GameObject>(path) ||
                        !File.ReadAllBytes(path).SequenceEqual(bytes) || Scan(path) != null)
                        throw new IOException("Could not verify the cleaned prefab.");
                }
                catch (Exception error)
                {
                    if (!File.ReadAllBytes(path).SequenceEqual(bytes))
                        throw new IOException("The prefab changed during import. Check the original backup at " + backup, error);
                    File.Copy(backup, path, true);
                    Import();
                    throw;
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            Debug.Log(PackageExport.Prefix + "Removed " + Count + " obsolete overrides from " + path + ". Backup: " + backup);
            return backup;
        }

        private void Import() => AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

        internal static bool Button(List<ObsoleteOverrides> plans)
        {
            if (plans == null || plans.Count == 0) return false;
            return GUILayout.Button(new GUIContent("Clean Up Obsolete Overrides (" + plans.Sum(p => p.Count) + ")...",
                "Review stale prefab targets before editing a source prefab. A backup is saved in Library/RyciaPackageExporter/Backups. Export must be restarted after cleanup."), GUILayout.Height(24));
        }

        internal static void Review(List<ObsoleteOverrides> plans, Action stopExport = null)
        {
            void Choose(ObsoleteOverrides plan)
            {
                stopExport?.Invoke();
                EditorApplication.delayCall += plan.Confirm;
            }
            if (plans.Count == 1) { Choose(plans[0]); return; }
            var menu = new GenericMenu();
            foreach (var plan in plans.OrderBy(p => p.path))
                menu.AddItem(new GUIContent(plan.path + " (" + plan.Count + ")"), false, () => Choose(plan));
            menu.ShowAsContext();
        }

        private void Confirm()
        {
            if (!EditorUtility.DisplayDialog("Clean Up Obsolete Overrides", path + "\n\nRemove " + Count +
                " obsolete overrides from this project prefab?\n\nProperty overrides: " + properties +
                "\nRemoved objects: " + objects + "\nRemoved components: " + components +
                "\n\nThis affects every use of this prefab. A backup will be saved in Library/RyciaPackageExporter/Backups. " +
                "There is no Unity Undo. Run export again after cleanup.", "Back Up and Clean", "Cancel")) return;
            try { Apply(); }
            catch (Exception ex) { EditorUtility.DisplayDialog("Cleanup failed", ex.Message, "OK"); }
            finally
            {
                foreach (var window in Resources.FindObjectsOfTypeAll<ryPackageExporter>()) window.RefreshAfterCleanup();
            }
        }
    }
}
