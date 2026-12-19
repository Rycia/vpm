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
            foreach (var row in report.guideRows)
                if (row.invalid) yield return "Fix the name or public listing for " + row.package.name + " before exporting.";
                else if (!row.indirect && (Id(row) == null || Source(row) == null))
                    yield return row.package.name + " requires manual installation. To automate it, provide a package ID and a public VPM listing.";
        }

        public static void Validate(DependencyReport report)
        {
            var required = report.guideRows.ToArray();
            if (required.Any(r => r.invalid)) throw new InvalidDataException("Fix invalid selected dependencies in Dependency View.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in required)
            {
                var id = Id(row);
                if (id == null) continue;
                if (!Regex.IsMatch(id, @"^[a-zA-Z0-9][a-zA-Z0-9_-]*(\.[a-zA-Z0-9_-]+)*$"))
                    throw new InvalidDataException("Invalid VPM package ID: " + id);
                if (!ids.Add(id)) throw new InvalidDataException("Duplicate selected dependency: " + id);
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
            var extras = new JArray();
            var indirect = new JArray();
            var verifyOnly = new JArray();
            var omitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in report.rows.Where(r => r.edit?.choice == DependencyChoice.Omit))
            {
                var id = Id(row) ?? report.rows.FirstOrDefault(r => string.Equals(r.package.name, row.package.name,
                    StringComparison.OrdinalIgnoreCase))?.package.id;
                if (!string.IsNullOrEmpty(id)) omitted.Add(id);
            }
            var pending = new Queue<DependencyRow>();
            // Keep explicit extras separate from omitted rows. Check indirect requirements
            // even when the recipient's installed parent has a different manifest.
            foreach (var row in report.guideRows)
            {
                var id = Id(row);
                if (id != null) omitted.Remove(id);
                if (id != null) pending.Enqueue(row);
                if (id == null || Source(row) == null)
                {
                    if (row.indirect && row.required && id != null) { verifyOnly.Add(id); continue; }
                    manual.Add(new JObject { ["optional"] = !row.required, ["name"] = row.package.name, ["version"] = row.package.version,
                        ["id"] = id, ["source"] = PackageSources.PublicUrl(row.url) });
                    continue;
                }
                if (!row.required) extras.Add(id);
                else if (row.indirect) indirect.Add(id);
                else roots.Add(id);
            }
            while (pending.Count > 0)
            {
                var row = pending.Dequeue();
                var id = Id(row);
                if (pins[id] != null) continue;
                pins[id] = new JObject { ["version"] = row.package.version, ["url"] = Source(row),
                    ["name"] = row.package.name };
                var package = row.package;
                if (string.IsNullOrEmpty(package.manifest) && inventory.TryGetValue(id, out var project)) package = project.package;
                if (string.IsNullOrEmpty(package.manifest)) continue;
                // Some packages list VPM neighbours in Unity's dependencies section.
                // Native registry dependencies remain Unity Package Manager's job.
                var dependencies = package.Requirements(key => !key.StartsWith("com.unity.", StringComparison.Ordinal) &&
                    inventory.TryGetValue(key, out var local) && Source(local) != null);
                pins[id]["requires"] = dependencies;
                foreach (var child in dependencies.Properties())
                {
                    if (omitted.Contains(child.Name) || child.Name == "com.vrcfury.temp") continue;
                    if (inventory.TryGetValue(child.Name, out var next)) pending.Enqueue(next);
                    else if (pins[child.Name] == null && PackageSources.ListingFallback(child.Name) is string listing)
                        pins[child.Name] = new JObject { ["url"] = listing };
                }
            }
            return new JObject { ["file"] = report.title + ".unitypackage", ["roots"] = roots, ["pins"] = pins,
                ["manual"] = manual, ["extras"] = extras, ["indirect"] = indirect, ["omitted"] = new JArray(omitted), ["verifyOnly"] = verifyOnly, ["proOnly"] = report.hasPoiyomiPro && !report.offerToon,
                ["official"] = PackageSources.ListingFallback("com.vrchat.base"),
                ["curated"] = PackageSources.ListingFallback("com.llealloo.audiolink"),
                ["poiyomi"] = PackageSources.ListingFallback("com.poiyomi.toon") };
        }

        // Keep content opaque until missing packages have compiled. A .cs file inside the
        // content could otherwise break compilation of the very script that installs them.
        public static string Wrap(string content, string target, DependencyReport report, Evaluation evaluation,
            PackageConfiguration config, SigningAccount account, string registeredKey = null)
        {
            var recipe = Recipe(report);
            var script = Guid.NewGuid().ToString("N");
            var payload = Guid.NewGuid().ToString("N");
            var shortId = script.Substring(0, 10);
            var folder = "Assets/_RyciaPackageImporter/" + shortId + "/Editor/";
            recipe["content"] = payload;
            recipe["hash"] = DependencyReport.Hash(content);
            var assets = new JObject();
            foreach (var path in evaluation.ExportPaths.Concat(evaluation.layout.empty))
                assets[AssetDatabase.AssetPathToGUID(path)] = evaluation.layout.Output(path);
            recipe["assets"] = assets;
            if (config.signInstaller)
            {
                if (!config.selfSigned && (registeredKey == null || registeredKey != PackageSigning.Fingerprint(config.signingAccount)))
                    throw new IOException("Rycia Signed requires a verified key. Open Installation > Link Discord and register the selected signing key.");
                recipe["signingMethod"] = config.selfSigned ? "self" : "rycia";
                SignedDownloads.Pin(recipe);
                if (!string.IsNullOrEmpty(config.signingAccount))
                {
                    if (account == null) throw new IOException("Verify the active VRChat account in Installation.");
                    account.Check(config.signingAccount);
                    recipe["creator"] = account.Name;
                }
                // Self Signed never reuses a registered or revoked device key.
                recipe = PackageSigning.Sign(recipe, config.selfSigned ? "self:" + config.signingAccount : config.signingAccount);
                if (!config.selfSigned)
                {
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                        if (BitConverter.ToString(sha.ComputeHash(Convert.FromBase64String((string)recipe["modulus"])))
                            .Replace("-", "").ToLowerInvariant() != registeredKey)
                            throw new IOException("The signing key changed during export. Check the selected profile and retry.");
                }
            }
            var template = DependencyResolver.PhysicalPath(Template);
            if (!File.Exists(template))
                template = AssetDatabase.FindAssets("ryPackageInstaller t:MonoScript").Select(AssetDatabase.GUIDToAssetPath)
                    .First(path => path.EndsWith("/ryPackageInstaller.cs"));
            // MenuItem needs a C# string literal. Escape menu accelerators independently.
            var label = report.title.Replace("&", "&&").Replace("/", "／").Replace("\\", "＼");
            var literal = Newtonsoft.Json.JsonConvert.ToString(label);
            var source = "#define RYCIA_GENERATED_SETUP\n" + File.ReadAllText(template)
                .Replace("/*SIGNED*/false", config.signInstaller ? "true" : "false")
                .Replace("__TOKEN__", script)
                .Replace("__SHORT__", shortId)
                .Replace("\"__LABEL__\"", literal);
            const string marker = "__RECIPE__";
            var offset = source.LastIndexOf(marker, StringComparison.Ordinal);
            if (offset < 0) throw new IOException("The package importer template is missing its manifest marker.");
            source = source.Remove(offset, marker.Length).Insert(offset,
                recipe.ToString(Newtonsoft.Json.Formatting.Indented).Replace("\"", "\"\""));
            using (var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
            using (var output = new GZipStream(file, CompressionLevel.Fastest))
            {
                void Meta(string guid, string name, string importer)
                {
                    PackageArchive.Entry(output, guid + "/pathname", folder + name);
                    PackageArchive.Entry(output, guid + "/asset.meta",
                        "fileFormatVersion: 2\nguid: " + guid + "\n" + importer + ":\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
                }
                Meta(script, "RyciaPackageImporter_" + shortId + ".cs", "MonoImporter");
                PackageArchive.Entry(output, script + "/asset", source);
                Meta(payload, report.title + ".packed", "DefaultImporter");
                using (var input = File.OpenRead(content)) PackageArchive.Entry(output, payload + "/asset", input);
                output.Write(new byte[1024], 0, 1024);
            }
            return target;
        }
    }
}
