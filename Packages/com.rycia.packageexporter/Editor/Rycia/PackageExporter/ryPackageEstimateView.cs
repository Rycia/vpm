using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Rycia.PackageExporter
{
    internal sealed partial class PackageEstimates
    {
        private enum Mode { Vram, Package, Build }
        private sealed class View
        {
            public bool open, activeOnly;
            public Mode mode;
            public string filter = "";
            public readonly HashSet<Category> groups = new HashSet<Category>();
            public int sort = 1;
            public bool descending = true;
            public Vector2 scroll;
            public PackageBuildReport build;
            public Task<PackageBuildReport> reading;
        }

        private sealed class Line
        {
            public Item file;
            public Category category;
            public Footprint footprint;
            public double middle;
            public long right;
            public string name, middleText, rightText, tip;
            public bool Group => file == null;
        }

        private const float RowHeight = 21;
        private readonly List<Line> visible = new List<Line>();
        private bool invalidate = true;
        private string summary, materialSummary;
        private GUIStyle left, center, right, heading, centerHeading, rightHeading;
        private static readonly GUIContent[] Modes = {
            new GUIContent("VRAM", Hint),
            new GUIContent("Package size", "Estimated compressed size and share of this export. Hover for source size including metadata."),
            new GUIContent("Last build", "Read the last completed VRChat build in this editor log. Only included asset paths are shown.")
        };

        private bool CompleteBuild()
        {
            if (view.reading == null || !view.reading.IsCompleted) return false;
            view.build = view.reading.Result;
            view.reading = null;
            invalidate = true;
            return true;
        }

        private void ReadBuild()
        {
            if (view.reading != null) return;
            var path = Application.consoleLogPath;
            view.reading = Task.Run(() => PackageBuildReport.Read(path));
            ResetList();
        }

        private void ResetList()
        {
            invalidate = true;
            view.scroll = Vector2.zero;
        }

        public void Draw(float windowHeight)
        {
            var title = "Estimated VRAM" + (materialSummary == null ? "" : "    •    Materials   " + materialSummary);
            view.open = EditorGUILayout.Foldout(view.open, new GUIContent(title, Hint), true);
            if (!view.open) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var mode = (Mode)GUILayout.Toolbar((int)view.mode, Modes, EditorStyles.miniButton, GUILayout.ExpandWidth(true));
                    if (mode != view.mode)
                    {
                        view.mode = mode;
                        view.sort = mode == Mode.Vram ? 1 : 2;
                        view.descending = true;
                        ResetList();
                        if (mode == Mode.Build && view.build == null) ReadBuild();
                    }
                    var filter = EditorGUILayout.TextField(view.filter, EditorStyles.toolbarSearchField, GUILayout.MinWidth(65), GUILayout.MaxWidth(180));
                    if (filter != view.filter) { view.filter = filter; ResetList(); }
                }
                if (view.mode == Mode.Build)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(view.reading != null))
                            if (GUILayout.Button("Read log", EditorStyles.miniButton, GUILayout.Width(73))) ReadBuild();
                        if (view.reading != null || view.build == null)
                        {
                            GUILayout.Label("Reading the latest VRChat build…", EditorStyles.miniLabel);
                            return;
                        }
                        if (view.build.error != null)
                        {
                            GUILayout.Label(view.build.error, EditorStyles.wordWrappedMiniLabel);
                            return;
                        }
                        GUILayout.Label(new GUIContent("Full build compressed   " + view.build.compressed,
                            "The last VRChat build can be a different avatar or world. Columns use its uncompressed sizes and percentages, matched to this export by original path."), EditorStyles.miniLabel);
                    }
                }
                if (view.mode == Mode.Vram && measured < files.Count)
                {
                    var rect = EditorGUILayout.GetControlRect(false, 18);
                    EditorGUI.ProgressBar(rect, (float)measured / files.Count, "Estimating VRAM   " + measured + " / " + files.Count);
                    return;
                }
                if (invalidate) Rebuild();
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent(summary, view.mode == Mode.Vram ? Hint : Modes[(int)view.mode].tooltip), EditorStyles.miniLabel);
                    if (view.mode == Mode.Vram)
                    {
                        var active = GUILayout.Toggle(view.activeOnly, new GUIContent("Active renderers",
                            "For prefab rows only, count enabled renderers on active objects. Leave off to include disabled objects and possible texture swaps."), EditorStyles.miniButton, GUILayout.Width(115));
                        if (active != view.activeOnly) { view.activeOnly = active; ResetList(); }
                    }
                }
                if (visible.Count == 0) return;
                DrawTable(windowHeight);
            }
        }

        private Footprint Chosen(Item item) => view.activeOnly && item.active != null ? item.active : item.all;
        private static string Share(double percent) => percent > 0 && percent < .1 ? "<0.1%" : percent.ToString("0.0") + "%";

        private Line Row(Item item)
        {
            var line = new Line { name = item.name, file = item, category = item.category };
            if (view.mode == Mode.Vram)
            {
                var fp = Chosen(item);
                if (fp == null && item.error == null) return null;
                line.footprint = fp;
                line.middle = fp?.total.pc ?? -1;
                line.right = fp?.total.mobile ?? -1;
            }
            else if (view.mode == Mode.Package)
            {
                line.right = item.packed;
                line.middle = item.packed < 0 ? -1 : packageBytes == 0 ? 0 : item.packed * 100d / packageBytes;
            }
            else
            {
                if (!view.build.assets.TryGetValue(item.path, out var entry)) return null;
                line.right = entry.bytes;
                line.middle = entry.percent;
            }
            return line;
        }

        private void Format(Line line)
        {
            line.middleText = line.middle < 0 ? "N/A" : view.mode == Mode.Vram ? Bytes((long)line.middle) : Share(line.middle);
            line.rightText = line.right < 0 ? "N/A" : Bytes(line.right);
        }

        private string Tooltip(Line line)
        {
            var item = line.file;
            if (item == null) return line.tip;
            var output = evaluation.layout.Output(item.path);
            var tip = item.path + (output == item.path ? "" : "\nExports to " + output);
            if (view.mode == Mode.Vram)
            {
                if (item.error != null) tip += "\nUnavailable - " + item.error;
                else
                {
                    var fp = line.footprint;
                    if (item.category == Category.Textures && fp.assets.Count == 1)
                        tip += "\n" + costs[fp.assets.First()].detail;
                    else
                    {
                        tip += "\n" + fp.Breakdown;
                        if (item.category == Category.Meshes)
                            foreach (var mesh in fp.assets.Take(3)) tip += "\n" + mesh.name + "   " + costs[mesh].detail;
                    }
                    if (item.active != null) tip += "\nAll and swaps   " + item.all.total.Label + "\nActive only   " + item.active.total.Label;
                    if (item.category == Category.Controllers || item.category == Category.Animations)
                        tip += "\nTextures reachable through references, including swaps. The file itself is not counted as VRAM.";
                }
            }
            if (item.packed >= 0) tip += "\nSource + metadata   " + Bytes(item.source) + "    Package   ~" + Bytes(item.packed);
            if (evaluation.assets.TryGetValue(item.path, out var asset) && asset.requiredBy.Count != 0)
                tip += "\nUsed by " + asset.requiredBy.Count + "   •   " + string.Join(", ", asset.requiredBy.Take(3).Select(System.IO.Path.GetFileName));
            return tip + "\nClick to highlight in Project.";
        }

        private void Rebuild()
        {
            invalidate = false;
            visible.Clear();
            var filter = view.filter.Trim();
            int count = 0, missing = 0;
            var rows = files.Values.Where(i => filter.Length == 0 || i.path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                evaluation.layout.Output(i.path).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(Row).Where(r => r != null).GroupBy(r => r.category).OrderBy(g => g.Key);
            foreach (var group in rows)
            {
                var lines = group.ToList();
                count += lines.Count;
                var header = new Line { category = group.Key, name = group.Key + "  (" + lines.Count + ")" };
                if (view.mode == Mode.Vram)
                {
                    var unique = new Footprint();
                    foreach (var entry in lines)
                        if (entry.footprint != null)
                            foreach (var resource in entry.footprint.assets) AddResource(unique, resource);
                    header.footprint = unique;
                    header.middle = unique.total.pc;
                    header.right = unique.total.mobile;
                    header.tip = unique.Breakdown + "\n" + Hint;
                    if (filter.Length == 0 && group.Key == Category.Materials) materialSummary = unique.total.Label;
                }
                else
                {
                    header.middle = lines.Sum(r => Math.Max(0, r.middle));
                    header.right = lines.Sum(r => Math.Max(0, r.right));
                    header.tip = Modes[(int)view.mode].tooltip;
                }
                var unavailable = lines.Count(r => r.right < 0);
                if (unavailable > 0)
                {
                    missing += unavailable;
                    header.tip += "\nUnavailable: " + unavailable;
                    if (unavailable == lines.Count) { header.middle = -1; header.right = -1; }
                }
                Format(header);
                visible.Add(header);
                if (!view.groups.Contains(group.Key) && filter.Length == 0) continue;
                lines.Sort((a, b) =>
                {
                    int result = view.sort == 0 ? StringComparer.OrdinalIgnoreCase.Compare(a.name, b.name) :
                        view.sort == 1 ? a.middle.CompareTo(b.middle) : a.right.CompareTo(b.right);
                    return result == 0 ? string.CompareOrdinal(a.file.path, b.file.path) : view.descending ? -result : result;
                });
                foreach (var line in lines) { Format(line); visible.Add(line); }
            }
            summary = count == 0 ? (view.mode == Mode.Build && filter.Length == 0 ? "No paths from this export in the last build." : "No matching assets.") :
                view.mode == Mode.Vram ? "Shared assets counted once per group" :
                view.mode == Mode.Build ? count + " matched paths   •   Uncompressed sizes" :
                count + " files   •   Package total ~" + Bytes(packageBytes);
            if (missing != 0) summary += "   •   " + missing + " unavailable";
        }

        private static GUIStyle Align(GUIStyle style, TextAnchor alignment) =>
            new GUIStyle(style) { alignment = alignment, clipping = TextClipping.Clip, wordWrap = false };

        private bool dark;
        private void DrawTable(float windowHeight)
        {
            if (left == null || dark != EditorGUIUtility.isProSkin)
            {
                dark = EditorGUIUtility.isProSkin;
                left = Align(EditorStyles.label, TextAnchor.MiddleLeft);
                center = Align(EditorStyles.label, TextAnchor.MiddleCenter);
                right = Align(EditorStyles.label, TextAnchor.MiddleRight);
                heading = Align(EditorStyles.boldLabel, TextAnchor.MiddleLeft);
                centerHeading = Align(EditorStyles.boldLabel, TextAnchor.MiddleCenter);
                rightHeading = Align(EditorStyles.boldLabel, TextAnchor.MiddleRight);
            }

            var full = visible.Count * RowHeight;
            var height = Mathf.Min(full, Mathf.Clamp(windowHeight * .30f, 100, 290));
            var top = EditorGUILayout.GetControlRect(false, RowHeight);
            var rect = EditorGUILayout.GetControlRect(false, height);
            var width = Mathf.Max(1, rect.width - (full > height ? GUI.skin.verticalScrollbar.fixedWidth + 2f : 0));
            var column = Mathf.Clamp(width * .22f, 84, 142);
            var nameWidth = Mathf.Max(1, width - column * 2);
            var metrics = view.mode == Mode.Vram;
            EditorGUI.DrawRect(top, new Color(0, 0, 0, .14f));
            void SortHeader(int index, float x, float span, string label, GUIStyle style)
            {
                var cell = new Rect(top.x + x, top.y, span, top.height);
                EditorGUIUtility.AddCursorRect(cell, MouseCursor.Link);
                var glyph = view.sort == index ? (view.descending ? " ▼" : " ▲") : "";
                if (GUI.Button(cell, new GUIContent(label + glyph, "Sort within each category. Click again to reverse."), style))
                {
                    view.descending = view.sort == index ? !view.descending : index != 0;
                    view.sort = index;
                    ResetList();
                }
            }
            SortHeader(0, 5, nameWidth - 5, "Asset", heading);
            SortHeader(1, nameWidth, column, metrics ? "PC" : "Share", centerHeading);
            SortHeader(2, nameWidth + column, column - 5, metrics ? "Mobile" : "Size", rightHeading);
            var viewport = new Rect(0, 0, width, full);
            view.scroll.y = Mathf.Clamp(view.scroll.y, 0, full - height);
            view.scroll = GUI.BeginScrollView(rect, view.scroll, viewport);
            try
            {
                var first = Mathf.FloorToInt(view.scroll.y / RowHeight);
                var end = Mathf.Min(visible.Count, Mathf.CeilToInt((view.scroll.y + height) / RowHeight));
                for (int i = Mathf.Max(0, first); i < end; i++)
                {
                    var line = visible[i];
                    var row = new Rect(0, i * RowHeight, width, RowHeight);
                    var hover = row.Contains(Event.current.mousePosition);
                    var filter = !string.IsNullOrWhiteSpace(view.filter);
                    var clickable = !line.Group || !filter;
                    if (hover && clickable) EditorGUI.DrawRect(row, new Color(.23f, .54f, .88f, .22f));
                    else if (line.Group || i % 2 == 0) EditorGUI.DrawRect(row, new Color(0, 0, 0, line.Group ? .10f : .045f));
                    if (clickable) EditorGUIUtility.AddCursorRect(row, MouseCursor.Link);
                    if (line.tip == null) line.tip = Tooltip(line);
                    if (line.Group)
                    {
                        var arrow = view.groups.Contains(line.category) || filter ? "▼" : "▶";
                        GUI.Label(new Rect(4, row.y, 17, row.height), arrow, EditorStyles.miniLabel);
                    }
                    else if (Event.current.type == EventType.Repaint)
                    {
                        var icon = AssetDatabase.GetCachedIcon(line.file.path);
                        if (icon != null) GUI.DrawTexture(new Rect(19, row.y + 2, 16, 16), icon, ScaleMode.ScaleToFit);
                    }
                    var indent = line.Group ? 20 : 39;
                    GUI.Label(new Rect(indent, row.y, nameWidth - indent, row.height), new GUIContent(line.name, line.tip), line.Group ? heading : left);
                    GUI.Label(new Rect(nameWidth, row.y, column, row.height), new GUIContent(line.middleText, line.tip), line.Group ? centerHeading : center);
                    GUI.Label(new Rect(nameWidth + column, row.y, column - 5, row.height), new GUIContent(line.rightText, line.tip), line.Group ? rightHeading : right);
                    if (hover && clickable && Event.current.type == EventType.MouseDown && Event.current.button == 0)
                    {
                        Event.current.Use();
                        if (line.Group)
                        {
                            if (!view.groups.Add(line.category)) view.groups.Remove(line.category);
                            invalidate = true;
                            GUI.changed = true;
                            EditorWindow.focusedWindow?.Repaint();
                        }
                        else Highlight(line.file.path);
                    }
                }
            }
            finally { GUI.EndScrollView(); }
        }

        private static void Highlight(string path)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (!asset) return;
            EditorUtility.FocusProjectWindow();
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }
    }
}
