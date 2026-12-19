using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Rycia.PackageExporter
{
    internal sealed class PackageTree : TreeView
    {
        private sealed class Item : TreeViewItem
        {
            public string path, explanation, tooltip;
            public string shown;
            public readonly HashSet<string> sources = new HashSet<string>();
            public readonly HashSet<string> from = new HashSet<string>();
            public ResolvedAsset asset;
            public bool folder, external;
            public int total, included;
        }
        private readonly Dictionary<int, Item> items = new Dictionary<int, Item>();
        private readonly PackageConfiguration configuration;
        private readonly Action<IEnumerable<string>, bool> edit;
        private readonly Action save;
        private readonly Action refresh;
        private readonly PackageEstimates estimates;
        private GUIStyle cautionFolder, cautionFile, mappedFolder, mappedFile, statusStyle;
        private Evaluation evaluation;
        public PackageTree(PackageConfiguration configuration, Evaluation evaluation, Action<IEnumerable<string>, bool> edit, Action save,
            Action refresh = null, PackageEstimates estimates = null)
            : base(configuration.treeState)
        {
            this.configuration = configuration; this.evaluation = evaluation; this.edit = edit; this.save = save;
            this.refresh = refresh; this.estimates = estimates;
            showBorder = true; rowHeight = 23; showAlternatingRowBackgrounds = true;
            Reload();
            if (!configuration.treeInitialized && items.Count > 0)
            {
                SetExpanded(items.Values.Where(i => i.depth <= 1).Select(i => i.id).ToList());
                configuration.treeInitialized = true;
            }
        }
        public void Update(Evaluation value) { evaluation = value; Reload(); }
        protected override TreeViewItem BuildRoot()
        {
            items.Clear();
            var root = new TreeViewItem(0, -1, "Root") { children = new List<TreeViewItem>() };
            var byPath = new Dictionary<string, Item>();
            var layout = evaluation.layout;
            foreach (var asset in evaluation.assets.Values.OrderBy(a => layout.Output(a.path), StringComparer.Ordinal).ThenByDescending(a => a.included))
            {
                var folder = AssetDatabase.IsValidFolder(asset.path);
                var output = layout.Output(asset.path);
                if (folder && output == "Assets" && asset.path != "Assets") continue;
                if (folder && !layout.folders.Contains(output)) continue;
                var item = Ensure(output, root, byPath);
                // Keep the exported row authoritative if an excluded file has the same destination.
                if (!folder && item.asset != null) continue;
                item.path = asset.path;
                item.sources.Add(asset.path);
                if (output != asset.path) item.from.Add(asset.path);
                item.asset = asset;
                item.explanation = asset.Explanation;
                item.tooltip = Tooltip(asset);
                item.folder = folder;
                if (output != asset.path)
                {
                    var source = asset.path;
                    for (var parent = item.parent as Item; parent != null && parent.shown != "Assets"; parent = parent.parent as Item)
                    {
                        var next = Path.GetDirectoryName(source)?.Replace('\\', '/');
                        if (string.IsNullOrEmpty(next) || layout.Output(next) != parent.shown) break;
                        source = next;
                        parent.sources.Add(source);
                        parent.from.Add(source);
                    }
                }
            }
            var packageFiles = evaluation.assets.Values.Where(a => a.external).ToLookup(a => a.path.Split('/')[1]);
            foreach (var package in evaluation.packages)
            {
                var item = Ensure("Packages/" + package.id, root, byPath);
                item.displayName = package.name + "  " + package.version;
                var origins = packageFiles[package.id].SelectMany(a => a.origins).Distinct().OrderBy(p => p).ToArray();
                item.tooltip = item.displayName + "\n" + package.id + "\n\nExternal package • not exported" +
                    ShortList("Used by", packageFiles[package.id].SelectMany(a => a.requiredBy).Distinct()) + "\n\nSelect for full details.";
                item.explanation = package.Label + "\n" + package.description + "\n" +
                    (package.requiredBy.Count == 0 ? "" : "Required by packages: " + string.Join(", ", package.requiredBy) + "\n") +
                    (package.dependencies.Count == 0 ? "" : "Requires: " + string.Join(", ", package.dependencies) + "\n") +
                    (origins.Length == 0 ? "" : "Originating included assets:\n" + string.Join("\n", origins));
            }
            foreach (var item in items.Values.OrderByDescending(i => i.depth))
            {
                if (!item.folder || layout.empty.Contains(item.path))
                { item.total++; if (item.asset != null && item.asset.included) item.included++; }
                if (item.sources.Count == 0 && !item.external) item.sources.Add(item.path);
                if (item.from.Count > 0)
                {
                    var origin = "Rewritten from:\n" + string.Join("\n", item.from.OrderBy(p => p)) + "\nExported to:\n" + item.shown;
                    item.tooltip = origin + "\n\n" + item.tooltip;
                    item.explanation = origin + "\n" + item.explanation;
                    if (item.asset == null) item.path = item.from.First();
                }
                if (item.parent is Item parent)
                {
                    parent.total += item.total; parent.included += item.included;
                    // A synthetic parent can represent several real project folders.
                    if (!parent.external && parent.shown != "Assets" && parent.asset == null && parent.from.Count == 0 &&
                        (item.from.Count != 0 || !AssetDatabase.IsValidFolder(parent.shown)))
                        parent.sources.UnionWith(item.sources);
                }
                item.icon = AssetDatabase.GetCachedIcon(item.path) as Texture2D;
                if (item.icon == null) item.icon = EditorGUIUtility.IconContent(item.folder ? "Folder Icon" : "DefaultAsset Icon").image as Texture2D;
            }
            SetupDepthsFromParentsAndChildren(root);
            return root;
        }
        private static string ShortList(string title, IEnumerable<string> paths)
        {
            var entries = paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
            if (entries.Length == 0) return "";
            return "\n\n" + title + " (" + entries.Length + ")\n" +
                string.Join("\n", entries.Take(3).Select(p => "• " + Path.GetFileName(p))) +
                (entries.Length > 3 ? "\n+ " + (entries.Length - 3) + " more" : "");
        }
        private static string Tooltip(ResolvedAsset asset)
        {
            var tip = Path.GetFileName(asset.path) + "\n" + asset.Status;
            if (asset.notes.Count > 0) tip += "\n\n" + string.Join("\n", asset.notes.Take(3));
            if (asset.cache != null || asset.lockedMaterial) tip += "\n\n" + ShaderGuard.Warning;
            if (asset.winner != null)
                tip += "\nRule " + (asset.winner.index + 1) + " • " + ObjectNames.NicifyVariableName(asset.winner.rule.type.ToString());
            tip += ShortList("Depends on", asset.dependencies);
            tip += ShortList("Required by", asset.requiredBy);
            tip += ShortList("Originating assets", asset.origins.Where(p => p != asset.path && !asset.requiredBy.Contains(p)));
            return tip + "\n\nSelect for full paths and details.";
        }
        private Item Ensure(string path, TreeViewItem root, Dictionary<string, Item> byPath)
        {
            if (byPath.TryGetValue(path, out var existing)) return existing;
            var parentPath = Path.GetDirectoryName(path)?.Replace('\\', '/');
            TreeViewItem parent = string.IsNullOrEmpty(parentPath) ? root : Ensure(parentPath, root, byPath);
            // Stable IDs preserve expanded and selected rows across imports, refreshes and domain reloads.
            uint hash = 2166136261;
            foreach (var c in path) hash = (hash ^ c) * 16777619;
            var id = (int)(hash & 0x7fffffff); if (id == 0) id = 1;
            while (items.ContainsKey(id)) id++;
            var item = new Item { id = id, depth = parent.depth + 1, displayName = Path.GetFileName(path),
                path = path, shown = path, folder = true, external = AssetPaths.Under(path, "Packages"), explanation = path, tooltip = path };
            parent.AddChild(item); items[id] = item; byPath[path] = item;
            return item;
        }
        protected override void RowGUI(RowGUIArgs args)
        {
            var item = (Item)args.item;
            var rect = args.rowRect;
            rect.x += GetContentIndent(item); rect.width -= GetContentIndent(item);
            if (!item.external)
            {
                var checkbox = new Rect(rect.x, rect.y + 2, 18, 18);
                var enabled = item.folder ? item.included > 0 || item.total == 0 && item.asset != null && item.asset.included : item.asset != null && item.asset.included;
                EditorGUI.showMixedValue = item.folder && item.included > 0 && item.included < item.total;
                using (new EditorGUI.DisabledScope(item.asset != null && item.asset.missing))
                {
                    EditorGUI.BeginChangeCheck();
                    var newValue = EditorGUI.Toggle(checkbox, new GUIContent("", item.tooltip), enabled);
                    if (EditorGUI.EndChangeCheck()) edit(item.sources, newValue);
                }
                EditorGUI.showMixedValue = false;
                rect.x += 21; rect.width -= 21;
            }
            var highlight = item.asset != null && (item.asset.cache != null || item.asset.lockedMaterial);
            var previous = GUI.color;
            if (highlight) GUI.color = new Color(1f, .84f, .18f);
            GUI.Label(new Rect(rect.x, rect.y + 3, 16, 16), new GUIContent(item.icon, item.tooltip));
            rect.x += 21; rect.width -= 21;
            var status = item.asset == null ? (item.external ? "External" : "") : item.asset.Status;
            if (statusStyle == null)
                statusStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip };
            var detail = new GUIContent(status, item.tooltip);
            float statusWidth = string.IsNullOrEmpty(status) ? 0 : statusStyle.CalcSize(detail).x + 6;
            float available = Mathf.Max(0, rect.width - 6);
            if (statusWidth > available * .44f) statusWidth = 0;
            var style = item.folder ? EditorStyles.boldLabel : EditorStyles.label;
            if (highlight)
            {
                if (cautionFile == null)
                {
                    cautionFile = new GUIStyle(EditorStyles.label);
                    cautionFolder = new GUIStyle(EditorStyles.boldLabel);
                    cautionFile.normal.textColor = cautionFolder.normal.textColor =
                        EditorGUIUtility.isProSkin ? new Color(1f, .86f, .25f) : new Color(.48f, .34f, 0f);
                }
                style = item.folder ? cautionFolder : cautionFile;
                GUI.color = previous;
            }
            else if (item.from.Count > 0)
            {
                if (mappedFile == null)
                {
                    mappedFile = new GUIStyle(EditorStyles.label);
                    mappedFolder = new GUIStyle(EditorStyles.boldLabel);
                    mappedFile.normal.textColor = mappedFolder.normal.textColor =
                        EditorGUIUtility.isProSkin ? new Color(.38f, .76f, 1f) : new Color(.02f, .33f, .72f);
                }
                style = item.folder ? mappedFolder : mappedFile;
            }
            else if (item.asset != null && (item.asset.Conflict || item.asset.missing || item.asset.brokenMotions.Count > 0)) GUI.color = new Color(1f, .65f, .25f);
            else if (item.asset != null && !item.asset.included && !item.external) GUI.color = new Color(previous.r, previous.g, previous.b, .58f);
            GUI.Label(new Rect(rect.x, rect.y, available - statusWidth, rect.height), new GUIContent(item.displayName, item.tooltip), style);
            GUI.color = previous;
            if (statusWidth > 0)
                GUI.Label(new Rect(rect.xMax - 6 - statusWidth, rect.y, statusWidth, rect.height), detail, statusStyle);
        }
        protected override bool CanMultiSelect(TreeViewItem item) { return true; }
        protected override void ExpandedStateChanged() { save(); }
        protected override void SelectionChanged(IList<int> selectedIds) { save(); }
        protected override bool DoesItemMatchSearch(TreeViewItem item, string search)
        {
            var node = (Item)item;
            return node.shown.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                node.path.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (node.asset != null && node.asset.Status.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
        }
        protected override void DoubleClickedItem(int id)
        {
            if (items.TryGetValue(id, out var item)) EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(item.path));
        }
        protected override void ContextClickedItem(int id)
        {
            if (!items.TryGetValue(id, out var item)) return;
            var menu = new GenericMenu();
            var assets = item.folder ? evaluation.assets.Values.Where(a => AssetPaths.Under(evaluation.layout.Output(a.path), item.shown)).ToArray()
                : new[] { item.asset };
            DependencyNavigation.Menu(menu, item.path, assets, evaluation);
            if (!item.folder && item.asset != null && !item.asset.missing)
                DependencyReplacement.Menu(menu, item.asset, configuration, refresh);
            menu.ShowAsContext();
        }
        public string[] SelectedPaths { get { return GetSelection().Where(items.ContainsKey).Select(i => items[i]).Where(i => !i.external).SelectMany(i => i.sources).Distinct().ToArray(); } }
        public string SelectionExplanation
        {
            get
            {
                var selected = GetSelection().FirstOrDefault();
                if (!items.TryGetValue(selected, out var item)) return "Select an asset to inspect its rules and dependency origins. Double-click to locate it in the Project window.";
                var explanation = item.explanation;
                if (estimates != null) explanation += estimates.Details(item.path);
                if (!item.external)
                {
                    var matches = evaluation.rules.Where(r => r.Matches(item.path)).Select(r => (r.index + 1) + ". " + ObjectNames.NicifyVariableName(r.rule.type.ToString()));
                    explanation += "\nMatching rules (in order): " + string.Join(" → ", matches);
                }
                return explanation;
            }
        }
        public void HandleDrop(Rect area)
        {
            var evt = Event.current;
            if (!area.Contains(evt.mousePosition) || (evt.type != EventType.DragUpdated && evt.type != EventType.DragPerform)) return;
            var paths = DragAndDrop.objectReferences.Select(AssetDatabase.GetAssetPath).Where(p => AssetPaths.Under(p, "Assets")).Distinct().ToArray();
            if (paths.Length == 0) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (evt.type == EventType.DragPerform) { DragAndDrop.AcceptDrag(); edit(paths, true); }
            evt.Use();
        }
    }
}
