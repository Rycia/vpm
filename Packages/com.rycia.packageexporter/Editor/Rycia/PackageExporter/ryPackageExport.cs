using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Rycia.PackageExporter
{
    internal static class PackageExport
    {
        public const string Prefix = "[Rycia's Package Exporter] ";
        internal static string HistoryKey(PackageConfiguration config)
        {
            return "Rycia.PackageExporter.Last." + Application.dataPath + "." + config.id;
        }
        public static string Export(PackageConfiguration config, Evaluation evaluation, string bulkDirectory = null, bool allowWarnings = false,
            Action<string, float> progress = null)
        {
            if (evaluation.layout.errors.Count > 0) throw new InvalidOperationException(evaluation.layout.errors[0]);
            if (evaluation.Invalid) throw new InvalidOperationException("Fix invalid rules and missing rule references before exporting.");
            var paths = evaluation.ExportPaths;
            if (paths.Length == 0 && evaluation.layout.empty.Count == 0) throw new InvalidOperationException("This configuration contains no exportable assets.");
            if (paths.Any(p => !File.Exists(DependencyResolver.PhysicalPath(p)))) throw new InvalidOperationException("Assets changed during validation. Refresh and try again.");
            // Recheck the output list independently of the preview and before creating any archive.
            var guard = new ShaderGuard(evaluation.rules);
            foreach (var path in paths.Concat(evaluation.layout.empty))
                if (!guard.Visible(path, out _)) throw new InvalidOperationException("Protected shader output blocked. Refresh the package and review " + path);
            var shaders = evaluation.shaders;
            if (shaders.Risk || shaders.hidden.Count > 0)
            {
                var message = shaders.Summary + "\n\n" + string.Join("\n", shaders.includedCaches.Concat(shaders.locked).Take(6));
                if (shaders.hidden.Count > 0)
                    message += "\n\n" + shaders.hidden.Count + " protected dependencies will be omitted. Materials can lose their shader on import.";
                // Neither Enter nor Escape should accept redistribution risk.
                if (Application.isBatchMode || EditorUtility.DisplayDialogComplex("Review locked shaders before exporting", message,
                    "Review materials", "Cancel", "Export anyway") != 2)
                    throw new OperationCanceledException("Export stopped for shader review.");
            }
            if (evaluation.Conflicts > 0 || evaluation.warnings.Count > 0)
            {
                var message = evaluation.Conflicts + " excluded dependencies and " + evaluation.warnings.Count + " inspection warnings.\n\n" +
                    string.Join("\n", evaluation.assets.Values.Where(a => a.Conflict).Take(8).Select(a => a.Explanation)) + "\n" +
                    string.Join("\n", evaluation.warnings.Take(8)) + "\n\nThe exclusions will stay in effect. Review the Tree View or export anyway.";
                if (!allowWarnings && (Application.isBatchMode || !EditorUtility.DisplayDialog("Review export dependencies", message, "Export anyway", "Review")))
                    throw new OperationCanceledException("Export stopped for dependency review.");
            }
            var preview = PackageFilename.Resolve(config, DateTime.Now);
            if (preview.error != null) throw new InvalidOperationException(preview.error);
            try { VerifyWritable(preview.directory); }
            catch (Exception e)
            {
                if (SamePath(preview.directory, Application.dataPath)) throw new IOException("The Assets fallback directory is not writable: " + e.Message, e);
                var fallback = new PackageConfiguration { filename = config.filename, directory = "" };
                preview = PackageFilename.Resolve(fallback, DateTime.Now);
                if (preview.error != null) throw new InvalidOperationException(preview.error);
                preview.warning = "Using Assets because the configured export directory is not writable: " + e.Message;
                VerifyWritable(preview.directory);
            }
            if (preview.warning != null) Debug.LogWarning(Prefix + preview.warning);
            string copyPath = null;
            if (!string.IsNullOrWhiteSpace(bulkDirectory))
            {
                if (!Directory.Exists(bulkDirectory)) throw new DirectoryNotFoundException("Bulk destination is unavailable: " + bulkDirectory);
                copyPath = Path.GetFullPath(Path.Combine(bulkDirectory, preview.filename));
                if (SamePath(copyPath, preview.FullPath)) copyPath = null;
                else if (File.Exists(copyPath)) throw new IOException("Bulk destination already exists; nothing was overwritten: " + copyPath);
            }
            if (File.Exists(preview.FullPath)) throw new IOException("Export already exists; nothing was overwritten: " + preview.FullPath);
            DependencyReport report = null;
            var setup = config.embedInstaller ? new DependencyReport(config, evaluation, preview.filename) : null;
            if (setup != null) CommissionSetup.Validate(setup);
            if (config.exportDependencies)
            {
                report = setup ?? new DependencyReport(config, evaluation, preview.filename);
                report.CheckDestination(preview.directory);
                if (copyPath != null) report.CheckDestination(Path.GetDirectoryName(copyPath));
            }
            // Export into a unique staging directory outside Assets. Move/Copy never overwrite, even if a collision appears after preflight.
            var staging = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "RyciaPackageExporter", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            var temporary = Path.Combine(staging, preview.filename);
            try
            {
                progress?.Invoke("Exporting " + preview.filename, .2f);
                if (paths.Length > 0)
                {
                    AssetDatabase.ExportPackage(paths, temporary, ExportPackageOptions.Default);
                    if (!File.Exists(temporary) || new FileInfo(temporary).Length == 0) throw new IOException("Unity did not produce a package.");
                }
                progress?.Invoke("Checking contents of " + preview.filename, .6f);
                var verified = PackageArchive.Prepare(temporary, paths, out var removed, evaluation.layout);
                if (removed > 0) Debug.LogWarning(Prefix + "Removed " + removed + " unexpected Unity archive entries; only the resolved asset set will be published.");
                progress?.Invoke("Saving " + preview.filename, .8f);
                if (setup != null) verified = CommissionSetup.Wrap(verified, temporary + ".setup", setup, evaluation);
                report?.Write(staging, verified);
                PublishSet(verified, staging, preview.FullPath, report);
                EditorPrefs.SetString(HistoryKey(config), preview.FullPath);
                Debug.Log(Prefix + Path.GetFileNameWithoutExtension(preview.filename) + " exported to \"" + preview.FullPath + "\".");
                if (copyPath != null)
                {
                    progress?.Invoke("Copying " + preview.filename, .9f);
                    try { PublishSet(preview.FullPath, staging, copyPath, report); Debug.Log(Prefix + "Copied identical package to \"" + copyPath + "\"."); }
                    catch (Exception e) { throw new IOException("Original export succeeded at " + preview.FullPath + ", but the bulk copy failed: " + e.Message, e); }
                }
                return preview.FullPath;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
                if (File.Exists(temporary + ".verified")) File.Delete(temporary + ".verified");
                File.Delete(temporary + ".setup");
                if (report != null)
                {
                    File.Delete(Path.Combine(staging, report.GuideName));
                    File.Delete(Path.Combine(staging, report.RepositoriesName));
                }
                if (Directory.Exists(staging)) Directory.Delete(staging);
            }
        }
        private static void PublishSet(string archive, string staging, string destination, DependencyReport report)
        {
            if (report == null) { Publish(archive, destination); return; }
            // Generate once. Both destinations receive the same text, timestamp and repository list.
            // Publish the archive last and roll back only companions created by this call on failure.
            var directory = Path.GetDirectoryName(destination);
            var created = new List<string>();
            try
            {
                foreach (var name in new[] { report.GuideName, report.RepositoriesName })
                {
                    var output = Path.Combine(directory, name);
                    Publish(Path.Combine(staging, name), output);
                    created.Add(output);
                }
                Publish(archive, destination);
            }
            catch
            {
                foreach (var path in created)
                {
                    try { File.Delete(path); }
                    catch (Exception e) { Debug.LogWarning(Prefix + "Could not remove incomplete export file " + path + ". " + e.Message); }
                }
                throw;
            }
        }

        private static void Publish(string source, string destination)
        {
            var temporary = Path.Combine(Path.GetDirectoryName(destination), ".rycia-export-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(source, temporary, false);
                File.Move(temporary, destination); // Atomic on the destination volume; fails if destination exists.
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        private static void VerifyWritable(string directory)
        {
            var probe = Path.Combine(directory, ".rycia-write-check-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
        }
        internal static bool SamePath(string left, string right)
        {
            return string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar),
                Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        public static void Run(IEnumerable<PackageConfiguration> configurations, DependencyResolver resolver, string bulkDirectory = null)
        {
            int succeeded = 0, failed = 0;
            var list = configurations.ToArray();
            try
            {
                // Rebuild immediately before export, rather than trusting an older tree preview.
                resolver.Invalidate();
                foreach (var config in list)
                {
                    try
                    {
                        var evaluation = RuleEvaluator.Evaluate(config, resolver);
                        EditorUtility.ClearProgressBar();
                        var index = succeeded + failed;
                        Export(config, evaluation, bulkDirectory, progress: (message, fraction) =>
                        {
                            if (!Application.isBatchMode)
                                EditorUtility.DisplayProgressBar("Rycia's Package Exporter • " + (index + 1) + " of " + list.Length,
                                    message, (index + fraction) / list.Length);
                        });
                        succeeded++;
                    }
                    catch (OperationCanceledException e) { failed++; Debug.LogWarning(Prefix + config.filename + ": " + e.Message); break; }
                    catch (Exception e) { failed++; Debug.LogError(Prefix + config.filename + ": " + e.Message); }
                }
            }
            finally { EditorUtility.ClearProgressBar(); AssetDatabase.Refresh(); }
            Debug.Log(Prefix + "Export summary: " + succeeded + " succeeded, " + failed + " failed or cancelled, " + (list.Length - succeeded - failed) + " skipped.");
        }
    }
}
