using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Rycia.PackageExporter
{
    internal enum ReviewDecision { Cancel, Export, ExportBatch }

    // One instance per Run. Only dependency prompts participate in this decision.
    internal sealed class ExportReviewSession
    {
        private readonly bool multiple;
        private readonly Func<string, Evaluation, bool, ReviewDecision> prompt;
        private bool skipRemaining;

        internal ExportReviewSession(int count, Func<string, Evaluation, bool, ReviewDecision> prompt = null)
        {
            multiple = count > 1;
            this.prompt = prompt ?? ryPackageExportReview.Ask;
        }

        internal bool Confirm(string filename, Evaluation evaluation)
        {
            if (skipRemaining) return true;
            var choice = prompt(filename, evaluation, multiple);
            skipRemaining = multiple && choice == ReviewDecision.ExportBatch;
            return skipRemaining || choice == ReviewDecision.Export;
        }
    }

    internal sealed class ryPackageExportReview : EditorWindow
    {
        private const int PageSize = 50;
        private string filename;
        private ResolvedAsset[] conflicts;
        private string[] warnings;
        private System.Collections.Generic.List<ObsoleteOverrides> obsolete;
        private bool multiple;
        private int tab, page;
        private Vector2 scroll;
        private ReviewDecision decision;

        internal static ReviewDecision Ask(string filename, Evaluation evaluation, bool multiple)
        {
            var window = CreateInstance<ryPackageExportReview>();
            window.titleContent = new GUIContent("Review Export Dependencies");
            window.filename = filename;
            window.multiple = multiple;
            window.conflicts = evaluation.assets.Values.Where(a => a.Conflict).OrderBy(a => a.path, StringComparer.Ordinal).ToArray();
            window.obsolete = evaluation.obsolete;
            window.warnings = evaluation.warnings.OrderBy(s => s, StringComparer.Ordinal).ToArray();
            window.tab = window.conflicts.Length == 0 ? 1 : 0;
            window.minSize = new Vector2(multiple ? 560 : 450, 350);
            var main = EditorGUIUtility.GetMainWindowPosition();
            var size = new Vector2(680, 500);
            window.position = new Rect(main.center - size / 2, size);
            window.ShowModalUtility();
            return window.decision;
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                Event.current.Use();
                Close();
                return;
            }
            using (new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins))
            {
                GUILayout.Space(8);
                GUILayout.Label(filename, new GUIStyle(EditorStyles.boldLabel) { fontSize = 14, wordWrap = true });
                EditorGUILayout.HelpBox(conflicts.Length > 0
                    ? "Some assets need files your rules exclude. Exporting now leaves those files out and may cause missing references."
                    : "The exporter could not verify every reference. Check the warnings before sharing this package.", MessageType.Warning);
                GUILayout.Space(4);
                var next = GUILayout.Toolbar(tab, new[] { "Excluded dependencies (" + conflicts.Length + ")",
                    "Inspection warnings (" + warnings.Length + ")" });
                if (ObsoleteOverrides.Button(obsolete))
                {
                    ObsoleteOverrides.Review(obsolete, () => Finish(ReviewDecision.Cancel));
                    GUIUtility.ExitGUI();
                }
                DrawDetails();
                if (next != tab) { tab = next; page = 0; scroll = Vector2.zero; }
                GUILayout.Space(6);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Export anyway", "Continue with this package and keep all exclusions."), GUILayout.Height(28)))
                        Finish(ReviewDecision.Export);
                    if (multiple && GUILayout.Button(new GUIContent("Export and skip batch warnings",
                        "Export this package and skip further dependency prompts for this batch only. Shader warnings still appear."), GUILayout.Height(28)))
                        Finish(ReviewDecision.ExportBatch);
                    if (GUILayout.Button(new GUIContent("Cancel", multiple ? "Stop this export and the remaining packages." : "Stop this export."), GUILayout.Height(28)))
                        Finish(ReviewDecision.Cancel);
                }
                GUILayout.Space(8);
            }
        }

        private void Finish(ReviewDecision result)
        {
            decision = result;
            Close();
        }

        private void DrawDetails()
        {
            int count = tab == 0 ? conflicts.Length : warnings.Length;
            int start = page * PageSize, end = Math.Min(count, start + PageSize);
            scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            if (count == 0) GUILayout.Label(tab == 0 ? "No excluded dependencies." : "No inspection warnings.", EditorStyles.centeredGreyMiniLabel);
            var heading = new GUIStyle(EditorStyles.boldLabel) { wordWrap = true };
            for (int i = start; i < end; i++)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    if (tab == 1) GUILayout.Label(warnings[i], EditorStyles.wordWrappedLabel);
                    else
                    {
                        var asset = conflicts[i];
                        GUILayout.Label(Path.GetFileName(asset.path), heading);
                        GUILayout.Label(asset.path, EditorStyles.wordWrappedMiniLabel);
                        if (asset.winner != null)
                            GUILayout.Label("Rule " + (asset.winner.index + 1) + "   " +
                                ObjectNames.NicifyVariableName(asset.winner.rule.type.ToString()), EditorStyles.wordWrappedLabel);
                        GUILayout.Label("Required by", heading);
                        foreach (var parent in asset.requiredBy.OrderBy(s => s, StringComparer.Ordinal))
                            GUILayout.Label(parent, EditorStyles.wordWrappedLabel);
                    }
                }
            }
            EditorGUILayout.EndScrollView();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Copy Full Report", "Copy all exclusions, dependency origins, and warnings, to the clipboard."), EditorStyles.miniButton))
                    EditorGUIUtility.systemCopyBuffer = filename + "\n\n" + string.Join("\n\n", conflicts.Select(c => c.Explanation).Concat(warnings));
                GUILayout.FlexibleSpace();
                if (count <= PageSize) return;
                using (new EditorGUI.DisabledScope(page == 0))
                    if (GUILayout.Button("Previous", EditorStyles.miniButton)) { page--; scroll = Vector2.zero; }
                GUILayout.Label((start + 1) + " - " + end + " of " + count, EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(end == count))
                    if (GUILayout.Button("Next", EditorStyles.miniButton)) { page++; scroll = Vector2.zero; }
            }
        }
    }
}
