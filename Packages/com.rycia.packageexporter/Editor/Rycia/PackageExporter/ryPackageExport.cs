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
        internal static string[] LastExportFiles(PackageConfiguration config)
        {
            var key = HistoryKey(config);
            var primary = EditorPrefs.GetString(key, "");
            if (string.IsNullOrEmpty(primary)) return Array.Empty<string>();
            var files = new List<string> { primary };
            var directory = Path.GetDirectoryName(primary);
            // Earlier versions did not record every output option.
            if (EditorPrefs.GetBool(key + ".paired", config.BothFormats))
                files.Add(Path.Combine(directory, PackageFilename.ImporterName(primary)));
            if (EditorPrefs.GetBool(key + ".dependencies", config.exportDependencies))
            {
                var stem = Path.Combine(directory, Path.GetFileNameWithoutExtension(primary));
                files.Add(stem + DependencyReport.TextSuffix);
                files.Add(stem + DependencyReport.RepoSuffix);
            }
            return files.ToArray();
        }

        internal static FilenamePreview ExistingBuild(PackageConfiguration config, string path)
        {
            if (!File.Exists(path) || !path.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase))
                throw new IOException("The selected build is missing. Choose an existing \".unitypackage\" file.");
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            var selected = Path.GetFileName(path);
            string name;
            try { name = PackageFilename.ResolveName(config.filename, directory, DateTime.Now, existingName: selected); }
            catch (ArgumentException) when (config.BothFormats && PackageFilename.StandardName(selected) != selected)
            {
                name = PackageFilename.ResolveName(config.filename, directory, DateTime.Now, existingName: PackageFilename.StandardName(selected));
                if (!File.Exists(Path.Combine(directory, name)))
                    throw new IOException("Select a build with its standard package present to re-export both formats.");
            }
            var stem = Path.Combine(directory, Path.GetFileNameWithoutExtension(name));
            if (!config.exportDependencies && (File.Exists(stem + DependencyReport.TextSuffix) || File.Exists(stem + DependencyReport.RepoSuffix)))
                throw new IOException("This build has companion files. Enable the dependency text file option in \"Dependency View\" or move the old companions first so the checksum won't be stale.");
            return new FilenamePreview { directory = directory, filename = name };
        }
        public static string Export(PackageConfiguration config, Evaluation evaluation, string bulkDirectory = null, bool allowWarnings = false,
            Action<string, float> progress = null, string replacePath = null, ExportReviewSession review = null, SigningAccount account = null, string registeredKey = null)
        {
            if (replacePath != null && bulkDirectory != null) throw new ArgumentException("Re-export only supports one destination.");
            if (evaluation.layout.prefabCopies.Values.Any(yaml => yaml == null))
                evaluation = RuleEvaluator.Evaluate(config, new DependencyResolver(), stageRepack: true);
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
                    "Review Materials", "Cancel", "Export Anyway") != 2)
                    throw new OperationCanceledException("Export stopped for shader review.");
            }
            var preview = replacePath == null ? PackageFilename.Resolve(config, DateTime.Now) : ExistingBuild(config, replacePath);
            if (preview.error != null) throw new InvalidOperationException(preview.error);
            if (!allowWarnings && (evaluation.Conflicts > 0 || evaluation.warnings.Count > 0) &&
                (Application.isBatchMode || !(review ?? new ExportReviewSession(1)).Confirm(preview.filename, evaluation)))
                throw new OperationCanceledException("Export cancelled during dependency review.");
            try { VerifyWritable(preview.directory); }
            catch (Exception e) when (replacePath == null)
            {
                if (SamePath(preview.directory, Application.dataPath)) throw new IOException("The \"Assets\" fallback directory is not writable: " + e.Message, e);
                var fallback = new PackageConfiguration { filename = config.filename, subrelease = config.subrelease, directory = "", embedInstaller = config.embedInstaller, alsoExportStandard = config.alsoExportStandard };
                preview = PackageFilename.Resolve(fallback, DateTime.Now);
                if (preview.error != null) throw new InvalidOperationException(preview.error);
                preview.warning = "Using \"Assets\" because the configured export directory is not writable: " + e.Message;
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
            if (replacePath == null && File.Exists(preview.FullPath)) throw new IOException("Export already exists; nothing was overwritten: " + preview.FullPath);
            DependencyReport report = null;
            var importerName = config.BothFormats ? PackageFilename.ImporterName(preview.filename) : null;
            if (importerName != null)
            {
                void CheckImporter(string directory, bool replacing)
                {
                    var path = Path.Combine(directory, importerName);
                    if (Directory.Exists(path) || (!replacing && File.Exists(path)))
                        throw new IOException("Importer destination already exists: " + path);
                }
                CheckImporter(preview.directory, replacePath != null);
                if (copyPath != null) CheckImporter(Path.GetDirectoryName(copyPath), false);
            }
            var setup = config.embedInstaller ? new DependencyReport(config, evaluation, importerName ?? preview.filename) : null;
            if (setup != null) CommissionSetup.Validate(setup);
            if (config.exportDependencies)
            {
                report = setup != null && importerName == null ? setup : new DependencyReport(config, evaluation, preview.filename);
                if (replacePath == null) report.CheckDestination(preview.directory);
                else if (report.Invalid) throw new InvalidOperationException("Check dependency names and sources in \"Dependency View\" before exporting.");
                if (copyPath != null) report.CheckDestination(Path.GetDirectoryName(copyPath));
            }
            // Finish validation, setup and checksums before publishing or replacing any files.
            var staging = Path.Combine(ExportCache, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            var temporary = Path.Combine(staging, "content.unitypackage");
            var importer = importerName == null ? null : Path.Combine(staging, importerName);
            try
            {
                progress?.Invoke("Exporting " + preview.filename, .2f);
                if (paths.Length > 0)
                {
                    AssetDatabase.ExportPackage(paths, temporary, ExportPackageOptions.Default);
                    if (!File.Exists(temporary) || new FileInfo(temporary).Length == 0) throw new IOException("Rycia's Package Exporter did not sucessfully produce a package!");
                }
                progress?.Invoke("Checking contents of " + preview.filename, .6f);
                var verified = PackageArchive.Prepare(temporary, paths, out var removed, evaluation.layout);
                if (removed > 0) Debug.LogWarning(Prefix + "Removed " + removed + " unexpected Unity archive entries; only the resolved asset set will be published.");
                progress?.Invoke("Saving " + preview.filename, .8f);
                if (setup != null)
                {
                    var wrapped = CommissionSetup.Wrap(verified, importer ?? temporary + ".setup", setup, evaluation, config, account, registeredKey);
                    if (importer == null) verified = wrapped;
                }
                report?.Write(staging, verified, importer);
                if (replacePath == null) PublishSet(verified, staging, preview.FullPath, report, importerName);
                else ReplaceSet(verified, staging, preview.FullPath, report, importerName);
                if (importer != null) Debug.Log(Prefix + "Also exported " + Path.Combine(preview.directory, importerName));
                EditorPrefs.SetString(HistoryKey(config), preview.FullPath);
                EditorPrefs.SetBool(HistoryKey(config) + ".paired", importer != null);
                EditorPrefs.SetBool(HistoryKey(config) + ".dependencies", report != null);
                Debug.Log(Prefix + Path.GetFileNameWithoutExtension(preview.filename) + " exported to \"" + preview.FullPath + "\".");
                if (copyPath != null)
                {
                    progress?.Invoke("Copying " + preview.filename, .9f);
                    try { PublishSet(preview.FullPath, staging, copyPath, report, importerName); Debug.Log(Prefix + "Copied identical package to \"" + copyPath + "\"."); }
                    catch (Exception e) { throw new IOException("Original export succeeded at " + preview.FullPath + ", but the bulk copy failed: " + e.Message, e); }
                }
                return preview.FullPath;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
                if (File.Exists(temporary + ".verified")) File.Delete(temporary + ".verified");
                File.Delete(temporary + ".setup");
                if (importer != null) File.Delete(importer);
                if (report != null)
                {
                    File.Delete(Path.Combine(staging, report.GuideName));
                    File.Delete(Path.Combine(staging, report.RepositoriesName));
                }
                if (Directory.Exists(staging)) Directory.Delete(staging);
            }
        }
        private static IEnumerable<string> Companions(DependencyReport report, string importerName)
        {
            if (report != null)
            {
                yield return report.GuideName;
                yield return report.RepositoriesName;
            }
            if (importerName != null) yield return importerName;
        }

        internal static void ReplaceSet(string archive, string staging, string destination, DependencyReport report, string importerName = null)
        {
            // Each replacement is atomic on its destination volume. Keep the previous
            // companions until the archive itself has been replaced successfully.
            var directory = Path.GetDirectoryName(destination);
            var changes = new Stack<(string path, string backup)>();
            void Replace(string source, string path, bool required)
            {
                var temp = Path.Combine(PublicationScratch(directory), ".rycia-rebuild-" + Guid.NewGuid().ToString("N"));
                try
                {
                    File.Copy(source, temp);
                    if (!required && !File.Exists(path))
                    {
                        File.Move(temp, path);
                        changes.Push((path, null));
                    }
                    else
                    {
                        var backup = temp + ".bak";
                        File.Replace(temp, path, backup);
                        changes.Push((path, backup));
                    }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            try
            {
                foreach (var name in Companions(report, importerName))
                    Replace(Path.Combine(staging, name), Path.Combine(directory, name), false);
                Replace(archive, destination, true);
            }
            catch
            {
                foreach (var change in changes)
                {
                    try
                    {
                        if (change.backup == null) File.Delete(change.path);
                        else File.Replace(change.backup, change.path, null);
                    }
                    catch (Exception e) { Debug.LogError(Prefix + "Could not restore \"" + change.path + "\". Backup: \"" + change.backup + "\". " + e.Message); }
                }
                throw;
            }
            foreach (var change in changes)
                if (change.backup != null)
                    try { File.Delete(change.backup); }
                    catch (Exception e) { Debug.LogWarning(Prefix + "Previous build backup retained at " + change.backup + ". " + e.Message); }
        }

        private static void PublishSet(string archive, string staging, string destination, DependencyReport report, string importerName)
        {
            // Generate once. Both destinations receive the same text, timestamp and repository list.
            // Publish the archive last and roll back only companions created by this call on failure.
            var directory = Path.GetDirectoryName(destination);
            var created = new List<string>();
            try
            {
                foreach (var name in Companions(report, importerName))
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
                    catch (Exception e) { Debug.LogWarning(Prefix + "Could not remove incomplete export file \"" + path + "\". " + e.Message); }
                }
                throw;
            }
        }

        private static void Publish(string source, string destination)
        {
            var temporary = Path.Combine(PublicationScratch(Path.GetDirectoryName(destination)), ".rycia-export-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(source, temporary, false);
                File.Move(temporary, destination); // Atomic on the destination volume; fails if destination exists.
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        private static string ExportCache => Path.Combine(Path.GetDirectoryName(Application.dataPath),
            "Library", "RyciaPackageExporter", "Exports");

        // Opening a saved window and selecting the menu can happen in the same frame.
        internal static void ScheduleCleanup()
        {
            EditorApplication.delayCall -= CleanupStaging;
            EditorApplication.delayCall += CleanupStaging;
        }

        internal static void CleanupStaging()
        {
            if (running) return;
            var cleaned = new List<string>();
            TryCleanup(() => SweepLegacyRepackFolders(cleaned));
            var library = new DirectoryInfo(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library"));
            var cache = new DirectoryInfo(Path.Combine(library.FullName, "RyciaPackageExporter"));
            TryCleanup(() =>
            {
                if (!LocalFolder(library) || !LocalFolder(cache)) return;
                TryCleanup(() => Sweep(new DirectoryInfo(ExportCache), false, cleaned));
                TryCleanup(() => Sweep(new DirectoryInfo(Path.Combine(cache.FullName, "Prefabs")), true, cleaned));
            });
            if (cleaned.Count > 0)
                Debug.Log(Prefix + "Cleaned up " + cleaned.Count + (cleaned.Count == 1 ? " temporary item." : " temporary items.") +
                    "\n" + string.Join("\n", cleaned));
        }

        private static void SweepLegacyRepackFolders(List<string> cleaned)
        {
            // Old releases created one folder directly under Assets per prefab.
            var assets = new DirectoryInfo(Application.dataPath);
            if (!LocalFolder(assets)) return;
            foreach (var folder in assets.GetDirectories("__RyciaRepack_*"))
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(folder.Name, @"\A__RyciaRepack_[0-9a-f]{32}\z")) continue;
                TryCleanup(() =>
                {
                    if (!LocalFolder(folder)) return;
                    var meta = new FileInfo(folder.FullName + ".meta");
                    if (meta.Exists && (meta.Attributes & FileAttributes.ReparsePoint) != 0) return;
                    var entries = folder.GetFileSystemInfos();
                    if (entries.Length > 2 || entries.Any(e => (e.Attributes &
                        (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)) return;
                    string prefab = null;
                    foreach (var entry in entries)
                    {
                        var name = entry.Name;
                        if (name.EndsWith(".meta", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 5);
                        if (!name.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                            (prefab != null && prefab != name)) return;
                        prefab = name;
                    }
                    var path = "Assets/" + folder.Name;
                    if (AssetDatabase.MoveAssetToTrash(path))
                        cleaned.Add("Moved to trash: " + path);
                    else
                        Debug.LogWarning(Prefix + "Could not move old staging folder to trash. Will retry on open: " + path);
                });
            }
        }

        private static bool LocalFolder(DirectoryInfo folder) =>
            folder.Exists && (folder.Attributes & FileAttributes.ReparsePoint) == 0;

        private static void TryCleanup(Action action)
        {
            try { action(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)
            {
                Debug.LogWarning(Prefix + "Could not clean up an export file. Will retry next time the exporter opens. " + e.Message);
            }
        }

        private static void Sweep(DirectoryInfo folder, bool prefabs, List<string> cleaned)
        {
            if (!LocalFolder(folder)) return;
            // Only these two flat publication patterns are disposable. A .bak may
            // be the only remaining copy of the user's previous build after a crash.
            if (!prefabs)
                foreach (var file in folder.GetFiles(".rycia-*"))
                    if (System.Text.RegularExpressions.Regex.IsMatch(file.Name,
                        @"\A\.rycia-(?:export-[0-9a-f]{32}\.tmp|rebuild-[0-9a-f]{32})\z"))
                        TryCleanup(() => DeleteScratch(file, cleaned));

            foreach (var job in folder.GetDirectories())
            {
                if (!Guid.TryParseExact(job.Name, "N", out _)) continue;
                TryCleanup(() =>
                {
                    if (!LocalFolder(job)) return;
                    foreach (var file in job.GetFiles())
                    {
                        var name = file.Name;
                        if (prefabs ? name.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) :
                            name == "content.unitypackage" || name == "content.unitypackage.verified" ||
                            name == "content.unitypackage.setup" ||
                            name.EndsWith(DependencyReport.TextSuffix, StringComparison.Ordinal) ||
                            name.EndsWith(DependencyReport.RepoSuffix, StringComparison.Ordinal))
                            TryCleanup(() => DeleteScratch(file, cleaned));
                    }
                    if (!job.EnumerateFileSystemInfos().Any()) DeleteScratch(job, cleaned);
                });
            }
        }

        private static void DeleteScratch(FileSystemInfo item, List<string> cleaned)
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) return;
            var path = Path.GetRelativePath(Path.GetDirectoryName(Application.dataPath), item.FullName).Replace('\\', '/');
            item.Delete();
            cleaned.Add("Deleted: " + path + (item is DirectoryInfo ? "/" : ""));
        }

        private static bool InAssets(string directory)
        {
            var root = Path.GetFullPath(Application.dataPath).TrimEnd(Path.DirectorySeparatorChar);
            var path = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
            return path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static string PublicationScratch(string directory)
        {
            // External exports can be on another drive. Keep their atomic rename and
            // rollback files on that drive. Never stage files in this project's Assets.
            if (!InAssets(directory)) return directory;
            return Directory.CreateDirectory(ExportCache).FullName;
        }

        private static void VerifyWritable(string directory)
        {
            // Do not create a throwaway asset just to check permissions. For Assets,
            // the final move or replace checks destination permissions.
            if (InAssets(directory))
            {
                if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
                return;
            }
            var probe = Path.Combine(directory, ".rycia-write-check-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
        }
        internal static bool SamePath(string left, string right)
        {
            return string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar),
                Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        private static bool running;
        public static async System.Threading.Tasks.Task Run(IEnumerable<PackageConfiguration> configurations, DependencyResolver resolver, string bulkDirectory = null, string replacePath = null)
        {
            if (running) { Debug.LogWarning(Prefix + "An export is already in progress."); return; }
            int succeeded = 0, failed = 0;
            var list = configurations.ToArray();
            var review = new ExportReviewSession(list.Length);
            if (replacePath != null && list.Length != 1) throw new ArgumentException("Choose one package to re-export.");
            running = true;
            try
            {
                // Rebuild immediately before export, rather than trusting an older tree preview.
                resolver.Invalidate();
                foreach (var config in list)
                {
                    var name = config.filename;
                    bool checkingKey = false;
                    try
                    {
                        name = Path.GetFileName(replacePath) ?? PackageFilename.Resolve(config, DateTime.Now).filename ?? name;
                        SigningAccount account = null;
                        if (config.embedInstaller && config.signInstaller && !string.IsNullOrEmpty(config.signingAccount))
                        {
                            if (!Application.isBatchMode) EditorUtility.DisplayProgressBar("Rycia's Package Exporter", "Verifying the active VRChat SDK session…", 0);
                            account = await SigningAccount.Verify(config.signingAccount);
                            if (!config.embedInstaller || !config.signInstaller || config.signingAccount != account.Id)
                                throw new IOException("Signing settings changed during account verification. Export again.");
                            resolver.Invalidate();
                        }
                        string registeredKey = null;
                        if (config.embedInstaller && config.signInstaller && !config.selfSigned)
                        {
                            checkingKey = true;
                            registeredKey = PackageSigning.Fingerprint(config.signingAccount);
                            if (registeredKey == null) throw new IOException("Rycia Signed requires a registered key. Open Installation > Link Discord to get started.");
                            if (!Application.isBatchMode) EditorUtility.DisplayProgressBar("Rycia's Package Exporter", "Checking signing key registration…", 0);
                            await RyciaPackageSigningPolicy.CheckRegistration(registeredKey);
                            checkingKey = false;
                            if (!config.embedInstaller || !config.signInstaller || config.selfSigned ||
                                registeredKey != PackageSigning.Fingerprint(config.signingAccount))
                                throw new IOException("Signing settings changed during verification. Export again.");
                        }
                        var evaluation = RuleEvaluator.Evaluate(config, resolver, stageRepack: true);
                        EditorUtility.ClearProgressBar();
                        var index = succeeded + failed;
                        Export(config, evaluation, bulkDirectory, replacePath: replacePath, review: review, account: account, registeredKey: registeredKey, progress: (message, fraction) =>
                        {
                            if (!Application.isBatchMode)
                                EditorUtility.DisplayProgressBar("Rycia's Package Exporter • " + (index + 1) + " of " + list.Length,
                                    message, (index + fraction) / list.Length);
                        });
                        succeeded++;
                    }
                    catch (OperationCanceledException e) when (!checkingKey) { failed++; Debug.LogWarning(Prefix + config.filename + ": " + e.Message); break; }
                    catch (Exception e)
                    {
                        failed++;
                        EditorUtility.ClearProgressBar();
                        Debug.LogError(Prefix + "\"" + name + "\": " + e);
                        if (!Application.isBatchMode)
                            EditorUtility.DisplayDialog("Package export failed", "\"" + name +
                                "\" failed to export.\n\n" + (checkingKey ? e.Message : "Please check the Console for more information."), "OK");
                    }
                }
            }
            finally { running = false; EditorUtility.ClearProgressBar(); AssetDatabase.Refresh(); }
            Debug.Log(Prefix + "Export summary: " + succeeded + " succeeded, " + failed + " failed or cancelled, " + (list.Length - succeeded - failed) + " skipped.");
        }
    }
}
