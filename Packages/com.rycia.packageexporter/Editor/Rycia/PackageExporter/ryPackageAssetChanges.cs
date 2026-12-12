using System;
using UnityEditor;

namespace Rycia.PackageExporter
{
    internal sealed class ExporterAssetChanges : AssetPostprocessor
    {
        internal static event Action<string[], string[], string[], string[]> Changed;
        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (importedAssets.Length + deletedAssets.Length + movedAssets.Length > 0)
                Changed?.Invoke(importedAssets, deletedAssets, movedAssets, movedFromAssetPaths);
        }
    }
}
