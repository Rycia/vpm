using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Rycia.Minitools
{
    internal static class ObjectShortcuts
    {
        private const string PathMenu = "GameObject/Rycia/Copy Full Path";
        private const string ShapeMenu = "CONTEXT/SkinnedMeshRenderer/Rycia/Blendshapes/";
        private const string HierarchyShapes = "GameObject/Rycia/Blendshapes/";
        private static Dictionary<string, float> clipboard;

        [MenuItem(PathMenu, true)]
        private static bool HasObject(MenuCommand command) =>
            command.context is GameObject || Selection.activeGameObject != null;

        [MenuItem(PathMenu, false, 10)]
        private static void CopyPath(MenuCommand command)
        {
            var obj = command.context as GameObject ?? Selection.activeGameObject;
            if (!obj) return;
            string path = AnimationUtility.CalculateTransformPath(obj.transform, null);
            EditorGUIUtility.systemCopyBuffer = path;
            Debug.Log("Copied path: " + path, obj);
        }

        private static SkinnedMeshRenderer RendererFor(MenuCommand command)
        {
            if (command.context is SkinnedMeshRenderer renderer) return renderer;
            var obj = command.context as GameObject ?? Selection.activeGameObject;
            return obj ? obj.GetComponent<SkinnedMeshRenderer>() : null;
        }

        [MenuItem(HierarchyShapes + "Copy", true)]
        [MenuItem(ShapeMenu + "Copy", true)]
        private static bool HasShapes(MenuCommand command) =>
            RendererFor(command) is SkinnedMeshRenderer r && r.sharedMesh && r.sharedMesh.blendShapeCount > 0;

        [MenuItem(HierarchyShapes + "Copy", false, 10)]
        [MenuItem(ShapeMenu + "Copy", false, 100)]
        private static void Copy(MenuCommand command)
        {
            if (!HasShapes(command)) return;
            var source = RendererFor(command);
            clipboard = Snapshot(source);
            Debug.Log($"Copied {clipboard.Count} blendshape weights from {source.name}.", source);
        }

        [MenuItem(HierarchyShapes + "Paste", true)]
        [MenuItem(ShapeMenu + "Paste", true)]
        private static bool CanPaste(MenuCommand command) =>
            clipboard != null && HasShapes(command) && !EditorUtility.IsPersistent(RendererFor(command));

        [MenuItem(HierarchyShapes + "Paste", false, 11)]
        [MenuItem(ShapeMenu + "Paste", false, 101)]
        private static void Paste(MenuCommand command)
        {
            if (!CanPaste(command)) return;
            var target = RendererFor(command);
            int count = Apply(target, clipboard);
            Debug.Log($"Pasted {count} matching blendshape weights onto {target.name}.", target);
        }

        internal static Dictionary<string, float> Snapshot(SkinnedMeshRenderer source)
        {
            var weights = new Dictionary<string, float>(StringComparer.Ordinal);
            var mesh = source.sharedMesh;
            for (int i = 0; i < mesh.blendShapeCount; ++i)
                weights[mesh.GetBlendShapeName(i)] = source.GetBlendShapeWeight(i);
            return weights;
        }

        internal static int Apply(SkinnedMeshRenderer target, Dictionary<string, float> weights)
        {
            int matches = 0;
            var mesh = target.sharedMesh;
            for (int i = 0; i < mesh.blendShapeCount; ++i)
            {
                if (!weights.TryGetValue(mesh.GetBlendShapeName(i), out float value)) continue;
                if (matches++ == 0) Undo.RecordObject(target, "Copy Blendshapes");
                target.SetBlendShapeWeight(i, value);
            }
            if (matches > 0 && PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            return matches;
        }
    }
}
