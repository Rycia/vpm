using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rycia.PackageExporter
{
    // Temporarily compile beside the exporter when testing in a project with the real SDK and VRCFury.
    public static class PackageExporterIntegration
    {
        [Serializable] private sealed class Report
        {
            public string unity, error;
            public List<string> passed = new List<string>();
            public string[] included, packages, warnings;
        }
        private static Type Find(string name)
        {
            return AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
        }
        private static void Check(Report report, bool value, string label)
        {
            if (!value) throw new Exception(label); report.passed.Add(label); Debug.Log("PASS: " + label);
        }
        public static void Run()
        {
            var report = new Report { unity = Application.unityVersion };
            var output = Path.GetFullPath("Logs/PackageExporterValidation"); Directory.CreateDirectory(output);
            var root = "Assets/__RyciaExporterValidation_" + Guid.NewGuid().ToString("N");
            GameObject go = null;
            try
            {
                AssetDatabase.CreateFolder("Assets", Path.GetFileName(root));
                var sdkController = AnimatorController.CreateAnimatorControllerAtPath(root + "/SDK.controller");
                var furyController = AnimatorController.CreateAnimatorControllerAtPath(root + "/Fury.controller");
                var clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, root + "/Fury.anim"); furyController.AddMotion(clip);
                var menu = ScriptableObject.CreateInstance(Find("VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu"));
                var parameters = ScriptableObject.CreateInstance(Find("VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters"));
                AssetDatabase.CreateAsset(menu, root + "/Menu.asset"); AssetDatabase.CreateAsset(parameters, root + "/Parameters.asset");
                go = new GameObject("Exporter SDK and VRCFury validation");
                var descriptorType = Find("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor");
                var descriptor = go.AddComponent(descriptorType);
                descriptorType.GetField("customExpressions").SetValue(descriptor, true);
                descriptorType.GetField("expressionsMenu").SetValue(descriptor, menu);
                descriptorType.GetField("expressionParameters").SetValue(descriptor, parameters);
                var layersField = descriptorType.GetField("baseAnimationLayers");
                var layerType = layersField.FieldType.GetElementType();
                var layer = Activator.CreateInstance(layerType);
                layerType.GetField("animatorController").SetValue(layer, sdkController);
                layerType.GetField("isDefault").SetValue(layer, false);
                var layers = Array.CreateInstance(layerType, 1); layers.SetValue(layer, 0); layersField.SetValue(descriptor, layers);
                var fury = go.AddComponent(Find("VF.Model.VRCFury"));
                var contentType = Find("VF.Model.Feature.FullController");
                var content = Activator.CreateInstance(contentType);
                var entryType = contentType.GetNestedType("ControllerEntry");
                var entry = Activator.CreateInstance(entryType);
                var wrapper = Activator.CreateInstance(Find("VF.Model.GuidController"));
                var flags = BindingFlags.Public | BindingFlags.Instance;
                wrapper.GetType().GetField("id", flags).SetValue(wrapper, AssetDatabase.AssetPathToGUID(root + "/Fury.controller") + ":9100000");
                wrapper.GetType().GetField("objRef", flags).SetValue(wrapper, furyController);
                entryType.GetField("controller").SetValue(entry, wrapper);
                ((IList)contentType.GetField("controllers").GetValue(content)).Add(entry);
                fury.GetType().GetField("content").SetValue(fury, content);
                PrefabUtility.SaveAsPrefabAsset(go, root + "/Avatar.prefab"); Object.DestroyImmediate(go); go = null;
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                var configuration = new PackageConfiguration();
                configuration.rules.Add(new ExportRule { type = RuleType.IncludeFiles, references = new List<AssetReference> { AssetReference.FromPath(root + "/Avatar.prefab") } });
                var resolver = new DependencyResolver { showProgress = false };
                var evaluated = RuleEvaluator.Evaluate(configuration, resolver);
                report.included = evaluated.ExportPaths; report.packages = evaluated.packages.Select(p => p.Label).ToArray(); report.warnings = evaluated.warnings.ToArray();
                Check(report, evaluated.ExportPaths.Contains(root + "/SDK.controller"), "Real VRChat descriptor controller is discovered");
                Check(report, evaluated.ExportPaths.Contains(root + "/Menu.asset") && evaluated.ExportPaths.Contains(root + "/Parameters.asset"), "Real VRChat expression menu and parameters are discovered");
                Check(report, evaluated.ExportPaths.Contains(root + "/Fury.controller") && evaluated.ExportPaths.Contains(root + "/Fury.anim"), "Real VRCFury managed-reference controller and animation are discovered");
                Check(report, evaluated.packages.Any(p => p.id == "com.vrchat.avatars") && evaluated.packages.Any(p => p.id == "com.vrcfury.vrcfury"), "Real SDK and VRCFury packages appear with installed metadata");
                Check(report, evaluated.ExportPaths.All(p => p.StartsWith(root + "/")), "Real integration adds no unrelated Assets or external package files to export");
                configuration.rules.Add(new ExportRule { type = RuleType.ExcludeFiles, references = new List<AssetReference> { AssetReference.FromPath(root + "/Fury.controller") } });
                evaluated = RuleEvaluator.Evaluate(configuration, resolver);
                Check(report, evaluated.assets[root + "/Fury.controller"].Conflict && !evaluated.ExportPaths.Contains(root + "/Fury.controller"), "Real VRCFury dependency exclusion remains in effect and is flagged");
            }
            catch (Exception e) { report.error = e.ToString(); Debug.LogException(e); }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(root);
                File.WriteAllText(Path.Combine(output, "integration.json"), JsonUtility.ToJson(report, true));
            }
            EditorApplication.Exit(report.error == null ? 0 : 1);
        }
    }
}
