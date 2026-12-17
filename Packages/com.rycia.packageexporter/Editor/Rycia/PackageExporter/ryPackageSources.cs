using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Rycia.PackageExporter
{
    // Only public listings that matched actual package IDs. Never export a user's entire
    // ALCOM repository list, local cache paths, package download URLs or private headers.
    internal static class PackageSources
    {
        private const string Official = "https://vrchat.github.io/packages/index.json";
        private const string Curated = "https://vrchat-community.github.io/vpm-listing-curated/index.json";
        // URL hints only, consulted after reading a local manifest. No repository
        // or package manager listing is ever enumerated to populate the inventory.
        internal static string ListingFallback(string id)
        {
            switch (id)
            {
                case "com.vrchat.base":
                case "com.vrchat.avatars":
                case "com.vrchat.worlds":
                case "com.vrchat.core.vpm-resolver": return Official;
                case "com.llealloo.audiolink":
                case "vrchat.blackstartx.gesture-manager":
                case "dev.vrlabs.av3manager": return Curated;
                case "com.vrcfury.vrcfury": return "https://vcc.vrcfury.com/";
                case "com.poiyomi.pro":
                case "com.poiyomi.thryeditor":
                case "com.poiyomi.toon": return "https://poiyomi.github.io/vpm/index.json";
                case "com.rycia.packageexporter": return "https://vpm.rycia-soulblight.net/index.json";
                case "nadena.dev.modular-avatar":
                case "nadena.dev.ndmf": return "https://vpm.nadena.dev/vpm.json";
                case "jp.lilxyzw.liltoon": return "https://lilxyzw.github.io/vpm-repos/vpm.json";
                case "com.furality.somnashader": return "https://furality.github.io/vcc-packages/index.json";
                case "at.pimaker.ltcgi": return "https://vpm.pimaker.at/index.json";
                case "com.awavr.core":
                case "com.awavr.hierarchyplus":
                case "com.awavr.noautogame":
                case "com.awavr.vrcsdkplus": return "https://awa-vr.github.io/vrc-tools-vpm/index.json";
                case "com.github.kurotu.material-replacer": return "https://kurotu.github.io/vpm-repos/vpm.json";
                case "com.hfcred.animationrepathing": return "https://hfcred.github.io/VPM-Listing/index.json";
                case "com.nanochip.avatarlimbscaling": return "https://xnanochip.github.io/VPM-Package-Listing/index.json";
                case "com.ygdr.animator":
                case "com.ygdr.mdv": return "https://yergoddamnright.github.io/YGDR-VPM-Listing/index.json";
                case "d4rkpl4y3r.d4rkavataroptimizer": return "https://d4rkc0d3r.github.io/vpm-repos/main.json";
                case "de.thryrallo.vrc.avatar-performance-tools": return "https://vpm.thry.dev/index.json";
                case "dev.foxscore.easy-login": return "https://foxscore.dev/vpm/index.json";
                case "dev.hai-vr.animator-as-code.v1":
                case "dev.hai-vr.animator-as-code.v1.modular-avatar":
                case "dev.hai-vr.animator-as-code.v1.vrchat":
                case "dev.hai-vr.animator-as-code.v1.vrchat-destructive-workflow":
                case "dev.hai-vr.fuck-osc-config": return "https://hai-vr.github.io/vpm-listing/index.json";
                case "dev.vrlabs.follower": return "https://api.vrlabs.dev/listings/category/Systems";
                case "dev.vrlabs.instancer": return "https://api.vrlabs.dev/listings/category/Components";
                case "gogoloco": return "https://spokeek.github.io/goloco/index.json";
                case "io.github.rurre.pumkinsavatartools": return "https://rurre.github.io/vpm/index.json";
                case "adjerry91.vrcft.templates": return "https://adjerry91.github.io/VRCFaceTracking-Templates/index.json";
                case "numeira.auto-certify-copyright-agreement": return "https://rerigferl.github.io/vpm/vpm.json";
                case "wholesomevr.sps-configurator": return "https://wholesomevr.github.io/SPS-Configurator/index.json";
                default: return null;
            }
        }

        public static bool DefaultListing(string url) { return url == Official || url == Curated; }

        public static string PublicUrl(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl) ||
                !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.HostNameType != UriHostNameType.Dns || uri.IsLoopback || !uri.Host.Contains(".") ||
                uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
                uri.UserInfo.Length > 0 || uri.Fragment.Length > 0) return null;
            // Some VPM listings (including LTCGI) end ZIP URLs with an empty query.
            // Never discard a populated query: it could contain a credential or select another file.
            if (uri.Query == "?") return uri.GetLeftPart(UriPartial.Path);
            return uri.Query.Length == 0 ? uri.AbsoluteUri : null;
        }

        [Serializable]
        private sealed class Author { public string name, url; }

        [Serializable]
        private sealed class Manifest
        {
            public string name, displayName, version, description, repo, storeUrl, homepage, documentationUrl;
            public Author author;
        }

        private static PackageDetails Read(string path)
        {
            var json = File.ReadAllText(path);
            var manifest = JsonUtility.FromJson<Manifest>(json);
            if (manifest == null || string.IsNullOrWhiteSpace(manifest.name))
                throw new InvalidDataException("Missing package name.");
            var id = manifest.name.Trim();
            var entry = new PackageDetails
            {
                id = id, name = Clean(manifest.displayName, id), description = manifest.description,
                version = Clean(manifest.version, "Unknown"), author = Clean(manifest.author?.name, "Not listed"),
                manifest = json
            };
            var listing = PublicUrl(manifest.repo);
            if (listing != null && !listing.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) listing = null;
            entry.listing = listing ?? ListingFallback(id);
            if (entry.listing != null)
                entry.method = DefaultListing(entry.listing) ? "VPM • built-in listing" : "VPM listing";
            else
            {
                entry.method = "Publisher";
                entry.page = PublicUrl(manifest.storeUrl) ?? PublicUrl(manifest.homepage) ??
                    PublicUrl(manifest.documentationUrl) ?? PublicUrl(manifest.author?.url);
                if (entry.page == null && id == "gay.shader.orbits_1") entry.page = "https://shader.gay/";
            }
            return entry;
        }

        private static string Clean(string text, string fallback)
        {
            return string.IsNullOrWhiteSpace(text) ? fallback : text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        // VRCFury writes its generated assets into a package-shaped scratch directory.
        internal static bool IsTemporary(PackageDetails package) =>
            string.Equals(package.id, "com.vrcfury.temp", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(package.name, "VRCFury Temp Files", StringComparison.OrdinalIgnoreCase);

        public static Dictionary<string, PackageDetails> Installed()
        {
            var packages = new Dictionary<string, PackageDetails>(StringComparer.Ordinal);
            var root = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Packages");
            if (!Directory.Exists(root)) return packages;
            foreach (var folder in Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.Ordinal))
            {
                var path = Path.Combine(folder, "package.json");
                if (!File.Exists(path)) continue;
                try
                {
                    var package = Read(path);
                    if (IsTemporary(package)) continue;
                    if (packages.ContainsKey(package.id))
                        Debug.LogWarning(PackageExport.Prefix + "Skipping duplicate package ID " + package.id + " in " + path);
                    else packages.Add(package.id, package);
                }
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException)
                {
                    Debug.LogWarning(PackageExport.Prefix + "Skipping " + path + ". " + e.Message);
                }
            }
            return packages;
        }
    }

    internal sealed class PackageDetails
    {
        public string id, name, version, author, method, page, listing, description, manifest;

        internal JObject Requirements(Func<string, bool> includeRegistryEntry)
        {
            if (string.IsNullOrWhiteSpace(manifest)) return new JObject();
            var data = JObject.Parse(manifest);
            var result = data["vpmDependencies"] as JObject ?? new JObject();
            if (data["dependencies"] is JObject unity)
                foreach (var dep in unity.Properties())
                    if (result[dep.Name] == null && includeRegistryEntry(dep.Name))
                        result[dep.Name] = dep.Value;
            return result;
        }
    }
}
