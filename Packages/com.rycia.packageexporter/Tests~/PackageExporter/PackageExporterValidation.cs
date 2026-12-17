using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rycia.PackageExporter
{
    internal sealed partial class PackageEstimates
    {
        internal void ValidateEstimates(string folder, Action<bool, string> check)
        {
            check(!Advance(double.MaxValue) && measured == 0, "Closed estimate panel skips measurement");
            view.open = true;
            Advance(0);
            check(measured == 1, "Measurement yields between assets");
            Advance(double.MaxValue);
            Rebuild();
            var mat = visible.Single(r => r.category == Category.Materials);
            check(mat.middle == 64 * 64 * 4 && mat.right == 32 * 32 * 4, "Shared textures count once with independent PC and Android limits");
            check(visible.All(r => r.Group), "Reports start with collapsed categories");
            var path = folder + "/Test Avatar.prefab";
            var prefab = files[path];
            check(prefab.all.meshes == 2 && prefab.active.meshes == 1 && prefab.all.total.pc > prefab.active.total.pc,
                "Inactive renderer and separate mesh buffers appear only in full prefab estimate");
            check(files[folder + "/Swaps.controller"].all.total.pc == mat.middle, "Controller follows material swaps");
            view.filter = "Test Avatar";
            view.activeOnly = true;
            Rebuild();
            check(visible.Count == 2 && visible[1].middle == prefab.active.total.pc, "Search opens matching groups and respects active renderers");
            view.filter = "";
            view.mode = Mode.Package;
            view.groups.Add(Category.Materials);
            Rebuild();
            check(Math.Abs(visible.Where(r => r.Group).Sum(r => r.middle) - 100) < .001, "Package percentages add up without shared-file duplication");
            Highlight(path);
            check(AssetDatabase.GetAssetPath(Selection.activeObject) == path, "Highlight selects original asset");
            var log = "avtr_test.prefab.unity3d\nCompressed Size: 3.2 MB\nUsed Assets and files from the Resources folder, sorted by uncompressed size:\n";
            view.build = PackageBuildReport.Parse(new StringReader(log + "  8 KB  1.0% Assets/Old.prefab\n-------\n" +
                log + "  1.5 mb   25.0% " + path + "\n 512 KB  5% Assets/Elsewhere.png\n-------\n" +
                log + "  10 B  0.1% Assets/Partial.png\n"));
            view.mode = Mode.Build;
            view.groups.Add(Category.Prefabs);
            Rebuild();
            check(visible.Count == 2 && visible[1].file == prefab && visible[1].right == 1572864 && visible[1].middle == 25,
                "Last complete build keeps paths with spaces and ignores unrelated assets and a partial report");
            check(PackageBuildReport.Parse(new StringReader("no build")).error != null, "Absent report has a useful fallback");
        }
    }

    [InitializeOnLoad]
    public static class PackageExporterValidation
    {
        [Serializable] private sealed class Report { public string unity; public List<string> passed = new List<string>(); public string error; }
        private static readonly Report report = new Report();
        private static DependencyResolver resolver = new DependencyResolver { showProgress = false };
        private const string Root = "Assets/ExportTest";
        static PackageExporterValidation()
        {
            if (SessionState.GetBool("RyciaValidation.ImportPending", false)) EditorApplication.update += AwaitImport;
        }
        private static string Output { get { return Path.GetFullPath("ValidationOutput"); } }
        private static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("FAILED: " + label);
            report.passed.Add(label); Debug.Log("PASS: " + label);
        }
        private static void RunChecked(Action body, string filename)
        {
            try
            {
                if (!Application.dataPath.Contains("PackageExporterValidation")) throw new Exception("Validation is restricted to the disposable validation project.");
                report.unity = Application.unityVersion; Directory.CreateDirectory(Output); body();
            }
            catch (Exception e) { report.error = e.ToString(); Debug.LogException(e); }
            finally { File.WriteAllText(Path.Combine(Output, filename), JsonUtility.ToJson(report, true)); }
            EditorApplication.Exit(report.error == null ? 0 : 1);
        }
        private static Evaluation Eval(PackageConfiguration config) { return RuleEvaluator.Evaluate(config, resolver); }
        private static ExportRule Explicit(RuleType type, params string[] paths)
        {
            return new ExportRule { type = type, references = paths.Select(AssetReference.FromPath).ToList() };
        }
        private static ExportRule Pattern(RuleType type, string pattern, NameMatch match = NameMatch.Contains)
        {
            return new ExportRule { type = type, patterns = new List<string> { pattern }, match = match };
        }
        private static void Write(string path, string text = "fixture")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, text);
        }
        public static void Run() { RunChecked(RunTests, "results.json"); }
        public static void RunRepack() { RunChecked(CheckRepack, "repack-results.json"); }
        public static void RunSigning() { RunChecked(CheckSigning, "signing-results.json"); }
        public static async void RunLocalTool()
        {
            if (!Application.dataPath.Contains("PackageExporterValidation")) throw new Exception("Disposable fixture only.");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CosignTool.Exe));
                if (!File.Exists(CosignTool.Exe)) File.Copy("cosign.exe", CosignTool.Exe);
                await CosignTool.Register();
                Check(CosignTool.Available, "Optional Cosign tool registered through Unity Package Manager");
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }
        private static void CheckSigning()
        {
            var plan = JObject.Parse(@"{'roots':['org.test.a'],'extras':['org.test.extra'],'omitted':['org.test.c'],'pins':{'org.test.a':{'url':'https://example.org/list','version':'1.0.0'}}}");
            var listing = new JObject { ["packages"] = new JObject() };
            plan["pins"]["org.test.extra"] = new JObject { ["url"] = "https://example.org/list" };
            foreach (var id in new[] { "org.test.a", "org.test.b", "org.test.extra" })
                listing["packages"][id] = new JObject { ["versions"] = new JObject { ["1.0.0"] = new JObject {
                    ["name"] = id, ["version"] = "1.0.0", ["url"] = "https://example.org/" + id + ".zip",
                    ["vpmDependencies"] = JObject.Parse(@"{'org.test.a':'1.x.x','org.test.b':'1.0.0','org.test.c':'*'}") } } };
            // A publisher can leave a bare '?' on an indirect dependency's ZIP.
            listing["packages"]["org.test.b"]["versions"]["1.0.0"]["url"] = "https://example.org/b.zip?";
            SignedDownloads.Pin(plan, _ => listing, _ => new string('a', 64));
            Check((string)plan["pins"]["org.test.b"]["download"]["url"] == "https://example.org/b.zip",
                "Empty query marker removed from the signed ZIP URL");
            foreach (var suffix in new[] { "?token=private", "?file=other?", "??", "#fragment", "?#fragment" })
                Check(PackageSources.PublicUrl("https://example.org/b.zip" + suffix) == null,
                    "Populated query or fragment remains blocked");
            Check(plan["pins"].Count() == 3 && plan["pins"]["org.test.extra"]["download"] != null && (string)plan["pins"]["org.test.b"]["download"]["zipSHA256"] == new string('a', 64),
                "Signed snapshot follows indirect requirements, handles cycles, pins extras, skips omitted packages and hashes missing checksums");
            var dir = Path.Combine(Output, Guid.NewGuid().ToString("N"));
            var tool = Path.GetFullPath("cosign.exe");
            var envelope = PackageSigning.SignLocal(plan, dir, tool);
            var verified = RyciaPackageSigningPolicy.VerifyEnvelope(envelope, out var status);
            Check(status.Contains("included key"), "Real Cosign signature verified in Unity");
            Check(plan.ToString() == verified.ToString(), "Verified plan preserves the signed JSON including timestamp");
            var second = PackageSigning.SignLocal(plan, dir, tool);
            Check((string)second["modulus"] == (string)envelope["modulus"], "Device key reused");
            var other = Convert.FromBase64String((string)envelope["manifest"]);
            other[0] ^= 1;
            envelope["manifest"] = Convert.ToBase64String(other);
            bool blocked = false;
            try { RyciaPackageSigningPolicy.VerifyEnvelope(envelope, out _); }
            catch (System.Security.Cryptography.CryptographicException) { blocked = true; }
            Check(blocked, "Modified signed manifest blocked");
        }
        public static void RunEstimates() { RunChecked(CheckEstimates, "estimates-results.json"); }
        private static void CheckEstimates()
        {
            Write("Packages/com.vrcfury.temp/package.json", "{\"name\":\"com.vrcfury.temp\",\"displayName\":\"VRCFury Temp Files\",\"version\":\"0.0.0\"}");
            Check(!PackageSources.Installed().ContainsKey("com.vrcfury.temp") &&
                !PackageSources.IsTemporary(new PackageDetails { id = "com.vrcfury.vrcfury", name = "VRCFury" }),
                "Generated VRCFury files are excluded without hiding VRCFury");
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "Estimates" + Guid.NewGuid().ToString("N")));
            var path = folder + "/Shared Texture.png";
            var pixels = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            Object.DestroyImmediate(pixels);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.mipmapEnabled = false;
            foreach (var platform in new[] { "Standalone", "Android" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                settings.overridden = true;
                settings.format = TextureImporterFormat.RGBA32;
                settings.maxTextureSize = platform == "Android" ? 32 : 64;
                importer.SetPlatformTextureSettings(settings);
            }
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var root = new GameObject("Test Avatar");
            var clip = new AnimationClip();
            for (int i = 0; i < 2; i++)
            {
                var part = new GameObject("Part " + i);
                part.transform.SetParent(root.transform);
                var mat = new Material(Shader.Find("Unlit/Texture")) { mainTexture = texture };
                AssetDatabase.CreateAsset(mat, folder + "/Material" + i + ".mat");
                var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
                AssetDatabase.CreateAsset(mesh, folder + "/Mesh" + i + ".asset");
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = mat;
                part.SetActive(i == 0);
                if (i == 1) AnimationUtility.SetObjectReferenceCurve(clip,
                    EditorCurveBinding.PPtrCurve("Part 0", typeof(MeshRenderer), "m_Materials.Array.data[0]"),
                    new[] { new ObjectReferenceKeyframe { time = 0, value = mat } });
            }
            AssetDatabase.CreateAsset(clip, folder + "/Swap.anim");
            var controller = AnimatorController.CreateAnimatorControllerAtPath(folder + "/Swaps.controller");
            controller.AddMotion(clip);
            PrefabUtility.SaveAsPrefabAsset(root, folder + "/Test Avatar.prefab");
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            resolver.Invalidate();
            var config = new PackageConfiguration();
            config.rules.Add(Explicit(RuleType.IncludeFolders, folder));
            var evaluation = Eval(config);
            new PackageEstimates(evaluation).ValidateEstimates(folder, Check);
            evaluation = new Evaluation { projectPackages = new Dictionary<string, PackageDetails>() };
            const string parent = "org.example.root", middle = "org.example.middle", leaf = "org.example.leaf";
            foreach (var id in new[] { parent, middle, leaf })
            {
                var next = id == parent ? middle : id == middle ? leaf : parent;
                evaluation.projectPackages[id] = new PackageDetails { id = id, name = id, listing = "https://example.org/" + id,
                    version = "1.0.0", manifest = "{\"vpmDependencies\":{\"" + next + "\":\"1.0.0\"}}" };
            }
            evaluation.packages.Add(new ExternalPackage { id = parent, name = parent });
            DependencyReport Report() => new DependencyReport(config, evaluation, "Test.unitypackage");
            var report = Report();
            Check(report.rows.Count(r => r.used && r.selected && r.required) == 3 &&
                report.rows.Single(r => r.package.id == leaf).requiredBy == "Required by\n• " + middle &&
                report.rows.Count(r => r.indirect) == 2 && evaluation.packages.Count == 1,
                "Dependency View follows multiple levels without adding file references to the tree");
            var recipe = CommissionSetup.Recipe(report);
            Check(recipe["roots"].Count() == 1 && recipe["pins"].Count() == 3 && (string)recipe["pins"][middle]["requires"][leaf] == "1.0.0" &&
                (string)recipe["pins"][leaf]["url"] == "https://example.org/" + leaf, "Cyclic manifest traversal captures indirect package sources");
            evaluation.projectPackages[parent].name = "Example Avatar";
            evaluation.projectPackages[parent].manifest = "{\"vpmDependencies\":{\"org.example.middle\":\"1\",\"org.example.absent\":\"1\",\"com.vrcfury.temp\":\"1\"}," +
                "\"dependencies\":{\"org.example.leaf\":\"1\",\"org.example.middle\":\"1\"}}";
            evaluation.projectPackages["org.example.unused"] = new PackageDetails { id = "org.example.unused", name = "Unused", version = "1.0.0" };
            report = Report();
            Check(report.rows.Count == 4 && report.rows.Single(r => !r.used).package.id == "org.example.unused" &&
                report.rows.Single(r => r.package.id == leaf).requiredBy == "Required by\n• Example Avatar (" + parent + ")\n• " + middle &&
                report.rows.Single(r => r.package.id == middle).requiredBy == "Required by\n• Example Avatar (" + parent + ")",
                "Shared dependencies list all distinct parents and ignore absent and generated packages");
            var selection = new DependencyOverride { id = middle, choice = DependencyChoice.Include };
            config.dependencyOverrides.Add(selection);
            report = Report();
            Check(report.rows.Any(r => r.package.id == middle && r.indirect && r.selected && !r.required) &&
                report.rows.Single(r => r.package.id == leaf).requiredBy == "Required by\n• Example Avatar (" + parent + ")" &&
                CommissionSetup.Recipe(report)["extras"].Values<string>().Contains(middle), "Previously optional choices remain optional and shared branches stay active");
            selection.choice = DependencyChoice.Omit;
            report = Report();
            Check(report.rows.Any(r => r.package.id == middle && r.used && !r.selected) &&
                !report.guideRows.Any(r => r.package.id == middle), "Omitted dependencies retain their Used row");

            int prompts = 0;
            var batch = new ExportReviewSession(4, (name, data, multi) =>
            {
                if (!multi) throw new Exception("Missing batch option");
                return ++prompts == 1 ? ReviewDecision.Export : ReviewDecision.ExportBatch;
            });
            Check(batch.Confirm("A", evaluation) && batch.Confirm("B", evaluation) && batch.Confirm("C", evaluation) &&
                batch.Confirm("D", evaluation) && prompts == 2, "Export anyway prompts again until the user accepts the batch");
            Check(!new ExportReviewSession(2, (n, e, multi) => multi ? ReviewDecision.Cancel : ReviewDecision.Export).Confirm("E", evaluation) &&
                !new ExportReviewSession(1, (n, e, multi) => multi ? ReviewDecision.Export : ReviewDecision.Cancel).Confirm("F", evaluation),
                "Batch approval resets, single exports hide the batch action and cancellation stops export");
        }

        private static void CheckActivation()
        {
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "Active" + Guid.NewGuid().ToString("N")));
            var sub = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(folder, "Nested"));
            var off = sub + "/Off.prefab";
            var on = sub + "/On.prefab";
            var inherit = sub + "/Inherited.prefab";
            var explicitlyOff = sub + "/Override.prefab";
            var source = new GameObject("Root");
            var child = new GameObject("Inactive child");
            child.transform.SetParent(source.transform);
            child.SetActive(false);
            var enabledParent = PrefabUtility.SaveAsPrefabAsset(source, on);
            source.SetActive(false);
            var disabledParent = PrefabUtility.SaveAsPrefabAsset(source, off);
            Object.DestroyImmediate(source);
            void SaveVariant(GameObject parent, string path)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(parent);
                instance.name = Path.GetFileNameWithoutExtension(path);
                instance.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                PrefabUtility.SaveAsPrefabAsset(instance, path);
                Object.DestroyImmediate(instance);
            }
            SaveVariant(disabledParent, inherit);
            SaveVariant(enabledParent, explicitlyOff);
            var original = new[] { off, on, inherit, explicitlyOff }.ToDictionary(p => p, File.ReadAllText);
            var dir = Path.Combine(Output, "Active-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var config = new PackageConfiguration { filename = "Forced <version>", directory = dir,
                showForceActive = true, forceActive = true };
            config.rules.Add(Explicit(RuleType.IncludeFiles, inherit, explicitlyOff));
            config.activeTargets.Add(AssetReference.FromPath(inherit));
            config.rewrites.Add(new ExportRewrite { source = AssetReference.FromPath(sub), destination = "Assets/Delivery" });
            resolver.Invalidate();
            Evaluation Stage() => RuleEvaluator.Evaluate(config, resolver, stageRepack: true);
            var preview = Eval(config);
            Check(preview.assets[inherit].forceActive && !preview.assets[explicitlyOff].forceActive &&
                preview.layout.prefabCopies[inherit] == null, "Force Active previews only the chosen variant");
            config.forceActive = false;
            var unchanged = Stage();
            Check(unchanged.layout.prefabCopies.Count == 0, "Disabled activation leaves output untouched");
            config.forceActive = true;
            var selected = Stage();
            Check(selected.layout.prefabCopies.Count == 1 && selected.ExportPaths.SequenceEqual(unchanged.ExportPaths),
                "Force Active never changes which files are included");
            var single = PackageExport.Export(config, selected, allowWarnings: true);
            config.activeTargets[0] = AssetReference.FromPath(folder);
            var recursive = Stage();
            Check(recursive.layout.prefabCopies.ContainsKey(off) && recursive.layout.prefabCopies.ContainsKey(explicitlyOff) &&
                !recursive.layout.prefabCopies.ContainsKey(on) && recursive.assets[on].forceActive, "Folder activation recurses and preserves active files");
            PackageExport.Export(config, recursive, allowWarnings: true);
            config.showRepack = config.forceRepack = true;
            config.repackTargets.Add(AssetReference.FromPath(inherit));
            var both = Stage();
            Check(both.assets[inherit].repacked && both.assets[inherit].forceActive && !both.ExportPaths.Contains(off),
                "Repack and activation combine without bringing back the original parent");
            PackageExport.Export(config, both, allowWarnings: true);
            Check(original.All(pair => File.ReadAllText(pair.Key) == pair.Value), "Export leaves every source prefab byte-for-byte unchanged");
            // Reimport the exact staged bytes in this disposable fixture to check Unity semantics.
            GameObject ImportCopy(Evaluation evaluation, string path)
            {
                File.WriteAllText(path, evaluation.layout.prefabCopies[path]);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Check(go.activeSelf && !go.transform.GetChild(0).gameObject.activeSelf, "Enabled only root of " + path);
                return go;
            }
            var actual = ImportCopy(selected, inherit);
            Check(PrefabUtility.GetCorrespondingObjectFromSource(actual) == disabledParent && !disabledParent.activeSelf,
                "Inherited inactive variant stays linked to its inactive base");
            Check(PrefabUtility.GetCorrespondingObjectFromSource(ImportCopy(recursive, explicitlyOff)) == enabledParent,
                "Explicit inactive override updated without breaking parent link");
            Check(PrefabUtility.GetPrefabAssetType(ImportCopy(both, inherit)) == PrefabAssetType.Regular,
                "Force Active preserves repacked standalone prefab");
            ImportCopy(recursive, off);
        }

        private static void CheckRepack()
        {
            CheckActivation();
            var directory = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "Repack" + Guid.NewGuid().ToString("N")));
            var originalPath = directory + "/Source.prefab";
            var pcPath = directory + "/PC.prefab";
            var mobilePath = directory + "/Mobile.prefab";
            var source = new GameObject("Source");
            var nested = new GameObject("Child");
            nested.AddComponent<BoxCollider>().size = Vector3.one;
            var child = (GameObject)PrefabUtility.InstantiatePrefab(PrefabUtility.SaveAsPrefabAsset(nested, directory + "/Child.prefab"));
            Object.DestroyImmediate(nested);
            child.transform.SetParent(source.transform);
            source.AddComponent<Animator>().runtimeAnimatorController = AnimatorController.CreateAnimatorControllerAtPath(directory + "/Private.controller");
            var original = PrefabUtility.SaveAsPrefabAsset(source, originalPath);
            Object.DestroyImmediate(source);
            GameObject Variant(GameObject parent, string path, int size)
            {
                var copy = (GameObject)PrefabUtility.InstantiatePrefab(parent);
                copy.name = Path.GetFileNameWithoutExtension(path);
                if (size == 2)
                {
                    var animator = copy.GetComponent<Animator>();
                    animator.runtimeAnimatorController = null;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                }
                var collider = copy.GetComponentInChildren<BoxCollider>();
                collider.size = Vector3.one * size;
                PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
                var result = PrefabUtility.SaveAsPrefabAsset(copy, path);
                Object.DestroyImmediate(copy);
                return result;
            }
            var pc = Variant(original, pcPath, 2);
            Variant(pc, mobilePath, 3);
            var before = File.ReadAllText(pcPath);
            var releaseDir = Path.Combine(Output, Path.GetFileName(directory));
            Directory.CreateDirectory(releaseDir);
            var config = new PackageConfiguration { filename = "Nié Lao's Moonfang (Stripe) & Friends <version>", directory = releaseDir,
                showRepack = true, forceRepack = true, exportDependencies = true };
            config.rules.Add(Explicit(RuleType.IncludeFiles, mobilePath, pcPath));
            config.repackTargets.Add(AssetReference.FromPath(pcPath));
            config.rewrites.Add(new ExportRewrite { source = AssetReference.FromPath(directory), destination = "Assets" });
            resolver.Invalidate();
            var eval = RuleEvaluator.Evaluate(config, resolver, stageRepack: true);
            Check(!eval.Invalid && eval.ExportPaths.Length == 2 && !eval.ExportPaths.Contains(originalPath) &&
                eval.layout.Output(pcPath) == "Assets/PC.prefab", "Repack excludes base and rewrites to Assets");
            // Model a reference emitted by Unity only when saving the unpacked copy.
            var menu = directory + "/Hoodie Menu.asset";
            AssetDatabase.CreateAsset(new AnimationClip(), menu);
            var extra = "\n  menu: {fileID: 7400000, guid: " + AssetDatabase.AssetPathToGUID(menu) + ", type: 2}";
            var saved = eval.layout.prefabCopies[pcPath];
            var staged = DependencyResolver.RepackedPrefab(pcPath, eval.layout, saved + extra + extra);
            Check(staged.paths.Count(p => p == menu) == 1 && staged.warnings.Any(w => w.Contains(menu)) &&
                !staged.paths.Contains(originalPath) && !staged.paths.Contains(directory + "/Private.controller"),
                "Serialized-only menu is discovered once before export without pulling the base or overridden controller");
            Check(Eval(config).layout.prefabCopies[pcPath] == null, "Preview does not create an unpacked prefab");
            var output = PackageExport.Export(config, eval, allowWarnings: true);
            Check(before == File.ReadAllText(pcPath), "Repack leaves source variant intact");
            config.repackTargets[0] = AssetReference.FromPath(directory);
            var folderEval = Eval(config);
            Check(folderEval.layout.prefabCopies.Keys.SequenceEqual(new[] { pcPath }) && folderEval.ExportPaths.Length == 2,
                "Folder target preserves mobile link and excludes nested source and overridden controller");
            config.subrelease = true;
            Check(PackageFilename.Resolve(config, DateTime.Now).filename.EndsWith("v1.1.unitypackage"), "Subrelease starts after v1");
            var minor = PackageExport.Export(config, Eval(config), allowWarnings: true);
            var replaced = PackageExport.Export(config, Eval(config), allowWarnings: true, replacePath: minor);
            Check(minor == replaced && File.Exists(output) && File.ReadAllText(Path.Combine(releaseDir, Path.GetFileNameWithoutExtension(minor) +
                DependencyReport.TextSuffix)).Contains(DependencyReport.Hash(minor)), "Re-export keeps version and updates checksum");
            config.subrelease = false;
            config.embedInstaller = true;
            var setup = PackageExport.Export(config, Eval(config), allowWarnings: true);
            Check(setup.EndsWith("v2.unitypackage"), "Next major version after subrelease");
            var versionDir = Path.Combine(releaseDir, "Versions"); Directory.CreateDirectory(versionDir);
            foreach (var v in new[] { "2.99", "3", "3.2", "3.10" })
                File.WriteAllText(Path.Combine(versionDir, "Avatar v" + v + ".unitypackage"), "");
            Check(PackageFilename.ResolveName("Avatar <version>", versionDir, DateTime.Now, true) == "Avatar v3.11.unitypackage" &&
                PackageFilename.ResolveName("Avatar <version>", versionDir, DateTime.Now) == "Avatar v4.unitypackage", "Numeric subrelease ordering and major reset");
            // Only the disposable fixture substitutes the saved bytes into its synthetic PC asset.
            File.WriteAllText(pcPath, eval.layout.prefabCopies[pcPath]);
            AssetDatabase.ImportAsset(pcPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(mobilePath, ImportAssetOptions.ForceSynchronousImport);
            pc = AssetDatabase.LoadAssetAtPath<GameObject>(pcPath);
            var mobile = AssetDatabase.LoadAssetAtPath<GameObject>(mobilePath);
            Check(PrefabUtility.GetPrefabAssetType(pc) == PrefabAssetType.Regular &&
                pc.GetComponentInChildren<BoxCollider>().size == Vector3.one * 2, "PC becomes standalone and retains overrides");
            Check(PrefabUtility.GetPrefabAssetType(mobile) == PrefabAssetType.Variant &&
                PrefabUtility.GetCorrespondingObjectFromSource(mobile) == pc &&
                mobile.GetComponentInChildren<BoxCollider>().size == Vector3.one * 3, "Mobile remains a variant with its own component overrides");
        }
        private static void CheckControllerReachability(AnimationClip shared)
        {
            const string path = Root + "/Shared/Reachability.controller";
            const string oldClipPath = Root + "/Shared/Detached.anim";
            var oldClip = new AnimationClip();
            AssetDatabase.CreateAsset(oldClip, oldClipPath);
            var probe = AnimatorController.CreateAnimatorControllerAtPath(path);
            probe.AddMotion(shared);
            var detached = new BlendTree { name = "Old blink tree", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(detached, probe);
            detached.AddChild(oldClip, 0f);
            detached.AddChild(shared, 1f);
            EditorUtility.SetDirty(detached);
            AssetDatabase.SaveAssets();
            resolver.Invalidate();

            var selection = new PackageConfiguration();
            selection.rules.Add(Explicit(RuleType.IncludeFiles, path));
            var before = Eval(selection);
            Check(!before.assets.ContainsKey(oldClipPath), "Clips referenced only by an orphan blend tree are ignored");
            Check(before.ExportPaths.Contains(AssetDatabase.GetAssetPath(shared)), "A clip shared with a connected state remains included");
            Check(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(detached, out _, out long detachedId), "Saved blend tree has a persistent ID");
            var linked = resolver.LinkedObjects(path, new[] { detachedId });
            Check(linked.paths.Contains(oldClipPath), "An explicit foreign reference can enter a disconnected subasset");
            var local = DependencyResolver.ControllerCopy(path, new[] { detachedId }, out var keep);
            Check(keep.Contains(detachedId) && local.Contains(AssetDatabase.AssetPathToGUID(oldClipPath)), "Controller copy retains referenced subassets");
            var pruned = DependencyResolver.ControllerCopy(path, Array.Empty<long>(), out _);
            Check(!pruned.Contains(AssetDatabase.AssetPathToGUID(oldClipPath)), "Unreferenced objects are left out of the isolated copy");

            var parent = new BlendTree { name = "Current blink tree" };
            AssetDatabase.AddObjectToAsset(parent, probe);
            parent.AddChild(detached, 0f);
            probe.AddMotion(parent);
            EditorUtility.SetDirty(parent);
            AssetDatabase.SaveAssets();
            resolver.Invalidate();
            Check(Eval(selection).ExportPaths.Contains(oldClipPath), "Reconnecting a nested blend tree restores its clip dependency");
        }

        private static void RunTests()
        {
            foreach (var name in new[] { "Names", "Original", "Bulk", "OtherOriginal" })
            {
                var directory = Path.Combine(Output, name);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            if (AssetDatabase.IsValidFolder(Root)) AssetDatabase.DeleteAsset(Root);
            Directory.CreateDirectory(Root + "/Avatar/_SOURCE/Nested");
            Directory.CreateDirectory(Root + "/Shared");
            Write(Root + "/Avatar/Readme.txt"); Write(Root + "/Avatar/Notes.txt");
            Write(Root + "/Avatar/_SOURCE/design.spp"); Write(Root + "/Avatar/_SOURCE/Nested/Keep.txt");
            Write(Root + "/Unrelated.txt");
            const string oldGuid = "12345678901234567890123456789012";
            const string newGuid = "abcdefabcdefabcdefabcdefabcdefab";
            var references = "  m_Texture: {fileID: 8900000, guid: " + oldGuid + ", type: 3}\n" +
                "  id: " + oldGuid + ":8900000\n  unrelated: " + oldGuid + "\n" +
                "  m_Motion: {fileID: -42, guid: " + oldGuid + ", type: 2}\n";
            var updated = DependencyReplacement.Rewrite(references, oldGuid, id => id == "8900000" ? newGuid + ":8900001" : null);
            Check(updated.Contains("m_Texture: {fileID: 8900001, guid: " + newGuid) && updated.Contains("id: " + newGuid + ":8900001") &&
                updated.Contains("unrelated: " + oldGuid) && updated.Contains("-42, guid: " + oldGuid), "Rewrite only the intended texture and wrapper reference");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var texture = new Texture2D(2, 2); texture.SetPixel(0, 0, Color.red); texture.Apply();
            AssetDatabase.CreateAsset(texture, Root + "/Shared/Texture.asset");
            var material = new Material(Shader.Find("Unlit/Texture")); material.mainTexture = texture;
            AssetDatabase.CreateAsset(material, Root + "/Shared/Material.mat");
            var clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, Root + "/Shared/Idle.anim");
            CheckControllerReachability(clip);
            var scriptPaths = new HashSet<string>();
            resolver.InspectScriptSource(Root + "/Avatar/Credits.cs",
                "// ignored = \"Assets/ExportTest/Unrelated.txt\";\nvar font = Path.Combine(dir, \"Readme.txt\");\n" +
                "var splash = \"Assets/ExportTest/Shared/Texture.asset\";", scriptPaths, new DependencyInfo());
            Check(scriptPaths.Contains(Root + "/Avatar/Readme.txt") && scriptPaths.Contains(Root + "/Shared/Texture.asset")
                && !scriptPaths.Contains(Root + "/Unrelated.txt"), "Resolve script-relative and literal paths while ignoring comments");
            var controller = AnimatorController.CreateAnimatorControllerAtPath(Root + "/Shared/Controller.controller");
            controller.AddMotion(clip);
            var wrappedClip = new AnimationClip(); AssetDatabase.CreateAsset(wrappedClip, Root + "/Shared/GuidOnly.anim");
            var go = new GameObject("Exporter fixture");
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<Animator>().runtimeAnimatorController = controller;
            var fixtureType = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("VF.Tests.ExporterFixture")).First(t => t != null);
            var component = go.AddComponent(fixtureType);
            var featureType = fixtureType.GetNestedType("Feature");
            var wrapperType = fixtureType.GetNestedType("GuidReference");
            var feature = Activator.CreateInstance(featureType); var wrapper = Activator.CreateInstance(wrapperType);
            featureType.GetField("next").SetValue(feature, feature);
            wrapperType.GetField("id").SetValue(wrapper, AssetDatabase.AssetPathToGUID(Root + "/Shared/GuidOnly.anim") + ":7400000");
            featureType.GetField("wrapped").SetValue(feature, wrapper); fixtureType.GetField("feature").SetValue(component, feature);
            fixtureType.GetField("reference").SetValue(component, texture);
            var externalType = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("ExporterExternalMarker")).First(t => t != null);
            go.AddComponent(externalType);
            PrefabUtility.SaveAsPrefabAsset(go, Root + "/Avatar/Avatar.prefab"); Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); resolver.Invalidate();

            var config = new PackageConfiguration();
            Check(Eval(config).assets.Count == 0, "New configuration and tree are empty");
            config.rules.Add(Explicit(RuleType.ExcludeFolders, Root + "/Avatar"));
            Check(Eval(config).assets.Count == 0, "Exclusion-only configuration cannot populate unrelated assets");
            config.rules.Clear(); config.rules.Add(Explicit(RuleType.IncludeFolders, Root + "/Avatar"));
            var result = Eval(config);
            Check(result.ExportPaths.Contains(Root + "/Avatar/Readme.txt"), "Folder inclusion populates export set");
            Check(result.ExportPaths.Contains(Root + "/Shared/Texture.asset") && result.ExportPaths.Contains(Root + "/Shared/Idle.anim"), "Prefab discovers transitive material, texture, controller and clip outside its folder");
            Check(result.ExportPaths.Contains(Root + "/Shared/GuidOnly.anim"), "Managed reference GUID-only wrapper discovers animation clip");
            Check(!result.ExportPaths.Contains(Root + "/Unrelated.txt") && !result.ExportPaths.Any(p => p.Contains("UnrelatedScript")), "Unrelated assets and scripts are not added");
            Check(result.packages.Any(p => p.id == "com.rycia.exporter-test" && p.version == "1.2.3") && !result.ExportPaths.Any(p => p.StartsWith("Packages/")), "External package metadata is identified without redistribution");
            Check(!result.packages.Any(p => p.id == "com.rycia.exporter-transitive"), "Manifest-only packages stay out of Tree View");
            Check(result.packages.All(p => result.assets.Values.Any(a => a.external && a.requiredBy.Count > 0 &&
                a.path.StartsWith("Packages/" + p.id + "/"))), "Every package row has an actual referenced file");
            var generated = Root + "/_LockedShaderCache";
            var baked = generated + "/Optimized.txt";
            Write(baked);
            AssetDatabase.Refresh(); resolver.Invalidate();
            var protection = new PackageConfiguration();
            protection.rules.Add(Explicit(RuleType.IncludeFolders, Root));
            protection.rules.Add(Explicit(RuleType.IncludeFiles, baked));
            var protectedResult = Eval(protection);
            Check(!protectedResult.assets.ContainsKey(generated) && !protectedResult.ExportPaths.Contains(baked),
                "Parent and individual file inclusions cannot bypass generated shader protection");
            protection.rules.Add(Explicit(RuleType.IncludeFolders, generated));
            var overrideResult = Eval(protection);
            Check(overrideResult.ExportPaths.Contains(baked) && overrideResult.shaders.includedCaches.Contains(generated),
                "An explicit cache folder inclusion is visible and marked for review");
            protection.rules.Last().enabled = false;
            Check(!Eval(protection).assets.ContainsKey(baked) && ShaderGuard.IsCacheName("_OptimizedShaders") &&
                ShaderGuard.IsCacheName("Mochie - Optimised Shaders") && ShaderGuard.IsCacheName("ValueFactory_Locked-Shader_Cache"),
                "Disabled overrides and spelling variations retain protection");
            Check(result.assets[Root + "/Shared/Texture.asset"].requiredBy.Contains(Root + "/Shared/Material.mat") &&
                result.assets[Root + "/Shared/Texture.asset"].origins.Contains(Root + "/Avatar/Avatar.prefab"), "Dependency inspector records direct referrers and originating prefab");

            var toggle = config.Duplicate();
            toggle.rules.Add(Pattern(RuleType.ExcludeFoldersByName, "_SOURCE"));
            var native = new PackageTree(toggle, Eval(toggle), (paths, include) => TreeRuleEdits.Apply(toggle, paths, include), () => { });
            native.ExpandAll();
            var design = native.GetRows().Single(row => row.displayName == "design.spp");
            native.SetSelection(new[] { design.id });
            Check(native.SelectionExplanation.Contains("Pattern exclusion") && toggle.rules.Count == 2,
                "Selecting an excluded row leaves its two ordered rules unchanged");
            toggle.rules[1].enabled = false;
            var restored = Eval(toggle);
            native.Update(restored);
            Check(native.SelectionExplanation.Contains("Included by folder") && restored.ExportPaths.Contains(Root + "/Avatar/_SOURCE/design.spp"),
                "Disabling the pattern in Rule View restores the selected native tree row and the export path");
            toggle.rules[1].enabled = true;
            native.Update(Eval(toggle));
            Check(native.SelectionExplanation.Contains("Pattern exclusion") && native.SelectedPaths.Single() == Root + "/Avatar/_SOURCE/design.spp",
                "Re-enabling the pattern updates the same selected tree row");
            native.SetSelection(native.GetRows().Where(row => row.displayName == "Readme.txt" || row.displayName == "Notes.txt").Select(row => row.id).ToArray());
            TreeRuleEdits.Apply(toggle, native.SelectedPaths, false);
            Check(toggle.rules.Count == 3 && toggle.rules[2].type == RuleType.ExcludeFiles && toggle.rules[2].references.Count == 2,
                "Native multiselection creates one ordered rule with both files");

            TreeRuleEdits.Apply(config, new[] { Root + "/Avatar/Readme.txt", Root + "/Avatar/Notes.txt" }, false);
            Check(config.rules.Count == 2 && config.rules[1].type == RuleType.ExcludeFiles && config.rules[1].references.Count == 2, "Multiple tree removals produce one grouped exclusion rule");
            result = Eval(config);
            Check(!result.ExportPaths.Contains(Root + "/Avatar/Notes.txt") && result.assets.ContainsKey(Root + "/Avatar/Notes.txt"), "Tree exclusion changes evaluation and leaves excluded row visible");
            TreeRuleEdits.Apply(config, new[] { Root + "/Avatar/_SOURCE" }, false);
            Write(Root + "/Avatar/_SOURCE/New.spp"); Write(Root + "/Avatar/New.txt");
            AssetDatabase.Refresh(); resolver.Invalidate(); result = Eval(config);
            Check(!result.ExportPaths.Contains(Root + "/Avatar/_SOURCE/New.spp") && result.assets.ContainsKey(Root + "/Avatar/_SOURCE/New.spp"), "Recursive folder removal covers future contents");
            Check(result.ExportPaths.Contains(Root + "/Avatar/New.txt"), "New assets enter existing folder inclusion automatically");
            config.rules.Add(Pattern(RuleType.ExcludeFoldersByName, "_source"));
            TreeRuleEdits.Apply(config, new[] { Root + "/Avatar/_SOURCE/Nested/Keep.txt" }, true);
            result = Eval(config);
            Check(result.ExportPaths.Contains(Root + "/Avatar/_SOURCE/Nested/Keep.txt") && !result.ExportPaths.Contains(Root + "/Avatar/_SOURCE/design.spp"), "Case-insensitive recursive pattern exclusion permits a later file exception");
            var exception = config.rules.Last(); config.rules.Remove(exception); config.rules.Insert(0, exception);
            Check(!Eval(config).ExportPaths.Contains(Root + "/Avatar/_SOURCE/Nested/Keep.txt"), "Rule reordering changes precedence");
            config.rules.Remove(exception); config.rules.Add(exception);
            config.rules.Add(Explicit(RuleType.ExcludeFiles, Root + "/Shared/Material.mat")); result = Eval(config);
            Check(result.assets[Root + "/Shared/Material.mat"].Conflict && !result.ExportPaths.Contains(Root + "/Shared/Material.mat"), "Explicit exclusion wins over required dependency and creates conflict");
            TreeRuleEdits.Apply(config, new[] { Root + "/Shared/Material.mat" }, true);
            Check(Eval(config).assets[Root + "/Shared/Material.mat"].included, "Tree restoration appends an inclusion rule and resolves conflict");
            config.rules.Add(Explicit(RuleType.ExcludeFiles, Root + "/Unrelated.txt"));
            Check(!Eval(config).assets.ContainsKey(Root + "/Unrelated.txt"), "Out-of-scope exclusion does not expand the tree");

            foreach (var match in new[] { NameMatch.Exact, NameMatch.Contains, NameMatch.StartsWith, NameMatch.EndsWith, NameMatch.Wildcard, NameMatch.Regex })
            {
                var patterns = new[] { "New.txt", "ew.t", "New", ".txt", "N?w.*", "^New\\.txt$" };
                var single = new PackageConfiguration(); single.rules.Add(Pattern(RuleType.IncludeFilesByName, patterns[(int)match], match));
                Check(Eval(single).ExportPaths.Contains(Root + "/Avatar/New.txt"), "Name matcher: " + match);
            }
            var extensionConfig = new PackageConfiguration(); extensionConfig.rules.Add(Pattern(RuleType.IncludeFilesByExtension, ".TXT"));
            extensionConfig.rules[0].scope = AssetReference.FromPath(Root + "/Avatar");
            Check(Eval(extensionConfig).ExportPaths.Contains(Root + "/Avatar/New.txt") && !Eval(extensionConfig).assets.ContainsKey(Root + "/Unrelated.txt"), "Extension matching honors case and folder scope");
            var invalid = new PackageConfiguration(); invalid.rules.Add(Pattern(RuleType.IncludeFilesByName, "[", NameMatch.Regex));
            Check(Eval(invalid).Invalid, "Invalid regex is reported safely");

            var moving = new PackageConfiguration(); moving.rules.Add(Explicit(RuleType.IncludeFiles, Root + "/Avatar/New.txt"));
            var originalGuid = moving.rules[0].references[0].guid;
            Check(AssetDatabase.MoveAsset(Root + "/Avatar/New.txt", Root + "/Shared/Moved.txt") == "", "Fixture asset moved through AssetDatabase");
            resolver.Invalidate();
            Check(Eval(moving).ExportPaths.Contains(Root + "/Shared/Moved.txt") && moving.rules[0].references[0].guid == originalGuid, "Explicit GUID rule survives asset move and rename");
            AssetDatabase.DeleteAsset(Root + "/Shared/Moved.txt"); resolver.Invalidate();
            Check(Eval(moving).Invalid && moving.rules[0].references[0].guid == originalGuid, "Deleted reference remains stored and is flagged missing");

            var names = Path.Combine(Output, "Names"); Directory.CreateDirectory(names);
            foreach (var path in Directory.GetFiles(names, "*.unitypackage")) File.Delete(path);
            var date = new DateTime(2026, 12, 11);
            Check(PackageFilename.ResolveName("ExampleAvatar <version>", names, date) == "ExampleAvatar v1.unitypackage", "Version starts at v1");
            File.WriteAllText(Path.Combine(names, "ExampleAvatar v2.unitypackage"), ""); File.WriteAllText(Path.Combine(names, "ExampleAvatar v16.unitypackage"), "");
            File.WriteAllText(Path.Combine(names, "Other v900.unitypackage"), "");
            Check(PackageFilename.ResolveName("ExampleAvatar <version>", names, date) == "ExampleAvatar v17.unitypackage", "Numeric highest version wins across gaps; unrelated names ignored");
            File.WriteAllText(Path.Combine(names, "ExampleAvatar v17.unitypackage"), ""); File.Delete(Path.Combine(names, "ExampleAvatar v17.unitypackage"));
            Check(PackageFilename.ResolveName("ExampleAvatar <version>", names, date) == "ExampleAvatar v17.unitypackage", "Deleting latest release allows version reuse");
            File.WriteAllText(Path.Combine(names, "ExampleAvatar v3 - 2025-01-02.unitypackage"), "");
            Check(PackageFilename.ResolveName("ExampleAvatar <version> - <yyyy/mm/dd>", names, date) == "ExampleAvatar v4 - 2026-12-11.unitypackage", "Combined date/version counts releases across different dates");
            Check(PackageFilename.ResolveName("<mm/dd/yyyy> <dd/mm/yyyy> <yy/mm/dd> <yyyy>", names, date) == "12-11-2026 11-12-2026 26-12-11 2026.unitypackage", "All requested date formats and combined placeholders resolve");
            Check(PackageFilename.ResolveName("<yyyy/m/d>", names, new DateTime(2026, 1, 2)) == "2026-01-02.unitypackage", "Months and days are always zero-padded");
            var rejected = false; try { PackageFilename.ResolveName("Bad <time>", names, date); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "Unsupported placeholders are rejected");
            Check(PackageFilename.EffectiveDirectory("", out var warning) == Application.dataPath.Replace('/', Path.DirectorySeparatorChar) && warning == null, "Empty directory defaults to Assets");
            PackageFilename.EffectiveDirectory(Path.Combine(names, "missing"), out warning); Check(warning != null, "Unavailable export directory reports fallback warning");

            var original = Path.Combine(Output, "Original"); var bulk = Path.Combine(Output, "Bulk"); Directory.CreateDirectory(original); Directory.CreateDirectory(bulk);
            config.filename = "Fixture <version> - <yyyy/mm/dd>"; config.directory = original;
            var export = PackageExport.Export(config, Eval(config), bulk, true);
            Check(File.ReadAllBytes(export).SequenceEqual(File.ReadAllBytes(Path.Combine(bulk, Path.GetFileName(export)))), "Bulk destination receives identical bytes and matching filename");
            Check(config.directory == original, "Bulk export leaves original directory unchanged");
            Check(!config.exportDependencies && !File.Exists(Path.ChangeExtension(export, "alcomrepositories")),
                "Companion files are opt-in for each configuration");
            var documented = config.Duplicate();
            documented.filename = "Guide <version>";
            documented.exportDependencies = true;
            var guideEvaluation = Eval(documented);
            var guide = new DependencyReport(documented, guideEvaluation, "Guide v1.unitypackage");
            Check(!guide.Guide(DateTimeOffset.Now).Contains("OPTIONAL DEPENDENCIES"), "Empty optional sections are omitted");
            Check(guide.rows.Count == 2 && guide.rows.All(r => File.Exists("Packages/" + r.package.id + "/package.json")),
                "Only the two physical fixture package folders are eligible");
            Check(guide.rows.Any(r => r.package.id == "com.rycia.exporter-test" && r.used && r.selected) &&
                guide.rows.Any(r => r.package.id == "com.rycia.exporter-transitive" && r.indirect && r.used && r.selected &&
                    r.requiredBy.Contains("Exporter External Fixture (com.rycia.exporter-test)")),
                "Guide defaults include dependencies of referenced packages");
            var shaderConfig = documented.Duplicate();
            var pro = new ManualDependency { name = "Poiyomi Pro", version = "11.0.59",
                vpmListing = true, source = "https://poiyomi.github.io/vpm/index.json" };
            shaderConfig.manualDependencies.Add(pro);
            var editions = new DependencyReport(shaderConfig, guideEvaluation, "Shader.unitypackage");
            Check(editions.Guide(DateTimeOffset.Now).Contains("Poiyomi Pro 11.0.59 or Poiyomi Toon") &&
                editions.listings.SequenceEqual(new[] { pro.source }) && editions.rows.Count == guide.rows.Count,
                "Toon is a guide alternative without a second package or listing");
            shaderConfig.poiyomiProOnly = true;
            var proGuide = new DependencyReport(shaderConfig, guideEvaluation, "Shader.unitypackage").Guide(DateTimeOffset.Now);
            Check(proGuide.Contains("Poiyomi Pro 11.0.59") && !proGuide.Contains("Poiyomi Toon"), "Pro-only packages omit the Toon alternative");
            const string listing = "https://example.org/index.json";
            documented.dependencyOverrides.Add(new DependencyOverride { id = "com.rycia.exporter-transitive",
                choice = DependencyChoice.Include, link = DependencyLink.VpmListing, url = listing });
            documented.dependencyOverrides.Add(new DependencyOverride { id = "com.rycia.exporter-test",
                link = DependencyLink.VpmListing, url = listing });
            documented.manualDependencies.Add(new ManualDependency { name = "FinalIK", author = "Fixture Author",
                version = "2.0", source = "Unity Asset Store" });
            documented.manualDependencies.Add(new ManualDependency { name = "Optional helper", optional = true,
                version = "1.0.0-beta.1", vpmListing = true, source = listing });
            documented.manualDependencies.Add(new ManualDependency { name = "Disabled helper", enabled = false });
            var guideArchive = PackageExport.Export(documented, guideEvaluation, bulk, true);
            Check(!documented.embedInstaller && EditorPrefs.GetString(PackageExport.HistoryKey(documented)) == guideArchive,
                "Setup starts off and last export points to the original bulk output");
            var recipe = CommissionSetup.Recipe(new DependencyReport(documented, guideEvaluation, "Commission.unitypackage"));
            Check(recipe["roots"].Count() == 1 && (string)recipe["roots"][0] == "com.rycia.exporter-test" &&
                recipe["pins"]["com.rycia.exporter-transitive"] != null && recipe["extras"].Any(p => (string)p == "com.rycia.exporter-transitive") &&
                recipe["manual"].Count() == 2, "Selected extras have pins, while entries without VPM IDs remain manual");
            var textName = Path.Combine(original, guide.GuideName);
            var repoName = Path.Combine(original, guide.RepositoriesName);
            var content = File.ReadAllText(textName);
            Check(content.Contains("SHA-256: " + DependencyReport.Hash(guideArchive)) &&
                content.Contains("https://vpm.rycia-soulblight.net/index.json"), "Guide identifies the final archive and VPM listing");
            var optionalStart = content.IndexOf("OPTIONAL DEPENDENCIES", StringComparison.Ordinal);
            Check(content.Contains("FinalIK 2.0") && content.IndexOf("FinalIK 2.0", StringComparison.Ordinal) < optionalStart &&
                content.Contains("Author - Fixture Author") && content.Contains("Source - Unity Asset Store") &&
                content.IndexOf("Optional helper 1.0.0-beta.1", StringComparison.Ordinal) > optionalStart &&
                content.Contains("PRERELEASE PACKAGES") && !content.Contains("Disabled helper") && !content.Contains("\u2014"),
                "Manual dependencies follow their section, source type, version and enabled flag");
            Check(content.Contains("Exporter External Fixture 1.2.3") && content.Contains(Application.unityVersion) &&
                content.IndexOf("com.rycia.exporter-transitive", StringComparison.Ordinal) > content.IndexOf("OPTIONAL DEPENDENCIES", StringComparison.Ordinal) &&
                File.ReadAllLines(repoName).SequenceEqual(new[] { listing }), "Guide includes optional selections and deduplicates ALCOM listings");
            Check(File.ReadAllBytes(textName).SequenceEqual(File.ReadAllBytes(Path.Combine(bulk, guide.GuideName))) &&
                File.ReadAllBytes(repoName).SequenceEqual(File.ReadAllBytes(Path.Combine(bulk, guide.RepositoriesName))),
                "Both destinations receive identical guide and repository files");
            Check(DependencyReport.IsGenerated(textName) && DependencyReport.IsGenerated(repoName), "Exporter recognizes companion files for exclusion");
            documented.dependencyOverrides.Last().choice = DependencyChoice.Omit;
            var withoutUsed = new DependencyReport(documented, guideEvaluation, "Guide v2.unitypackage");
            Check(!withoutUsed.Guide(DateTimeOffset.Now).Contains("Exporter External Fixture") &&
                guideEvaluation.packages.Any(p => p.id == "com.rycia.exporter-test"), "Omitting a reported dependency preserves the asset graph");
            File.WriteAllText(Path.Combine(bulk, withoutUsed.GuideName), "keep");
            rejected = false;
            try { PackageExport.Export(documented, guideEvaluation, bulk, true); } catch (IOException) { rejected = true; }
            Check(rejected && !File.Exists(Path.Combine(original, "Guide v2.unitypackage")) &&
                File.ReadAllText(Path.Combine(bulk, withoutUsed.GuideName)) == "keep", "A bulk guide collision stops export before any overwrite");
            var contaminated = Path.Combine(Output, "ExtraEntries.unitypackage");
            AssetDatabase.ExportPackage(new[] { Root + "/Avatar/Readme.txt", Root + "/Unrelated.txt" }, contaminated, ExportPackageOptions.Default);
            var filtered = PackageArchive.Prepare(contaminated, new[] { Root + "/Avatar/Readme.txt" }, out var removed);
            Check(removed > 0 && filtered != contaminated, "Archive guard removes unexpected native exporter entries");
            Check(PackageArchive.Prepare(filtered, new[] { Root + "/Avatar/Readme.txt" }, out removed) == filtered && removed == 0, "Filtered archive contains exactly the requested GUID entries");
            var missingRejected = false;
            try { PackageArchive.Prepare(contaminated, new[] { Root + "/Avatar/Notes.txt" }, out removed); } catch (IOException) { missingRejected = true; }
            Check(missingRejected, "Archive guard rejects missing requested assets");
            File.WriteAllText(Path.Combine(Output, "export-path.txt"), export);
            File.WriteAllLines(Path.Combine(Output, "expected-assets.txt"), Eval(config).ExportPaths);
            var fixedName = new PackageConfiguration { filename = "Collision", directory = original, rules = new List<ExportRule> { Explicit(RuleType.IncludeFiles, Root + "/Avatar/Readme.txt") } };
            var fixedExport = PackageExport.Export(fixedName, Eval(fixedName), original, true);
            var rewrite = fixedName.Duplicate();
            rewrite.rewrites.Add(new ExportRewrite { source = AssetReference.FromPath(Root), destination = "Assets/General" });
            rewrite.rewrites.Add(new ExportRewrite { source = AssetReference.FromPath(Root + "/Avatar"), destination = "Assets/Client/Art" });
            var mapped = Eval(rewrite);
            Check(mapped.ExportPaths.Single() == Root + "/Avatar/Readme.txt" &&
                mapped.layout.Output(mapped.ExportPaths.Single()) == "Assets/Client/Art/Readme.txt", "Nested rewrite runs after evaluation");
            var rewrittenArchive = PackageArchive.Prepare(fixedExport, mapped.ExportPaths, out _, mapped.layout);
            Check(File.Exists(rewrittenArchive) && rewrittenArchive != fixedExport, "Rewrite creates an independent output archive");
            rewrite.rewrites[0].destination = "Assets/../invalid";
            Check(Eval(rewrite).Invalid, "Unsafe rewrite destinations block export");
            AssetDatabase.CreateFolder(Root, "Empty");
            AssetDatabase.CreateFolder(Root + "/Empty", "Implicit");
            resolver.Invalidate();
            var empty = new PackageConfiguration { rules = new List<ExportRule> { Explicit(RuleType.IncludeFolders, Root + "/Empty") } };
            Check(Eval(empty).layout.empty.SequenceEqual(new[] { Root + "/Empty" }), "Only explicitly selected empty folders survive");
            Check(File.Exists(fixedExport), "Same original and bulk destination produces one package");
            rejected = false; try { PackageExport.Export(fixedName, Eval(fixedName), null, true); } catch (IOException) { rejected = true; }
            Check(rejected, "Existing original package is never overwritten");
            fixedName.filename = "BulkCollision"; File.WriteAllText(Path.Combine(bulk, "BulkCollision.unitypackage"), "sentinel");
            rejected = false; try { PackageExport.Export(fixedName, Eval(fixedName), bulk, true); } catch (IOException) { rejected = true; }
            Check(rejected && !File.Exists(Path.Combine(original, "BulkCollision.unitypackage")), "Bulk collision is detected before original export");
            File.Copy(export, Root + "/Avatar/Old.unitypackage"); AssetDatabase.Refresh(); resolver.Invalidate();
            Check(!Eval(config).ExportPaths.Any(p => p.EndsWith(".unitypackage")), "Previously exported packages are excluded from future packages");
            var other = config.Duplicate(); other.directory = Path.Combine(Output, "OtherOriginal"); Directory.CreateDirectory(other.directory);
            var reviewRequired = false;
            try { PackageExport.Export(config, Eval(config)); } catch (OperationCanceledException) { reviewRequired = true; }
            Check(reviewRequired, "Unattended export cannot bypass dependency review");
            var simpleA = new PackageConfiguration { filename = "All A <version>", directory = original, rules = new List<ExportRule> { Explicit(RuleType.IncludeFiles, Root + "/Avatar/Readme.txt") } };
            var simpleB = simpleA.Duplicate(); simpleB.filename = "All B <version>"; simpleB.directory = other.directory;
            PackageExport.Run(new[] { simpleA, simpleB }, resolver).GetAwaiter().GetResult();
            Check(File.Exists(Path.Combine(original, "All A v1.unitypackage")) && File.Exists(Path.Combine(other.directory, "All B v1.unitypackage")), "Export All respects each configuration's original directory");
            var tree = new PackageTree(config, Eval(config), (paths, include) => TreeRuleEdits.Apply(config, paths, include), () => { });
            Check(tree != null, "Native TreeView constructs from the evaluated shared configuration");
            var settings = ExporterSettings.instance; settings.packages.Clear(); settings.packages.Add(config); settings.Persist();
            Check(File.Exists("ProjectSettings/RyciaPackageExporter.asset"), "Configuration persists outside Assets and package installation");
            var savedFilename = config.filename;
            Undo.IncrementCurrentGroup();
            Undo.RegisterCompleteObjectUndo(settings, "Validation rename"); settings.packages[0].filename = "Changed";
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            Check(settings.packages[0].filename == savedFilename, "Configuration edits support Undo");
            settings.Persist();
        }
        public static void VerifyPersistence()
        {
            RunChecked(() =>
            {
                var settings = ExporterSettings.instance;
                Check(settings.packages.Count == 1 && settings.packages[0].rules.Count > 4, "Configuration and ordered rules survive Editor restart and recompilation");
                Check(settings.packages[0].filename.StartsWith("Fixture <version>"), "Filename placeholders persist across restart");
                Check(Eval(settings.packages[0]).ExportPaths.Contains(Root + "/Avatar/Avatar.prefab"), "Persisted GUID references reevaluate after restart");
            }, "persistence.json");
        }
        public static void Import()
        {
            if (!Application.dataPath.Contains("PackageExporterValidation")) throw new Exception("Use a disposable validation project.");
            SessionState.SetBool("RyciaValidation.ImportPending", true);
            SessionState.SetFloat("RyciaValidation.ImportDeadline", (float)EditorApplication.timeSinceStartup + 180);
            EditorApplication.update += AwaitImport;
            AssetDatabase.ImportPackage(File.ReadAllText("import-path.txt"), false);
            // ImportPackage queues work and may reload assemblies. The Editor loop must continue without -quit.
        }
        private static void AwaitImport()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Avatar/Avatar.prefab");
            if (prefab != null && prefab.GetComponents<Component>().All(c => c != null))
            {
                EditorApplication.update -= AwaitImport;
                SessionState.SetBool("RyciaValidation.ImportPending", false);
                VerifyImport();
            }
            else if (EditorApplication.timeSinceStartup > SessionState.GetFloat("RyciaValidation.ImportDeadline", 0))
            {
                EditorApplication.update -= AwaitImport;
                SessionState.SetBool("RyciaValidation.ImportPending", false);
                RunChecked(() => { throw new Exception("Package import did not finish with valid scripts within 180 seconds."); }, "import-verified.json");
            }
        }
        [MenuItem("Rycia/Validation/Reset fixture and open exporter")]
        public static void OpenDemo()
        {
            if (!Application.dataPath.Contains("PackageExporterValidation")) throw new Exception("Use a disposable validation project.");
            var configuration = new PackageConfiguration { filename = "Fixture <version>", directory = Path.Combine(Output, "Original") };
            configuration.rules.Add(Explicit(RuleType.IncludeFolders, Root + "/Avatar"));
            configuration.rules.Add(Pattern(RuleType.ExcludeFoldersByName, "_SOURCE"));
            ExporterSettings.instance.packages = new List<PackageConfiguration> { configuration };
            ExporterSettings.instance.Persist();
            ryPackageExporter.Open();
        }
        public static void VerifyImport()
        {
            RunChecked(() =>
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Avatar/Avatar.prefab");
                Check(prefab != null && prefab.GetComponents<Component>().All(c => c != null), "Clean imported prefab has no missing scripts with required external package installed");
                Check(prefab.GetComponent<MeshRenderer>().sharedMaterial.mainTexture != null, "Clean import preserves material and texture references");
                Check(prefab.GetComponent<Animator>().runtimeAnimatorController.animationClips.Length > 0, "Clean import preserves controller and clip references");
                Check(Eval(new PackageConfiguration { rules = new List<ExportRule> { Explicit(RuleType.IncludeFiles, Root + "/Avatar/Avatar.prefab") } }).ExportPaths.Contains(Root + "/Shared/GuidOnly.anim"), "Clean import preserves GUID-wrapper references");
            }, "import-verified.json");
        }
    }
}
