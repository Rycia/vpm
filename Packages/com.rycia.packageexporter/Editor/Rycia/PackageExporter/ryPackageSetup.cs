using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace Rycia.PackageExporter
{
    internal static class CommissionSetup
    {
        private const string Template = "Packages/com.rycia.packageexporter/Editor/Rycia/PackageExporter/ryPackageInstaller.cs";

        private static string Id(DependencyRow row)
        {
            if (!string.IsNullOrEmpty(row.package.id)) return row.package.id;
            if (row.IsPoiyomiPro) return "com.poiyomi.pro";
            if (string.Equals(row.package.name, "Poiyomi Toon", StringComparison.OrdinalIgnoreCase)) return "com.poiyomi.toon";
            return null;
        }

        private static string Source(DependencyRow row)
        {
            if (row.listing) return PackageSources.PublicUrl(row.url);
            var id = Id(row);
            if (string.IsNullOrEmpty(row.package.id) && id != null) return PackageSources.ListingFallback(id);
            return null;
        }

        public static IEnumerable<string> Problems(DependencyReport report)
        {
            foreach (var row in report.guideRows.Where(r => r.required))
                if (row.invalid) yield return "Fix the name or public listing for " + row.package.name + " before exporting.";
                else if (Id(row) == null || Source(row) == null)
                    yield return row.package.name + " requires manual installation. To automate it, provide a package ID and a public VPM listing.";
        }

        public static void Validate(DependencyReport report)
        {
            var required = report.guideRows.Where(r => r.required).ToArray();
            if (required.Any(r => r.invalid)) throw new InvalidDataException("Fix invalid required dependencies in Dependency View.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in required)
            {
                var id = Id(row);
                if (id == null) continue;
                if (!Regex.IsMatch(id, @"^[a-zA-Z0-9][a-zA-Z0-9_-]*(\.[a-zA-Z0-9_-]+)*$"))
                    throw new InvalidDataException("Invalid VPM package ID: " + id);
                if (!ids.Add(id)) throw new InvalidDataException("Duplicate required dependency: " + id);
            }
        }

        // Only carry public sources and pins for the selected dependency graph.
        internal static JObject Recipe(DependencyReport report)
        {
            Validate(report);
            var pins = new JObject();
            var roots = new JArray();
            var manual = new JArray();
            var inventory = report.rows.ToDictionary(r => r.package.id);
            var pending = new Queue<DependencyRow>();
            foreach (var row in report.guideRows.Where(r => r.required))
            {
                var id = Id(row);
                if (id == null || Source(row) == null)
                {
                    manual.Add(new JObject { ["name"] = row.package.name, ["version"] = row.package.version,
                        ["id"] = id, ["source"] = PackageSources.PublicUrl(row.url) });
                    continue;
                }
                roots.Add(id);
                pending.Enqueue(row);
            }
            while (pending.Count > 0)
            {
                var row = pending.Dequeue();
                var id = Id(row);
                if (pins[id] != null) continue;
                pins[id] = new JObject { ["version"] = row.package.version, ["url"] = Source(row),
                    ["name"] = row.package.name };
                if (string.IsNullOrEmpty(row.package.manifest)) continue;
                var dependencies = JObject.Parse(row.package.manifest)["vpmDependencies"] as JObject;
                if (dependencies == null) continue;
                foreach (var child in dependencies.Properties())
                    if (inventory.TryGetValue(child.Name, out var next)) pending.Enqueue(next);
            }
            return new JObject { ["file"] = report.title + ".unitypackage", ["roots"] = roots, ["pins"] = pins,
                ["manual"] = manual, ["proOnly"] = report.hasPoiyomiPro && !report.offerToon,
                ["poiyomi"] = PackageSources.ListingFallback("com.poiyomi.toon") };
        }

        // Keep content opaque until missing packages have compiled. A .cs file inside the
        // content could otherwise break compilation of the very script that installs them.
        public static string Wrap(string content, string target, DependencyReport report, Evaluation evaluation)
        {
            var recipe = Recipe(report);
            var script = Guid.NewGuid().ToString("N");
            var payload = Guid.NewGuid().ToString("N");
            var folder = "Assets/RyciaCommissionSetup/" + script + "/Editor/";
            recipe["content"] = payload;
            recipe["hash"] = DependencyReport.Hash(content);
            var assets = new JObject();
            foreach (var path in evaluation.ExportPaths.Concat(evaluation.layout.empty))
                assets[AssetDatabase.AssetPathToGUID(path)] = evaluation.layout.Output(path);
            recipe["assets"] = assets;
            var template = DependencyResolver.PhysicalPath(Template);
            if (!File.Exists(template))
                template = AssetDatabase.FindAssets("ryPackageInstaller t:MonoScript").Select(AssetDatabase.GUIDToAssetPath)
                    .First(path => path.EndsWith("/ryPackageInstaller.cs"));
            var label = Regex.Replace(report.title, @"[^\p{L}\p{N} ._-]", "").Trim();
            var source = "#define RYCIA_GENERATED_SETUP\n" + File.ReadAllText(template)
                .Replace("__TOKEN__", script).Replace("__LABEL__", label.Replace("__", "_") + " (" + script.Substring(0, 6) + ")")
                .Replace("__RECIPE__", Convert.ToBase64String(
                    Encoding.UTF8.GetBytes(recipe.ToString(Newtonsoft.Json.Formatting.None))));
            using (var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
            using (var output = new GZipStream(file, CompressionLevel.Fastest))
            {
                void Meta(string guid, string name, string importer)
                {
                    PackageArchive.Entry(output, guid + "/pathname", folder + name);
                    PackageArchive.Entry(output, guid + "/asset.meta",
                        "fileFormatVersion: 2\nguid: " + guid + "\n" + importer + ":\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
                }
                Meta(script, "RyciaSetup_" + script + ".cs", "MonoImporter");
                PackageArchive.Entry(output, script + "/asset", source);
                Meta(payload, "Content.ryciapayload", "DefaultImporter");
                using (var input = File.OpenRead(content)) PackageArchive.Entry(output, payload + "/asset", input);
                output.Write(new byte[1024], 0, 1024);
            }
            return target;
        }
    }
}
