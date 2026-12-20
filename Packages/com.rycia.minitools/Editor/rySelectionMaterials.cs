using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rycia.Minitools
{
    // Follow live component values, including prefab overrides. Never walk a scene's
    // dependency list or a Transform's parents to find materials for a selection.
    internal sealed class SelectionMaterials
    {
        private readonly HashSet<Object> visited = new HashSet<Object>();
        private readonly Queue<Object> pending = new Queue<Object>();
        private readonly HashSet<Material> materials = new HashSet<Material>();
        private readonly HashSet<string> folders = new HashSet<string>();

        internal static HashSet<Material> Collect(IEnumerable<Object> selection)
        {
            var scan = new SelectionMaterials();
            foreach (var selected in selection)
            {
                if (!selected) continue;
                string path = AssetDatabase.GetAssetPath(selected);
                if (selected is DefaultAsset && AssetDatabase.IsValidFolder(path))
                    scan.folders.Add(path);
                else
                    scan.Enqueue(selected);
            }

            if (scan.folders.Count > 0)
            {
                foreach (var guid in AssetDatabase.FindAssets("", new List<string>(scan.folders).ToArray()))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                    if (type != null && IsAsset(type))
                        scan.Enqueue(AssetDatabase.LoadMainAssetAtPath(path));
                }
            }

            while (scan.pending.Count != 0) scan.Visit(scan.pending.Dequeue());
            return scan.materials;
        }

        private static bool IsAsset(Type type) =>
            typeof(Material).IsAssignableFrom(type) || type == typeof(GameObject) ||
            typeof(Motion).IsAssignableFrom(type) || typeof(RuntimeAnimatorController).IsAssignableFrom(type) ||
            typeof(ScriptableObject).IsAssignableFrom(type);

        private void Enqueue(Object item)
        {
            if (!item || item is Transform || !visited.Add(item)) return;
            if (item is Material material) materials.Add(material);
            else if (item is Component || IsAsset(item.GetType())) pending.Enqueue(item);
        }

        private void Visit(Object item)
        {
            switch (item)
            {
                case GameObject root:
                    foreach (var component in root.GetComponentsInChildren<Component>(true))
                        Enqueue(component);
                    return;
                case AnimationClip clip:
                    foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                        foreach (var key in AnimationUtility.GetObjectReferenceCurve(clip, binding))
                            Reference(key.value);
                    foreach (var evt in AnimationUtility.GetAnimationEvents(clip))
                        Reference(evt.objectReferenceParameter);
                    return;
                case AnimatorOverrideController overrides:
                    var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                    overrides.GetOverrides(pairs);
                    foreach (var pair in pairs) Enqueue(pair.Value ? pair.Value : pair.Key);
                    return;
                case RuntimeAnimatorController controller:
                    foreach (var motion in controller.animationClips) Enqueue(motion);
                    // State machine behaviours may have their own material references.
                    if (controller is UnityEditor.Animations.AnimatorController animator)
                        foreach (var behaviour in animator.GetBehaviours<StateMachineBehaviour>()) Enqueue(behaviour);
                    return;
                case Renderer renderer:
                    foreach (var material in renderer.sharedMaterials) Enqueue(material);
                    break;
            }
            ReadReferences(item);
        }

        private void Reference(Object reference)
        {
            if (!reference) return;
            // A constraint, contact, etc. can point to a completely separate avatar.
            // Scene children were already discovered from the selected roots.
            if ((reference is GameObject || reference is Component) && !EditorUtility.IsPersistent(reference))
                return;
            Enqueue(reference);
        }

        private void ReadReferences(Object item)
        {
            bool fury = (item.GetType().Namespace ?? "").StartsWith("VF.", StringComparison.Ordinal);
            var seenManaged = new HashSet<long>();
            using var serialized = new SerializedObject(item);
            using var property = serialized.GetIterator();
            bool enter = true;
            while (property.Next(enter))
            {
                var kind = property.propertyType;
                enter = kind == SerializedPropertyType.Generic ||
                    (kind == SerializedPropertyType.ManagedReference && seenManaged.Add(property.managedReferenceId));
                if (kind == SerializedPropertyType.ObjectReference)
                {
                    switch (property.name)
                    {
                        case "m_GameObject":
                        case "m_Script":
                        case "m_CorrespondingSourceObject":
                        case "m_PrefabInstance":
                        case "m_PrefabAsset":
                            continue;
                    }
                    Reference(property.objectReferenceValue);
                }
                else if (fury && kind == SerializedPropertyType.String && property.name == "id")
                {
                    // A live objRef wins if the ID still points at an old swap.
                    string path = property.propertyPath;
                    using var direct = serialized.FindProperty(path.Substring(0, path.Length - 2) + "objRef");
                    if (direct == null || direct.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var value = direct.objectReferenceValue;
                    if (!value || value.GetType() == typeof(Object))
                    {
                        Reference(FuryReference(property.stringValue));
                    }
                }
            }
        }

        private static Object FuryReference(string id)
        {
            // VrcfObjectId stores GUID[:localFileID][|path[|name]]. Resolve by
            // identity only, since cached paths and names can be out of date.
            if (string.IsNullOrEmpty(id)) return null;
            string key = id.Split('|')[0];
            long fileId = 0;
            if (key.Length < 32 || (key.Length > 32 &&
                (key[32] != ':' || !long.TryParse(key.Substring(33), out fileId)))) return null;
            string guid = key.Substring(0, 32);
            if (!Guid.TryParseExact(guid, "N", out _)) return null;
            string asset = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(asset)) return null;
            if (fileId == 0) return AssetDatabase.LoadMainAssetAtPath(asset);
            foreach (var candidate in AssetDatabase.LoadAllAssetsAtPath(asset))
                if (candidate && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(candidate, out _, out long localId)
                    && localId == fileId) return candidate;
            return AssetDatabase.LoadMainAssetAtPath(asset) as RuntimeAnimatorController;
        }
    }
}
