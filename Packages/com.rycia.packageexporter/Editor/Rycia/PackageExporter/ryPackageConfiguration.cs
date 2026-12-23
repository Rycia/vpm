using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Rycia.PackageExporter
{
    // Project-local settings deliberately live outside Assets and this updatable package.
    [FilePath("ProjectSettings/RyciaPackageExporter.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class ExporterSettings : ScriptableSingleton<ExporterSettings>
    {
        public int schemaVersion = 1;
        public List<PackageConfiguration> packages = new List<PackageConfiguration>();
        public void Persist() { Save(true); }
    }

    [Serializable]
    internal sealed class PackageConfiguration
    {
        public string id = Guid.NewGuid().ToString("N");
        public string filename = "New Package <version>";
        public bool subrelease;
        public string directory = "";
        public List<ExportRule> rules = new List<ExportRule>();
        public List<ExportRewrite> rewrites = new List<ExportRewrite>();
        public List<AssetReference> repackTargets = new List<AssetReference>();
        public bool showRepack, forceRepack;
        public List<AssetReference> activeTargets = new List<AssetReference>();
        public bool showForceActive, forceActive;
        public List<AssetReference> editorOnlyTargets = new List<AssetReference>();
        public bool showRemoveEditorOnly, removeEditorOnly;
        public bool embedInstaller = false;
        public bool alsoExportStandard;
        public bool BothFormats => embedInstaller && alsoExportStandard;
        public bool signInstaller;
        // False is the default for new configurations and older serialized settings.
        public bool selfSigned;
        public string signingAccount = "";
        public bool exportDependencies;
        public bool poiyomiProOnly;
        public List<DependencyOverride> dependencyOverrides = new List<DependencyOverride>();
        public List<ManualDependency> manualDependencies = new List<ManualDependency>();
        public bool collapseUsed, expandUnused;
        public bool expanded = true;
        public int view;
        public string search = "";
        public TreeViewState treeState = new TreeViewState();
        public bool treeInitialized;
        public PackageConfiguration Duplicate()
        {
            var copy = JsonUtility.FromJson<PackageConfiguration>(JsonUtility.ToJson(this));
            copy.id = Guid.NewGuid().ToString("N");
            copy.filename += " Copy";
            // Embedding an editor script requires an explicit choice for each package.
            copy.embedInstaller = false;
            copy.alsoExportStandard = false;
            return copy;
        }
    }

    internal enum DependencyChoice { Auto, Include, Omit }
    internal enum DependencyLink { Auto, VpmListing, Website, None }

    [Serializable]
    internal sealed class ManualDependency
    {
        public bool enabled = true, expanded = true;
        public bool optional, vpmListing;
        public string name = "", author = "", version = "", source = "", packageId = "";
    }

    [Serializable]
    internal sealed class DependencyOverride
    {
        public string id;
        public DependencyChoice choice;
        public bool optional;
        public DependencyLink link;
        public string url = "";
    }

    internal enum RuleType
    {
        IncludeFiles, IncludeFolders, IncludeFilesByName, IncludeFoldersByName, IncludeFilesByExtension,
        ExcludeFiles, ExcludeFolders, ExcludeFilesByName, ExcludeFoldersByName, ExcludeFilesByExtension
    }
    internal enum NameMatch { Exact, Contains, StartsWith, EndsWith, Wildcard, Regex }

    [Serializable]
    internal sealed class AssetReference
    {
        public string guid = "";
        public string path = "";
        public string Resolve()
        {
            // A deleted GUID must not silently bind to a new asset reusing the old path.
            if (string.IsNullOrEmpty(guid)) return path;
            var current = AssetDatabase.GUIDToAssetPath(guid);
            return !string.IsNullOrEmpty(current) && AssetDatabase.AssetPathToGUID(current, AssetPathToGUIDOptions.OnlyExistingAssets) == guid ? current : "";
        }
        public static AssetReference FromPath(string path)
        {
            return new AssetReference { path = path.Replace('\\', '/'), guid = AssetDatabase.AssetPathToGUID(path) };
        }
    }

    [Serializable]
    internal sealed class ExportRule
    {
        public bool enabled = true;
        public RuleType type;
        public List<AssetReference> references = new List<AssetReference>();
        public List<string> patterns = new List<string> { "" };
        public NameMatch match = NameMatch.Contains;
        public bool caseSensitive;
        public AssetReference scope = new AssetReference();
        public bool expanded = true;
        public bool Includes { get { return (int)type < 5; } }
        public int Kind { get { return (int)type % 5; } }
        public bool IsExplicit { get { return Kind < 2; } }
        public bool IsFolder { get { return Kind == 1 || Kind == 3; } }
        public ExportRule Duplicate() { return JsonUtility.FromJson<ExportRule>(JsonUtility.ToJson(this)); }
    }

    internal static class TreeRuleEdits
    {
        // Only coalesce the last rule. Moving an edit past another rule would change precedence.
        public static void Apply(PackageConfiguration config, IEnumerable<string> paths, bool include)
        {
            var selected = paths.Where(p => p == "Assets" || p.StartsWith("Assets/", StringComparison.Ordinal))
                .Distinct().ToArray();
            var folders = selected.Where(AssetDatabase.IsValidFolder).ToArray();
            selected = selected.Where(p => !folders.Any(f => p != f && AssetPaths.Under(p, f))).ToArray();
            foreach (var group in selected.GroupBy(AssetDatabase.IsValidFolder))
            {
                var type = include ? (group.Key ? RuleType.IncludeFolders : RuleType.IncludeFiles)
                    : (group.Key ? RuleType.ExcludeFolders : RuleType.ExcludeFiles);
                var rule = config.rules.LastOrDefault();
                if (rule == null || !rule.enabled || rule.type != type)
                {
                    rule = new ExportRule { type = type };
                    config.rules.Add(rule);
                }
                foreach (var path in group)
                    if (!rule.references.Any(r => r.Resolve() == path)) rule.references.Add(AssetReference.FromPath(path));
            }
        }
    }
}
