using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rycia.PackageExporter
{
    internal static class DependencyReplacement
    {
        private const string Move = "Move & include at...";
        private static readonly Regex Wrapper = new Regex(@"(?m)^([ \t]*(?:- )?id:\s*['""]?)([0-9a-fA-F]{32}):(-?\d+)(?=['""]?[ \t]*\r?$)");

        public static void Menu(GenericMenu menu, ResolvedAsset asset, PackageConfiguration config, Action refresh)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            foreach (var broken in asset.brokenMotions.Distinct())
            {
                var id = broken.Split(':')[1];
                menu.AddItem(new GUIContent("Replace missing motion " + id + "..."), false,
                    () => Schedule(() => Repair(asset.path, broken, config), refresh));
            }
            if (!asset.requiredBy.Any(p => p.StartsWith("Assets/")) || asset.cache != null || asset.lockedMaterial ||
                new[] { ".cs", ".dll", ".asmdef", ".asmref", ".unity" }.Contains(Path.GetExtension(asset.path).ToLowerInvariant())) return;
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Replace dependency with..."), false,
                () => Schedule(() => Replace(asset.path, config, false), refresh));
            if (!asset.external) return;
            menu.AddItem(new GUIContent(Move), false,
                () => Schedule(() => Replace(asset.path, config, true), refresh));
        }

        private static void Schedule(Action action, Action refresh)
        {
            EditorApplication.delayCall += () =>
            {
                try { action(); }
                catch (Exception e) { EditorUtility.DisplayDialog("Dependency replacement", e.GetBaseException().Message, "OK"); }
                finally { refresh?.Invoke(); }
            };
        }

        private static string FolderHint(string owner)
        {
            var dir = Path.GetDirectoryName(owner)?.Replace('\\', '/') ?? "Assets";
            var sibling = (Path.GetDirectoryName(dir) ?? "Assets").Replace('\\', '/') + "/Animations";
            return AssetDatabase.IsValidFolder(sibling) ? sibling : dir;
        }

        private static string Pick(string title, string folder, string extension)
        {
            var file = EditorUtility.OpenFilePanel(title, Path.GetFullPath(folder), extension);
            if (string.IsNullOrEmpty(file)) return null;
            var result = FileUtil.GetProjectRelativePath(file);
            if (!AssetPaths.Exportable(result) || AssetDatabase.LoadMainAssetAtPath(result) == null)
                throw new IOException("Choose an imported file in this project's \"Assets\" folder.");
            return result;
        }

        private static void Repair(string owner, string broken, PackageConfiguration config)
        {
            var path = Pick("Choose the intended local animation", FolderHint(owner), "anim");
            if (path == null) return;
            var target = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (target == null) throw new IOException("Select an AnimationClip.");
            var key = broken.Split(':');
            var tx = new Changes();
            CheckWritable(owner);
            var yaml = ReadYaml(owner);
            var updated = Rewrite(yaml, key[0], id => id == key[1] ? Reference(target) : null);
            if (updated == yaml) throw new IOException("The missing reference has changed. Refresh the tree.");
            tx.Text(owner, updated);
            tx.Commit(config, new[] { path }, "Use " + path + " for missing animation " + key[1] + "?");
        }

        private static void Replace(string source, PackageConfiguration config, bool copy)
        {
            var evaluation = RuleEvaluator.Evaluate(config, new DependencyResolver { showProgress = false });
            if (!evaluation.assets.TryGetValue(source, out var dependency) || dependency.requiredBy.Count == 0)
                throw new IOException("This dependency is no longer used. Refresh the tree.");
            var first = dependency.requiredBy.Where(p => p.StartsWith("Assets/")).OrderBy(p => p).First();
            string ext = Path.GetExtension(source);
            var destination = copy ? EditorUtility.SaveFilePanelInProject(Move, Path.GetFileNameWithoutExtension(source),
                ext.TrimStart('.'), "Choose where to save your copy.", ext == ".anim" ? FolderHint(first) : Path.GetDirectoryName(first)?.Replace('\\', '/'))
                : Pick("Select a local replacement", FolderHint(first), "");
            if (string.IsNullOrEmpty(destination)) return;
            if (source.Equals(destination, StringComparison.OrdinalIgnoreCase) || !AssetPaths.Exportable(destination) ||
                dependency.requiredBy.Contains(destination) || !evaluation.shaders.Visible(destination, out var cache) || cache != null)
                throw new IOException("Choose a different file in Assets outside protected shader folders.");
            if (copy && !ext.Equals(Path.GetExtension(destination), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Keep the source file extension.");
            var tx = new Changes();
            var include = new List<string> { destination };
            var guid = AssetDatabase.AssetPathToGUID(source);
            var oldMain = AssetDatabase.LoadMainAssetAtPath(source);
            if (oldMain == null) throw new IOException("Could not resolve " + source);
            var existing = AssetDatabase.LoadMainAssetAtPath(destination);
            if (existing != null && !Compatible(oldMain, existing))
                throw new IOException("The existing destination has a different asset type.");
            var byId = Objects(source);
            var to = copy ? byId : Objects(destination);
            HashSet<long> selected = null;
            string destinationGuid = AssetDatabase.AssetPathToGUID(destination, AssetPathToGUIDOptions.OnlyExistingAssets);
            if (copy)
            {
                if (source.Split('/').Any(ShaderGuard.IsCacheName) || ShaderGuard.IsGeneratedShader(oldMain as Shader))
                    throw new IOException("Use the source's shader package. Generated shaders and shader caches are protected.");
                if (oldMain is Material)
                {
                    var material = new ResolvedAsset { path = source };
                    evaluation.shaders.Inspect(material);
                    if (material.lockedMaterial) throw new IOException("Cannot redistribute a locked material.");
                }
                destinationGuid = tx.Copy(source, destination);
                if (ext == ".controller" && dependency.linkedObjects.Count > 0)
                    tx.Text(destination, DependencyResolver.ControllerCopy(source, dependency.linkedObjects, out selected));
            }
            var skipped = new List<string>();
            int edited = 0;
            foreach (var owner in dependency.requiredBy.OrderBy(p => p))
            {
                if (!owner.StartsWith("Assets/") || owner.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ||
                    evaluation.assets[owner].lockedMaterial || evaluation.assets[owner].cache != null ||
                    !IsYaml(owner))
                {
                    skipped.Add(owner);
                    continue;
                }
                CheckWritable(owner);
                var yaml = ReadYaml(owner);
                var updated = Rewrite(yaml, guid, id =>
                {
                    if (selected != null && !selected.Contains(long.Parse(id))) return null;
                    if (!byId.TryGetValue(id, out var obj)) return null;
                    if (copy)
                    {
                        tx.Expect(destination, id, obj.GetType());
                        return destinationGuid + ":" + id;
                    }
                    if (obj == oldMain && Compatible(obj, existing)) return Reference(existing);
                    if (to.TryGetValue(id, out var same) && Compatible(obj, same) && same.name == obj.name) return Reference(same);
                    var matches = to.Values.Where(t => Compatible(obj, t) && t.name == obj.name).ToArray();
                    if (matches.Length == 1) return Reference(matches[0]);
                    throw new IOException("No unambiguous replacement for " + obj.name + " in " + destination);
                });
                if (updated == yaml) { skipped.Add(owner); continue; }
                tx.Text(owner, updated);
                edited++;
            }
            if (edited == 0) throw new IOException("No editable serialized references were found. Scenes, locked materials, scripts and binary files are left alone.");
            tx.Commit(config, include, source + "\n→ " + destination + "\n\nUpdate references in " + edited +
                " included asset(s). The original stays in place." +
                (selected == null ? "" : "\nRetain the main controller and linked objects (" + selected.Count + " total).") +
                (skipped.Count == 0 ? "" : "\n\nSkipped " + skipped.Count + " unsupported or locked files:\n" + string.Join("\n", skipped.Take(6))));
        }

        private static bool Compatible(Object a, Object b)
        {
            return a != null && b != null && (a.GetType() == b.GetType() ||
                (a is Texture x && b is Texture y && x.dimension == y.dimension));
        }

        private static Dictionary<string, Object> Objects(string path)
        {
            var result = new Dictionary<string, Object>();
            void Index(Object obj)
            {
                if (obj != null && AssetDatabase.GetAssetPath(obj) == path &&
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out _, out long id))
                    result[id.ToString()] = obj;
            }
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                Index(obj);
                if (obj is GameObject root && root.transform.parent == null)
                    foreach (var component in root.GetComponentsInChildren<Component>(true))
                        if (component != null) { Index(component); Index(component.gameObject); }
            }
            return result;
        }

        private static string Reference(Object obj)
        {
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out var guid, out long id))
                throw new IOException("The chosen object has no saved asset ID.");
            return guid + ":" + id;
        }

        internal static string Rewrite(string yaml, string guid, Func<string, string> map)
        {
            var result = DependencyResolver.ExternalPointer.Replace(yaml, m =>
            {
                if (m.Groups[2].Value != guid) return m.Value;
                var key = map(m.Groups[1].Value);
                if (key == null) return m.Value;
                var parts = key.Split(':');
                return m.Value.Replace(guid, parts[0]).Remove(m.Groups[1].Index - m.Index, m.Groups[1].Length)
                    .Insert(m.Groups[1].Index - m.Index, parts[1]);
            });
            return Wrapper.Replace(result, m => m.Groups[2].Value != guid ? m.Value :
                m.Groups[1].Value + (map(m.Groups[3].Value) ?? (guid + ":" + m.Groups[3].Value)));
        }

        private static void CheckWritable(string path)
        {
            if (!File.Exists(path)) return;
            if (!AssetDatabase.IsOpenForEdit(path) || new FileInfo(path).IsReadOnly ||
                AssetDatabase.LoadAllAssetsAtPath(path).Any(o => o != null && EditorUtility.IsDirty(o)))
                throw new IOException("Save pending changes and check write access before replacing references in " + path);
            if (path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
            {
                var guard = new ShaderGuard(new List<CompiledRule>());
                var material = new ResolvedAsset { path = path };
                guard.Inspect(material);
                if (material.lockedMaterial) throw new IOException("Unlock this material first: " + path);
            }
        }

        private static bool IsYaml(string path)
        {
            using (var reader = File.OpenText(path))
            {
                var prefix = new char[5];
                return reader.ReadBlock(prefix, 0, prefix.Length) == prefix.Length && new string(prefix) == "%YAML";
            }
        }

        private static string ReadYaml(string path)
        {
            if (!IsYaml(path)) throw new IOException("This operation needs a Unity text-serialized file: " + path);
            return File.ReadAllText(path, new UTF8Encoding(false, true));
        }

        // Stage edits before confirmation. No Unity objects are modified in memory and no
        // package files are moved. Keep original bytes outside Assets for manual recovery.
        private sealed class Changes
        {
            private readonly Dictionary<string, byte[]> writes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> create = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<(string path, string id), Type> expected = new Dictionary<(string, string), Type>();
            private string overwrite;

            public void Expect(string path, string id, Type type) { expected[(path, id)] = type; }
            public void Text(string path, string value) { writes[path] = new UTF8Encoding(false).GetBytes(value); }

            private string NewGuid(string path, string importer)
            {
                if (File.Exists(path) || File.Exists(path + ".meta") || !create.Add(path))
                    throw new IOException("Destination already used: " + path);
                create.Add(path + ".meta");
                var guid = Guid.NewGuid().ToString("N");
                Text(path + ".meta", "fileFormatVersion: 2\nguid: " + guid + "\n" + importer);
                return guid;
            }

            public string Copy(string source, string path)
            {
                var file = DependencyResolver.PhysicalPath(source);
                writes[path] = File.ReadAllBytes(file);
                if (File.Exists(path))
                {
                    CheckWritable(path);
                    overwrite = path;
                    var guid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
                    if (string.IsNullOrEmpty(guid)) throw new IOException("Import the existing destination before overwriting it.");
                    return guid;
                }
                var meta = File.ReadAllText(file + ".meta");
                var prefix = Regex.Match(meta, @"\AfileFormatVersion: 2\r?\nguid: [0-9a-fA-F]{32}\r?\n");
                if (!prefix.Success) throw new IOException("The source has an unsupported metadata format.");
                return NewGuid(path, meta.Substring(prefix.Length));
            }

            public void Commit(PackageConfiguration config, IEnumerable<string> include, string message)
            {
                var assets = writes.Keys.Where(k => !k.EndsWith(".meta")).ToArray();
                var backup = "Library/RyciaPackageExporter/Backups/" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
                if (!EditorUtility.DisplayDialog("Confirm dependency replacement", message +
                    (overwrite == null ? "" : "\n\nOVERWRITE " + overwrite + "\nIts existing GUID and import settings will be kept. Other users of this file will see the new contents.") +
                    "\n\nFiles to write (" + assets.Length + "):\n" + string.Join("\n", assets.Take(6)) +
                    (assets.Length > 6 ? "\n..." : "") + "\n\nThis writes files directly. Backup: " + backup,
                    overwrite == null ? "Apply & include" : "Overwrite & include", "Cancel")) return;

                Directory.CreateDirectory(backup);
                File.WriteAllLines(backup + "/created.txt", create);
                foreach (var path in writes.Keys)
                {
                    if (!Path.GetFullPath(path).StartsWith(Path.GetFullPath("Assets") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Invalid output path: " + path);
                    if (create.Contains(path)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(backup + "/" + path));
                    File.Copy(path, backup + "/" + path);
                }
                var touched = new List<string>();
                try
                {
                    foreach (var pair in writes)
                    {
                        using (var stream = File.Open(pair.Key, create.Contains(pair.Key) ? FileMode.CreateNew : FileMode.Truncate, FileAccess.Write))
                        {
                            touched.Add(pair.Key);
                            stream.Write(pair.Value, 0, pair.Value.Length);
                        }
                    }
                    Import(assets);
                    foreach (var path in assets)
                        if (AssetDatabase.LoadMainAssetAtPath(path) == null) throw new IOException("Import failed: " + path);
                    foreach (var group in expected.GroupBy(pair => pair.Key.path))
                    {
                        var imported = Objects(group.Key);
                        foreach (var item in group)
                            if (!imported.TryGetValue(item.Key.id, out var obj) || obj.GetType() != item.Value)
                                throw new IOException("The copy did not preserve object ID " + item.Key.id + " in " + group.Key);
                    }
                }
                catch
                {
                    foreach (var path in touched)
                        if (create.Contains(path)) File.Delete(path);
                        else File.Copy(backup + "/" + path, path, true);
                    AssetDatabase.Refresh();
                    throw;
                }
                TreeRuleEdits.Apply(config, include, true);
                ExporterSettings.instance.Persist();
                Debug.Log("Dependency replacement completed. Originals saved to " + backup);
            }

            private static void Import(IEnumerable<string> paths)
            {
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (var path in paths)
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
                finally { AssetDatabase.StopAssetEditing(); }
            }
        }
    }
}
