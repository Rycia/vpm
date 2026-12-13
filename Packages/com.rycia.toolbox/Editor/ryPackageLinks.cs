using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace Rycia.Toolbox
{
    // Public data is a sorted object of SHA-256 -> storefront URLs. Queries never leave this PC.
    internal sealed class PackageLinks
    {
        public const string Address="https://rycia.github.io/vpm/package-links.json";
        const int Limit=4<<20;
        static readonly Regex Key=new(@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant);
        readonly Dictionary<string,string[]> rows=new(StringComparer.Ordinal);
        public bool stale;
        public int Count=>rows.Count;
        public static PackageLinks Parse(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length>Limit) throw new InvalidDataException();
            var result=new PackageLinks();
            var doc=JObject.Parse(json,new Newtonsoft.Json.Linq.JsonLoadSettings {
                DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error });
            foreach (var row in doc.Properties())
            {
                if (!Key.IsMatch(row.Name) || !(row.Value is JArray values) || values.Count<1 || values.Count>12)
                    throw new InvalidDataException();
                var links=new List<string>();
                foreach (var token in values)
                {
                    if (token.Type!=JTokenType.String) throw new InvalidDataException();
                    string url=(string)token;
                    if (url.Length>1024 || !url.StartsWith("https://",StringComparison.Ordinal) ||
                        StoreLink.Read(new Link{url=url})?.url!=url || links.Contains(url,Words.CI)) throw new InvalidDataException();
                    links.Add(url);
                }
                result.rows.Add(row.Name,links.ToArray());
            }
            if (result.Count==0) throw new InvalidDataException();
            return result;
        }
        public static PackageLinks Load(bool force,CancellationToken token,string cache=null,HttpMessageHandler transport=null)
        {
            cache??=Store.Cached("LibraryIndex","store-directory-v1");
            PackageLinks prior=null;
            try
            {
                if (File.Exists(cache))
                {
                    prior=Parse(Store.Read(cache,Limit));
                    var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(cache);
                    if (!force && age>=TimeSpan.Zero && age<TimeSpan.FromHours(24)) return prior;
                }
            }
            catch { prior=null; }
            token.ThrowIfCancellationRequested();
            try
            {
                using var http=new HttpClient(transport??new StoreHttps(Limit)){Timeout=TimeSpan.FromSeconds(20)};
                http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                using var response=http.GetAsync(Address,token).GetAwaiter().GetResult();
                response.EnsureSuccessStatusCode();
                var bytes=response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                if (bytes.Length>Limit) throw new InvalidDataException();
                var current=Parse(Encoding.UTF8.GetString(bytes));
                token.ThrowIfCancellationRequested();
                Store.CacheBytes(cache,bytes);
                return current;
            }
            catch when (!token.IsCancellationRequested)
            {
                prior??=new PackageLinks();
                prior.stale=true;
                return prior;
            }
        }
        public IEnumerable<string> Lookup(IEnumerable<string> hashes)=>hashes.Where(h=>h!=null && rows.ContainsKey(h))
            .SelectMany(h=>rows[h]).Distinct(Words.CI);
        public int Append(Product product,IEnumerable<string> hashes,bool onlyEmpty)
        {
            if (onlyEmpty && (product.skipAutoLinks || product.links.Any(l=>l.type=="Product" && !string.IsNullOrWhiteSpace(l.url)))) return 0;
            int count=product.links.Count;
            foreach (string url in Lookup(hashes)) StoreLink.AddProducts(product,url);
            return product.links.Count-count;
        }
        // Keep looking up the same archive cheap across domain reloads, including interrupted scans.
        public static string Digest(Package p,CancellationToken token,bool force=false,string cache=null)
        {
            token.ThrowIfCancellationRequested();
            if (p.size<=0 || !p.Current()) return null;
            cache??=Store.Cached("LibraryIndex","unitypackage-sha256|"+p.Signature);
            if (!force && File.Exists(cache))
            {
                try
                {
                    string value=Store.Read(cache,128);
                    if (Key.IsMatch(value)) return value;
                }
                catch (IOException) { }
            }
            using var file=new FileStream(p.path,FileMode.Open,FileAccess.Read,FileShare.Read,131072,FileOptions.SequentialScan);
            using var sha=SHA256.Create();
            byte[] buffer=new byte[131072];
            int read;
            while ((read=file.Read(buffer,0,buffer.Length))>0)
            {
                token.ThrowIfCancellationRequested();
                sha.TransformBlock(buffer,0,read,null,0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
            if (file.Length!=p.size || !p.Current()) return null;
            string hash=Store.Hex(sha.Hash);
            Store.CacheBytes(cache,Encoding.ASCII.GetBytes(hash));
            return hash;
        }
        public static string Identity(Part p)
        {
            if (p.unavailable || p.data.keepSeparate || p.data.selection.Count!=0 || p.data.merged.Count!=0 ||
                p.missingPackages || p.packages.Count==0 || p.packages.Any(pkg=>string.IsNullOrEmpty(pkg.sha256))) return "";
            return string.Join("|",p.packages.Select(pkg=>pkg.sha256).Distinct().OrderBy(s=>s,StringComparer.Ordinal));
        }
        public static void FillBlanks(Product d,StoreLink source,StoreResult result)
        {
            if (result.adult || result.error!="") return;
            // Auto-fill has narrower semantics than Refresh store info. Skip previously recorded
            // values as well as local edits. A future manual refresh can still compare alternatives.
            var missing=result.values.Where(v=>!string.IsNullOrWhiteSpace(v.Value) &&
                !d.storeFacts.Any(f=>f.field==v.Key) && (!Metadata.Maps(v.Key) || string.IsNullOrWhiteSpace(Metadata.LocalValue(d,v.Key))))
                .ToDictionary(v=>v.Key,v=>v.Value);
            if (missing.Count>0) Metadata.Record(d,source.platform,source.url,missing,fillOnly:true);
        }
    }
}
