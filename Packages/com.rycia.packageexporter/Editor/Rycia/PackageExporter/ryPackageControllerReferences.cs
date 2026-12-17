using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;

namespace Rycia.PackageExporter
{
    internal sealed partial class DependencyResolver
    {
        // A .controller can retain old states and blend trees as hidden subassets.
        // The native dependency API reports their clips even after all links to them are gone.
        private sealed class ControllerNode
        {
            public readonly HashSet<long> children = new HashSet<long>();
            public readonly HashSet<string> paths = new HashSet<string>();
            public readonly DependencyInfo inspection = new DependencyInfo();
        }

        private static void InspectController(string path, HashSet<string> paths, DependencyInfo info)
        {
            var main = AssetDatabase.LoadMainAssetAtPath(path) as AnimatorController;
            var objects = AssetDatabase.LoadAllAssetsAtPath(path);
            if (main == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(main, out _, out long root))
            {
                // Without a reliable root, keep the conservative whole-file result.
                foreach (var obj in objects)
                    if (obj != null) InspectObject(obj, path, paths, info);
                InspectYaml(path, paths, info);
                return;
            }

            var nodes = new Dictionary<long, ControllerNode> { [root] = new ControllerNode() };
            bool complete = true;
            foreach (var obj in objects)
            {
                if (obj == null) continue;
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out _, out long id))
                {
                    complete = false;
                    InspectObject(obj, path, paths, info);
                    continue;
                }
                if (!nodes.TryGetValue(id, out var node)) nodes[id] = node = new ControllerNode();
                InspectObject(obj, path, node.paths, node.inspection, target =>
                {
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target, out _, out long child))
                        node.children.Add(child);
                    else complete = false;
                });
            }

            // Saved YAML can contain references that Unity didn't load, including missing GUIDs.
            // Attribute those to their owning object instead of adding them globally a second time.
            if (!ReadControllerYaml(path, root, nodes))
            {
                complete = false;
                InspectYaml(path, paths, info);
            }
            var reachable = new HashSet<long>();
            var pending = new Stack<long>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var id = pending.Pop();
                if (!reachable.Add(id)) continue;
                if (!nodes.TryGetValue(id, out var node)) { complete = false; continue; }
                foreach (var child in node.children) pending.Push(child);
            }

            // Subtract only proven detached references. Preserve unknown native edges and
            // restore shared dependencies if even one connected object uses them.
            if (complete)
                foreach (var pair in nodes)
                    if (!reachable.Contains(pair.Key)) paths.ExceptWith(pair.Value.paths);
            foreach (var pair in nodes)
            {
                if (complete && !reachable.Contains(pair.Key)) continue;
                paths.UnionWith(pair.Value.paths);
                info.warnings.UnionWith(pair.Value.inspection.warnings);
                info.controllerObjects.UnionWith(pair.Value.inspection.controllerObjects);
            }
        }

        private static readonly Regex ControllerHeader = new Regex(@"^--- !u!(\d+) &(-?\d+)\b");
        private readonly Dictionary<string, DependencyInfo> linkedCache = new Dictionary<string, DependencyInfo>();

        // A file can own several independent controllers. A layer can point directly at a
        // state machine stored in another file, even when that file's main controller is empty.
        public DependencyInfo LinkedObjects(string path, long[] ids)
        {
            var key = path + ":" + string.Join(",", ids.OrderBy(id => id));
            if (linkedCache.TryGetValue(key, out var cached)) return cached;
            var result = new DependencyInfo();
            try
            {
                var nodes = new Dictionary<long, ControllerNode>();
                var main = AssetDatabase.LoadMainAssetAtPath(path);
                if (main == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(main, out _, out long root) ||
                    !ReadControllerYaml(path, root, nodes) || nodes.Count == 0)
                    throw new IOException("Cannot inspect linked controller objects. Check the file's serialization mode.");
                var selected = Reachable(nodes, ids);
                result.paths.AddRange(selected.SelectMany(id => nodes[id].paths).Distinct().OrderBy(p => p));
                foreach (var id in selected)
                {
                    result.warnings.UnionWith(nodes[id].inspection.warnings);
                    result.controllerObjects.UnionWith(nodes[id].inspection.controllerObjects);
                }
            }
            catch (System.Exception e) { result.warnings.Add(path + " - " + e.Message); }
            return linkedCache[key] = result;
        }

        private static HashSet<long> Reachable(Dictionary<long, ControllerNode> nodes, IEnumerable<long> roots)
        {
            var pending = new Stack<long>(roots);
            var visited = new HashSet<long>();
            while (pending.Count > 0)
            {
                long id = pending.Pop();
                if (!visited.Add(id)) continue;
                if (!nodes.TryGetValue(id, out var node)) throw new IOException("Missing controller object " + id);
                foreach (var child in node.children) pending.Push(child);
            }
            return visited;
        }

        internal static string ControllerCopy(string path, IEnumerable<long> requested, out HashSet<long> selected)
        {
            var nodes = new Dictionary<long, ControllerNode>();
            var main = AssetDatabase.LoadMainAssetAtPath(path);
            if (main == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(main, out _, out long root) ||
                !ReadControllerYaml(path, root, nodes) || nodes.Count == 0)
                throw new IOException("Cannot safely isolate the referenced objects in this controller.");
            var keep = Reachable(nodes, requested.Append(root));
            selected = keep;
            var yaml = File.ReadAllText(PhysicalPath(path));
            return Regex.Replace(yaml, @"(?ms)^--- !u!\d+ &(-?\d+)\b.*?(?=^--- !u!|\z)",
                match => keep.Contains(long.Parse(match.Groups[1].Value)) ? match.Value : "");
        }
        private static readonly Regex LocalPointer = new Regex(@"\{\s*fileID:\s*(-?\d+)\s*\}");
        private static readonly Regex ExternalGuid = new Regex(@"\bguid:\s*([0-9a-fA-F]{32})\b");
        internal static readonly Regex ExternalPointer = new Regex(
            @"\{fileID:\s*(-?\d+),\s*guid:\s*([0-9a-fA-F]{32}),\s*type:\s*\d+\s*\}");

        private static void InspectBlendTree(string path, HashSet<string> paths, DependencyInfo info)
        {
            var tree = AssetDatabase.LoadAssetAtPath<BlendTree>(path);
            if (tree == null) { InspectYaml(path, paths, info); return; }
            // A standalone BlendTree has a complete, enumerable list of child motions.
            // Older import artifacts can still name a controller after a child was replaced.
            var direct = new HashSet<string>();
            InspectObject(tree, path, direct, info);
            var file = PhysicalPath(path);
            if (!File.Exists(file)) { paths.UnionWith(direct); return; }
            using (var reader = File.OpenText(file))
            {
                if (reader.Peek() != '%') { paths.UnionWith(direct); return; }
                var yaml = reader.ReadToEnd();
                if (!yaml.StartsWith("%YAML") || Regex.Matches(yaml, @"(?m)^--- !u!").Count != 1)
                {
                    paths.UnionWith(direct);
                    InspectYaml(path, paths, info);
                    return;
                }
                foreach (Match pointer in ExternalPointer.Matches(yaml))
                {
                    var guid = pointer.Groups[2].Value;
                    var target = AssetDatabase.GUIDToAssetPath(guid);
                    if (target.EndsWith(".controller", System.StringComparison.OrdinalIgnoreCase) &&
                        long.TryParse(pointer.Groups[1].Value, out var id))
                    {
                        bool found = false;
                        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(target))
                            if (obj is UnityEngine.Motion && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out _, out long local) && local == id)
                            { found = true; break; }
                        if (!found)
                        {
                            info.brokenMotions.Add(guid + ":" + id);
                            info.warnings.Add(path + ": missing animation " + id + " in " + target + ". Choose a replacement on the blend tree.");
                            continue;
                        }
                        info.controllerObjects.Add((target, id));
                    }
                    AddGuid(guid, path, direct, info);
                }
                paths.RemoveWhere(p => p.EndsWith(".controller", System.StringComparison.OrdinalIgnoreCase) && !direct.Contains(p));
                paths.UnionWith(direct);
            }
        }

        private static bool ReadControllerYaml(string path, long root, Dictionary<long, ControllerNode> nodes)
        {
            var file = PhysicalPath(path);
            if (!File.Exists(file)) return true;
            using (var reader = File.OpenText(file))
            {
                var prefix = new char[5];
                if (reader.ReadBlock(prefix, 0, prefix.Length) != prefix.Length || new string(prefix) != "%YAML")
                    return true; // Binary controller. Use the serialized object graph alone.
                ControllerNode current = null;
                bool foundRoot = false;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("---", System.StringComparison.Ordinal))
                    {
                        var header = ControllerHeader.Match(line);
                        if (!header.Success || !long.TryParse(header.Groups[2].Value, out var id)) return false;
                        if (id == root && header.Groups[1].Value == "91") foundRoot = true;
                        if (!nodes.TryGetValue(id, out current)) nodes[id] = current = new ControllerNode();
                        continue;
                    }
                    if (current == null) continue;
                    if (line.Contains("fileID:"))
                        foreach (Match m in LocalPointer.Matches(line))
                            if (long.TryParse(m.Groups[1].Value, out var local) && local != 0) current.children.Add(local);
                    if (line.Contains("guid:"))
                    {
                        foreach (Match m in ExternalGuid.Matches(line))
                            AddGuid(m.Groups[1].Value, path, current.paths, current.inspection);
                        foreach (Match pointer in ExternalPointer.Matches(line))
                        {
                            var target = AssetDatabase.GUIDToAssetPath(pointer.Groups[2].Value);
                            if (target != path && target.EndsWith(".controller", System.StringComparison.OrdinalIgnoreCase) &&
                                long.TryParse(pointer.Groups[1].Value, out var id) && id != 9100000)
                                current.inspection.controllerObjects.Add((target, id));
                        }
                    }
                }
                return foundRoot;
            }
        }
    }
}
