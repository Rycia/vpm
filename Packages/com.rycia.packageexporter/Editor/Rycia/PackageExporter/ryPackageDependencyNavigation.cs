using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rycia.PackageExporter
{
    internal static class DependencyNavigation
    {
        public static void Menu(GenericMenu menu, string path, ResolvedAsset[] assets, Evaluation evaluation)
        {
            menu.AddItem(new GUIContent("Select asset in Project"), false, () => Highlight(new[] { path }));
            var parents = assets.SelectMany(a => a.requiredBy).Distinct().OrderBy(p => p).ToArray();
            var children = assets.SelectMany(a => a.dependencies).Distinct().OrderBy(p => p).ToArray();
            AddHighlight(menu, "Highlight assets using this in Project", parents);
            AddHighlight(menu, "Highlight dependencies it uses in Project", children);
            var controller = FindController(parents, evaluation);
            var label = new GUIContent("Open first dependent controller");
            if (controller == null) menu.AddDisabledItem(label);
            else menu.AddItem(label, false, () => EditorApplication.delayCall += () => Open(controller, path));
        }

        private static void AddHighlight(GenericMenu menu, string name, string[] paths)
        {
            var label = new GUIContent(name + " (" + paths.Length + ")");
            if (paths.Length == 0) menu.AddDisabledItem(label);
            else menu.AddItem(label, false, () => Highlight(paths));
        }

        private static void Highlight(IEnumerable<string> paths)
        {
            var objects = paths.Select(AssetDatabase.LoadMainAssetAtPath).Where(o => o != null).ToArray();
            if (objects.Length == 0) return;
            EditorUtility.FocusProjectWindow();
            Selection.objects = objects;
            EditorGUIUtility.PingObject(objects[0]);
        }

        private static string FindController(string[] parents, Evaluation evaluation)
        {
            var queue = new Queue<string>(parents);
            var seen = new HashSet<string>();
            while (queue.Count != 0)
            {
                var path = queue.Dequeue();
                if (!seen.Add(path)) continue;
                if (path.StartsWith("Assets/") && path.EndsWith(".controller", StringComparison.OrdinalIgnoreCase) &&
                    (!evaluation.assets.TryGetValue(path, out var owner) || owner.linkedObjects.Count == 0 ||
                     AssetDatabase.LoadAssetAtPath<AnimatorController>(path)?.layers.Length > 0)) return path;
                if (evaluation.assets.TryGetValue(path, out var asset))
                    foreach (var parent in asset.requiredBy.OrderBy(p => p)) queue.Enqueue(parent);
            }
            return null;
        }

        private sealed class Location
        {
            public AnimatorState state;
            public AnimationClip clip;
            public int layer;
            public readonly List<AnimatorStateMachine> machines = new List<AnimatorStateMachine>();
            public readonly HashSet<AnimatorStateMachine> visited = new HashSet<AnimatorStateMachine>();
        }

        private static bool Match(Motion motion, string path, HashSet<Motion> seen, Location location)
        {
            if (motion == null || !seen.Add(motion)) return false;
            if (AssetDatabase.GetAssetPath(motion) == path)
            {
                location.clip = motion as AnimationClip;
                return true;
            }
            if (motion is BlendTree tree)
                foreach (var child in tree.children)
                    if (Match(child.motion, path, seen, location)) return true;
            return false;
        }

        private static bool Locate(AnimatorStateMachine machine, string path, Location location)
        {
            if (machine == null || !location.visited.Add(machine)) return false;
            location.machines.Add(machine);
            foreach (var entry in machine.states)
                if (entry.state != null && Match(entry.state.motion, path, new HashSet<Motion>(), location))
                {
                    location.state = entry.state;
                    return true;
                }
            foreach (var child in machine.stateMachines)
                if (Locate(child.stateMachine, path, location)) return true;
            location.machines.RemoveAt(location.machines.Count - 1);
            return false;
        }

        private static void Open(string controllerPath, string path)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null) return;
            var location = new Location();
            var layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
                if (Locate(layers[i].stateMachine, path, location)) { location.layer = i; break; }
            Selection.activeObject = controller;
            AssetDatabase.OpenAsset(controller);
            if (location.state == null) return;
            EditorApplication.delayCall += () => Focus(controller, location);
        }

        // Unity has no public API for Animator layer navigation. Only navigate the window
        // that actually opened this controller. The state and clip still work on other versions.
        private static void Focus(AnimatorController controller, Location location)
        {
            if (controller == null || location.state == null) return;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = Type.GetType("UnityEditor.Graphs.AnimatorControllerTool, UnityEditor.Graphs");
            EditorWindow animator = null;
            try
            {
                if (type != null)
                    animator = Resources.FindObjectsOfTypeAll(type).OfType<EditorWindow>()
                        .FirstOrDefault(w => type.GetProperty("animatorController", flags)?.GetValue(w) as AnimatorController == controller);
                if (animator != null)
                {
                    type.GetProperty("selectedLayerIndex", flags)?.SetValue(animator, location.layer);
                    type.GetMethod("BuildBreadCrumbsFromSMHierarchy", flags)?.Invoke(animator, new object[] { location.machines });
                    type.GetMethod("UpdateStateMachineSelection", flags)?.Invoke(animator, null);
                }
                Selection.activeObject = location.state;
                if (animator != null)
                {
                    var graph = type.GetProperty("activeGraphGUI", flags)?.GetValue(animator);
                    graph?.GetType().GetMethod("SyncGraphToUnitySelection", flags)?.Invoke(graph, new object[] { true });
                    type.GetMethod("FrameSelection", flags)?.Invoke(animator, null);
                    animator.Repaint();
                }
            }
            catch (Exception e)
            {
                Selection.activeObject = location.state;
                Debug.LogWarning("Could not frame the Animator state: " + e.GetBaseException().Message);
            }
            if (location.clip != null)
            {
                var animation = EditorWindow.GetWindow<AnimationWindow>();
                try
                {
                    var edit = typeof(AnimationWindow).GetMethod("EditAnimationClip", flags, null, new[] { typeof(AnimationClip) }, null);
                    if (edit != null) edit.Invoke(animation, new object[] { location.clip });
                    else animation.animationClip = location.clip;
                }
                catch (Exception) { AssetDatabase.OpenAsset(location.clip); }
                animation.Repaint();
                if (animator != null) animator.Focus();
            }
        }
    }
}
