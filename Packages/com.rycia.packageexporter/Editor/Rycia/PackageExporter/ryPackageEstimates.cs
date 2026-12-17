using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rycia.PackageExporter
{
    internal sealed partial class PackageEstimates
    {
        private enum Category { Prefabs, Materials, Textures, Meshes, Controllers, Animations, Audio, Shaders, Scripts, Scenes, Other }

        private struct Usage
        {
            public long pc, mobile;
            public string detail;
            public string Label => "PC ~" + Bytes(pc) + "    Mobile ~" + Bytes(mobile);
        }

        private sealed class Item
        {
            public string path, name, error;
            public Category category;
            public long packed = -1, source;
            public Footprint all, active;
        }

        private sealed class Footprint
        {
            public readonly HashSet<UnityEngine.Object> assets = new HashSet<UnityEngine.Object>();
            public Usage total;
            public long geometry;
            public int meshes;
            public string Breakdown => "Textures (" + (assets.Count - meshes) + ")   PC " + Bytes(total.pc - geometry) +
                "   Mobile " + Bytes(total.mobile - geometry) + "\nMesh Buffers (" + meshes + ")   " + Bytes(geometry);
        }

        private readonly Evaluation evaluation;
        private readonly Dictionary<string, Item> files = new Dictionary<string, Item>(StringComparer.Ordinal);
        private readonly Dictionary<UnityEngine.Object, Usage> costs = new Dictionary<UnityEngine.Object, Usage>();
        private readonly Dictionary<Material, Texture[]> materialTextures = new Dictionary<Material, Texture[]>();
        private int measured;
        private long packageBytes;
        private readonly View view;
        public readonly GUIContent Header;
        private const string Hint = "Approximate VRAM from textures and mesh buffers. Each group counts shared resources once. Groups overlap. " +
            "PC uses Standalone settings, mobile platforms like Quest or iOS uses Android or iOS. Excludes generated avatar changes, shaders and runtime effects.";
        private static string Bytes(long value) => EditorUtility.FormatBytes(value);

        private static Category Classify(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".prefab": return Category.Prefabs;
                case ".mat": return Category.Materials;
                case ".png": case ".jpg": case ".jpeg": case ".tga": case ".psd": case ".psb": case ".tif": case ".tiff":
                case ".bmp": case ".exr": case ".hdr": case ".dds": case ".cubemap": case ".rendertexture": return Category.Textures;
                case ".fbx": case ".obj": case ".blend": case ".dae": case ".mesh": return Category.Meshes;
                case ".controller": case ".overridecontroller": case ".blendtree": return Category.Controllers;
                case ".anim": case ".mask": case ".playable": return Category.Animations;
                case ".ogg": case ".wav": case ".mp3": case ".aiff": case ".flac": return Category.Audio;
                case ".shader": case ".cginc": case ".hlsl": case ".shadergraph": case ".compute": return Category.Shaders;
                case ".cs": case ".dll": case ".asmdef": case ".asmref": return Category.Scripts;
                case ".unity": return Category.Scenes;
                default: return Category.Other;
            }
        }

        public PackageEstimates(Evaluation evaluation, PackageEstimates previous = null)
        {
            this.evaluation = evaluation;
            view = previous?.view ?? new View();
            long raw = 0, estimate = 0;
            int missing = 0;
            foreach (var path in evaluation.ExportPaths)
            {
                var file = new Item { path = path, name = Path.GetFileName(path), category = Classify(path) };
                files.Add(path, file);
                try
                {
                    var bytes = new FileInfo(path).Length;
                    var meta = new FileInfo(path + ".meta");
                    var metadata = meta.Exists ? meta.Length : 0;
                    file.source = bytes + metadata;
                    raw += file.source;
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
                    file.packed = (long)(bytes * ratio + metadata * .3) + 600;
                    estimate += file.packed;
                }
                catch (IOException) { missing++; }
                catch (UnauthorizedAccessException) { missing++; }
            }
            packageBytes = estimate;
            Header = new GUIContent(evaluation.ExportPaths.Length + " assets   ~" + EditorUtility.FormatBytes(estimate),
                "Estimated \".unitypackage\" size from file types and typical compression. Source files with metadata: " +
                EditorUtility.FormatBytes(raw) + ". Actual compression and previews vary." + (missing == 0 ? "" : " Unreadable files: " + missing));
        }

        // All Unity API calls stay on the main thread. Only measure while this panel is open.
        public bool Advance(double deadline)
        {
            if (!view.open) return false;
            if (view.mode == Mode.Build) return CompleteBuild();
            if (view.mode != Mode.Vram || measured >= evaluation.ExportPaths.Length) return false;
            do
            {
                var item = files[evaluation.ExportPaths[measured++]];
                Inspect(item);
            }
            while (measured < evaluation.ExportPaths.Length && EditorApplication.timeSinceStartup < deadline);
            if (measured == evaluation.ExportPaths.Length) invalidate = true;
            return true;
        }

        public string Details(string path)
        {
            if (!files.TryGetValue(path, out var item)) return "";
            if (item.category == Category.Prefabs) Inspect(item);
            if (item.error != null) return "\nEstimate unavailable - " + item.error;
            if (item.all == null) return "";
            return "\nEstimated VRAM   " + item.all.total.Label + "\n" + item.all.Breakdown +
                (item.active == null ? "" : "\nActive renderers   " + item.active.total.Label);
        }

        private void Inspect(Item item)
        {
            if (item.all != null || item.error != null) return;
            var path = item.path;
            try
            {
                if (item.category == Category.Other && path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                {
                    var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                    if (typeof(Texture).IsAssignableFrom(type)) item.category = Category.Textures;
                    else if (type == typeof(Mesh)) item.category = Category.Meshes;
                    else if (type == typeof(Material)) item.category = Category.Materials;
                }
                var footprint = new Footprint();
                switch (item.category)
                {
                    case Category.Prefabs:
                        var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                        if (!root) throw new IOException("Could not load prefab.");
                        item.active = new Footprint();
                        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                        {
                            var active = renderer.enabled;
                            for (var t = renderer.transform; active && t != null; t = t.parent) active &= t.gameObject.activeSelf;
                            foreach (var mat in renderer.sharedMaterials)
                            {
                                AddMaterial(footprint, mat);
                                if (active) AddMaterial(item.active, mat);
                            }
                            var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh :
                                renderer is MeshRenderer ? renderer.GetComponent<MeshFilter>()?.sharedMesh : null;
                            AddResource(footprint, mesh);
                            if (active) AddResource(item.active, mesh);
                        }
                        AddReferencedTextures(footprint, path);
                        break;
                    case Category.Materials:
                        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (!material) throw new IOException("Could not load material.");
                        AddMaterial(footprint, material);
                        break;
                    case Category.Textures:
                        var texture = AssetDatabase.LoadAssetAtPath<Texture>(path);
                        if (!texture) throw new IOException("Could not load texture.");
                        AddResource(footprint, texture);
                        break;
                    case Category.Meshes:
                        foreach (var meshAsset in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>()) AddResource(footprint, meshAsset);
                        break;
                    case Category.Controllers:
                    case Category.Animations:
                        AddReferencedTextures(footprint, path);
                        break;
                    default: return;
                }
                item.all = footprint;
            }
            catch (Exception ex) { item.error = ex.Message; item.active = null; }
        }

        // Use the exporter's existing reference graph, including animated swaps. A
        // controller's row describes its reachable textures, never its file as GPU data.
        private void AddReferencedTextures(Footprint target, string path)
        {
            var pending = new Stack<string>();
            var seen = new HashSet<string>();
            pending.Push(path);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                if (!seen.Add(current) || !evaluation.assets.TryGetValue(current, out var asset)) continue;
                var category = files.TryGetValue(current, out var item) ? item.category : Classify(current);
                if (category == Category.Materials)
                {
                    AddMaterial(target, AssetDatabase.LoadAssetAtPath<Material>(current));
                    continue;
                }
                if (category == Category.Textures)
                {
                    AddResource(target, AssetDatabase.LoadAssetAtPath<Texture>(current));
                    continue;
                }
                if (category == Category.Scripts || category == Category.Shaders) continue;
                foreach (var child in asset.dependencies) pending.Push(child);
            }
        }

        private void AddMaterial(Footprint target, Material material)
        {
            if (!material || !material.shader) return;
            if (!materialTextures.TryGetValue(material, out var list))
                materialTextures[material] = list = material.GetTexturePropertyNames().Select(p => material.GetTexture(p))
                    .Where(t => t != null).Distinct().ToArray();
            foreach (var texture in list) AddResource(target, texture);
        }

        private void AddResource(Footprint target, UnityEngine.Object resource)
        {
            if (resource == null || !target.assets.Add(resource)) return;
            if (!costs.TryGetValue(resource, out var usage))
            {
                if (resource is Texture texture) usage = Measure(texture);
                else
                {
                    var mesh = (Mesh)resource;
                    long vertices = 0, indices = 0;
                    for (int i = 0; i < mesh.vertexBufferCount; i++) vertices += (long)mesh.vertexCount * mesh.GetVertexBufferStride(i);
                    for (int i = 0; i < mesh.subMeshCount; i++) indices += (long)mesh.GetIndexCount(i) * (mesh.indexFormat == IndexFormat.UInt16 ? 2 : 4);
                    usage.pc = usage.mobile = vertices + indices;
                    usage.detail = mesh.vertexCount.ToString("N0") + " vertices   •   " + mesh.subMeshCount + " submeshes   •   " +
                        mesh.blendShapeCount + " blend shapes\nVertices " + Bytes(vertices) + "   Indices " + Bytes(indices);
                }
                costs[resource] = usage;
            }
            if (resource is Mesh) { target.meshes++; target.geometry += usage.pc; }
            target.total.pc += usage.pc;
            target.total.mobile += usage.mobile;
        }

        private static Usage Measure(Texture texture)
        {
            var path = AssetDatabase.GetAssetPath(texture);
            var importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || !(texture is Texture2D || texture is Cubemap))
            {
                var memory = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture);
                return new Usage { pc = memory, mobile = memory, detail = "Current runtime memory used as a fallback for both platforms." };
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
            var cube = texture is Cubemap;
            var pc = Platform(importer, "Standalone", width, height, cube, out var pcInfo);
            var mobile = Platform(importer, "Android", width, height, cube, out var mobileInfo);
            return new Usage { pc = pc, mobile = mobile, detail = "PC   " + pcInfo + "\nMobile   " + mobileInfo +
                (importer.mipmapEnabled ? "\nMipmaps included" : "\nNo mipmaps") + (cube ? "   •   6 faces" : "") };
        }

        private static long Platform(TextureImporter importer, string platform, int w, int h, bool cube, out string detail)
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
            detail = w + " × " + h + "   " + format;
            long sum = 0, above2k = 0;
            while (true)
            {
                var level = (long)((w + block - 1) / block) * ((h + block - 1) / block) * bytes;
                sum += level;
                if (Math.Max(w, h) > 2048) above2k += level;
                if (!importer.mipmapEnabled || (w <= 1 && h <= 1)) break;
                w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
            }
            if (above2k > 0)
            {
                var saving = importer.mipmapEnabled ? above2k : sum - (long)Math.Ceiling(sum * Math.Pow(2048d / Math.Max(w, h), 2));
                detail += "   •   2K cap could save ~" + Bytes(saving * (cube ? 6 : 1));
            }
            return sum * (cube ? 6 : 1);
        }
    }
}
