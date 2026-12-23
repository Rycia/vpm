using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Rycia.PackageExporter
{
    internal sealed class DependencyRow
    {
        public readonly PackageDetails package;
        public readonly bool used, selected, prerelease, required, indirect;
        public readonly string requiredBy;
        public readonly DependencyOverride edit;
        public readonly string method, url;
        public readonly bool listing, invalid;
        public bool IsPoiyomiPro
        {
            get
            {
                return string.Equals(package.id, "com.poiyomi.pro", StringComparison.OrdinalIgnoreCase) ||
                    (string.IsNullOrEmpty(package.id) &&
                    (string.Equals(package.name, "Poiyomi Pro", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(package.name, "com.poiyomi.pro", StringComparison.OrdinalIgnoreCase)));
            }
        }
        public DependencyRow(PackageDetails package, bool direct, DependencyOverride edit, List<PackageDetails> parents)
        {
            this.package = package;
            if (parents != null)
                requiredBy = "Required by\n" + string.Join("\n", parents.OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(p => p.id, StringComparer.Ordinal).Select(p => "• " + p.name + (p.name == p.id ? "" : " (" + p.id + ")")));
            indirect = !direct && parents != null;
            used = direct || indirect;
            required = used && !Optional(edit, indirect);
            this.edit = edit;
            var choice = edit?.choice ?? DependencyChoice.Auto;
            selected = choice == DependencyChoice.Auto ? used : choice == DependencyChoice.Include;
            prerelease = IsPrerelease(package.version);
            switch (edit?.link ?? DependencyLink.Auto)
            {
                case DependencyLink.VpmListing:
                case DependencyLink.Website:
                    listing = edit.link == DependencyLink.VpmListing;
                    method = listing ? "VPM listing" : "Source";
                    url = PackageSources.PublicUrl(edit.url);
                    invalid = url == null;
                    break;
                case DependencyLink.None:
                    method = "Contact the source for installation instructions";
                    break;
                default:
                    method = package.method;
                    listing = package.listing != null;
                    url = package.listing ?? package.page;
                    break;
            }
        }
        // A checked Unused row was saved as Include and promised as optional in earlier guides.
        internal static bool Optional(DependencyOverride edit, bool indirect) =>
            edit?.optional == true || (indirect && edit?.choice == DependencyChoice.Include);

        public DependencyRow(ManualDependency item)
        {
            selected = item.enabled;
            required = !item.optional;
            package = new PackageDetails
            {
                name = (item.name ?? "").Trim(), version = (item.version ?? "").Trim(),
                author = (item.author ?? "").Trim(), id = item.vpmListing ? (item.packageId ?? "").Trim() : null
            };
            prerelease = IsPrerelease(package.version);
            listing = item.vpmListing;
            method = listing ? "VPM listing" : "Source";
            url = listing ? PackageSources.PublicUrl(item.source) : (item.source ?? "").Trim();
            invalid = package.name.Length == 0 || (listing && url == null);
        }

        private static bool IsPrerelease(string version)
        {
            return Regex.IsMatch(version, @"^[vV]?\d+\.\d+(?:\.\d+)?-[0-9a-zA-Z]");
        }
    }

    // Keep manual guide entries out of the project's detected package inventory.
    internal sealed class DependencyReport
    {
        public const string TextSuffix = " Dependencies.txt";
        public const string RepoSuffix = ".alcomrepositories";
        private const string Header = "Package dependencies for ";
        public readonly List<DependencyRow> rows;
        internal readonly DependencyRow[] guideRows;
        private readonly bool embedded, bothFormats;
        public readonly bool hasPoiyomiPro, offerToon;
        public readonly string[] listings;
        public readonly string title;
        public string GuideName { get { return title + TextSuffix; } }
        public string RepositoriesName { get { return title + RepoSuffix; } }
        public bool Invalid { get { return guideRows.Any(r => r.invalid); } }

        public DependencyReport(PackageConfiguration config, Evaluation evaluation, string filename)
        {
            title = Path.GetFileNameWithoutExtension(filename);
            embedded = config.embedInstaller;
            bothFormats = config.BothFormats;
            var direct = new HashSet<string>(evaluation.packages.Select(p => p.id));
            var manual = config.manualDependencies.Where(item => item.enabled).Select(item => new DependencyRow(item))
                .Where(r => !PackageSources.IsTemporary(r.package)).ToArray();
            var manualIds = new HashSet<string>(manual.Select(r => r.package.id).Where(id => !string.IsNullOrEmpty(id)));
            var parents = new Dictionary<string, List<PackageDetails>>();
            var visited = new HashSet<string>();
            var pending = new Queue<string>(direct.Concat(manualIds));
            DependencyOverride Edit(string id) => config.dependencyOverrides.FirstOrDefault(o => o.id == id);
            while (pending.Count > 0)
            {
                var id = pending.Dequeue();
                if (!visited.Add(id) || !evaluation.projectPackages.TryGetValue(id, out var parent) ||
                    PackageSources.IsTemporary(parent)) continue;
                var edit = Edit(id);
                if (edit?.choice == DependencyChoice.Omit || DependencyRow.Optional(edit, !direct.Contains(id)) ||
                    manual.Any(r => r.package.id == id && !r.required)) continue;
                // Record each edge even if we have already visited the child via a different branch.
                try
                {
                    foreach (var dep in parent.Requirements(evaluation.projectPackages.ContainsKey).Properties())
                    {
                        if (dep.Name == id || !evaluation.projectPackages.ContainsKey(dep.Name)) continue;
                        if (!parents.TryGetValue(dep.Name, out var list)) parents[dep.Name] = list = new List<PackageDetails>();
                        list.Add(parent);
                        pending.Enqueue(dep.Name);
                    }
                }
                catch (Newtonsoft.Json.JsonException ex)
                {
                    Debug.LogWarning(PackageExport.Prefix + "Cannot read dependencies of " + id + ". " + ex.Message);
                }
            }
            // Neither stale references nor saved overrides can create new rows.
            rows = evaluation.projectPackages.Values.Where(p => !PackageSources.IsTemporary(p))
                .OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase)
                .Select(p => new DependencyRow(p, direct.Contains(p.id), Edit(p.id),
                    parents.TryGetValue(p.id, out var list) ? list : null)).ToList();
            guideRows = rows.Where(r => r.selected && !(r.indirect && manualIds.Contains(r.package.id))).Concat(manual).ToArray();
            // An alternative in the instructions only. Never infer an installed Toon package or version.
            hasPoiyomiPro = guideRows.Any(r => r.IsPoiyomiPro);
            offerToon = hasPoiyomiPro && !config.poiyomiProOnly;
            listings = guideRows.Where(r => r.listing && !r.invalid && !PackageSources.DefaultListing(r.url))
                .Select(r => r.url).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        }

        public static bool IsGenerated(string path)
        {
            if (path.StartsWith("Assets/RyciaCommissionSetup/", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("Assets/_RyciaPackageImporter/", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.EndsWith(RepoSuffix, StringComparison.OrdinalIgnoreCase)) return true;
            if (!path.EndsWith(TextSuffix, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return false;
            try
            {
                using (var reader = File.OpenText(path))
                {
                    var buffer = new char[Header.Length];
                    return reader.ReadBlock(buffer, 0, buffer.Length) == buffer.Length && new string(buffer) == Header;
                }
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        public string Guide(DateTimeOffset when, string sha256 = null, string importerHash = null)
        {
            var timeZone = TimeZoneInfo.Local;
            var zone = timeZone.IsDaylightSavingTime(when) ? timeZone.DaylightName : timeZone.StandardName;
            var text = new StringBuilder();
            text.AppendLine(Header + title + ".unitypackage");
            text.AppendLine("SHA-256: " + (sha256 ?? "Calculated when the package is exported"));
            if (bothFormats)
            {
                text.AppendLine("Importer: " + title + PackageFilename.ImporterSuffix + ".unitypackage");
                text.AppendLine("SHA-256: " + (importerHash ?? "Calculated when the package is exported"));
            }
            text.AppendLine("Unity " + Application.unityVersion);
            text.AppendLine("Exported " + when.ToString("yyyy-MM-dd HH:mm:ss 'UTC'zzz", CultureInfo.InvariantCulture) + " (" + zone + ")");
            text.AppendLine();
            text.AppendLine("BEFORE IMPORTING");
            if (embedded)
            {
                if (bothFormats)
                {
                    text.AppendLine("Choose ONE package. Both contain the same content.");
                    text.AppendLine("Standard: Install the required dependencies first, then import " + title + ".unitypackage.");
                    text.AppendLine("Guided: Open " + title + PackageFilename.ImporterSuffix + ".unitypackage in a VRChat SDK project. Select both items inside it.");
                }
                else text.AppendLine("Open a VRChat SDK project and import both files. The \".packed\" file in the package contains your Unity content.");
                text.AppendLine("Review the dependencies in Rycia's Package Importer. You can install them automatically or manually.");
                text.AppendLine("To try again, go to the top bar under \"Rycia > Package Importer > Run\" " + title + (bothFormats ? PackageFilename.ImporterSuffix : "") + ".");
                text.AppendLine("Install any manual requirements first!");
            }
            else text.AppendLine("Install all required dependencies before importing the main package.");
            text.AppendLine("The versions listed below were the versions used when its creator exported them, and are the minimum required version for each dependency.");
            text.AppendLine();
            text.AppendLine(embedded ? "For manual installation or updates, use the listed sources in VCC or ALCOM." :
                "Use the source listed for each dependency. Install VPM packages through VCC or ALCOM.");
            text.AppendLine("Importing a VPM dependency as a \".unitypackage\" file instead of can break your package!");
            if (guideRows.Any(r => r.prerelease))
            {
                text.AppendLine();
                text.AppendLine("PRERELEASE PACKAGES");
                text.AppendLine("This list includes \"beta\" or other pre-release versions of a dependency.\n" +
                    "Enable prerelease packages in your package manager. In ALCOM, go to \"Manage Project > Select Packages\" and turn \"Show Prerelease Packages\" on.");
            }
            Section(text, true);
            if (guideRows.Any(r => !r.required)) Section(text, false);
            text.AppendLine();
            text.AppendLine("ALCOM SETUP");
            text.AppendLine("For VRChat content, ALCOM is reccomended over VCC by Rycia's Package Exporter. ALCOM is the community version of the official VRChat project manager, with several quality-of-life improvements.");
            text.AppendLine("https://vrc-get.anatawa12.com/en/alcom/");
            if (listings.Length > 0)
            {
                text.AppendLine("1. In ALCOM, choose \"Import Repository List\" in \"Repositories\" and select");
                text.AppendLine("   \"" + RepositoriesName + "\".");
                text.AppendLine("2. Review the sources and choose \"Add Repositories\". Skip any you already have.");
                text.AppendLine("3. Open \"Manage\" on your project and install the required VPM packages.");
            }
            else text.AppendLine("No additional VPM listings are included. You can skip importing the repository file.");
            text.AppendLine("The repository file is for ALCOM only. It adds package sources to your package list, and you must install them to your project seperately.");
            text.AppendLine();
            text.AppendLine("Exported by Rycia's Package Exporter - https://vpm.rycia-soulblight.net/");
            text.AppendLine("VPM listing - https://vpm.rycia-soulblight.net/index.json");
            return text.Replace('\u2014', '-').ToString();
        }

        private void Section(StringBuilder text, bool required)
        {
            text.AppendLine();
            text.AppendLine(required ? "REQUIRED DEPENDENCIES" : "OPTIONAL DEPENDENCIES");
            int number = 0;
            foreach (var r in guideRows.Where(r => r.required == required))
            {
                var p = r.package;
                var eitherEdition = offerToon && r.IsPoiyomiPro;
                text.AppendLine((++number) + ". " + p.name + (string.IsNullOrEmpty(p.version) ? "" : " " + p.version) +
                    (r.prerelease ? " (prerelease)" : "") + (eitherEdition ? " or Poiyomi Toon" : ""));
                if (eitherEdition)
                {
                    text.AppendLine("   com.poiyomi.pro or com.poiyomi.toon");
                    text.AppendLine("   Install one or the other. Choose Pro if the materials use Pro-only features. Poiyomi Pro will always look better, but comes with a (well worth it) subscription fee, while Poiyomi Toon is free to use and lacks certain advanced features. For most users, Poiyomi Toon is acceptable in place of Poiyomi Pro.");
                }
                else if (!string.IsNullOrEmpty(p.id)) text.AppendLine("   " + p.id);
                if (!string.IsNullOrEmpty(p.author)) text.AppendLine("   Author - " + p.author);
                if (!string.IsNullOrEmpty(r.url)) text.AppendLine("   " + r.method + " - " + r.url);
                else if (!string.IsNullOrEmpty(p.id)) text.AppendLine("   " + r.method);
            }
            if (number == 0) text.AppendLine("None listed.");
        }

        public void CheckDestination(string directory)
        {
            if (Invalid) throw new InvalidOperationException("Double check dependencies and sources in \"Dependency View\" before exporting.");
            foreach (var name in new[] { GuideName, RepositoriesName })
            {
                var path = Path.Combine(directory, name);
                if (File.Exists(path) || Directory.Exists(path))
                    throw new IOException("Dependency output already exists! Nothing was overwritten at \"" + path + "\".");
            }
        }

        internal static string Hash(string path)
        {
            using (var input = File.OpenRead(path))
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }

        public void Write(string staging, string archive, string importer = null)
        {
            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(staging, GuideName), Guide(DateTimeOffset.Now, Hash(archive), importer == null ? null : Hash(importer)), utf8);
            File.WriteAllLines(Path.Combine(staging, RepositoriesName), listings, utf8);
        }
    }
}
