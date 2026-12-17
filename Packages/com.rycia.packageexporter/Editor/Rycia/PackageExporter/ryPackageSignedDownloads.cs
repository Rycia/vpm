using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace Rycia.PackageExporter
{
    // Snapshot only selected package records. Never embed other catalog entries or private URLs.
    internal static class SignedDownloads
    {
        internal static void Pin(JObject recipe)
        {
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = 536870912 })
            {
                byte[] Fetch(string url)
                {
                    var request = http.GetAsync(url);
                    while (!request.IsCompleted)
                    {
                        if (!UnityEngine.Application.isBatchMode && EditorUtility.DisplayCancelableProgressBar(
                            "Preparing package signing", "Checking " + new Uri(url).Host, .75f))
                            throw new OperationCanceledException("Cancelled signed package export.");
                        System.Threading.Thread.Sleep(50);
                    }
                    using (var response = request.GetAwaiter().GetResult())
                    {
                        response.EnsureSuccessStatusCode();
                        if (response.RequestMessage.RequestUri.Scheme != "https") throw new IOException("Insecure download redirect!");
                        return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                    }
                }
                Pin(recipe, url => JObject.Parse(System.Text.Encoding.UTF8.GetString(Fetch(url)).TrimStart('\uFEFF')), url =>
                {
                    using (var sha = SHA256.Create())
                        return BitConverter.ToString(sha.ComputeHash(Fetch(url))).Replace("-", "").ToLowerInvariant();
                });
            }
        }

        internal static void Pin(JObject recipe, Func<string, JObject> catalog, Func<string, string> digest)
        {
            var pins = (JObject)recipe["pins"];
            var omitted = new HashSet<string>((recipe["omitted"] ?? recipe["optional"] ?? new JArray()).Values<string>(), StringComparer.OrdinalIgnoreCase);
            var catalogs = new Dictionary<string, JObject>();
            int count = 0;
            void Visit(string id, string parent, string range)
            {
                if (omitted.Contains(id) || id == "com.vrcfury.temp") return;
                var pin = pins[id] as JObject;
                if (pin == null) pins[id] = pin = new JObject();
                var floor = RyciaPackageSigningPolicy.Minimum(range);
                if (pin["download"] != null)
                {
                    if (RyciaPackageSigningPolicy.Compare((string)pin["version"], floor) < 0)
                        throw new IOException("Update " + id + " to at least " + floor + " before signing.");
                    return;
                }
                if (++count > 128) throw new IOException("Too many dependencies to sign.");
                var url = PackageSources.PublicUrl((string)pin["url"] ?? PackageSources.ListingFallback(id) ?? parent);
                if (url == null) throw new IOException("Set a public listing for " + id + " in Dependency View before signing.");
                if (!catalogs.TryGetValue(url, out var data)) catalogs[url] = data = catalog(url);
                var versions = data["packages"]?[id]?["versions"] as JObject;
                if (versions == null) throw new IOException("No listing entry for " + id + " at " + new Uri(url).Host);
                var sourceVersion = (string)pin["version"];
                var minimum = RyciaPackageSigningPolicy.Minimum(sourceVersion);
                if (RyciaPackageSigningPolicy.Compare(floor, minimum) > 0) minimum = floor;
                var version = !string.IsNullOrEmpty(sourceVersion) && versions[sourceVersion] != null &&
                    RyciaPackageSigningPolicy.Compare(sourceVersion, minimum) >= 0 ? sourceVersion :
                    RyciaPackageSigningPolicy.SelectVersion(versions.Properties().Select(p => p.Name), minimum);
                if (version == null) throw new IOException("No eligible download for " + id + " at or above " + minimum);
                var entry = versions[version];
                var address = PackageSources.PublicUrl((string)entry["url"]);
                if ((string)entry["name"] != id || (string)entry["version"] != version)
                    throw new IOException("Cannot sign " + id + " " + version + ". The listing's package ID or version does not match its entry.");
                if (address == null)
                    throw new IOException("Cannot sign " + id + " " + version + ". The listing at " + new Uri(url).Host +
                        " must provide an HTTPS download URL without credentials, query parameters or a fragment.");
                var hash = (string)entry["zipSHA256"];
                if (string.IsNullOrWhiteSpace(hash)) hash = digest(address);
                if (!Regex.IsMatch(hash, @"\A[0-9a-fA-F]{64}\z")) throw new IOException("Invalid SHA-256 for " + id);
                pin["url"] = url;
                pin["version"] = version;
                pin["download"] = new JObject { ["name"] = id, ["version"] = version, ["url"] = address, ["zipSHA256"] = hash,
                    ["displayName"] = (string)entry["displayName"] ?? id, ["unity"] = (string)entry["unity"],
                    ["vpmDependencies"] = entry["vpmDependencies"]?.DeepClone() };
                foreach (var map in new[] { pin["requires"] as JObject, entry["vpmDependencies"] as JObject })
                    if (map != null)
                        foreach (var dep in map.Properties()) Visit(dep.Name, url, (string)dep.Value);
            }
            foreach (var id in recipe["roots"].Values<string>()
                .Concat((recipe["extras"] ?? new JArray()).Values<string>())
                .Concat((recipe["indirect"] ?? new JArray()).Values<string>()))
            {
                Visit(id, null, null);
                if (id == "com.poiyomi.pro" && !(bool)recipe["proOnly"]) Visit("com.poiyomi.toon", null, null);
                if (id == "com.poiyomi.toon") Visit("com.poiyomi.pro", null, null);
            }
        }
    }
}
