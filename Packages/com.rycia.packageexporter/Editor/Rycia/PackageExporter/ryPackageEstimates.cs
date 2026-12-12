using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rycia.PackageExporter
{
    internal sealed class PackageEstimates
    {
        private readonly Evaluation evaluation;
        private readonly Dictionary<string, string> prefabs = new Dictionary<string, string>();
        private readonly Dictionary<Texture, Usage> textures = new Dictionary<Texture, Usage>();
        private string materials;
        public bool expanded;
        public readonly GUIContent Header;
        private const string Hint = "Approximate resident texture memory, counting shared textures once. Prefabs add vertex and index buffers. PC uses Standalone, mobile uses Android. Excludes shader programs, runtime effects and generated avatar changes.";

        public PackageEstimates(Evaluation evaluation)
        {
            this.evaluation = evaluation;
            long raw = 0, estimate = 0;
            int missing = 0;
            foreach (var path in evaluation.ExportPaths)
            {
                try
                {
                    var bytes = new FileInfo(path).Length;
                    var meta = new FileInfo(path + ".meta");
                    var metadata = meta.Exists ? meta.Length : 0;
                    raw += bytes + metadata;
                    // Approximate gzip by source type without reading or compressing the whole project.
                    var ext = Path.GetExtension(path).ToLowerInvariant();
                    double ratio;
                    switch (ext)
                    {
                        case ".png": case ".jpg": case ".jpeg": case ".ogg": case ".mp3":
                        case ".zip": case ".mp4": case ".spp": ratio = .99; break;
                        case ".prefab": case ".unity": case ".anim": case ".controller": case ".mat":
                        case ".blendtree": ratio = .15; break;
                        case ".cs": case ".shader": case ".json": case ".txt": ratio = .33; break;
                        case ".fbx": case ".psd": ratio = .83; break;
                        default: ratio = .65; break;
                    }
                    estimate += (long)(bytes * ratio + metadata * .3) + 600;
                }
                catch (IOException) { missing++; }
                catch (UnauthorizedAccessException) { missing++; }
            }
            Header = new GUIContent(evaluation.ExportPaths.Length + " assets   ~" + EditorUtility.FormatBytes(estimate),
                "Estimated .unitypackage size from file types and typical compression. Source files with metadata: " +
                EditorUtility.FormatBytes(raw) + ". Actual compression and previews vary." + (missing == 0 ? "" : " Unreadable files: " + missing));
        }

        public void Draw()
        {
            expanded = EditorGUILayout.Foldout(expanded, new GUIContent("Estimated VRAM" +
                (materials == null ? "" : "   -   Materials   " + materials), Hint), true);
            if (!expanded) return;
            if (materials == null)
                materials = Estimate(evaluation.ExportPaths.Where(p => p.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                    .Select(AssetDatabase.LoadAssetAtPath<Material>), null);
            EditorGUILayout.LabelField(new GUIContent("Material textures   " + materials, Hint), EditorStyles.miniLabel);
            foreach (var path in evaluation.ExportPaths.Where(IsPrefab))
                EditorGUILayout.LabelField(new GUIContent(Path.GetFileName(path) + "   " + Prefab(path), path + "\n" + Hint), EditorStyles.miniLabel);
        }

        private static bool IsPrefab(string path) { return path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase); }
        public string Details(string path)
        {
            return IsPrefab(path) ? "\nEstimated VRAM   " + Prefab(path) : "";
        }

        private string Prefab(string path)
        {
            if (prefabs.TryGetValue(path, out var text)) return text;
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null) return prefabs[path] = "Unavailable";
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var shared = renderers.SelectMany(r => r.sharedMaterials).ToList();
            // Include material swaps from clips and serialized components, too.
            var pending = new Stack<string>();
            var seen = new HashSet<string>();
            pending.Push(path);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                if (!seen.Add(current) || !evaluation.assets.TryGetValue(current, out var asset)) continue;
                if (current.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                    shared.Add(AssetDatabase.LoadAssetAtPath<Material>(current));
                foreach (var child in asset.dependencies) pending.Push(child);
            }
            var meshes = root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                .Concat(renderers.OfType<SkinnedMeshRenderer>().Select(r => r.sharedMesh));
            return prefabs[path] = Estimate(shared, meshes);
        }

        private struct Usage { public long pc, mobile; }
        private string Estimate(IEnumerable<Material> materialsToCount, IEnumerable<Mesh> meshes)
        {
            try
            {
                long geometry = 0;
                if (meshes != null)
                    foreach (var mesh in meshes.Where(m => m != null).Distinct())
                    {
                        for (int i = 0; i < mesh.vertexBufferCount; i++)
                            geometry += (long)mesh.vertexCount * mesh.GetVertexBufferStride(i);
                        for (int i = 0; i < mesh.subMeshCount; i++)
                            geometry += (long)mesh.GetIndexCount(i) * (mesh.indexFormat == IndexFormat.UInt16 ? 2 : 4);
                    }
                long pc = geometry, mobile = geometry;
                var seen = new HashSet<Texture>();
                foreach (var mat in materialsToCount.Where(m => m != null && m.shader != null).Distinct())
                    foreach (var property in mat.GetTexturePropertyNames())
                    {
                        var texture = mat.GetTexture(property);
                        if (texture == null || !seen.Add(texture)) continue;
                        if (!textures.TryGetValue(texture, out var cost))
                            textures[texture] = cost = Measure(texture);
                        pc += cost.pc;
                        mobile += cost.mobile;
                    }
                return "PC ~" + EditorUtility.FormatBytes(pc) + "    Mobile ~" + EditorUtility.FormatBytes(mobile);
            }
            catch (Exception e) { return "Unavailable - " + e.Message; }
        }

        private static Usage Measure(Texture texture)
        {
            var path = AssetDatabase.GetAssetPath(texture);
            var importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || !(texture is Texture2D || texture is Cubemap))
            {
                var memory = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture);
                return new Usage { pc = memory, mobile = memory };
            }
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            if (texture is Cubemap)
            {
                // Convert the source layout to one face before applying platform limits.
                if (width == height * 6) width = height;
                else if (height == width * 6) height = width;
                else if (width * 3 == height * 4) width = height = width / 4;
                else if (height * 3 == width * 4) width = height = height / 4;
                else width = height = texture.width;
            }
            return new Usage {
                pc = Platform(importer, "Standalone", width, height, texture is Cubemap),
                mobile = Platform(importer, "Android", width, height, texture is Cubemap)
            };
        }

        private static long Platform(TextureImporter importer, string platform, int w, int h, bool cube)
        {
            var settings = importer.GetPlatformTextureSettings(platform);
            var limit = settings.overridden ? settings.maxTextureSize : importer.maxTextureSize;
            if (Math.Max(w, h) > limit)
            {
                float factor = (float)limit / Math.Max(w, h);
                w = Mathf.Max(1, Mathf.RoundToInt(w * factor));
                h = Mathf.Max(1, Mathf.RoundToInt(h * factor));
            }
            var format = (settings.overridden && settings.format != TextureImporterFormat.Automatic ?
                settings.format : importer.GetAutomaticFormat(platform)).ToString();
            int block = 1, bytes = 4;
            if (format.Contains("ASTC"))
            {
                block = new[] { 12, 10, 8, 6, 5, 4 }.FirstOrDefault(n => format.Contains(n + "x" + n));
                if (block == 0) block = 4;
                bytes = 16;
            }
            else if (format.StartsWith("DXT") || format.StartsWith("BC") || format.StartsWith("ETC") || format.StartsWith("EAC"))
            {
                block = 4;
                bytes = format.StartsWith("DXT1") || format == "BC4" || format.Contains("RGB4") ||
                    format == "ETC2_RGB" || format == "ETC2_RGBA1" || format == "EAC_R" || format == "EAC_R_SIGNED" ? 8 : 16;
            }
            else if (format == "Alpha8" || format == "R8") bytes = 1;
            else if (format == "RGB16" || format == "R16" || format == "RG16" || format == "RHalf" || format.EndsWith("4444")) bytes = 2;
            else if (format == "RGB24") bytes = 3;
            else if (format == "RGBAHalf" || format == "RGFloat" || format == "RGBA64") bytes = 8;
            else if (format == "RGBAFloat") bytes = 16;
            long sum = 0;
            while (true)
            {
                sum += (long)((w + block - 1) / block) * ((h + block - 1) / block) * bytes;
                if (!importer.mipmapEnabled || (w <= 1 && h <= 1)) break;
                w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
            }
            return sum * (cube ? 6 : 1);
        }
    }
}
