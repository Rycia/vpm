using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

public class ryCopyArmatureTransforms : EditorWindow
{
    private GameObject sourceArmature;
    private GameObject targetArmature;

    // Multipliers (default to 1)
    private float positionMultiplier = 1f;
    private float scaleMultiplier = 1f;

    // Space selection
    private bool useWorldSpace = false;

    // Checkbox to control duplicate name handling
    private bool matchFirstUniqueName = true;

    [MenuItem("Rycia/Objects/Copy Armature Transforms", false, Rycia.Minitools.MinitoolsMenu.SubmenuPriority)]
    static void Init()
    {
        var window = (ryCopyArmatureTransforms)
            EditorWindow.GetWindow(typeof(ryCopyArmatureTransforms));

        window.titleContent = new GUIContent("Copy Armature Transforms");
        window.Show();
    }

    void OnGUI()
    {
        GUILayout.Label("Copy transforms from one armature to another", EditorStyles.boldLabel);

        sourceArmature = (GameObject)EditorGUILayout.ObjectField(
            "Source Armature", sourceArmature, typeof(GameObject), true);

        targetArmature = (GameObject)EditorGUILayout.ObjectField(
            "Target Armature", targetArmature, typeof(GameObject), true);

        EditorGUILayout.Space();

        GUILayout.Label("Multipliers", EditorStyles.boldLabel);
        positionMultiplier = EditorGUILayout.FloatField("Position Multiplier", positionMultiplier);
        scaleMultiplier = EditorGUILayout.FloatField("Scale Multiplier", scaleMultiplier);

        EditorGUILayout.Space();

        // World / Local toggle
        useWorldSpace = EditorGUILayout.Toggle("Use World Space", useWorldSpace);
        // RENAMED: Toggle label changed as requested
        matchFirstUniqueName = EditorGUILayout.Toggle("Ignore Hierarchy & Match By Name", matchFirstUniqueName);

        EditorGUILayout.Space();

        // Main copy button
        if (GUILayout.Button("Copy All Transforms"))
        {
            if (ValidateArmatures())
                CopyArmatureTransforms(sourceArmature, targetArmature, true, true, true);
        }

        EditorGUILayout.Space();

        // Horizontal buttons for individual transforms
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Copy Position"))
        {
            if (ValidateArmatures())
                CopyArmatureTransforms(sourceArmature, targetArmature, true, false, false);
        }
        if (GUILayout.Button("Copy Rotation"))
        {
            if (ValidateArmatures())
                CopyArmatureTransforms(sourceArmature, targetArmature, false, true, false);
        }
        if (GUILayout.Button("Copy Scale"))
        {
            if (ValidateArmatures())
                CopyArmatureTransforms(sourceArmature, targetArmature, false, false, true);
        }
        EditorGUILayout.EndHorizontal();
    }

    private bool ValidateArmatures()
    {
        if (sourceArmature == null || targetArmature == null)
        {
            EditorUtility.DisplayDialog(
                "Error",
                "Please assign both a source and a target armature!",
                "OK"
            );
            return false;
        }
        return true;
    }

    private void CopyArmatureTransforms(
        GameObject source,
        GameObject target,
        bool copyPosition,
        bool copyRotation,
        bool copyScale
    )
    {
        Dictionary<string, Transform> targetBones = new Dictionary<string, Transform>();

        // Build the target bones dictionary
        foreach (Transform t in target.GetComponentsInChildren<Transform>(true))
        {
            if (targetBones.ContainsKey(t.name))
            {
                // If we already have this bone name and the box is checked, skip it.
                // This preserves the first one found (top-to-bottom).
                if (matchFirstUniqueName)
                    continue;
            }
            // Assigns the bone to the dictionary (will overwrite if matchFirstUniqueName is false)
            targetBones[t.name] = t;
        }

        int copied = 0;
        // Track which source bones we have already processed to prevent duplicate overwriting
        HashSet<string> processedSourceBones = new HashSet<string>();

        foreach (Transform src in source.GetComponentsInChildren<Transform>(true))
        {
            // Skip duplicate source bones if the checkbox is enabled
            if (matchFirstUniqueName)
            {
                if (processedSourceBones.Contains(src.name))
                    continue; // Already copied a bone with this name, move on to the next
                processedSourceBones.Add(src.name);
            }

            if (targetBones.TryGetValue(src.name, out Transform tgt))
            {
                Undo.RecordObject(tgt, "Copy Armature Transforms");

                if (useWorldSpace)
                {
                    if (copyPosition) tgt.position = src.position * positionMultiplier;
                    if (copyRotation) tgt.rotation = src.rotation;
                    if (copyScale)
                    {
                        // Compute localScale so world scale matches source
                        Vector3 parentScale = tgt.parent ? tgt.parent.lossyScale : Vector3.one;
                        tgt.localScale = new Vector3(
                            src.lossyScale.x / parentScale.x * scaleMultiplier,
                            src.lossyScale.y / parentScale.y * scaleMultiplier,
                            src.lossyScale.z / parentScale.z * scaleMultiplier
                        );
                    }
                }
                else // Local space
                {
                    if (copyPosition) tgt.localPosition = src.localPosition * positionMultiplier;
                    if (copyRotation) tgt.localRotation = src.localRotation;
                    if (copyScale) tgt.localScale = src.localScale * scaleMultiplier;
                }

                copied++;
            }
        }

        EditorUtility.DisplayDialog(
            "Done",
            $"Copied {GetTransformNames(copyPosition, copyRotation, copyScale)} to {copied} matching bones.",
            "OK"
        );
    }

    private string GetTransformNames(bool pos, bool rot, bool scale)
    {
        List<string> names = new List<string>();
        if (pos) names.Add("Position");
        if (rot) names.Add("Rotation");
        if (scale) names.Add("Scale");
        return string.Join(", ", names);
    }
}
