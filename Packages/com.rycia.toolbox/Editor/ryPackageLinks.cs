using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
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
    // Keep only a short membership filter and records actually used during this editor session.
    internal sealed class PackageLinks
    {
        public const string Address="https://vpm.rycia-soulblight.net/package-links/";
        const int Limit=1<<20;
        static readonly Regex Key=new(@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant);
        internal sealed class Entry
        {
            public string[] links,linkedHashes;
            public string VersionKey(string hash)
            {
                var pages=links.Where(v=>v!=RyciaShop.FuralityPortal).OrderBy(v=>v,StringComparer.Ordinal);
                return pages.Any()?string.Join(",",pages):null;
            }
        }
        readonly HashSet<string> prefixes=new(StringComparer.Ordinal);
        readonly ConcurrentDictionary<string,Entry> rows=new(StringComparer.Ordinal);
        static readonly object gate=new();
        static PackageLinks session;
        readonly DateTime created=DateTime.UtcNow;
        public volatile bool stale;
        public int Count=>rows.Count;
        public static Entry Parse(string hash,string json)
        {
            if (!Key.IsMatch(hash) || string.IsNullOrEmpty(json) || json.Length>32768) throw new InvalidDataException();
            var doc=JObject.Parse(json,new JsonLoadSettings {DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
            string[] Values(string field,int max)
            {
                if (!(doc[field] is JArray items) || items.Count>max || items.Any(i=>i.Type!=JTokenType.String))
                    throw new InvalidDataException();
                var values=items.Select(i=>(string)i).ToArray();
                if (values.Distinct(Words.CI).Count()!=values.Length) throw new InvalidDataException();
                return values;
            }
            var row=new Entry {links=Values("links",12),linkedHashes=doc["linkedHashes"]==null?Array.Empty<string>():Values("linkedHashes",128)};
            if (doc.Count!=(doc["linkedHashes"]==null?1:2) || row.links.Length==0 || row.linkedHashes.Any(h=>h==hash || !Key.IsMatch(h)))
                throw new InvalidDataException();
            foreach (string url in row.links)
                if (url.Length>1024 || !url.StartsWith("https://",StringComparison.Ordinal) ||
                    url.StartsWith("https://discord.com/") || (url.StartsWith("https://www.patreon.com/") &&
                    !Regex.IsMatch(url,@"\Ahttps://www\.patreon\.com/posts/[1-9][0-9]{0,18}\z")) || StoreLink.Read(new Link{url=url})?.url!=url) throw new InvalidDataException();
            return row;
        }
        static string Read(string file,int limit,CancellationToken token,HttpMessageHandler transport)
        {
            using var http=new HttpClient(transport??new StoreHttps(limit),transport==null){Timeout=TimeSpan.FromSeconds(15)};
            http.DefaultRequestHeaders.Accept.ParseAdd(file.EndsWith(".json")?"application/json":"text/plain");
            using var response=http.GetAsync(Address+file,token).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            var bytes=response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            if (bytes.Length>limit) throw new InvalidDataException();
            token.ThrowIfCancellationRequested();
            return Encoding.UTF8.GetString(bytes);
        }
        public static PackageLinks Load(bool force,CancellationToken token,HttpMessageHandler transport=null)
        {
            token.ThrowIfCancellationRequested();
            lock (gate)
            {
                if (transport==null && !force && session!=null && DateTime.UtcNow-session.created<TimeSpan.FromHours(24))
                    return session;
                var result=new PackageLinks();
                try
                {
                    var text=Read("prefixes.txt",Limit,token,transport);
                    foreach (var prefix in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!Regex.IsMatch(prefix,@"\A[0-9a-f]{12}\z") || !result.prefixes.Add(prefix))
                            throw new InvalidDataException();
                    }
                    if (result.prefixes.Count==0) throw new InvalidDataException();
                    if (transport==null) session=result;
                    return result;
                }
                catch when (!token.IsCancellationRequested)
                {
                    // A partial or unavailable filter must never trigger requests for arbitrary hashes.
                    return new PackageLinks {stale=true};
                }
            }
        }
        public Entry Resolve(string hash,CancellationToken token,HttpMessageHandler transport=null)
        {
            token.ThrowIfCancellationRequested();
            if (hash==null || !Key.IsMatch(hash) || !prefixes.Contains(hash.Substring(0,12))) return null;
            lock (rows)
            {
                if (rows.TryGetValue(hash,out var existing)) return existing;
                try
                {
                    var entry=Parse(hash,Read(hash+".json",32768,token,transport));
                    rows.TryAdd(hash,entry);
                    return entry;
                }
                catch when (!token.IsCancellationRequested) { stale=true; return null; }
            }
        }
        public IEnumerable<string> Lookup(IEnumerable<string> hashes)=>hashes
            .SelectMany(h=>h!=null && rows.TryGetValue(h,out var row)?row.links:Array.Empty<string>()).Distinct(Words.CI);
        public int Append(Product product,IEnumerable<string> hashes,bool onlyEmpty)
        {
            if (onlyEmpty && (product.skipAutoLinks || product.links.Any(l=>l.type=="Product" && !string.IsNullOrWhiteSpace(l.url)))) return 0;
            int count=product.links.Count;
            foreach (string url in Lookup(hashes)) StoreLink.AddProducts(product,url);
            return product.links.Count-count;
        }
        public static bool LooseAsset(FileInfo file) =>
            Words.CI.Equals(file.Extension,".fbx") || (Words.CI.Equals(file.Extension,".png") &&
            !Regex.IsMatch(file.Name,@"(?i)^(?:thumb(?:nail)?|cover|preview|banner|logo|icon|gallery|screenshot|poster)(?:[\W_\d]|$)"));

        // Match distribution names, not incidental mentions in clothing or prefab names.
        static readonly Regex DependencyArchive=new(
            @"^(?:(?:\d+|shader)[ _.-]+)*(?:poi(?:yomi)?[ _-]?(?:toon|pro)(?:shader)?|poiyomi|liltoon|mochies[ ._-]+unity[ ._-]+shaders|unlitwf|com\.mmmaellon\.smartobjectsync|final[ _-]?ik[ _.-]*v?[\d.]+[ _-]+stub)(?:[\W_\d]|$)",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static bool IsDependency(Package p)=>DependencyArchive.IsMatch(Path.GetFileName(p.path)??"");

        // Keep standalone dependencies eligible, including folders of multiple shader versions.
        public static bool Bundled(Package p)
        {
            var part=p.owner;
            if (part==null || !IsDependency(p) || part.Category=="Shaders") return false;
            return part.packages.Any(other=>!IsDependency(other)) ||
                part.looseAssets.Any(a=>Words.CI.Equals(Path.GetExtension(a.path),".fbx"));
        }

        public static void PrepareLooseFiles(Part part)
        {
            part.looseFingerprint=null;
            if (part.looseAssets.Count==0 || part.packages.Any(p=>!Bundled(p))) return;
            var files=part.looseAssets.Where(a=>Words.CI.Equals(Path.GetExtension(a.path),".fbx")).ToArray();
            if (files.Length==0) files=part.looseAssets.ToArray();
            part.looseFingerprint=files.Length==1 ? files[0] : new Package {owner=part,info=new Variant(),
                members=files,size=files.Sum(f=>f.size),path=part.Folder};
        }
        public static IEnumerable<Package> LookupFiles(Part part) => part.looseFingerprint!=null
            ? new[]{part.looseFingerprint} : part.packages.Where(p=>!Bundled(p));

        // Keep looking up the same archive cheap across domain reloads, including interrupted scans.
        public static string Digest(Package p,CancellationToken token,bool force=false,string cache=null)
        {
            token.ThrowIfCancellationRequested();
            if (p.size<=0 || !p.Current()) return null;
            if (p.members!=null)
            {
                var hashes=p.members.Select(m=>Digest(m,token,force)).ToArray();
                if (hashes.Contains(null) || !p.Current()) return null;
                return Store.Hash(string.Join("\n",hashes.OrderBy(h=>h,StringComparer.Ordinal)));
            }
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
                p.missingPackages || p.packages.Count==0 || p.packages.Any(pkg=>Bundled(pkg) || string.IsNullOrEmpty(pkg.sha256))) return "";
            return string.Join("|",p.packages.Select(pkg=>pkg.versionGroup??pkg.sha256).Distinct().OrderBy(s=>s,StringComparer.Ordinal));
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
