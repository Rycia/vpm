#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

namespace Rycia.Editor
{
    public class ryCopyBlendshapeValues : EditorWindow
    {
        private SkinnedMeshRenderer baseMesh;
        private List<SkinnedMeshRenderer> targetMeshes = new List<SkinnedMeshRenderer>();
        private Vector2 scrollPos;

        [MenuItem("Rycia/Objects/Copy Blendshape Values", false, Rycia.Minitools.MinitoolsMenu.SubmenuPriority)]
        public static void ShowWindow()
        {
            var window = GetWindow<ryCopyBlendshapeValues>("Copy Blendshapes");
            window.minSize = new Vector2(350, 400);
            window.Show();
        }

        private void OnGUI()
        {
            GUILayout.Label("Blendshape Value Copier", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Copies blendshape weights from the Base Mesh to all Target Meshes. Matches by exact name and ignores missing shapes.", MessageType.Info);
            EditorGUILayout.Space();

            // Base Mesh Slot
            baseMesh = (SkinnedMeshRenderer)EditorGUILayout.ObjectField("Base Mesh (Body)", baseMesh, typeof(SkinnedMeshRenderer), true);
            EditorGUILayout.Space();

            // Target Meshes Array
            GUILayout.Label("Target Meshes (Clothing)", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            int newCount = Mathf.Max(0, EditorGUILayout.IntField("Array Size", targetMeshes.Count));
            if (GUILayout.Button("Add", GUILayout.Width(50))) newCount++;
            if (GUILayout.Button("Clear", GUILayout.Width(50))) newCount = 0;
            EditorGUILayout.EndHorizontal();

            // Adjust list size dynamically
            while (newCount < targetMeshes.Count) targetMeshes.RemoveAt(targetMeshes.Count - 1);
            while (newCount > targetMeshes.Count) targetMeshes.Add(null);

            // Scrollable list for targets
            scrollPos = EditorGUILayout.BeginScrollView(scrollPos, EditorStyles.helpBox, GUILayout.Height(200));
            for (int i = 0; i < targetMeshes.Count; i++)
            {
                targetMeshes[i] = (SkinnedMeshRenderer)EditorGUILayout.ObjectField($"Target {i}", targetMeshes[i], typeof(SkinnedMeshRenderer), true);
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space();

            // Execute Button
            if (GUILayout.Button("Copy Blendshapes", GUILayout.Height(40)))
            {
                CopyBlendshapes();
            }
        }

        private void CopyBlendshapes()
        {
            if (baseMesh == null || baseMesh.sharedMesh == null)
            {
                EditorUtility.DisplayDialog("Error", "Please assign a valid Base Mesh (Body).", "OK");
                return;
            }

            int processedTargets = 0;
            int totalShapesCopied = 0;

            foreach (var target in targetMeshes)
            {
                if (target == null || target.sharedMesh == null) continue;

                // Register undo so you can Ctrl+Z the blendshape changes
                Undo.RecordObject(target, "Copy Blendshapes");

                Mesh bMesh = baseMesh.sharedMesh;
                Mesh tMesh = target.sharedMesh;
                int shapesCopiedForTarget = 0;

                for (int i = 0; i < bMesh.blendShapeCount; i++)
                {
                    string shapeName = bMesh.GetBlendShapeName(i);
                    float shapeWeight = baseMesh.GetBlendShapeWeight(i);

                    // Check if the target mesh actually has a blendshape with this exact name
                    int targetIndex = tMesh.GetBlendShapeIndex(shapeName);
                    if (targetIndex != -1)
                    {
                        target.SetBlendShapeWeight(targetIndex, shapeWeight);
                        shapesCopiedForTarget++;
                    }
                }

                if (shapesCopiedForTarget > 0)
                {
                    processedTargets++;
                    totalShapesCopied += shapesCopiedForTarget;
                }
            }

            EditorUtility.DisplayDialog("Complete", $"Successfully copied {totalShapesCopied} blendshape values across {processedTargets} target mesh(es).", "OK");
        }
    }
}
#endif
