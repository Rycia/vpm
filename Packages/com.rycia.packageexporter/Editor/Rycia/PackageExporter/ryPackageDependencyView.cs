using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Rycia.PackageExporter
{
    public sealed partial class ryPackageExporter
    {
        private static readonly string[] LinkOptions = { "Automatic", "VPM listing", "Website / store", "No link" };
        private static readonly string[] ManualRequirements = { "Required", "Optional" };
        private static readonly string[] ManualSources = { "Website / store / instructions", "VPM listing" };

        private void DrawDependencyView(PackageConfiguration config, Display display)
        {
            using (new GUILayoutGroupScope(!Compact))
            {
                bool save = EditorGUILayout.ToggleLeft(new GUIContent("Save Dependencies.txt",
                    "Save the dependency list, repositories, export time and SHA-256 next to the package."), config.exportDependencies, EditorStyles.boldLabel);
                if (save != config.exportDependencies) Change(() => config.exportDependencies = save, false);
                var method = !config.embedInstaller ? "Off" : config.signInstaller ? (config.selfSigned ? "Self Signed" : "Rycia Signed") : "Unsigned";
                if (GUILayout.Button(new GUIContent("Installation   •   " + method, "Open installation and signing settings."), EditorStyles.miniButton, GUILayout.MaxWidth(214)))
                    Change(() => config.view = 3, false);
            }
            var embed = config.embedInstaller;
            if (display?.evaluation == null) return;
            var filename = display.preview?.error == null ? display.preview?.filename : null;
            if (display.report == null || display.reportName != filename)
            {
                display.reportName = filename;
                display.report = new DependencyReport(config, display.evaluation, filename ?? "Preview.unitypackage");
            }
            var report = display.report;
            if (embed)
            {
                EditorGUILayout.LabelField("Recipients review missing packages before download. Paid packages may require sign-in.", EditorStyles.wordWrappedMiniLabel);
                foreach (var issue in CommissionSetup.Problems(report)) EditorGUILayout.HelpBox(issue, MessageType.Warning);
            }
            if (config.exportDependencies && filename != null)
                EditorGUILayout.LabelField(report.GuideName + "\n" + report.RepositoriesName, EditorStyles.wordWrappedMiniLabel);
            if (report.hasPoiyomiPro)
            {
                var label = new GUIContent("Offer Poiyomi Toon in place of Pro",
                    "Offer the ability to use Poiyomi Toon in place of Poiyomi Pro. Disable this if materials in your package rely on effects only available to Poiyomi Pro.");
                bool offer = EditorGUILayout.ToggleLeft(label, report.offerToon);
                if (offer != report.offerToon)
                    Change(() => { config.poiyomiProOnly = !offer; display.report = null; }, false);
            }
            var omitted = report.rows.Count(r => r.used && !r.selected);
            if (omitted > 0) EditorGUILayout.HelpBox(omitted + " detected package(s) omitted from the guide. Assets or other packages may still require them.", MessageType.Warning);
            if (report.Invalid) EditorGUILayout.HelpBox("Check the highlighted dependencies. Each enabled manual entry needs a name, and VPM listings need a public HTTPS URL.", MessageType.Error);
            SectionBreak();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                display.dependencyFilter = EditorGUILayout.TextField(display.dependencyFilter, EditorStyles.toolbarSearchField);
                if (GUILayout.Button("Clear", EditorStyles.toolbarButton, GUILayout.Width(46))) display.dependencyFilter = "";
                using (new EditorGUI.DisabledScope(config.dependencyOverrides.Count == 0))
                    if (GUILayout.Button(new GUIContent("Reset overrides", "Restore automatic selections and links for this configuration. Undo is available."), EditorStyles.toolbarButton, GUILayout.Width(108)))
                        Change(() => { config.dependencyOverrides.Clear(); display.report = null; }, false);
            }
            EditorGUILayout.LabelField(embed ? "Expand a package to edit its source. Checked optional packages appear in the installer." :
                "Tick packages to list them in the guide. Expand a row to inspect or change its source.", EditorStyles.wordWrappedMiniLabel);
            DrawPackageGroup(config, display, report, true);
            DrawPackageGroup(config, display, report, false);
            GUILayout.Space(4);
            DrawManualDependencies(config, display);
            GUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                display.previewGuide = EditorGUILayout.Foldout(display.previewGuide, Compact ? "Guide preview" : "Guide preview   •   " + report.listings.Length + " VPM listings", true);
                using (new EditorGUI.DisabledScope(report.Invalid))
                    if (GUILayout.Button("Copy Guide", GUILayout.Width(90))) EditorGUIUtility.systemCopyBuffer = report.Guide(DateTimeOffset.Now);
            }
            if (display.previewGuide)
            {
                var content = report.Guide(DateTimeOffset.Now);
                display.guideScroll = EditorGUILayout.BeginScrollView(display.guideScroll, GUILayout.Height(245));
                var style = EditorStyles.wordWrappedLabel;
                var height = style.CalcHeight(new GUIContent(content), Mathf.Max(160, position.width - 70));
                EditorGUILayout.SelectableLabel(content, style, GUILayout.Height(height + 20));
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawManualDependencies(PackageConfiguration config, Display display)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Manual Dependencies", EditorStyles.boldLabel);
                foreach (var item in config.manualDependencies.ToArray())
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        EditorGUI.BeginChangeCheck();
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            item.enabled = GUILayout.Toggle(item.enabled, new GUIContent("", "Include this entry in the guide. Untick to keep it for later."), GUILayout.Width(18));
                            var title = string.IsNullOrWhiteSpace(item.name) ? "New Dependency" : item.name;
                            var area = GUILayoutUtility.GetRect(60f, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                            item.expanded = EditorGUI.Foldout(area, item.expanded, title, true);
                            item.optional = EditorGUILayout.Popup(item.optional ? 1 : 0, ManualRequirements, GUILayout.Width(90)) == 1;
                            if (GUILayout.Button(new GUIContent("Remove", "Remove this entry from the guide. Undo is available."), EditorStyles.miniButton, GUILayout.Width(61)))
                                Change(() => { config.manualDependencies.Remove(item); display.report = null; }, false);
                        }
                        if (item.expanded)
                        {
                            item.name = EditorGUILayout.TextField(new GUIContent("Name", "Enter the dependency name, for example FinalIK or FinalIK Stub."), item.name);
                            item.author = EditorGUILayout.TextField(new GUIContent("Author", "Enter the publisher or creator. Leave blank to omit."), item.author);
                            item.version = EditorGUILayout.TextField(new GUIContent("Version", "Enter the minimum required version, for example 2.2 or 1.0.0-beta.1. Leave blank if unknown."), item.version);
                            item.vpmListing = EditorGUILayout.Popup("Source type", item.vpmListing ? 1 : 0, ManualSources) == 1;
                            if (item.vpmListing)
                            {
                                const string idHint = "For automatic setup, enter the exact name from package.json, e.g. \"com.vrcfury.vrcfury\". Leave blank for manual installation.";
                                item.packageId = EditorGUILayout.TextField(new GUIContent("VPM Package ID", idHint), item.packageId);
                                FieldTooltip(idHint);
                            }
                            var hint = item.vpmListing
                                ? "Enter a public HTTPS repository listing, such as \"https://example.org/index.json\". This listing also goes into the ALCOM file."
                                : "Enter a public store link or a short instruction, such as Install from the Unity Asset Store. This appears only in the text guide.";
                            item.source = EditorGUILayout.TextField(new GUIContent(item.vpmListing ? "VPM Listing URL" : "Source", hint), item.source);
                            FieldTooltip(hint);
                        }
                        if (EditorGUI.EndChangeCheck())
                        {
                            // DrawPackage records the settings object for Undo before drawing this tab.
                            display.report = null;
                            Settings.Persist();
                            Repaint();
                        }
                        if (item.enabled && string.IsNullOrWhiteSpace(item.name))
                            EditorGUILayout.HelpBox("Enter a dependency name or remove this entry.", MessageType.Warning);
                        if (item.enabled && item.vpmListing && PackageSources.PublicUrl(item.source) == null)
                            EditorGUILayout.HelpBox("Use a public HTTPS listing URL without credentials, a query or a fragment.", MessageType.Warning);
                    }
                }
                if (GUILayout.Button(new GUIContent("+ Add manual dependency", "List a dependency outside Packages, such as Final IK. Required VPM entries with an ID can also be installed by embedded setup.")))
                    Change(() => { config.manualDependencies.Add(new ManualDependency()); display.report = null; }, false);
            }
        }

        private void DrawPackageGroup(PackageConfiguration config, Display display, DependencyReport report, bool used)
        {
            var rows = report.rows.Where(r => r.used == used).ToList();
            var filter = display.dependencyFilter.Trim();
            bool expanded = used ? !config.collapseUsed : config.expandUnused;
            var label = (used ? "Used packages" : Compact ? "Unused packages" : "Unused packages  •  Optional") +
                "   (" + rows.Count(r => r.selected) + " of " + rows.Count + ")";
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var header = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                var open = EditorGUI.BeginFoldoutHeaderGroup(header, expanded || filter.Length > 0, label);
                EditorGUI.EndFoldoutHeaderGroup();
                if (filter.Length == 0 && open != expanded)
                    Change(() => { if (used) config.collapseUsed = !open; else config.expandUnused = open; }, false);
                if (!open) return;
                if (!used) EditorGUILayout.LabelField("No exported assets or required packages reference these installed packages. Tick one to offer it as an optional install.", EditorStyles.wordWrappedMiniLabel);
                int shown = 0;
                foreach (var row in rows)
                {
                    var p = row.package;
                    if (filter.Length > 0 && (p.name + " " + p.id + " " + p.author + " " + row.requiredBy).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    shown++;
                    DrawDependencyRow(config, display, row);
                }
                if (shown == 0) GUILayout.Label(filter.Length == 0 ? "No packages in this section." : "No matching packages.", EditorStyles.miniLabel);
            }
        }

        private void DrawDependencyRow(PackageConfiguration config, Display display, DependencyRow row)
        {
            var p = row.package;
            var open = display.openPackages.Contains(p.id);
            using (new EditorGUILayout.HorizontalScope())
            {
                var value = GUILayout.Toggle(row.selected, new GUIContent("", "Include this package in the dependency guide. Asset selection stays unchanged."), GUILayout.Width(18));
                if (value != row.selected)
                    EditDependency(config, display, row, o => o.choice = !value ? DependencyChoice.Omit :
                        row.used ? DependencyChoice.Auto : DependencyChoice.Include);
                var label = new GUIContent(p.name + "   " + p.version + (row.indirect ? "   •   indirect" : "") +
                    (row.prerelease ? "   •   prerelease" : "") + (row.used && !row.required ? "   •   optional" : ""),
                    (row.requiredBy == null ? "" : row.requiredBy + "\n\n") + p.id + "\n" + p.author + "\n" + (row.url ?? row.method));
                var area = GUILayoutUtility.GetRect(80f, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                if (EditorGUI.Foldout(area, open, label, true) != open)
                {
                    if (open) display.openPackages.Remove(p.id); else display.openPackages.Add(p.id);
                }
                if (row.invalid && row.selected) GUILayout.Label("Check link", EditorStyles.boldLabel, GUILayout.Width(78));
                if (row.edit != null && GUILayout.Button(new GUIContent("Reset", "Restore automatic selection and source for this package."), EditorStyles.miniButton, GUILayout.Width(48)))
                    Change(() => { config.dependencyOverrides.Remove(row.edit); display.report = null; }, false);
            }
            if (!open) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label(p.id + "   •   " + p.author, EditorStyles.wordWrappedLabel);
                if (row.used)
                {
                    var optional = EditorGUILayout.ToggleLeft(new GUIContent("Optional", "Offer this package during setup. Recipients can untick it unless another installed package needs it."), !row.required);
                    if (optional == row.required) EditDependency(config, display, row, o =>
                    {
                        o.optional = optional;
                        if (!optional && o.choice == DependencyChoice.Include) o.choice = DependencyChoice.Auto;
                    });
                    if (row.requiredBy != null) EditorGUILayout.LabelField(row.requiredBy, EditorStyles.wordWrappedMiniLabel);
                    var sources = display.evaluation.assets.Values.Where(a => a.external && a.path.StartsWith("Packages/" + p.id + "/", StringComparison.Ordinal))
                        .SelectMany(a => a.requiredBy).Distinct().OrderBy(s => s).ToArray();
                    if (sources.Length > 0) EditorGUILayout.LabelField("Referenced by " + string.Join(", ", sources.Take(3)) +
                        (sources.Length > 3 ? " and " + (sources.Length - 3) + " more" : ""), EditorStyles.wordWrappedMiniLabel);
                }
                var link = row.edit?.link ?? DependencyLink.Auto;
                var next = (DependencyLink)EditorGUILayout.Popup("Distribution source", (int)link, LinkOptions);
                if (next != link)
                    EditDependency(config, display, row, o => { o.link = next; o.url = ""; });
                else if (link == DependencyLink.Website || link == DependencyLink.VpmListing)
                {
                    string url = EditorGUILayout.DelayedTextField(new GUIContent("Public HTTPS URL",
                        "Use a public listing URL for ALCOM or a store page for the guide only. Never enter keys, private or signed URLs."), row.edit.url);
                    if (url != row.edit.url)
                    {
                        var safe = PackageSources.PublicUrl(url);
                        if (safe != null || string.IsNullOrWhiteSpace(url))
                            EditDependency(config, display, row, o => o.url = safe ?? "");
                        else ShowNotification(new GUIContent("Use public HTTPS without credentials, query or fragment."));
                    }
                    if (row.invalid) EditorGUILayout.HelpBox("Enter a public HTTPS URL or choose \"Automatic\".", MessageType.Warning);
                }
                else EditorGUILayout.LabelField(row.method + (row.url == null ? "" : "   " + row.url), EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void EditDependency(PackageConfiguration config, Display display, DependencyRow row, Action<DependencyOverride> update)
        {
            Change(() =>
            {
                var edit = config.dependencyOverrides.FirstOrDefault(o => o.id == row.package.id);
                if (edit == null)
                {
                    edit = new DependencyOverride { id = row.package.id };
                    config.dependencyOverrides.Add(edit);
                }
                update(edit);
                if (edit.choice == DependencyChoice.Auto && edit.link == DependencyLink.Auto && !edit.optional) config.dependencyOverrides.Remove(edit);
                display.report = null;
            }, false);
        }
    }
}
