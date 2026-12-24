#if RYCIA_MINITOOLS_AVATARS || (UNITY_2021_3 && !RYCIA_MINITOOLS_WORLDS)
using UnityEngine;
using UnityEditor;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;

public class RyciaTexturesBulkOptimize
{
    private const int MaxDefaultResolution = 2048;
    private const int MaxAndroidResolution = 1024;
    private const int CreditArtResolution = 4096;

    // --- Category Name Lists ---
    private static readonly HashSet<string> IconFolderNames = new HashSet<string>
    {
        "icons", "menu icons", "menuicons", "_icons", "~icons", "!icons",
        "cl_icons", "customicons", "iconpose", "iconvrc", "mainmenu", "submenu"
    };

    private static readonly HashSet<string> NoiseFolderNames = new HashSet<string> { "noise" };
    private static readonly HashSet<string> ExplicitNoisePaths = new HashSet<string>
    {
        "packages/com.poiyomi.pro/_poiyomishaders/textures/fur",
        "packages/com.poiyomi.pro/_poiyomishaders/textures/detail",
        "packages/com.poiyomi.pro/_poiyomishaders/textures/distortion",
        "packages/com.poiyomi.pro/_poiyomishaders/textures/masks",
        "packages/com.poiyomi.pro/_poiyomishaders/textures/misc",
        "packages/com.poiyomi.pro/_poiyomishaders/textures/pixels"
    };

    private static readonly HashSet<string> MatcapFolderNames = new HashSet<string> { "matcap", "matcaps" };
    private static readonly HashSet<string> ExplicitMatcapPaths = new HashSet<string>
    {
        "packages/com.poiyomi.pro/_poiyomishaders/textures/matcaps"
    };

    private static readonly HashSet<string> RampFolderNames = new HashSet<string> { "ramp", "ramps", "gradient", "gradients", "_gradients" };
    private static readonly HashSet<string> ExplicitRampPaths = new HashSet<string>
    {
        "packages/com.poiyomi.pro/_poiyomishaders/textures/ramps"
    };

    // Strict Exact Matches for 1024px Assets
    private static readonly HashSet<string> Exact1024Textures = new HashSet<string>
    {
        "eyes base color", "eyes emissive", "eyes emissive mask", "eyes normal",
        "misc base color", "misc emissive", "misc emissive mask",
        "horns base color", "horns emissive", "horns emissive mask"
    };

