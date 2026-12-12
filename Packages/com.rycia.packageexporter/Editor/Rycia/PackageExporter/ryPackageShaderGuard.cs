using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Rycia.PackageExporter
{
    // One guard per evaluation. A parent inclusion, filename rule or dependency cannot opt into a cache.
    internal sealed class ShaderGuard
    {
        public const string Warning = "Poiyomi Pro terms prohibit distributing avatar bases with locked materials. " +
            "Unlock before sharing and remove generated shader folders. Check other shader licenses separately.";
        private readonly HashSet<string> overrides = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> cacheFolders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> hidden = new HashSet<string>();
        public readonly HashSet<string> includedCaches = new HashSet<string>();
        public readonly List<string> locked = new List<string>();
        public readonly List<string> canLock = new List<string>();
        public readonly List<string> canUnlock = new List<string>();
        public bool Risk { get { return locked.Count > 0 || includedCaches.Count > 0; } }
        public string Summary { get { return locked.Count + " locked material(s), " + includedCaches.Count + " generated shader folder(s) included. " + Warning; } }

        public ShaderGuard(List<CompiledRule> rules)
        {
            foreach (var rule in rules.Where(r => r.rule.enabled && r.rule.type == RuleType.IncludeFolders))
                foreach (var reference in rule.rule.references)
                {
                    var path = reference.Resolve();
                    if (!string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path) && IsCacheName(Path.GetFileName(path)) && rule.Matches(path) &&
                        !rules.Any(r => r.index > rule.index && !r.rule.Includes && r.Matches(path)))
                        overrides.Add(path);
                }
        }

        internal static bool IsCacheName(string name)
        {
            var key = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]", "").Replace("optimis", "optimiz");
            return key.Contains("optimizedshader") || key.Contains("shaderoptimized") || key.Contains("optimizedmaterialshader") ||
                key.Contains("shadercache") || key.Contains("shaderlocked") ||
                key.Replace("unlockedshader", "").Contains("lockedshader") ||
                key.Contains("generatedshader") || key.Contains("shadergenerated") || key == "thryuploadmaterials";
        }

        private string CacheFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || folder == "Assets") return null;
            if (cacheFolders.TryGetValue(folder, out var known)) return known;
            var parent = CacheFolder(Path.GetDirectoryName(folder)?.Replace('\\', '/'));
            // Every protected ancestor must itself have an explicit folder rule.
            if ((parent == null || overrides.Contains(parent)) && IsCacheName(Path.GetFileName(folder))) parent = folder;
            return cacheFolders[folder] = parent;
        }

        public bool Visible(string path, out string cache)
        {
            cache = null;
            if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) return true;
            var folder = AssetDatabase.IsValidFolder(path);
            cache = CacheFolder(folder ? path : Path.GetDirectoryName(path)?.Replace('\\', '/'));
            if (cache != null) return overrides.Contains(cache);
            if (folder || !path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase)) return true;
            // Also catch a generated shader copied out of its original cache.
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (IsGeneratedShader(shader)) return false;
            if (File.Exists(path))
                using (var reader = File.OpenText(path))
                {
                    var buffer = new char[4096];
                    var header = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
                    if (Regex.IsMatch(header, @"\bShader\s*""Hidden/(Locked|Optimi[sz]ed)/", RegexOptions.IgnoreCase)) return false;
                }
            return true;
        }

        private static bool GeneratedName(string name)
        {
            return name.StartsWith("Hidden/Locked/", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Hidden/Optimized/", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Hidden/Optimised/", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsGeneratedShader(Shader shader)
        {
            return shader != null && (GeneratedName(shader.name) || Thry.IsLocked(shader));
        }

        public void Inspect(ResolvedAsset asset)
        {
            if (asset.cache != null) includedCaches.Add(asset.cache);
            if (!asset.path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) return;
            var material = AssetDatabase.LoadAssetAtPath<Material>(asset.path);
            if (material == null) return;
            var shader = material.shader;
            var shaderPath = shader == null ? "" : AssetDatabase.GetAssetPath(shader);
            bool thryLocked = Thry.IsLocked(material);
            asset.lockedMaterial = thryLocked || (shader != null && GeneratedName(shader.name)) ||
                (!string.IsNullOrEmpty(shaderPath) && CacheFolder(Path.GetDirectoryName(shaderPath)?.Replace('\\', '/')) != null) ||
                ((shader == null || shader.name == "Hidden/InternalErrorShader") && !string.IsNullOrEmpty(material.GetTag("AllLockedGUIDS", false)));
            if (asset.lockedMaterial) locked.Add(asset.path);
            // Thry redirects variant operations to the parent. Never edit a parent via a variant.
            if (material.isVariant) return;
            if (thryLocked && Thry.Unlock != null) canUnlock.Add(asset.path);
            else if (!asset.lockedMaterial && Thry.Lock != null && Thry.Supports(shader)) canLock.Add(asset.path);
        }

        public void ChangeMaterials(bool lockMaterials)
        {
            var paths = lockMaterials ? canLock : canUnlock;
            var operation = lockMaterials ? "Lock" : "Unlock";
            if (paths.Count == 0) return;
            var message = operation + " " + paths.Count + " included material assets with Thry?\n\n" +
                string.Join("\n", paths.Take(6)) + (paths.Count > 6 ? "\n… and " + (paths.Count - 6) + " more" : "") +
                "\n\nThis edits shared .mat files and may save pending asset changes. No scene objects are targeted. " +
                (lockMaterials ? Warning : "Wait for shader imports to finish before exporting.");
            if (!EditorUtility.DisplayDialog(operation + " package materials", message, operation, "Cancel")) return;
            var materials = paths.Select(p => AssetDatabase.LoadAssetAtPath<Material>(p)).Where(m => m != null && !m.isVariant).ToArray();
            var method = lockMaterials ? Thry.Lock : Thry.Unlock;
            var progress = method.GetParameters()[1].ParameterType;
            var mode = Enum.IsDefined(progress, "Cancellable") ? Enum.Parse(progress, "Cancellable") : Enum.ToObject(progress, 0);
            var completed = (bool)method.Invoke(null, new object[] { materials, mode });
            if (!completed) Debug.LogWarning(PackageExport.Prefix + operation + " stopped. Review the remaining materials before exporting.");
        }

        // Keep the exporter usable when Poiyomi/Thry is absent. Only invoke recognized optimizer APIs.
        private static class Thry
        {
            private static readonly Type Optimizer = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("Thry.ThryEditor.ShaderOptimizer") ?? a.GetType("Thry.ShaderOptimizer"))
                .FirstOrDefault(t => t != null);
            internal static readonly MethodInfo Lock = Batch("LockMaterials"), Unlock = Batch("UnlockMaterials");
            private static readonly MethodInfo LockedShader = Optimizer?.GetMethod("IsShaderLocked", new[] { typeof(Shader) });
            private static readonly MethodInfo LockedMaterial = Optimizer?.GetMethod("IsMaterialLocked", new[] { typeof(Material) });
            private static readonly MethodInfo Compatible = Optimizer?.GetMethod("IsShaderUsingThryOptimizer", new[] { typeof(Shader) });

            private static MethodInfo Batch(string name)
            {
                if (Optimizer == null) return null;
                return Optimizer.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m =>
                {
                    var args = m.GetParameters();
                    return m.Name == name && m.ReturnType == typeof(bool) && args.Length == 2 &&
                        args[0].ParameterType == typeof(IEnumerable<Material>) && args[1].ParameterType.IsEnum;
                });
            }
            private static bool Check(MethodInfo method, UnityEngine.Object target)
            {
                if (target == null || method == null) return false;
                try { return (bool)method.Invoke(null, new object[] { target }); }
                catch (TargetInvocationException e)
                {
                    throw new InvalidOperationException("Could not check shader lock state for " + target.name + ". " + e.GetBaseException().Message, e);
                }
            }
            internal static bool IsLocked(Shader shader) { return Check(LockedShader, shader); }
            internal static bool IsLocked(Material material) { return Check(LockedMaterial, material); }
            internal static bool Supports(Shader shader) { return Check(Compatible, shader); }
        }
    }
}
