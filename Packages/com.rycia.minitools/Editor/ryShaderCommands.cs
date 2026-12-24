using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rycia.Minitools
{
    // Thry can be bundled in Assets or installed as a package. Resolve the actual
    // optimizer API instead of referencing its assembly or requiring a package ID.
    internal static class ShaderCommands
    {
        internal enum Operation { Lock, Relock, Unlock }

        private static readonly Type Optimizer = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("Thry.ThryEditor.ShaderOptimizer") ?? a.GetType("Thry.ShaderOptimizer"))
            .FirstOrDefault(t => t != null);
        private static readonly Func<Material, bool> Locked = Query<Material>("IsMaterialLocked");
        private static readonly Func<Shader, bool> Supports = Query<Shader>("IsShaderUsingThryOptimizer");
        private static readonly MethodInfo Lock = Batch("LockMaterials");
        private static readonly MethodInfo Unlock = Batch("UnlockMaterials");
        private static readonly MethodInfo Relock = Batch("RelockMaterials");

        private static Func<T, bool> Query<T>(string name)
        {
            var method = Optimizer?.GetMethod(name, new[] { typeof(T) });
            return method != null && method.IsStatic && method.ReturnType == typeof(bool)
                ? (Func<T, bool>)Delegate.CreateDelegate(typeof(Func<T, bool>), method) : null;
        }

        private static MethodInfo Batch(string name) =>
            Optimizer?.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(method =>
            {
                if (method.Name != name || method.ReturnType != typeof(bool)) return false;
                var p = method.GetParameters();
                return (p.Length == 1 || (p.Length == 2 && p[1].ParameterType.IsEnum)) &&
                    p[0].ParameterType == typeof(IEnumerable<Material>);
            });

        internal static bool Available()
        {
            if (Supports == null || Locked == null || Lock == null || Unlock == null) return false;
            // Check the common names first. Avoid loading a project's materials to build a menu.
            foreach (var info in ShaderUtil.GetAllShaderInfo().OrderByDescending(s =>
                s.name.IndexOf("poiyomi", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                if (info.name.StartsWith("Hidden/", StringComparison.OrdinalIgnoreCase)) continue;
                var shader = Shader.Find(info.name);
                if (shader && Supports(shader)) return true;
            }
            return false;
        }

        internal static List<Material> Targets(IEnumerable<Material> materials, Operation operation, out int skipped)
        {
            var result = new List<Material>();
            skipped = 0;
            foreach (var material in materials)
            {
                if (!material) continue;
                bool locked = Locked(material);
                if (operation == Operation.Lock && locked || operation == Operation.Unlock && !locked) continue;
                if (!locked && (!material.shader || !Supports(material.shader))) continue;
                // Optimizers may redirect a variant operation to its unselected parent.
                string path = AssetDatabase.GetAssetPath(material);
                if (
#if UNITY_2022_1_OR_NEWER
                    material.isVariant ||
#endif
                    !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) ||
                    !AssetDatabase.IsMainAsset(material) || !AssetDatabase.IsOpenForEdit(material) ||
                    (System.IO.File.Exists(path) && new System.IO.FileInfo(path).IsReadOnly))
                {
                    ++skipped;
                    continue;
                }
                result.Add(material);
            }
            return result;
        }

        private static bool Invoke(MethodInfo method, List<Material> materials)
        {
            var parameters = method.GetParameters();
            if (parameters.Length == 1) return (bool)method.Invoke(null, new object[] { materials });
            var progress = parameters[1].ParameterType;
            var mode = Enum.IsDefined(progress, "Uncancellable") ? Enum.Parse(progress, "Uncancellable") : Enum.ToObject(progress, 0);
            return (bool)method.Invoke(null, new[] { materials, mode });
        }

        internal static bool Apply(Operation operation, List<Material> targets)
        {
            if (operation == Operation.Lock) return Invoke(Lock, targets);
            if (operation == Operation.Unlock) return Invoke(Unlock, targets);
            if (Relock != null) return Invoke(Relock, targets);
            var locked = targets.Where(Locked).ToList();
            return (locked.Count == 0 || Invoke(Unlock, locked)) && Invoke(Lock, targets);
        }

        internal static void Run(Operation operation, Object[] selection)
        {
            if (selection.Length == 0 || EditorApplication.isPlayingOrWillChangePlaymode) return;
            try
            {
                var materials = SelectionMaterials.Collect(selection);
                var targets = Targets(materials, operation, out int skipped);
                string summary = $"Found {materials.Count} unique materials. Skipped {skipped} variants, embedded or non-editable materials.";
                if (targets.Count == 0)
                {
                    Debug.Log($"[Minitools] No eligible materials to {operation.ToString().ToLowerInvariant()}. {summary}");
                    return;
                }

                string details = operation == Operation.Relock
                    ? "\nRelock rebuilds locked shaders and locks unlocked materials." : "";
                if (!EditorUtility.DisplayDialog($"Rycia â€¢ {operation} shaders",
                    $"{operation} {targets.Count} referenced material assets?\n{summary}{details}\n\n" +
                    "This includes animation and component references. Shared materials change everywhere they are used.",
                    operation.ToString(), "Cancel")) return;

                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName(operation + " selected shaders");
                try
                {
                    bool ok = Apply(operation, targets);
                    int failed = 0;
                    foreach (var material in targets)
                    {
                        if (!material || Locked(material) != (operation != Operation.Unlock)) ++failed;
                        if (material) AssetDatabase.SaveAssetIfDirty(material);
                    }
                    if (!ok || failed > 0)
                        Debug.LogWarning($"[Minitools] {operation} incomplete. {failed} of {targets.Count} materials are not in the requested state. Check the optimizer log.");
                    else Debug.Log($"[Minitools] {operation} completed for {targets.Count} materials. {summary}");
                }
                finally { Undo.CollapseUndoOperations(group); }
            }
            catch (Exception error)
            {
                Debug.LogError($"[Minitools] {operation} stopped. {error.GetBaseException().Message}");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }
    }

    // A MenuItem validator only disables commands. Register them dynamically so
    // projects without a compatible shader don't get an empty Shaders submenu.
    [InitializeOnLoad]
    internal sealed class ShaderMenus : AssetPostprocessor
    {
        private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly MethodInfo Add = typeof(Menu).GetMethod("AddMenuItem", Flags, null,
            new[] { typeof(string), typeof(string), typeof(bool), typeof(int), typeof(Action), typeof(Func<bool>) }, null);
        private static readonly MethodInfo Remove = typeof(Menu).GetMethod("RemoveMenuItem", Flags, null, new[] { typeof(string) }, null);
        private static bool registered;
        private static bool queued;

        static ShaderMenus()
        {
            EditorApplication.delayCall += Refresh;
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] from)
        {
            if (!imported.Concat(deleted).Concat(moved).Any(p => p.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))) return;
            EditorApplication.delayCall -= Refresh;
            EditorApplication.delayCall += Refresh;
        }

        internal static void Refresh()
        {
            if (Add == null || Remove == null || AssetDatabase.IsAssetImportWorkerProcess()) return;
            bool enabled = ShaderCommands.Available();
            if (enabled == registered) return;
            foreach (ShaderCommands.Operation op in Enum.GetValues(typeof(ShaderCommands.Operation)))
            {
                Register("GameObject/Rycia/Shaders/" + op, 10 + (int)op, op, enabled);
                Register("Assets/Rycia/Shaders/" + op, 980 + (int)op, op, enabled);
                Register(MinitoolsMenu.MaterialMenu + "Shaders/" + op + " Selected", MinitoolsMenu.SubmenuPriority + (int)op, op, enabled);
            }
            registered = enabled;
        }

        private static void Register(string path, int priority, ShaderCommands.Operation op, bool enabled)
        {
            if (!enabled)
            {
                Remove.Invoke(null, new object[] { path });
                return;
            }
            Func<bool> validate = () => !queued && !EditorApplication.isPlayingOrWillChangePlaymode && Selection.objects.Length > 0;
            Action execute = () =>
            {
                // Hierarchy commands can be dispatched once per selected object.
                if (queued) return;
                var selected = Selection.objects;
                queued = true;
                EditorApplication.delayCall += () =>
                {
                    try { ShaderCommands.Run(op, selected); }
                    finally { queued = false; }
                };
            };
            Add.Invoke(null, new object[] { path, "", false, priority, execute, validate });
        }
    }
}
