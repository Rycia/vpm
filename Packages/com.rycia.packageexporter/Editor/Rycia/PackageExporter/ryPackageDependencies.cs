using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Object = UnityEngine.Object;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Rycia.PackageExporter
{
    internal sealed class DependencyInfo
    {
        public ObsoleteOverrides obsolete;
        public readonly List<string> paths = new List<string>();
        public readonly HashSet<string> warnings = new HashSet<string>();
        public readonly Dictionary<string, string> reasons = new Dictionary<string, string>();
        public readonly List<string> brokenMotions = new List<string>();
        public readonly HashSet<(string path, long id)> controllerObjects = new HashSet<(string, long)>();
    }

    internal sealed partial class DependencyResolver
    {
        private readonly Dictionary<string, DependencyInfo> cache = new Dictionary<string, DependencyInfo>();
        private string[] projectPaths;
        private Dictionary<string, PackageDetails> projectPackages;
        public Dictionary<string, PackageDetails> ProjectPackages
        {
            get { return projectPackages ?? (projectPackages = PackageSources.Installed()); }
        }
        private double lastProgress;
        public bool showProgress = true;
        public string[] ProjectPaths
        {
            get { return projectPaths ?? (projectPaths = AssetDatabase.GetAllAssetPaths().Where(p => AssetPaths.Under(p, "Assets") &&
                !p.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) &&
                !DependencyReport.IsGenerated(p)).ToArray()); }
        }
        public void Invalidate() { cache.Clear(); linkedCache.Clear(); projectPaths = null; projectPackages = null; scriptNames = null; }
        public void InvalidatePaths(HashSet<string> changes, bool structure)
        {
            if (structure || changes.Any(p => p.EndsWith(".controller", StringComparison.OrdinalIgnoreCase))) linkedCache.Clear();
            if (structure || (projectPaths != null && changes.Any(p => p.StartsWith("Assets/") && !cache.ContainsKey(p))))
                projectPaths = null;
            bool scripts = changes.Any(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase));
            if (scripts) scriptNames = null;
            if (changes.Any(p => p.StartsWith("Packages/"))) projectPackages = null;
            // A saved texture or material does not change the direct GUIDs of every
            // referencing prefab. Revisit parents for moved files and compound assets.
            var compound = structure ? changes : new HashSet<string>(changes.Where(p =>
                p.EndsWith(".controller", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
            foreach (var entry in cache.ToArray())
                if (changes.Contains(entry.Key) || (compound.Count > 0 && entry.Value.paths.Any(compound.Contains)) ||
                    (structure && (entry.Value.warnings.Count != 0 || entry.Key.EndsWith(".cs"))) ||
                    (scripts && entry.Key.EndsWith(".cs")))
                    cache.Remove(entry.Key);
        }
        public void Progress(string path, int count)
        {
            if (!showProgress || EditorApplication.timeSinceStartup - lastProgress < .15) return;
            lastProgress = EditorApplication.timeSinceStartup;
            if (EditorUtility.DisplayCancelableProgressBar("Rycia's Package Exporter", "Scanning " + count + ": " + path, .5f))
                throw new OperationCanceledException("Dependency check cancelled!");
        }
        public DependencyInfo Direct(string path)
        {
            if (cache.TryGetValue(path, out var cached)) return cached;
            var info = new DependencyInfo();
            var paths = new HashSet<string>();
            try
            {
                foreach (var dependency in AssetDatabase.GetDependencies(path, false)) Add(paths, dependency, path);
                var extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".controller")
                    InspectController(path, paths, info);
                else if (extension == ".blendtree")
                    InspectBlendTree(path, paths, info);
                else if (extension == ".prefab" || extension == ".asset" || extension == ".overridecontroller" || extension == ".anim" || extension == ".mat")
                {
                    var inspected = new HashSet<int>();
                    foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                    {
                        if (asset == null || !inspected.Add(asset.GetInstanceID())) continue;
                        if (asset is GameObject go)
                        {
                            if (go.transform.parent != null) continue;
                            foreach (var component in go.GetComponentsInChildren<Component>(true))
                            {
                                if (component == null) { info.warnings.Add(path + ": missing script component."); continue; }
                                if (inspected.Add(component.GetInstanceID())) InspectObject(component, path, paths, info);
                            }
                        }
                        else
                        {
                            InspectObject(asset, path, paths, info);
                            if (asset.GetType().FullName == "VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu")
                                using (var menu = new SerializedObject(asset))
                                {
                                    var parameters = menu.FindProperty("Parameters")?.objectReferenceValue;
                                    if (parameters != null)
                                        info.reasons[AssetDatabase.GetAssetPath(parameters)] =
                                            "Menu.Parameters (SDK parameter lookup, separate from visible controls)";
                                }
                        }
                    }
                }
                // Raw GUID checks report references that Unity drops from GetDependencies when missing.
                if (extension == ".prefab" || extension == ".asset" || extension == ".unity" || extension == ".anim" || extension == ".mat")
                    InspectYaml(path, paths, info);
                if (extension == ".shader" || extension == ".cginc" || extension == ".hlsl" || extension == ".compute")
                    InspectShader(path, paths, info);
                if (extension == ".cs")
                {
                    if (path.StartsWith("Assets/")) InspectScript(path, paths, info);
                    var assembly = CompilationPipeline.GetAssemblyNameFromScriptPath(path);
                    if (!string.IsNullOrEmpty(assembly)) Add(paths, CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly), path);
                    // asmref boundaries also need to survive export, including GUID-based targets.
                    for (var folder = Path.GetDirectoryName(path)?.Replace('\\', '/'); !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder)?.Replace('\\', '/'))
                    {
                        var physical = PhysicalPath(folder);
                        if (Directory.Exists(physical))
                        {
                            var boundaries = Directory.GetFiles(physical, "*.asmref").Concat(Directory.GetFiles(physical, "*.asmdef")).ToArray();
                            foreach (var boundary in boundaries) Add(paths, folder + "/" + Path.GetFileName(boundary), path);
                            if (boundaries.Length > 0) break;
                        }
                        if (folder == "Assets" || folder.Split('/').Length <= 2 && folder.StartsWith("Packages/")) break;
                    }
                    if (path.StartsWith("Assets/")) info.warnings.Add("Script dependencies: " + path +
                        " - serialized script and assembly references are included. Code-only helper types, reflection and runtime loads may require an explicit folder/file rule.");
                }
                if (extension == ".asmdef" || extension == ".asmref") InspectAssembly(path, paths, info);
            }
            catch (Exception e) { info.warnings.Add(path + ": dependency inspection failed: " + e.Message); }
            info.paths.AddRange(paths.OrderBy(p => p, StringComparer.Ordinal));
            info.obsolete = ObsoleteOverrides.Detect(path, info);
            cache[path] = info;
            return info;
        }

        private static void Add(HashSet<string> paths, string value, string self)
        {
            if (string.IsNullOrEmpty(value)) return;
            value = value.Replace('\\', '/');
            if (value != self && (value.StartsWith("Assets/") || value.StartsWith("Packages/")) && !AssetDatabase.IsValidFolder(value)) paths.Add(value);
        }
        private static void InspectObject(Object asset, string path, HashSet<string> paths, DependencyInfo info,
            Action<Object> localReference = null, bool unpacked = false)
        {
            using (var serialized = new SerializedObject(asset))
            {
                var iterator = serialized.GetIterator();
                // SerializeReference can form cycles. Visit each managed object once per host.
                var visited = new HashSet<long>();
                var enterChildren = true;
                while (iterator.Next(enterChildren))
                {
                    enterChildren = iterator.propertyType == SerializedPropertyType.Generic ||
                        (iterator.propertyType == SerializedPropertyType.ManagedReference && visited.Add(iterator.managedReferenceId));
                    if (iterator.propertyType == SerializedPropertyType.ObjectReference)
                    {
                        if (unpacked && (iterator.propertyPath == "m_CorrespondingSourceObject" ||
                            iterator.propertyPath == "m_PrefabInstance" || iterator.propertyPath == "m_PrefabAsset")) continue;
                        var target = iterator.objectReferenceValue;
                        if (target != null)
                        {
                            var targetPath = AssetDatabase.GetAssetPath(target);
                            if (targetPath == path) localReference?.Invoke(target);
                            else
                            {
                                Add(paths, targetPath, path);
                                if (targetPath.EndsWith(".controller", StringComparison.OrdinalIgnoreCase) &&
                                    AssetDatabase.IsSubAsset(target) && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target, out _, out long localId))
                                    info.controllerObjects.Add((targetPath, localId));
                            }
                        }
                        else if (iterator.objectReferenceInstanceIDValue != 0) info.warnings.Add(path + ": missing object reference at " + iterator.propertyPath);
                    }
                    // VRCFury GuidWrapper has id = "GUID:localFileID" alongside objRef. Read without running upgrades or setters.
                    else if (iterator.propertyType == SerializedPropertyType.String && iterator.name == "id" &&
                        (asset.GetType().Namespace ?? "").StartsWith("VF", StringComparison.Ordinal) &&
                        Regex.IsMatch(iterator.stringValue ?? "", "^[0-9a-fA-F]{32}:-?[0-9]+$"))
                        AddGuid(iterator.stringValue.Substring(0, 32), path, paths, info);
                }
            }
        }
        private static void AddGuid(string guid, string path, HashSet<string> paths, DependencyInfo info)
        {
            if (guid.StartsWith("0000000000000000", StringComparison.Ordinal)) return; // Unity built-in resources.
            var dependency = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(dependency) || string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(dependency, AssetPathToGUIDOptions.OnlyExistingAssets))) info.warnings.Add(path + ": missing serialized GUID " + guid);
            else Add(paths, dependency, path);
        }
        private static void InspectYaml(string path, HashSet<string> paths, DependencyInfo info)
        {
            var physical = PhysicalPath(path);
            if (!File.Exists(physical)) return;
            using (var reader = File.OpenText(physical))
            {
                var header = new char[5];
                if (reader.ReadBlock(header, 0, header.Length) != header.Length || new string(header) != "%YAML") return;
                string line;
                while ((line = reader.ReadLine()) != null)
                    foreach (Match match in Regex.Matches(line, @"\bguid:\s*([0-9a-fA-F]{32})\b")) AddGuid(match.Groups[1].Value, path, paths, info);
            }
        }
        private static void InspectShader(string path, HashSet<string> paths, DependencyInfo info)
        {
            var physical = PhysicalPath(path);
            if (!File.Exists(physical)) return;
            var text = File.ReadAllText(physical);
            text = Regex.Replace(text, @"/\*[\s\S]*?\*/|//[^\r\n]*", "");
            foreach (Match match in Regex.Matches(text, "(?m)^\\s*#\\s*include(?:_with_pragmas)?\\s*[\"<]([^\">]+)[\">]"))
            {
                var include = match.Groups[1].Value.Replace('\\', '/');
                var candidate = include.StartsWith("Assets/") || include.StartsWith("Packages/") ? include :
                    NormalizeAssetPath(Path.GetDirectoryName(path)?.Replace('\\', '/') + "/" + include);
                if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(candidate))) Add(paths, candidate, path);
                else if (!File.Exists(Path.Combine(EditorApplication.applicationContentsPath, "CGIncludes", include)))
                    info.warnings.Add(path + ": unresolved shader include " + include + ". Add the required file/folder explicitly if it uses a custom include search path.");
            }
        }
        [Serializable] private sealed class AssemblyDefinition { public string[] references; public string reference; public string[] precompiledReferences; }
        private static void InspectAssembly(string path, HashSet<string> paths, DependencyInfo info)
        {
            var physical = PhysicalPath(path);
            if (!File.Exists(physical)) return;
            var data = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(physical));
            foreach (var reference in (data.references ?? Array.Empty<string>()).Concat(string.IsNullOrEmpty(data.reference) ? Array.Empty<string>() : new[] { data.reference }))
            {
                var target = reference.StartsWith("GUID:") ? AssetDatabase.GUIDToAssetPath(reference.Substring(5)) :
                    CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(reference);
                if (!string.IsNullOrEmpty(target)) Add(paths, target, path);
                else info.warnings.Add(path + ": unresolved assembly reference " + reference);
            }
            foreach (var dll in data.precompiledReferences ?? Array.Empty<string>())
            {
                var candidates = AssetDatabase.GetAllAssetPaths().Where(p => Path.GetFileName(p).Equals(dll, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (candidates.Length == 1) Add(paths, candidates[0], path);
                else info.warnings.Add(path + ": precompiled reference " + dll + " could not be uniquely resolved.");
            }
        }
        private static string NormalizeAssetPath(string path)
        {
            var pieces = new List<string>();
            foreach (var piece in path.Split('/'))
            {
                if (piece == "..") { if (pieces.Count > 0) pieces.RemoveAt(pieces.Count - 1); }
                else if (piece != "." && piece.Length > 0) pieces.Add(piece);
            }
            return string.Join("/", pieces);
        }
        public static string PhysicalPath(string assetPath)
        {
            if (assetPath.StartsWith("Packages/"))
            {
                var package = PackageInfo.FindForAssetPath(assetPath);
                if (package != null) return Path.Combine(package.resolvedPath, assetPath.Substring(package.assetPath.Length).TrimStart('/'));
            }
            return Path.GetFullPath(assetPath);
        }
    }

    internal sealed class ExternalPackage
    {
        public string id, name, version, description;
        public readonly HashSet<string> requiredBy = new HashSet<string>();
        public readonly HashSet<string> dependencies = new HashSet<string>();
        public string Label { get { return name + " (" + id + ") " + version; } }
    }
    internal static class ExternalPackages
    {
        public static List<ExternalPackage> Inspect(IEnumerable<string> paths, Dictionary<string, PackageDetails> projectPackages)
        {
            var found = new Dictionary<string, ExternalPackage>();
            var referenced = paths.Select(p => p.Split('/')[1]).Distinct().ToArray();
            if (referenced.Length == 0) return new List<ExternalPackage>();
            foreach (var id in referenced)
            {
                if (!projectPackages.TryGetValue(id, out var package)) continue;
                var entry = new ExternalPackage { id = id, name = package.name,
                    version = package.version, description = package.description };
                found[id] = entry;
                foreach (Match section in Regex.Matches(package.manifest, "\"(?:dependencies|vpmDependencies)\"\\s*:\\s*\\{([^}]+)\\}"))
                    foreach (Match dependency in Regex.Matches(section.Groups[1].Value, "\"([^\"]+)\"\\s*:")) entry.dependencies.Add(dependency.Groups[1].Value);
            }
            // Manifest declarations can explain a relationship, but cannot create a package row.
            foreach (var entry in found.Values)
            {
                entry.dependencies.IntersectWith(found.Keys);
                foreach (var dependency in entry.dependencies)
                    if (found.TryGetValue(dependency, out var child)) child.requiredBy.Add(entry.id);
            }
            return found.Values.OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
