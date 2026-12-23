using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;

namespace Rycia.PackageExporter
{
    internal static class AssetPaths
    {
        public static bool Under(string path, string folder)
        {
            return path.Equals(folder, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
        }
        public static bool Exportable(string path)
        {
            return path.StartsWith("Assets/", StringComparison.Ordinal) &&
                !path.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase) &&
                !DependencyReport.IsGenerated(path) &&
                !path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) && !AssetDatabase.IsValidFolder(path);
        }
    }

    internal sealed class CompiledRule
    {
        public readonly ExportRule rule;
        public readonly int index;
        public readonly List<string> warnings = new List<string>();
        public readonly List<string> missing = new List<string>();
        private readonly HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Func<string, bool>> matchers = new List<Func<string, bool>>();
        private string scope;
        public bool valid = true;
        public int affected;

        public CompiledRule(ExportRule rule, int index)
        {
            this.rule = rule; this.index = index;
            if (!rule.enabled) return;
            if (rule.IsExplicit)
            {
                foreach (var reference in rule.references)
                {
                    var path = reference.Resolve();
                    if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)))
                    {
                        missing.Add(reference.path);
                        warnings.Add("Missing reference: " + reference.path);
                        continue;
                    }
                    if (!AssetPaths.Under(path, "Assets")) { warnings.Add("Rules must target Assets: \"" + path + "\""); continue; }
                    if (AssetDatabase.IsValidFolder(path) != rule.IsFolder)
                    { warnings.Add("Wrong reference type: \"" + path + "\""); continue; }
                    paths.Add(path);
                }
                if (paths.Count == 0) warnings.Add("Add at least one valid " + (rule.IsFolder ? "folder." : "file."));
            }
            else
            {
                scope = rule.scope.Resolve();
                if (!string.IsNullOrEmpty(rule.scope.guid) || !string.IsNullOrEmpty(rule.scope.path))
                {
                    if (string.IsNullOrEmpty(scope) || !AssetDatabase.IsValidFolder(scope) || !AssetPaths.Under(scope, "Assets"))
                    { valid = false; warnings.Add("The scope folder is missing or outside \"Assets\"."); }
                }
                try
                {
                    foreach (var value in rule.patterns.Where(v => !string.IsNullOrWhiteSpace(v)))
                    {
                        var pattern = rule.Kind == 4 ? value.Trim().TrimStart('*').TrimStart('.') : value;
                        var comparison = rule.caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                        if (rule.Kind == 4 || rule.match == NameMatch.Exact) matchers.Add(s => s.Equals(pattern, comparison));
                        else if (rule.match == NameMatch.Contains) matchers.Add(s => s.IndexOf(pattern, comparison) >= 0);
                        else if (rule.match == NameMatch.StartsWith) matchers.Add(s => s.StartsWith(pattern, comparison));
                        else if (rule.match == NameMatch.EndsWith) matchers.Add(s => s.EndsWith(pattern, comparison));
                        else
                        {
                            var expression = rule.match == NameMatch.Wildcard
                                ? "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$" : pattern;
                            var regex = new Regex(expression, RegexOptions.CultureInvariant |
                                (rule.caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase), TimeSpan.FromMilliseconds(50));
                            matchers.Add(s => regex.IsMatch(s));
                        }
                    }
                    if (matchers.Count == 0) warnings.Add("Enter at least one file extension or pattern.");
                }
                catch (ArgumentException e) { valid = false; warnings.Add("Invalid pattern: " + e.Message); }
            }
        }

        public bool Matches(string path)
        {
            if (!rule.enabled || !valid) return false;
            if (rule.IsExplicit) return rule.IsFolder ? paths.Any(p => AssetPaths.Under(path, p)) : paths.Contains(path);
            if (!string.IsNullOrEmpty(scope) && !AssetPaths.Under(path, scope)) return false;
            try
            {
                if (rule.Kind == 4) return !AssetDatabase.IsValidFolder(path) && matchers.Any(m => m(Path.GetExtension(path).TrimStart('.')));
                if (rule.Kind == 2) return !AssetDatabase.IsValidFolder(path) && matchers.Any(m => m(Path.GetFileName(path)));
                var folder = AssetDatabase.IsValidFolder(path) ? path : Path.GetDirectoryName(path)?.Replace('\\', '/');
                while (!string.IsNullOrEmpty(folder))
                {
                    if (!string.IsNullOrEmpty(scope) && !AssetPaths.Under(folder, scope)) break;
                    if (matchers.Any(m => m(Path.GetFileName(folder)))) return true;
                    folder = Path.GetDirectoryName(folder)?.Replace('\\', '/');
                }
            }
            catch (RegexMatchTimeoutException) { valid = false; warnings.Add("Regex took too long to compute! Simplify the expression."); }
            return false;
        }
    }

    internal sealed class ResolvedAsset
    {
        public string path;
        public bool included, missing, external, lockedMaterial;
        public bool repacked, forceActive, strippedEditorOnly;
        public string cache;
        public CompiledRule winner;
        public readonly List<string> dependencies = new List<string>();
        public readonly List<string> notes = new List<string>();
        public readonly List<string> brokenMotions = new List<string>();
        public readonly HashSet<long> linkedObjects = new HashSet<long>();
        public readonly HashSet<string> requiredBy = new HashSet<string>();
        public readonly HashSet<string> origins = new HashSet<string>();
        public bool Conflict { get { return !included && !external && requiredBy.Count > 0; } }
        public string Status
        {
            get
            {
                if (missing) return "Missing";
                if (brokenMotions.Count > 0) return "Missing motion";
                if (external) return "External dependency";
                if (lockedMaterial) return "Locked material";
                if (included && cache != null) return "Shader cache override";
                if (Conflict) return "Excluded • required dependency";
                if (!included) return winner != null && !winner.rule.IsExplicit ? "Pattern exclusion" : "Excluded";
                if (strippedEditorOnly) return forceActive ? "EditorOnly removed + Active" : "EditorOnly removed";
                if (forceActive) return repacked ? "Force Repack + Active" : "Force Active";
                if (repacked) return "Force Repack";
                if (winner == null) return "Dependency";
                if (winner.rule.IsFolder) return "Included by folder";
                return winner.rule.IsExplicit ? "Explicitly included" : "Included by pattern";
            }
        }
        public string Explanation
        {
            get
            {
                return path + "\n" + Status + (winner == null ? "" : "\nLast matching rule: " + (winner.index + 1) + ". " + ObjectNames.NicifyVariableName(winner.rule.type.ToString()))
                    + (lockedMaterial || cache != null ? "\n" + ShaderGuard.Warning : "")
                    + (notes.Count == 0 ? "" : "\n" + string.Join("\n", notes))
                    + (dependencies.Count == 0 ? "" : "\nDepends on:\n" + string.Join("\n", dependencies))
                    + (requiredBy.Count == 0 ? "" : "\nDirectly required by:\n" + string.Join("\n", requiredBy.OrderBy(x => x)))
                    + (origins.Any(p => p != path && !requiredBy.Contains(p)) ? "\nOther originating assets:\n" +
                        string.Join("\n", origins.Where(p => p != path && !requiredBy.Contains(p)).OrderBy(x => x)) : "");
            }
        }
    }

    internal sealed class Evaluation
    {
        public Dictionary<string, PackageDetails> projectPackages;
        public readonly Dictionary<string, ResolvedAsset> assets = new Dictionary<string, ResolvedAsset>(StringComparer.Ordinal);
        public readonly List<CompiledRule> rules = new List<CompiledRule>();
        public readonly List<ObsoleteOverrides> obsolete = new List<ObsoleteOverrides>();
        public readonly HashSet<string> warnings = new HashSet<string>();
        public readonly List<ExternalPackage> packages = new List<ExternalPackage>();
        public ShaderGuard shaders;
        public readonly ExportLayout layout = new ExportLayout();
        private string[] exportPaths;
        public string[] ExportPaths { get { return exportPaths ?? (exportPaths = assets.Values.Where(a => a.included && !a.missing && !a.external && AssetPaths.Exportable(a.path)).Select(a => a.path).OrderBy(p => p, StringComparer.Ordinal).ToArray()); } }
        public int Conflicts { get; internal set; }
        public int ExcludedCount { get; internal set; }
        public bool Invalid { get { return layout.errors.Count != 0 || rules.Any(r => r.rule.enabled && r.warnings.Count > 0); } }
    }

    internal static class RuleEvaluator
    {
        public static Evaluation Evaluate(PackageConfiguration config, DependencyResolver resolver, bool stageRepack = false)
        {
            var result = new Evaluation { projectPackages = resolver.ProjectPackages };
            result.rules.AddRange(config.rules.Select((r, i) => new CompiledRule(r, i)));
            result.shaders = new ShaderGuard(result.rules);
            if (!result.rules.Any(r => r.rule.enabled && r.rule.Includes)) return result;
            var universe = resolver.ProjectPaths;
            var scope = new HashSet<string>();
            foreach (var rule in result.rules.Where(r => r.rule.enabled && r.rule.Includes))
            {
                foreach (var path in universe) if (rule.Matches(path)) scope.Add(path);
                foreach (var missing in rule.missing.Where(p => !string.IsNullOrEmpty(p))) scope.Add(missing);
            }
            foreach (var path in scope)
            {
                if (!result.shaders.Visible(path, out var cache)) continue;
                result.assets[path] = Decide(path, result.rules, false, cache);
            }
            var roots = result.assets.Values.Where(a => a.included && !a.missing && !AssetDatabase.IsValidFolder(a.path)).Select(a => a.path).ToArray();
            var queue = new Queue<string>(roots);
            var linked = new Queue<(string owner, long[] ids)>();
            var visited = new HashSet<string>();
            var repack = PrefabRepack.Targets(config.showRepack && config.forceRepack, config.repackTargets, "Force Repack", result.layout);
            var strip = PrefabRepack.Targets(config.showRemoveEditorOnly && config.removeEditorOnly,
                config.editorOnlyTargets, "Remove EditorOnly", result.layout);
            var active = PrefabRepack.Targets(config.showForceActive && config.forceActive, config.activeTargets, "Force Active", result.layout);
            var selectedForRepack = new HashSet<string>(roots.Where(p => PrefabRepack.IsPrefab(p) &&
                repack.Any(t => AssetPaths.Under(p, t))));
            while (queue.Count > 0 || linked.Count > 0)
            {
                string path;
                DependencyInfo dependencies;
                if (linked.Count > 0)
                {
                    var group = linked.Dequeue();
                    path = group.owner;
                    dependencies = resolver.LinkedObjects(path, group.ids);
                }
                else
                {
                    path = queue.Dequeue();
                    if (!visited.Add(path)) continue;
                    resolver.Progress(path, visited.Count);
                    result.shaders.Inspect(result.assets[path]);
                    var removed = PrefabRepack.IsPrefab(path) && strip.Any(t => AssetPaths.Under(path, t))
                        ? PrefabRepack.EditorOnlyObjects(path, result.layout) : null;
                    var flatten = PrefabRepack.IsPrefab(path) && repack.Any(p => AssetPaths.Under(path, p)) &&
                        !PrefabRepack.KeepVariant(path, selectedForRepack, result.assets[path]);
                    if (removed != null || flatten)
                    {
                        // Preview is read-only. During export the exact copy we inspect goes into the archive.
                        var yaml = stageRepack ? PrefabRepack.Build(path, removed, flatten) : null;
                        result.layout.prefabCopies.Add(path, yaml);
                        result.assets[path].repacked = flatten;
                        result.assets[path].strippedEditorOnly = removed != null;
                        if (flatten) result.assets[path].notes.Add(PrefabRepack.Hint);
                        if (removed != null) result.assets[path].notes.Add("Remove EditorOnly omits " + removed.Count +
                            " GameObject(s) from this copy." + (flatten ? "" : " Prefab links are preserved."));
                        dependencies = DependencyResolver.EditedPrefab(path, result.layout, yaml, removed, flatten);
                    }
                    else dependencies = resolver.Direct(path);
                    if (PrefabRepack.IsPrefab(path) && active.Any(target => AssetPaths.Under(path, target)))
                    {
                        result.assets[path].forceActive = true;
                        result.assets[path].notes.Add(PrefabActivation.Hint);
                        result.layout.prefabCopies.TryGetValue(path, out var yamlCopy);
                        if (stageRepack) yamlCopy = PrefabActivation.Apply(path, yamlCopy, flatten);
                        if (!stageRepack || yamlCopy != null) result.layout.prefabCopies[path] = yamlCopy;
                    }
                }
                result.assets[path].brokenMotions.AddRange(dependencies.brokenMotions);
                foreach (var broken in dependencies.brokenMotions)
                    result.assets[path].notes.Add("Missing motion " + broken + " - right-click to choose a replacement.");
                if (dependencies.obsolete != null && result.assets[path].included) result.obsolete.Add(dependencies.obsolete);
                foreach (var warning in dependencies.warnings) result.warnings.Add(warning);
                // Do not mutate the cached edges. A different package can have a different override.
                var childrenForPath = result.assets[path].dependencies;
                foreach (var dependency in dependencies.paths)
                {
                    // Unity also uses virtual Packages/ paths for its built-ins and registry cache.
                    if (dependency.StartsWith("Packages/", StringComparison.Ordinal) &&
                        !result.projectPackages.ContainsKey(dependency.Split('/')[1])) continue;
                    if (!result.assets.TryGetValue(dependency, out var asset))
                    {
                        if (!result.shaders.Visible(dependency, out var cache))
                        {
                            result.shaders.hidden.Add(dependency);
                            continue;
                        }
                        asset = Decide(dependency, result.rules, true, cache);
                        result.assets.Add(dependency, asset);
                    }
                    if (asset.included || asset.external)
                    {
                        var ids = dependencies.controllerObjects.Where(o => o.path == dependency)
                            .Select(o => o.id).Where(asset.linkedObjects.Add).ToArray();
                        if (ids.Length > 0) linked.Enqueue((dependency, ids));
                    }
                    if (asset.requiredBy.Contains(path)) continue;
                    childrenForPath.Add(dependency);
                    asset.requiredBy.Add(path);
                    if (dependencies.reasons.TryGetValue(dependency, out var reason))
                    {
                        asset.notes.Add(Path.GetFileName(path) + " - " + reason);
                        result.assets[path].notes.Add(reason + " - " + Path.GetFileName(dependency));
                    }
                    // For external files only the explicitly linked controller objects are followed.
                    if (asset.included && !asset.missing) queue.Enqueue(dependency);
                }
            }
            // Propagate all origins through shared graphs, including cycles, without repeating API scans.
            var propagation = new Queue<string>();
            foreach (var root in roots) { result.assets[root].origins.Add(root); propagation.Enqueue(root); }
            var pending = new HashSet<string>(roots);
            while (propagation.Count > 0)
            {
                var parent = propagation.Dequeue(); pending.Remove(parent);
                foreach (var child in result.assets[parent].dependencies)
                {
                    var target = result.assets[child];
                    var count = target.origins.Count;
                    target.origins.UnionWith(result.assets[parent].origins);
                    if (target.origins.Count != count && target.dependencies.Count > 0 && pending.Add(child)) propagation.Enqueue(child);
                }
            }
            var files = result.assets.Values.Where(a => !a.external && !AssetDatabase.IsValidFolder(a.path)).ToArray();
            result.ExcludedCount = files.Count(a => !a.included);
            result.Conflicts = files.Count(a => a.Conflict);
            foreach (var rule in result.rules)
                rule.affected = files.Count(a => rule.Matches(a.path));
            result.packages.AddRange(ExternalPackages.Inspect(result.assets.Values.Where(a => a.external).Select(a => a.path), result.projectPackages));
            result.layout.Build(config, result);
            return result;
        }

        private static ResolvedAsset Decide(string path, List<CompiledRule> rules, bool dependency, string cache)
        {
            var external = path.StartsWith("Packages/", StringComparison.Ordinal);
            var winner = external ? null : rules.LastOrDefault(r => r.Matches(path));
            var missing = string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets));
            return new ResolvedAsset { path = path, external = external, missing = missing, winner = winner, cache = cache,
                included = !external && !missing && (winner == null ? dependency : winner.rule.Includes)
                    && (AssetPaths.Exportable(path) || AssetDatabase.IsValidFolder(path)) };
        }
    }
}