    [MenuItem(Rycia.Minitools.MinitoolsMenu.MaterialMenu + "Bulk Optimize Textures", false, Rycia.Minitools.MinitoolsMenu.SubmenuPriority)]
    public static void ReduceTextures()
    {
        List<string> searchFolders = new List<string>();
        List<string> explicitTexturePaths = new List<string>();

        foreach (Object obj in Selection.GetFiltered(typeof(Object), SelectionMode.Assets))
        {
            string path = AssetDatabase.GetAssetPath(obj);

            if (AssetDatabase.IsValidFolder(path))
            {
                searchFolders.Add(path);
            }
            else if (path.EndsWith(".png") || path.EndsWith(".jpg") || path.EndsWith(".tga") || path.EndsWith(".psd"))
            {
                explicitTexturePaths.Add(path);
            }
        }

        bool wholeProject = searchFolders.Count == 0 && explicitTexturePaths.Count == 0;
        if (wholeProject)
        {
            searchFolders.Add("Assets");
            searchFolders.Add("Packages");
        }

        List<string> texturePaths = new List<string>();
        if (searchFolders.Count > 0)
        {
            string[] found = AssetDatabase.FindAssets("t:Texture2D", searchFolders.ToArray());
            foreach (string guid in found)
            {
                texturePaths.Add(AssetDatabase.GUIDToAssetPath(guid));
            }
        }

        texturePaths.AddRange(explicitTexturePaths);

        int totalCount = texturePaths.Count;

        string scope = wholeProject
            ? "No supported selection was found. This will update texture import settings across the entire project, including Assets and Packages."
            : "This will update texture import settings in your selection.";
        if (!EditorUtility.DisplayDialog(
                "Rycia's Bulk Optimizer",
                $"{scope}\n\nOptimize {totalCount} textures? This may take a long time.",
                "Yes", "Cancel"))
        {
            Debug.Log("Texture optimization canceled by user.");
            return;
        }

        try
        {
            for (int i = 0; i < texturePaths.Count; i++)
            {
                string path = texturePaths[i];
                EditorUtility.DisplayProgressBar("Optimizing Textures", $"Processing {i + 1}/{totalCount}: {path}", (float)i / totalCount);
                OptimizeTexture(path);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Texture reduction complete. Processed {texturePaths.Count} textures.");
    }

    private static bool IsCreditArt(TextureImporter importer, string name, string directory, bool inIconFolder)
    {
        // Match whole names. "Icon Logo", "Splash Water" and "Credits" are not artwork markers.
        bool artworkName = name == "splash" || name == "logo";
        if (!artworkName && name != "splashsimple" && name != "logosimple") return false;
        if (importer.textureType != TextureImporterType.Sprite &&
            importer.textureType != TextureImporterType.Default) return false;

        // Credit inspectors load the image by path next to the component, even
        // when the entire credits folder lives under Menu Icons.
        if (Regex.IsMatch(directory.Replace('\\', '/'), @"(?:^|/)credits?(?:/|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
        if (Directory.Exists(directory))
        {
            foreach (string script in Directory.EnumerateFiles(directory, "*.cs"))
                if (script.EndsWith("CreditComponent.cs", System.StringComparison.OrdinalIgnoreCase))
                    return true;
        }

        // A plain menu sprite called Logo can still be a real menu control.
        return artworkName && !inIconFolder && importer.textureType == TextureImporterType.Sprite;
    }

    private static void OptimizeTexture(string path)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return;

        bool modified = false;

        string fileNameOriginal = Path.GetFileNameWithoutExtension(path);
        string fileNameLower = fileNameOriginal.ToLowerInvariant();
        string directoryPath = Path.GetDirectoryName(path) ?? "";

        string normalizedDirLower = directoryPath.Replace('\\', '/').ToLower();

        // Check if the filename contains "normal" or "_normal" so files like "Body Normal.png" get flagged even if Type is Default
        bool isNormalMap = importer.textureType == TextureImporterType.NormalMap ||
                           fileNameLower.Contains("normal") ||
                           fileNameLower.EndsWith("_n");

        TextureImporterCompression targetCompression = isNormalMap ? TextureImporterCompression.Compressed : TextureImporterCompression.CompressedLQ;

        // --- Classify via Text Matching ---
        bool isIcon = fileNameLower.Contains("icon");
        bool isNoise = fileNameLower.Contains("noise") || ExplicitNoisePaths.Contains(normalizedDirLower);
        bool isMatcap = fileNameLower.Contains("matcap") || ExplicitMatcapPaths.Contains(normalizedDirLower);
        bool isRamp = fileNameLower.Contains("ramp") || fileNameLower.Contains("gradient") || ExplicitRampPaths.Contains(normalizedDirLower);
        bool isAO = fileNameLower.Contains("ambient occlusion") || fileNameLower.Contains("ambientocclusion") || Regex.IsMatch(fileNameLower, @"\bao\b");

        // Classify via nested folder hierarchy traversal
        if (!string.IsNullOrEmpty(directoryPath))
        {
            string[] folders = directoryPath.Split(new char[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar });
            foreach (string folder in folders)
            {
                string folderLower = folder.ToLower();
                if (IconFolderNames.Contains(folderLower)) isIcon = true;
                if (NoiseFolderNames.Contains(folderLower)) isNoise = true;
                if (MatcapFolderNames.Contains(folderLower)) isMatcap = true;
                if (RampFolderNames.Contains(folderLower)) isRamp = true;
                if (folderLower.Contains("ambient occlusion") || folderLower.Contains("ambientocclusion") || Regex.IsMatch(folderLower, @"\bao\b")) isAO = true;
            }
        }

        // =========================================================================
        // CATEGORY CASCADE (Lowest Cap Wins Priority, Except Absolute Exact Rules)
        // =========================================================================

        // Restore old 128px limits, including explicit mobile overrides. Leave
        // sprite slicing, transparency, readability and other import settings alone.
        if (IsCreditArt(importer, fileNameLower, directoryPath, isIcon))
        {
            if (importer.maxTextureSize != CreditArtResolution) { importer.maxTextureSize = CreditArtResolution; modified = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }

            foreach (string platform in new[] { "Standalone", "Android", "iPhone" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                if (!settings.overridden) continue;
                if (settings.maxTextureSize == CreditArtResolution &&
                    settings.textureCompression == TextureImporterCompression.Uncompressed &&
                    settings.format == TextureImporterFormat.Automatic && !settings.crunchedCompression) continue;
                settings.maxTextureSize = CreditArtResolution;
                settings.textureCompression = TextureImporterCompression.Uncompressed;
                settings.format = TextureImporterFormat.Automatic;
                settings.crunchedCompression = false;
                importer.SetPlatformTextureSettings(settings);
                modified = true;
            }
        }
        // --- 0. FONT textures: absolute 2048 max size, no compression ---
        else if (fileNameLower.EndsWith("_font"))
        {
            if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; modified = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }

            SetPlatformSettings(importer, "Standalone", 2048, TextureImporterCompression.Uncompressed, ref modified);
            SetPlatformSettings(importer, "Android", 2048, TextureImporterCompression.Uncompressed, ref modified);
            SetPlatformSettings(importer, "iPhone", 2048, TextureImporterCompression.Uncompressed, ref modified);
        }
        // --- 1. CRITICAL PRIORITY: Body Base Color exact rules (Capped at 4096 max size) ---
        else if (fileNameOriginal == "Body Base Color" || fileNameOriginal == "Body Emissive" || fileNameOriginal == "Body Emissive Mask")
        {
            if (importer.maxTextureSize != 4096) { importer.maxTextureSize = 4096; modified = true; }
            if (importer.textureCompression != targetCompression) { importer.textureCompression = targetCompression; modified = true; }
            if (importer.mipmapEnabled || importer.streamingMipmaps) { importer.mipmapEnabled = false; importer.streamingMipmaps = false; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }
            if (importer.compressionQuality != 50) { importer.compressionQuality = 50; modified = true; }

            int bodyAndroidSize = Mathf.Clamp(4096 / 2, 32, MaxAndroidResolution);
            SetPlatformSettings(importer, "Android", bodyAndroidSize, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", bodyAndroidSize, targetCompression, ref modified);
        }
        // --- 2. EXACT MATCHES: Eyes, Misc, Horns (Strictly 1024 max size) ---
        else if (Exact1024Textures.Contains(fileNameLower))
        {
            if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; modified = true; }
            if (importer.textureCompression != targetCompression) { importer.textureCompression = targetCompression; modified = true; }
            if (importer.mipmapEnabled || importer.streamingMipmaps) { importer.mipmapEnabled = false; importer.streamingMipmaps = false; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }
            if (importer.compressionQuality != 50) { importer.compressionQuality = 50; modified = true; }

            int exactAndroidSize = Mathf.Clamp(1024 / 2, 32, MaxAndroidResolution);
            SetPlatformSettings(importer, "Android", exactAndroidSize, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", exactAndroidSize, targetCompression, ref modified);
        }
        // --- 3. Handle Cubemaps ---
        else if (importer.textureShape == TextureImporterShape.TextureCube)
        {
            if (importer.maxTextureSize != 512) { importer.maxTextureSize = 512; modified = true; }

            // FIXED: Ensure mipmaps are explicitly enabled for cubemaps no matter what
            if (!importer.mipmapEnabled)
            {
                importer.mipmapEnabled = true;
                modified = true;
            }

            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);

            if (settings.cubemapConvolution != TextureImporterCubemapConvolution.None)
            {
                settings.cubemapConvolution = TextureImporterCubemapConvolution.None;
                modified = true;
            }
            if (!settings.seamlessCubemap)
            {
                settings.seamlessCubemap = true;
                modified = true;
            }
            if (modified) importer.SetTextureSettings(settings);

            int cubemapAndroidSize = Mathf.Clamp(512 / 2, 32, MaxAndroidResolution);
            SetPlatformSettings(importer, "Android", cubemapAndroidSize, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", cubemapAndroidSize, targetCompression, ref modified);
        }
        // --- 4. Handle Icons (128px limit + UI Sprite settings) ---
        else if (isIcon)
        {
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; modified = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; modified = true; }
            if (importer.spritePixelsPerUnit != 100f) { importer.spritePixelsPerUnit = 100f; modified = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; modified = true; }
            if (!importer.isReadable) { importer.isReadable = true; modified = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; modified = true; }

            if (importer.maxTextureSize != 128) { importer.maxTextureSize = 128; modified = true; }
            if (importer.textureCompression != targetCompression) { importer.textureCompression = targetCompression; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }
            if (importer.compressionQuality != 50) { importer.compressionQuality = 50; modified = true; }

            SetPlatformSettings(importer, "Android", 128, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", 128, targetCompression, ref modified);
        }
        // --- 5. Handle Ramps / Gradients (128px limit) ---
        else if (isRamp)
        {
            if (importer.maxTextureSize != 128) { importer.maxTextureSize = 128; modified = true; }
            if (importer.textureCompression != targetCompression) { importer.textureCompression = targetCompression; modified = true; }
            if (importer.mipmapEnabled || importer.streamingMipmaps) { importer.mipmapEnabled = false; importer.streamingMipmaps = false; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }
            if (importer.compressionQuality != 50) { importer.compressionQuality = 50; modified = true; }

            SetPlatformSettings(importer, "Android", 128, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", 128, targetCompression, ref modified);
        }
        // --- 6. Handle Ambient Occlusion (512px limit) ---
        else if (isAO)
        {
            if (importer.maxTextureSize != 512) { importer.maxTextureSize = 512; modified = true; }
            if (importer.textureCompression != targetCompression) { importer.textureCompression = targetCompression; modified = true; }
            if (importer.mipmapEnabled || importer.streamingMipmaps) { importer.mipmapEnabled = false; importer.streamingMipmaps = false; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }
            if (importer.compressionQuality != 50) { importer.compressionQuality = 50; modified = true; }

            int aoAndroidSize = Mathf.Clamp(512 / 2, 32, MaxAndroidResolution);
            SetPlatformSettings(importer, "Android", aoAndroidSize, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", aoAndroidSize, targetCompression, ref modified);
        }
        // --- 7. Handle Noise Textures (512px limit) ---
        else if (isNoise)
        {
            if (importer.maxTextureSize != 512) { importer.maxTextureSize = 512; modified = true; }
            if (importer.textureCompression != targetCompression) { importer.textureCompression = targetCompression; modified = true; }
            if (importer.mipmapEnabled || importer.streamingMipmaps) { importer.mipmapEnabled = false; importer.streamingMipmaps = false; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }
            if (importer.compressionQuality != 50) { importer.compressionQuality = 50; modified = true; }

            int noiseAndroidSize = Mathf.Clamp(512 / 2, 32, MaxAndroidResolution);
            SetPlatformSettings(importer, "Android", noiseAndroidSize, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", noiseAndroidSize, targetCompression, ref modified);
        }
        // --- 8. Handle Matcaps (512px limit) ---
        else if (isMatcap)
        {
            if (importer.maxTextureSize != 512) { importer.maxTextureSize = 512; modified = true; }
            if (importer.textureCompression != targetCompression) { importer.textureCompression = targetCompression; modified = true; }
            if (importer.mipmapEnabled || importer.streamingMipmaps) { importer.mipmapEnabled = false; importer.streamingMipmaps = false; modified = true; }
            if (importer.crunchedCompression) { importer.crunchedCompression = false; modified = true; }
            if (importer.compressionQuality != 50) { importer.compressionQuality = 50; modified = true; }

            int matcapAndroidSize = Mathf.Clamp(512 / 2, 32, MaxAndroidResolution);
            SetPlatformSettings(importer, "Android", matcapAndroidSize, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", matcapAndroidSize, targetCompression, ref modified);
        }
        // --- 9. Fallback Default Textures ---
        else
        {
            int baseSize = importer.maxTextureSize;
            int newMaxTextureSize = Mathf.Min(baseSize, MaxDefaultResolution);

            if (isNormalMap || importer.textureType == TextureImporterType.SingleChannel)
            {
                newMaxTextureSize = Mathf.Min(newMaxTextureSize, MaxDefaultResolution / 2);
            }

            if (fileNameLower.Contains("_hq"))
            {
                newMaxTextureSize = Mathf.Min(baseSize, MaxDefaultResolution * 2);
            }

            if (fileNameLower.Contains("ambient occlusion") && baseSize > 1024)
            {
                newMaxTextureSize = 1024;
            }

            if (importer.maxTextureSize != newMaxTextureSize)
            {
                importer.maxTextureSize = newMaxTextureSize;
                modified = true;
            }

            if (importer.textureCompression != targetCompression)
            {
                importer.textureCompression = targetCompression;
                modified = true;
            }

            if (importer.mipmapEnabled || importer.streamingMipmaps)
            {
                importer.mipmapEnabled = false;
                importer.streamingMipmaps = false;
                modified = true;
            }

            if (importer.crunchedCompression)
            {
                importer.crunchedCompression = false;
                modified = true;
            }

            int newAndroidSize = Mathf.Clamp(newMaxTextureSize / 2, 32, MaxAndroidResolution);

            SetPlatformSettings(importer, "Android", newAndroidSize, targetCompression, ref modified);
            SetPlatformSettings(importer, "iPhone", newAndroidSize, targetCompression, ref modified);
        }

        if (modified)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Debug.Log($"[Rycia's Bulk Texture Optimizer] Updated texture: {path}");
        }
        else
        {
            Debug.Log($"[Rycia's Bulk Texture Optimizer] Skipped (Already Optimized): {path}");
        }
    }

    private static void SetPlatformSettings(TextureImporter importer, string platform, int size,
        TextureImporterCompression compression, ref bool modified)
    {
        TextureImporterPlatformSettings current = importer.GetPlatformTextureSettings(platform);

        bool needsChange = false;
        TextureImporterPlatformSettings settings = new TextureImporterPlatformSettings
        {
            name = platform,
            overridden = true,
            maxTextureSize = size,
            textureCompression = compression,
            format = TextureImporterFormat.Automatic,
            crunchedCompression = false,
            compressionQuality = 50
        };

        if (!current.overridden) needsChange = true;
        if (current.format != TextureImporterFormat.Automatic) needsChange = true;
        if (current.maxTextureSize != size) needsChange = true;
        if (current.textureCompression != compression) needsChange = true;
        if (current.crunchedCompression) needsChange = true;
        if (current.compressionQuality != 50) needsChange = true;

        if (needsChange)
        {
            importer.SetPlatformTextureSettings(settings);
            modified = true;
        }
    }
}
#endif
