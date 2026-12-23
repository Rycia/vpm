using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rycia.PackageExporter
{
    public sealed partial class ryPackageExporter : EditorWindow
    {
        private sealed class Display
        {
            public Evaluation evaluation;
            public PackageEstimates estimates;
            public bool stale;
            public PackageTree tree;
            public FilenamePreview preview;
            public Vector2 detailsScroll, warningScroll;
            public bool showWarnings, showShaders;
            public readonly HashSet<string> openPackages = new HashSet<string>();
            public DependencyReport report;
            public string reportName;
            public string dependencyFilter = "";
            public bool previewGuide;
            public Vector2 guideScroll;
            public string error;
        }
        private readonly Dictionary<string, Display> displays = new Dictionary<string, Display>();
        private readonly DependencyResolver resolver = new DependencyResolver();
        private Vector2 scroll;
        private SearchField search;
        private GUIStyle packageNameStyle, packageInfoStyle, shaderFoldoutStyle;
        private bool headerDark;
        private bool dirty = true, namesDirty = true;
        private bool visible, structureChanged;
        private readonly HashSet<string> changedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private double refreshAfter;
        private DateTime date;
        private ExporterSettings Settings { get { return ExporterSettings.instance; } }
        private static readonly string[] RuleLabels = { "Include Files", "Include Folders (Recursive)", "Include Files by Name or Pattern", "Include Folders by Name or Pattern", "Include Files by Extension",
            "Exclude Files", "Exclude Folders (Recursive)", "Exclude Files by Name or Pattern", "Exclude Folders by Name or Pattern", "Exclude Files by Extension" };

        [MenuItem("Rycia/Package Exporter")]
        public static void Open()
        {
            var window = GetWindow<ryPackageExporter>();
            window.titleContent = new GUIContent("Rycia's Package Exporter");
            window.minSize = new Vector2(350, 320);
            window.Show();
            PackageExport.ScheduleCleanup();
        }
        private void OnEnable()
        {
            PackageExport.ScheduleCleanup();
            packageNameStyle = packageInfoStyle = null;
            titleContent = new GUIContent("Rycia's Package Exporter"); minSize = new Vector2(350, 320);
            search = new SearchField(); date = DateTime.Today; dirty = namesDirty = true;
            ExporterAssetChanges.Changed += AssetsChanged;
            EditorApplication.update += Tick;
            EditorApplication.focusChanged += EditorFocusChanged;
            Undo.undoRedoEvent += UndoRedo;
        }
        private void OnDisable()
        {
            ExporterAssetChanges.Changed -= AssetsChanged;
            EditorApplication.update -= Tick;
            EditorApplication.focusChanged -= EditorFocusChanged;
            Undo.undoRedoEvent -= UndoRedo;
            Settings.Persist();
        }
        private void EditorFocusChanged(bool focused)
        {
            if (focused && visible) OnFocus();
        }
        private void OnFocus()
        {
            foreach (var profile in discordProfiles.Values)
                if (profile.username == null || !profile.HasBadge(EditorApplication.timeSinceStartup)) profile.refreshAt = 0;
            namesDirty = true;
            Repaint();
        }
        private void OnBecameVisible() { visible = true; }
        private void OnBecameInvisible() { visible = false; }
        private void AssetsChanged(string[] imported, string[] deleted, string[] moved, string[] old)
        {
            // Never inspect or load assets inside Unity's import callback.
            structureChanged |= deleted.Length + moved.Length + old.Length > 0;
            foreach (var path in imported.Concat(deleted).Concat(moved).Concat(old))
                if (!path.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase))
                    changedPaths.Add(path);
            if (changedPaths.Count > 0) refreshAfter = EditorApplication.timeSinceStartup + .7;
        }
        private bool Affected(Evaluation result)
        {
            if (result == null) return true;
            foreach (var path in changedPaths)
            {
                if (result.assets.ContainsKey(path) || result.shaders.hidden.Contains(path)) return true;
                if (path.StartsWith("Packages/"))
                {
                    if (path.EndsWith("/package.json") || path.Split('/').Length == 2) return true;
                    continue;
                }
                if (!path.StartsWith("Assets/")) continue;
                if (structureChanged && result.assets.Keys.Any(p => AssetPaths.Under(p, path))) return true;
                if (result.rules.Any(r => r.rule.enabled && r.rule.Includes &&
                    (r.Matches(path) || r.missing.Contains(path)))) return true;
            }
            return false;
        }
        internal void RefreshAfterCleanup() => ProjectChanged();
        private void ProjectChanged() { resolver.Invalidate(); Dirty(); }
        private void UndoRedo(in UndoRedoInfo change)
        {
            if (change.undoName != "Edit Rule" &&
                change.undoName?.StartsWith("Edit Package", StringComparison.OrdinalIgnoreCase) != true) return;
            Settings.Persist();
            Dirty();
        }
        private void Dirty() { dirty = namesDirty = true; refreshAfter = EditorApplication.timeSinceStartup + .2; Repaint(); }
        private void Change(Action action, bool evaluate = true)
        {
            Undo.RecordObject(Settings, "Edit Package Exporter"); action(); Settings.Persist();
            if (evaluate) Dirty(); else { namesDirty = true; Repaint(); }
        }
        private void Later(Action action) { EditorApplication.delayCall += () => { if (this != null) Change(action); }; }
        private void Tick()
        {
            if (!visible) return;
            if (date != DateTime.Today) { date = DateTime.Today; namesDirty = true; }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.timeSinceStartup < refreshAfter) return;
            if (changedPaths.Count != 0)
            {
                changedPaths.RemoveWhere(DependencyReport.IsGenerated);
                resolver.InvalidatePaths(changedPaths, structureChanged);
                if (!dirty)
                    foreach (var display in displays.Values) display.stale |= Affected(display.evaluation);
                changedPaths.Clear();
                structureChanged = false;
            }
            if (dirty || displays.Values.Any(d => d.stale))
            {
                bool all = dirty;
                dirty = false;
                resolver.showProgress = false;
                try
                {
                    foreach (var config in Settings.packages)
                    {
                        if (!displays.TryGetValue(config.id, out var display)) displays[config.id] = display = new Display();
                        if (!all && !display.stale) continue;
                        display.stale = false;
                        try
                        {
                            display.report = null;
                            display.evaluation = RuleEvaluator.Evaluate(config, resolver); display.error = null;
                            display.estimates = new PackageEstimates(display.evaluation, display.estimates);
                            // Rebind callbacks after Undo/Redo, which may replace serialized configuration objects.
                            display.tree = new PackageTree(config, display.evaluation,
                                (paths, include) => Later(() => TreeRuleEdits.Apply(config, paths, include)), () => Settings.Persist(),
                                ProjectChanged, display.estimates);
                        }
                        catch (Exception e) { display.error = e.Message; display.evaluation = null; display.tree = null; }
                    }
                    foreach (var key in displays.Keys.Where(id => !Settings.packages.Any(p => p.id == id)).ToArray()) displays.Remove(key);
                }
                finally { resolver.showProgress = true; }
                namesDirty = true; Repaint();
            }
            if (namesDirty)
            {
                namesDirty = false;
                foreach (var config in Settings.packages)
                    if (displays.TryGetValue(config.id, out var display)) display.preview = PackageFilename.Resolve(config, DateTime.Now);
                Repaint();
            }
            // Share one small time budget across all visible, expanded reports.
            var deadline = EditorApplication.timeSinceStartup + .004;
            foreach (var config in Settings.packages)
            {
                if (EditorApplication.timeSinceStartup >= deadline) break;
                if (config.expanded && displays.TryGetValue(config.id, out var panel) && panel.evaluation != null &&
                    panel.estimates.Advance(deadline)) Repaint();
            }
        }
        private static readonly string[] Tabs = { "Tree View", "Rule View", "Dependencies", "Installation" };
        private static readonly string[] ShortTabs = { "Tree", "Rules", "Dependencies", "Install" };
        private bool Compact => position.width < 500;
        private bool Wide => position.width >= 720;

        private static void SectionBreak()
        {
            GUILayout.Space(5);
            var line = EditorGUILayout.GetControlRect(false, 1, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(line, EditorGUIUtility.isProSkin ? new Color(1, 1, 1, .13f) : new Color(0, 0, 0, .2f));
            GUILayout.Space(4);
        }

        private void OnGUI()
        {
            float oldWidth = EditorGUIUtility.labelWidth;
            try
            {
                EditorGUIUtility.labelWidth = Mathf.Clamp(position.width * .24f, 108f, 154f);
                DrawWindow();
            }
            finally { EditorGUIUtility.labelWidth = oldWidth; }
        }

        private void DrawWindow()
        {
            visible = true;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(Settings.packages.Count == 0 || EditorApplication.isCompiling))
                {
                    if (GUILayout.Button("Export All", EditorStyles.toolbarButton)) QueueExport(Settings.packages.ToArray(), null);
                    if (GUILayout.Button("Bulk Export To...", EditorStyles.toolbarButton))
                    {
                        var destination = EditorUtility.OpenFolderPanel("Additional bulk export destination \"", Application.dataPath, "\"");
                        if (!string.IsNullOrEmpty(destination)) QueueExport(Settings.packages.ToArray(), destination);
                    }
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton)) ProjectChanged();
                if (GUILayout.Button(new GUIContent("+", "Create an empty package configuration"), EditorStyles.toolbarButton, GUILayout.Width(28)))
                    Later(() => Settings.packages.Add(new PackageConfiguration()));
            }
            scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            if (Settings.packages.Count == 0)
                EditorGUILayout.HelpBox("Create your first package with \"+\". Add an inclusion rule or drag a folder into its \"Tree View\". Each package keeps its own config.", MessageType.Info);
            foreach (var config in Settings.packages.ToArray()) DrawPackage(config);
            EditorGUILayout.EndScrollView();
        }
        private void QueueExport(PackageConfiguration[] configs, string destination)
        {
            EditorApplication.delayCall += async () => { await PackageExport.Run(configs, resolver, destination); if (this != null) Dirty(); };
        }
        private void DrawHeaderLabels(Rect row, string filename, Display display)
        {
            if (packageNameStyle == null || headerDark != EditorGUIUtility.isProSkin)
            {
                headerDark = EditorGUIUtility.isProSkin;
                packageNameStyle = new GUIStyle(EditorStyles.boldLabel) { clipping = TextClipping.Clip, wordWrap = false };
                packageInfoStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
                shaderFoldoutStyle = new GUIStyle(EditorStyles.foldout) { clipping = TextClipping.Clip, wordWrap = false };
                // A copied EditorStyle can retain the text color from a previous skin or GUI state.
                foreach (var style in new[] { packageNameStyle, packageInfoStyle })
                {
                    var shade = headerDark ? (style == packageNameStyle ? .86f : .76f) : (style == packageNameStyle ? .12f : .24f);
                    style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor =
                        new Color(shade, shade, shade);
                }
            }
            var tint = GUI.color;
            var content = GUI.contentColor;
            try
            {
                GUI.color = GUI.contentColor = Color.white;
                var name = new GUIContent(filename, filename);
                var info = display?.evaluation == null ? new GUIContent("…") : display.estimates.Header;
                float infoWidth = Mathf.Ceil(packageInfoStyle.CalcSize(info).x);
                float nameWidth = Mathf.Ceil(packageNameStyle.CalcSize(name).x);
                row.xMin = Mathf.Min(row.xMax, row.xMin + Mathf.Max(16f, EditorStyles.foldoutHeader.padding.left));
                const float gap = 10f;
                if (row.width >= nameWidth + gap + infoWidth)
                {
                    GUI.Label(new Rect(row.xMax - infoWidth, row.y, infoWidth, row.height), info, packageInfoStyle);
                    row.width -= infoWidth + gap;
                }
                GUI.Label(row, name, packageNameStyle);
            }
            finally { GUI.color = tint; GUI.contentColor = content; }
        }
        private void DrawPackage(PackageConfiguration config)
        {
            displays.TryGetValue(config.id, out var display);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var filename = display?.preview?.filename ?? config.filename;
                    // Use the space left by the two buttons, including when a scrollbar is visible.
                    var row = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                    // Draw the full header before reserving space for either label.
                    // A regular Foldout paints only as far as the inspector label width.
                    var expanded = EditorGUI.BeginFoldoutHeaderGroup(row, config.expanded, GUIContent.none);
                    EditorGUI.EndFoldoutHeaderGroup();
                    DrawHeaderLabels(row, filename, display);
                    if (expanded != config.expanded) Change(() => config.expanded = expanded, false);
                    if (GUILayout.Button("Export", GUILayout.Width(58))) QueueExport(new[] { config }, null);
                    if (GUILayout.Button("⋮", GUILayout.Width(24))) ConfigMenu(config);
                }
                if (!config.expanded) return;
                GUILayout.Space(4);
                Undo.RecordObject(Settings, "Edit package filename and location");
                EditorGUI.BeginChangeCheck();
                using (new GUILayoutGroupScope(Wide))
                {
                    config.filename = EditorGUILayout.TextField(new GUIContent("Filename", "Combine <version> and date placeholders such as <yyyy/mm/dd>. Rename this field to rename the configuration."), config.filename);
                    if (config.filename.Contains("<version>"))
                        config.subrelease = EditorGUILayout.ToggleLeft(new GUIContent("Subrelease",
                            "Keep the highest major version and increment the suffix, e.g. v3 → v3.1 → v3.2. Starts at v1.1 in an empty folder. Turn off for v4 after v3.2."),
                            config.subrelease, GUILayout.Width(110));
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    config.directory = EditorGUILayout.TextField(new GUIContent("Export folder", "Empty or unavailable locations fall back to the \"Assets\" folder. Relative paths start at the project root."), config.directory);
                    if (GUILayout.Button("Browse...", GUILayout.Width(74)))
                    {
                        var selected = EditorUtility.OpenFolderPanel("Package Export Location", display?.preview?.directory ?? Application.dataPath, "");
                        if (selected.Length > 0) { config.directory = selected; GUI.changed = true; }
                    }
                }
                if (EditorGUI.EndChangeCheck()) { Settings.Persist(); namesDirty = true; }
                if (display?.preview?.warning != null) EditorGUILayout.HelpBox(display.preview.warning, MessageType.Warning);
                if (display?.preview?.error != null) EditorGUILayout.HelpBox(display.preview.error, MessageType.Error);
                if (display?.error != null) EditorGUILayout.HelpBox(display.error + " Use Refresh to retry.", MessageType.Error);
                if (display?.evaluation != null)
                {
                    display.estimates.Draw(position.height);
                    DrawShaderControls(config, display);
                }
                GUILayout.Space(5);
                int view = position.width < 400
                    ? GUILayout.SelectionGrid(config.view, Tabs, 2, GUILayout.Height(46))
                    : GUILayout.Toolbar(config.view, Compact ? ShortTabs : Tabs, GUILayout.Height(24));
                GUILayout.Space(5);
                if (view != config.view) Change(() => config.view = view, false);
                if (config.view == 0) DrawTree(config, display);
                else if (config.view == 1) DrawRules(config, display);
                else if (config.view == 2) DrawDependencyView(config, display);
                else DrawInstallation(config, display);
                if (display?.evaluation != null)
                {
                    var evaluation = display.evaluation;
                    foreach (var error in evaluation.layout.errors) EditorGUILayout.HelpBox(error, MessageType.Error);
                    DrawReview(config, display);
                }
            }
        }

        private void DrawReview(PackageConfiguration config, Display display)
        {
            var evaluation = display.evaluation;
            SectionBreak();
            var summary = EditorGUILayout.GetControlRect(false, 20);
            var cell = new Rect(summary.x, summary.y, summary.width / 3, summary.height);
            GUI.Label(cell, evaluation.ExportPaths.Length + " included", EditorStyles.boldLabel);
            cell.x += cell.width;
            GUI.Label(cell, evaluation.ExcludedCount + " excluded", EditorStyles.centeredGreyMiniLabel);
            cell.x += cell.width;
            var conflicts = new GUIContent(evaluation.Conflicts + (evaluation.Conflicts == 1 ? " conflict" : " conflicts"));
            var style = evaluation.Conflicts > 0 ? EditorStyles.boldLabel : EditorStyles.miniLabel;
            cell.xMin = Mathf.Max(cell.x, cell.xMax - style.CalcSize(conflicts).x - 2);
            GUI.Label(cell, conflicts, style);
            if (evaluation.Invalid && config.view != 1)
                EditorGUILayout.HelpBox("Fix missing references or invalid rules in Rule View before exporting.", MessageType.Error);
            if (evaluation.Conflicts > 0)
                EditorGUILayout.HelpBox("Excluded assets are still required. Review flagged rows in Tree View before exporting.", MessageType.Warning);

            int count = evaluation.warnings.Count;
            if (count > 0)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
                    var label = count + (Compact ? " warnings" : " dependency warnings");
                    display.showWarnings = EditorGUI.Foldout(rect, display.showWarnings,
                        new GUIContent(label, "Review dependency inspection warnings. Runtime loads and generated references may be missing."), true);
                    if (GUILayout.Button(new GUIContent("Copy warnings", "Copy all dependency inspection warnings."), EditorStyles.miniButton, GUILayout.Width(104)))
                        EditorGUIUtility.systemCopyBuffer = string.Join("\n", evaluation.warnings);
                }
                using (new EditorGUI.DisabledScope(dirty || display.stale))
                    if (ObsoleteOverrides.Button(evaluation.obsolete)) ObsoleteOverrides.Review(evaluation.obsolete);
                if (display.showWarnings)
                {
                    EditorGUILayout.HelpBox("Runtime loads, reflection and generated references cannot always be discovered.", MessageType.Warning);
                    display.warningScroll = EditorGUILayout.BeginScrollView(display.warningScroll, GUILayout.Height(Mathf.Min(count * 44f, Mathf.Clamp(position.height * .24f, 100f, 300f))));
                    foreach (var warning in evaluation.warnings) EditorGUILayout.LabelField(warning, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.EndScrollView();
                }
            }
            if (config.view != 2)
                using (new EditorGUI.DisabledScope(evaluation.packages.Count == 0))
                    if (GUILayout.Button(new GUIContent("Copy detected packages", "Copy file-based package references. Use Dependencies to customize the installation plan."), EditorStyles.miniButton))
                        EditorGUIUtility.systemCopyBuffer = string.Join("\n", evaluation.packages.Select(p => p.Label));
        }
        internal static GUIContent ShaderHeader(GUIStyle style, float width, int locked, int omitted)
        {
            const string title = "Material Shaders";
            var counts = title + "   •   " + locked + " locked";
            var full = counts + "   •   " + omitted + " protected dependencies omitted";
            var label = new GUIContent(full, full);
            if (style.CalcSize(label).x > width) label.text = counts + "   •   " + omitted + " omitted";
            if (style.CalcSize(label).x > width) label.text = counts;
            if (style.CalcSize(label).x > width) label.text = title;
            return label;
        }
        private void DrawShaderControls(PackageConfiguration config, Display display)
        {
            var shaders = display.evaluation.shaders;
            using (new EditorGUILayout.HorizontalScope())
            {
                // Measure only the space left by the buttons and the scroll bar.
                var row = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight, GUILayout.MinWidth(0), GUILayout.ExpandWidth(true));
                row.width = Mathf.Max(0, row.width - 6f);
                var label = ShaderHeader(shaderFoldoutStyle, EditorGUI.IndentedRect(row).width, shaders.locked.Count, shaders.hidden.Count);
                display.showShaders = EditorGUI.Foldout(row, display.showShaders, label, true, shaderFoldoutStyle);
                using (new EditorGUI.DisabledScope(dirty || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    using (new EditorGUI.DisabledScope(shaders.canUnlock.Count == 0))
                        if (GUILayout.Button(new GUIContent("Unlock", "Unlock " + shaders.canUnlock.Count + " included Thry materials for distribution."), GUILayout.Width(64)))
                            QueueShaderChange(config, false);
                    using (new EditorGUI.DisabledScope(shaders.canLock.Count == 0))
                        if (GUILayout.Button(new GUIContent("Lock", "Optimize " + shaders.canLock.Count + " compatible materials for local use. Unlock before sharing."), GUILayout.Width(52)))
                            QueueShaderChange(config, true);
                }
            }
            if (shaders.Risk)
            {
                string risk = shaders.locked.Count > 0 ? "Unlock locked materials before sharing. " : "";
                if (shaders.includedCaches.Count > 0) risk += "Remove generated shader folders before distribution. ";
                EditorGUILayout.HelpBox(risk + "Poiyomi Pro prohibits distributing locked shaders.", MessageType.Warning);
                FieldTooltip(shaders.Summary);
            }
            else if (shaders.hidden.Count > 0)
                EditorGUILayout.HelpBox("Locked and compiled shaders files are omitted. Check the material shader list for references that may break after import.", MessageType.Warning);
            if (!display.showShaders) return;
            EditorGUILayout.HelpBox("\"Lock\" and \"Unlock\" affect included, non-variant .mat assets supported by the installed Thry optimizer. Use the shader's own tools for unsupported materials. Generated shader folders stay hidden unless you explicitly add that exact folder in \"Rule View\".", MessageType.Info);
            foreach (var path in shaders.includedCaches) EditorGUILayout.LabelField("Cache Override   " + path, EditorStyles.wordWrappedMiniLabel);
            foreach (var path in shaders.locked) EditorGUILayout.LabelField("Locked   " + path, EditorStyles.wordWrappedMiniLabel);
            foreach (var path in shaders.hidden) EditorGUILayout.LabelField("Omitted   " + path, EditorStyles.wordWrappedMiniLabel);
        }
        private void QueueShaderChange(PackageConfiguration config, bool lockMaterials)
        {
            EditorApplication.delayCall += () =>
            {
                if (this == null || !Settings.packages.Contains(config) || EditorApplication.isPlayingOrWillChangePlaymode) return;
                try
                {
                    resolver.Invalidate();
                    var current = RuleEvaluator.Evaluate(config, resolver);
                    EditorUtility.ClearProgressBar();
                    if (current.Invalid) throw new InvalidOperationException("Fix invalid rules before changing material assets!");
                    current.shaders.ChangeMaterials(lockMaterials);
                }
                catch (OperationCanceledException) { }
                catch (Exception e) { Debug.LogError(PackageExport.Prefix + e.GetBaseException().Message); }
                finally { EditorUtility.ClearProgressBar(); ProjectChanged(); }
            };
        }
        private void ConfigMenu(PackageConfiguration config)
        {
            var menu = new GenericMenu();
            var files = PackageExport.LastExportFiles(config);
            var last = files.FirstOrDefault();
            var show = new GUIContent("Show Last Export");
            if (string.IsNullOrEmpty(last)) menu.AddDisabledItem(show);
            else menu.AddItem(show, false, () => ShowExport(files));
            var again = new GUIContent("Re-export Last Package Build (Overwrites Version)...");
            if (!File.Exists(last)) menu.AddDisabledItem(again);
            else menu.AddItem(again, false, () => ReExport(config, last));
            menu.AddItem(new GUIContent("Re-export Existing Build..."), false, () =>
            {
                var folder = PackageFilename.EffectiveDirectory(config.directory, out _);
                var selected = EditorUtility.OpenFilePanel("Choose the build to replace", folder, "unitypackage");
                if (!string.IsNullOrEmpty(selected)) ReExport(config, selected);
            });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Duplicate"), false, () => Change(() => Settings.packages.Insert(Settings.packages.IndexOf(config) + 1, config.Duplicate())));
            var index = Settings.packages.IndexOf(config);
            AddMove(menu, "Move Up", index > 0, () => Move(Settings.packages, index, -1));
            AddMove(menu, "Move Down", index < Settings.packages.Count - 1, () => Move(Settings.packages, index, 1));
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Delete"), false, () => Change(() => Settings.packages.Remove(config)));
            menu.ShowAsContext();
        }
        private void ReExport(PackageConfiguration config, string path)
        {
            try
            {
                var target = PackageExport.ExistingBuild(config, path);
                var message = "Rebuild using the current rules and replace this file?\n\n" + target.FullPath +
                    "\n\nThe filename and version will stay the same. Other copies will stay unchanged.";
                if (config.BothFormats)
                    message = "Rebuild both formats at the same version? Existing files at these paths will be replaced.\n\n" +
                        target.FullPath + "\n" + Path.Combine(target.directory, PackageFilename.ImporterName(target.filename));
                if (config.exportDependencies) message += "\nThe matching dependency guide and repository list will also be replaced.";
                if (!EditorUtility.DisplayDialog("Re-export Build", message, "Replace Build", "Cancel")) return;
                EditorApplication.delayCall += async () =>
                {
                    await PackageExport.Run(new[] { config }, resolver, replacePath: target.FullPath);
                    if (this != null) Dirty();
                };
            }
            catch (Exception e) { EditorUtility.DisplayDialog("Cannot re-export", e.Message, "OK"); }
        }
        private void AddMove(GenericMenu menu, string label, bool enabled, Action action)
        {
            if (enabled) menu.AddItem(new GUIContent(label), false, () => Change(action)); else menu.AddDisabledItem(new GUIContent(label));
        }
        private static void Move<T>(List<T> list, int index, int direction)
        {
            var item = list[index]; list.RemoveAt(index); list.Insert(index + direction, item);
        }
        private void DrawTree(PackageConfiguration config, Display display)
        {
            if (display?.tree == null) { GUILayout.Label("Preparing asset tree…", EditorStyles.miniLabel); return; }
            using (new GUILayoutGroupScope(!Compact))
            {
                var value = search.OnGUI(config.search);
                if (value != config.search) { config.search = value; Settings.Persist(); }
                DrawSelectionActions(config, display);
            }
            DrawAssetTree(config, display);
        }

        private void DrawSelectionActions(PackageConfiguration config, Display display)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var selected = display.tree.SelectedPaths;
                GUILayout.Label(selected.Length + " selected", EditorStyles.miniLabel, GUILayout.Width(74));
                if (Compact) GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(selected.Length == 0))
                {
                    if (GUILayout.Button(Compact ? "Add" : "Add Selected", GUILayout.Width(Compact ? 62 : 95))) Later(() => TreeRuleEdits.Apply(config, selected, true));
                    if (GUILayout.Button(Compact ? "Remove" : "Remove Selected", GUILayout.Width(Compact ? 76 : 115))) Later(() => TreeRuleEdits.Apply(config, selected, false));
                }
            }
        }

        private void DrawAssetTree(PackageConfiguration config, Display display)
        {
            if (display.evaluation.assets.Count == 0)
                EditorGUILayout.HelpBox("No assets yet. Add a rule in \"Rule View\" or drag-&-drop files or folders from the \"Project\" window here.", MessageType.Info);
            // Share all spare height between open trees. On small docks the outer scroll view owns overflow.
            var rect = GUILayoutUtility.GetRect(100f, 100000f, 180f, 100000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            display.tree.searchString = config.search;
            display.tree.OnGUI(rect); display.tree.HandleDrop(rect);
            var text = display.tree.SelectionExplanation;
            var height = EditorStyles.wordWrappedMiniLabel.CalcHeight(new GUIContent(text), Mathf.Max(120f, position.width - 62f)) + 6f;
            display.detailsScroll = EditorGUILayout.BeginScrollView(display.detailsScroll, GUILayout.Height(Mathf.Clamp(height, 23f, 110f)));
            EditorGUILayout.SelectableLabel(text, EditorStyles.wordWrappedMiniLabel, GUILayout.Height(height));
            EditorGUILayout.EndScrollView();
        }
        private const string ExtensionHelp = "Enter \"spp\" to match files like \"Body.spp\". You can also use \".spp\" or \"*.spp\".\n\n" +
            "Use one extension per row. Only the part after the last dot is compared. For Body*.spp, use Files by Name or Pattern with Wildcard.";
        private const string ScopeHelp = "Leave empty for no folder restriction. To limit this rule, drag a folder here or enter a path like Assets/ExampleAvatar/Materials. Subfolders are included.";
        private const string FileHelp = "Drag a file from the Project window or enter its full project path, including the extension.\n\nAssets/ExampleAvatar/Body.mat\n\nUse a name or pattern rule for wildcards.";
        private const string FolderHelp = "Drag a folder from the Project window or enter its project path.\n\nAssets/ExampleAvatar/Materials\n\nThe rule applies to all files and subfolders, including future additions. No trailing /* is needed.";

        private static string PatternHelp(ExportRule rule)
        {
            if (rule.Kind == 4) return ExtensionHelp;
            bool folder = rule.IsFolder;
            string target = folder ? "Match a folder name. This applies to every file in that folder and its subfolders." :
                "Match the file name including its extension. Use the folder field below to restrict the path.";
            string example;
            switch (rule.match)
            {
                case NameMatch.Exact:
                    example = folder ? "Enter _SOURCE to match that whole folder name." : "Enter \"Body.spp\" to match that whole file name.";
                    break;
                case NameMatch.Contains:
                    example = folder ? "Enter _SOURCE to match _SOURCE or Body_SOURCE." : "Enter \"Body\" to match \"Body.spp\" or \"MyBody.png\".";
                    break;
                case NameMatch.StartsWith:
                    example = folder ? "Enter _ to match _SOURCE and _DLC." : "Enter \"Body\" to match \"Body.mat\" and \"Body_Mask.png\".";
                    break;
                case NameMatch.EndsWith:
                    example = folder ? "Enter _SOURCE to match Body_SOURCE." : "Enter \".spp\" to match \"Body.spp\" or \"_Mask.png\" to match \"Body_Mask.png\".";
                    break;
                case NameMatch.Wildcard:
                    example = (folder ? "Enter *_SOURCE to match Body_SOURCE." : "Enter \"Body*.spp\" to match \"Body.spp\" and \"Body_01.spp\".") +
                        "\n* matches zero or more characters. ? matches exactly one. The pattern covers the whole name.";
                    break;
                case NameMatch.Regex:
                    example = (folder ? @"^_(SOURCE|DLC)$ matches _SOURCE or _DLC." : @"^Body_\d+\.spp$ matches Body_01.spp.") +
                        "\nUse .NET regex without enclosing slashes. ^ and $ anchor the start and end.";
                    break;
                default: return target;
            }
            if (rule.match != NameMatch.Wildcard && rule.match != NameMatch.Regex)
                example += "\nUse plain text. Switch to Wildcard for \"*\" or \"?\".";
            return example + "\n\n" + target;
        }

        // IMGUI label tooltips alone do not cover the editable half of a field.
        private static void FieldTooltip(string text)
        {
            if (Event.current.type != EventType.Repaint) return;
            var rect = GUILayoutUtility.GetLastRect();
            if (rect.Contains(Event.current.mousePosition)) GUI.Label(rect, new GUIContent("", text), GUIStyle.none);
        }

        private void DrawRules(PackageConfiguration config, Display display)
        {
            foreach (var rule in config.rules.ToArray()) DrawRule(config, rule, display);
            if (GUILayout.Button(new GUIContent("+ Add Rule", "Rules run top-to-bottom. The last enabled rule wins. You can reinclude an excluded file later in the rule list.")))
            {
                var menu = new GenericMenu();
                for (var i = 0; i < RuleLabels.Length; i++)
                {
                    var type = (RuleType)i;
                    menu.AddItem(new GUIContent(RuleLabels[i]), false, () => Change(() => config.rules.Add(new ExportRule { type = type })));
                }
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Force Repack", PrefabRepack.Hint), config.showRepack,
                    () => Change(() => { config.showRepack = config.forceRepack = true; }));
                menu.AddItem(new GUIContent("Remove EditorOnly", PrefabRepack.EditorOnlyHint), config.showRemoveEditorOnly,
                    () => Change(() => { config.showRemoveEditorOnly = config.removeEditorOnly = true; }));
                menu.AddItem(new GUIContent("Force Active", PrefabActivation.Hint), config.showForceActive,
                    () => Change(() => { config.showForceActive = config.forceActive = true; }));
                menu.ShowAsContext();
            }
            if (config.showRepack) DrawPrefabRule("Force Repack", PrefabRepack.Hint, config.repackTargets,
                config.forceRepack, value => config.forceRepack = value, () => config.showRepack = false);
            if (config.showRemoveEditorOnly) DrawPrefabRule("Remove EditorOnly", PrefabRepack.EditorOnlyHint, config.editorOnlyTargets,
                config.removeEditorOnly, value => config.removeEditorOnly = value, () => config.showRemoveEditorOnly = false);
            if (config.showForceActive) DrawPrefabRule("Force Active", PrefabActivation.Hint, config.activeTargets,
                config.forceActive, value => config.forceActive = value, () => config.showForceActive = false);
            DrawRewrites(config);
        }
        private void DrawRule(PackageConfiguration config, ExportRule rule, Display display)
        {
            var index = config.rules.IndexOf(rule);
            var compiled = display?.evaluation?.rules.FirstOrDefault(r => r.index == index);
            if (index > 0) GUILayout.Space(3);
            Undo.RecordObject(Settings, "Edit Rule");
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    rule.enabled = EditorGUILayout.Toggle(rule.enabled, GUILayout.Width(18));
                    rule.expanded = EditorGUI.Foldout(GUILayoutUtility.GetRect(40, 18, GUILayout.Width(40)), rule.expanded, (index + 1) + ".", true);
                    rule.type = (RuleType)EditorGUILayout.Popup((int)rule.type, RuleLabels);
                    FieldTooltip(RuleLabels[(int)rule.type] + "\n\n" + (rule.IsExplicit ? (rule.IsFolder ? FolderHelp : FileHelp) : PatternHelp(rule)));
                    if (GUILayout.Button("⋮", GUILayout.Width(24)))
                    {
                        var menu = new GenericMenu();
                        menu.AddItem(new GUIContent("Duplicate"), false, () => Change(() => config.rules.Insert(index + 1, rule.Duplicate())));
                        AddMove(menu, "Move Up", index > 0, () => Move(config.rules, index, -1));
                        AddMove(menu, "Move Down", index < config.rules.Count - 1, () => Move(config.rules, index, 1));
                        menu.AddItem(new GUIContent("Delete"), false, () => Change(() => config.rules.Remove(rule)));
                        menu.ShowAsContext();
                    }
                }
                if (rule.expanded)
                {
                    GUILayout.Space(3);
                    if (rule.IsExplicit)
                    {
                        for (var i = 0; i < rule.references.Count; i++)
                        {
                            var entry = i;
                            if (i > 0 && !Wide) GUILayout.Space(3);
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                ReferenceField(rule.references[i], rule.IsFolder);
                                if (GUILayout.Button("−", GUILayout.Width(23))) Later(() => rule.references.RemoveAt(entry));
                            }
                        }
                        if (GUILayout.Button(new GUIContent(rule.IsFolder ? "+ Folder" : "+ File", rule.IsFolder ? FolderHelp : FileHelp)))
                            Later(() => rule.references.Add(new AssetReference()));
                    }
                    else
                    {
                        bool extension = rule.Kind == 4;
                        if (!extension)
                        {
                            rule.match = (NameMatch)EditorGUILayout.EnumPopup("Match type", rule.match);
                            FieldTooltip(PatternHelp(rule));
                        }
                        var syntax = PatternHelp(rule);
                        rule.caseSensitive = EditorGUILayout.Toggle("Case Sensitive", rule.caseSensitive);
                        FieldTooltip(extension ? "Off matches both \"spp\" and \"SPP\". On requires the same capitalization as your entry." :
                            "Off treats \"Body\" and \"body\" as equal. On requires matching capitalization.");
                        for (var i = 0; i < rule.patterns.Count; i++)
                        {
                            var entry = i;
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                rule.patterns[i] = EditorGUILayout.TextField(new GUIContent(extension ? "Extension" : "Pattern", syntax), rule.patterns[i]);
                                FieldTooltip(syntax);
                                if (GUILayout.Button("−", GUILayout.Width(23))) Later(() => rule.patterns.RemoveAt(entry));
                            }
                        }
                        if (GUILayout.Button(new GUIContent(extension ? "+ Extension" : "+ Pattern", extension ?
                            "Add one extension per row, for example \"spp\" in one row and \"psd\" in another. Either can match." :
                            "Add another pattern using the same match type. A match on any row is enough."))) Later(() => rule.patterns.Add(""));
                        GUILayout.Label(new GUIContent("Restrict to folder (optional)", ScopeHelp), EditorStyles.miniLabel);
                        ReferenceField(rule.scope, true, ScopeHelp);
                    }
                    if (compiled != null)
                    {
                        GUILayout.Label((rule.enabled ? compiled.affected + " matching assets" : "Disabled") + (rule.IsFolder ? " • Recursive" : ""), EditorStyles.miniLabel);
                        foreach (var warning in compiled.warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
                    }
                }
            }
            if (EditorGUI.EndChangeCheck()) { Settings.Persist(); Dirty(); }
            var area = GUILayoutUtility.GetLastRect();
            if (rule.IsExplicit) HandleRuleDrop(area, rule);
        }
        // Stack related controls on narrow docks without changing their order.
        private readonly struct GUILayoutGroupScope : IDisposable
        {
            private readonly bool horizontal;
            public GUILayoutGroupScope(bool horizontal)
            {
                this.horizontal = horizontal;
                if (horizontal) EditorGUILayout.BeginHorizontal();
                else EditorGUILayout.BeginVertical();
            }
            public void Dispose()
            {
                if (horizontal) EditorGUILayout.EndHorizontal();
                else EditorGUILayout.EndVertical();
            }
        }

        private void ReferenceField(AssetReference reference, bool folder, string tooltip = null)
        {
            tooltip = tooltip ?? (folder ? FolderHelp : FileHelp);
            var path = reference.Resolve();
            var asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path);
            using (new GUILayoutGroupScope(Wide))
            {
                EditorGUI.BeginChangeCheck();
                var replacement = Wide
                    ? EditorGUILayout.ObjectField(asset, typeof(Object), false, GUILayout.Width(Mathf.Clamp(position.width * .3f, 185, 340)))
                    : EditorGUILayout.ObjectField(asset, typeof(Object), false);
                FieldTooltip(tooltip);
                if (EditorGUI.EndChangeCheck())
                {
                    var replacementPath = replacement == null ? "" : AssetDatabase.GetAssetPath(replacement);
                    if (replacement == null || AssetPaths.Under(replacementPath, "Assets") && AssetDatabase.IsValidFolder(replacementPath) == folder)
                    { reference.path = replacementPath; reference.guid = replacement == null ? "" : AssetDatabase.AssetPathToGUID(replacementPath); }
                    else ShowNotification(new GUIContent("Choose " + (folder ? "a folder" : "a file") + " under \"Assets\"."));
                }
                EditorGUI.BeginChangeCheck();
                var edited = EditorGUILayout.DelayedTextField(string.IsNullOrEmpty(path) ? reference.path : path);
                FieldTooltip(tooltip);
                if (EditorGUI.EndChangeCheck())
                {
                    reference.path = edited.Replace('\\', '/').TrimEnd('/');
                    reference.guid = AssetDatabase.AssetPathToGUID(reference.path);
                }
            }
        }
        private void HandleRuleDrop(Rect area, ExportRule rule)
        {
            var evt = Event.current;
            if (!area.Contains(evt.mousePosition) || (evt.type != EventType.DragUpdated && evt.type != EventType.DragPerform)) return;
            var paths = DragAndDrop.objectReferences.Select(AssetDatabase.GetAssetPath).Where(p => AssetPaths.Under(p, "Assets") && AssetDatabase.IsValidFolder(p) == rule.IsFolder).Distinct().ToArray();
            if (paths.Length == 0) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (evt.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                Later(() => { foreach (var path in paths) if (!rule.references.Any(r => r.Resolve() == path)) rule.references.Add(AssetReference.FromPath(path)); });
            }
            evt.Use();
        }
    }
}
