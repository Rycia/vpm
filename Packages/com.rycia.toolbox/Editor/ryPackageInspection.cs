using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace Rycia.Toolbox
{
    internal sealed class Member
    {
        public string guid, path, hash, metaHash;
        public long bytes;
        public List<string> references = new();
        public bool Model => Regex.IsMatch(path,@"(?i)\.(obj|fbx)$");
    }
    internal sealed class Inspection
    {
        public List<Member> files = new();
        public List<string> features = new(), suggestions = new();
        public List<Dependency> declared = new();
        public Dictionary<string,string> detected=new(Words.CI);
        public bool hasShaderSources;
        public List<string> optimized=new();
    }

    // Strict reader for Unity's GUID/pathname, GUID/asset, GUID/asset.meta tar layout.
    // Never materialize archive paths. Only one explicitly requested model can leave the stream.
    internal static class Archive
    {
        private static readonly Regex Entry = new(@"^([a-fA-F0-9]{32})(?:/(asset|asset\.meta|pathname|preview\.png)?)?$");
        private static readonly Regex GuidRef = new(@"(?i)\bguid\s*:\s*([a-f0-9]{32})\b");
        private static readonly Regex PackageId = new(@"^[a-z0-9][a-z0-9\-_.]{1,120}$");
        private static readonly Regex TextAsset = new(@"(?i)\.(prefab|mat|unity|asset|anim|controller|shader|asmdef|json|meta|md|txt)$");
        private static readonly string[] Indicators = { "AudioLink","VRCFury","Modular Avatar","PhysBone","VRCContact","Constraint","Face Tracking" };
        public static string CachePath(Package p,Limits limits) => Store.Cached("PackageManifests","v6" + p.Signature + Store.Json(limits));
        public static Inspection Inspect(Package p,Limits limits,CancellationToken cancel,bool force=false,string cache=null)
        {
            if (!p.Current()) throw new IOException();
            cache ??= CachePath(p,limits);
            if (!force && File.Exists(cache))
            {
                try
                {
                    var saved=Store.Parse<Inspection>(Store.Read(cache,64<<20));
                    if (saved.files.Count>0 && saved.files.All(f=>Safe(f.path) && Regex.IsMatch(f.guid,"^[0-9a-f]{32}$") && f.references!=null)
                        && saved.suggestions!=null && saved.features!=null && saved.declared!=null && saved.detected!=null &&
                        saved.optimized!=null && saved.detected.All(hit=>KnownAssets.Names.ContainsKey(hit.Key) && Safe(hit.Value))) return saved;
                }
                catch { }
            }
            var result=Read(p,limits,cancel,null,out _);
            if (!p.Current()) throw new IOException();
            Store.CacheBytes(cache,Encoding.UTF8.GetBytes(Store.Json(result)));
            return result;
        }

        public static byte[] Model(Package p,Member member,Limits limits,CancellationToken cancel,string cache=null)
        {
            if (!p.Current() || !member.Model || member.bytes<=0 || member.bytes>Math.Min(limits.fileMB,limits.memoryMB/3)*1048576L)
                throw new InvalidDataException();
            cache ??=Store.Cached("Previews",p.Signature+member.guid+member.hash);
            using var sha=SHA256.Create();
            if (File.Exists(cache) && new FileInfo(cache).Length==member.bytes)
            {
                byte[] cached=File.ReadAllBytes(cache);
                if (Store.Hex(sha.ComputeHash(cached))==member.hash) return cached;
            }
            Read(p,limits,cancel,member,out byte[] model);
            if (model==null || Store.Hex(sha.ComputeHash(model))!=member.hash) throw new InvalidDataException();
            Store.CacheBytes(cache,model);
            return model;
        }

        public static bool Safe(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length>4096 || path.Count(c=>c=='/')>64 || path.Any(char.IsControl) || path.IndexOfAny(new[]{'\\',':','*','?','"','<','>','|'})>=0) return false;
            return (path=="Assets" || path.StartsWith("Assets/",StringComparison.Ordinal) || path.StartsWith("Packages/",StringComparison.Ordinal)) &&
                path.Split('/').All(s => s.Length>0 && s!="." && s!=".." && !s.EndsWith(".") && !s.EndsWith(" "));
        }
        private static long Number(byte[] header,int start,int length)
        {
            var digits=Encoding.ASCII.GetString(header,start,length).Trim('\0',' ');
            if (digits.Length==0 || digits.Any(c => c<'0' || c>'7')) throw new InvalidDataException();
            return Convert.ToInt64(digits,8);
        }
        private static void Fill(Stream source,byte[] buffer,int count)
        {
            int offset=0;
            while (offset<count)
            {
                int n=source.Read(buffer,offset,count-offset);
                if (n==0) throw new EndOfStreamException();
                offset+=n;
            }
        }
        private static Inspection Read(Package p,Limits limits,CancellationToken cancel,Member wanted,out byte[] model)
        {
            model=null;
            if (p.size>limits.archiveMB*1048576L) throw new InvalidDataException();
            using var input=File.OpenRead(p.path);
            using var gzip=new GZipStream(input,CompressionMode.Decompress);
            var map=new Dictionary<string,Member>();
            var seen=new HashSet<string>(Words.CI);
            var result=new Inspection();
            var automatic=wanted==null?new ArchiveDependencies():null;
            var buffer=new byte[65536];
            var header=new byte[512];
            long remaining=limits.expandedMB*1048576L;
            int refs=0;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            void Check()
            {
                cancel.ThrowIfCancellationRequested();
                if (timer.Elapsed.TotalSeconds>limits.seconds) throw new TimeoutException();
            }
            while (true)
            {
                Check();
                Fill(gzip,header,512);
                if (header.All(b=>b==0)) break;
                long checksum=0;
                for (int i=0;i<512;i++) checksum+=i>=148 && i<156 ? 32 : header[i];
                if (checksum!=Number(header,148,8) || header[345]!=0) throw new InvalidDataException();
                string name=Encoding.ASCII.GetString(header,0,100).TrimEnd('\0');
                var match=Entry.Match(name);
                if (!match.Success || !seen.Add(name) || seen.Count>limits.entries) throw new InvalidDataException();
                var guid=match.Groups[1].Value.ToLowerInvariant();
                var type=match.Groups[2].Value;
                long size=Number(header,124,12);
                long padding=(512-size%512)%512;
                remaining-=512+size+padding;
                if (remaining<0 || size>limits.fileMB*1048576L) throw new InvalidDataException();
                if (header[156]=='5' && size==0 && type=="") continue;
                if ((header[156]!=0 && header[156]!='0') || type=="" || (type=="pathname" && size>4096)) throw new InvalidDataException();
                if (!map.TryGetValue(guid,out var member)) map[guid]=member=new Member { guid=guid };
                bool take=wanted!=null && wanted.guid==guid && type=="asset";
                if (take && size!=wanted.bytes) throw new InvalidDataException();
                bool sample=wanted==null && (type=="asset" || type=="asset.meta") && (member.path==null || TextAsset.IsMatch(member.path) || type=="asset.meta");
                int length=take || type=="pathname" ? (int)size : sample ? (int)Math.Min(size,262144) : 0;
                byte[] data=length>0 ? new byte[length] : Array.Empty<byte>();
                bool detect=automatic!=null && type=="asset" && (member.path==null ||
                    member.path.EndsWith(".mat",StringComparison.OrdinalIgnoreCase) ||
                    member.path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase));
                if (detect) automatic.Start(member);
                using var sha=(type=="asset" || type=="asset.meta") && wanted==null ? SHA256.Create() : null;
                for (long pos=0;pos<size;)
                {
                    Check();
                    int n=(int)Math.Min(buffer.Length,size-pos);
                    Fill(gzip,buffer,n);
                    if (detect && pos==0 && Array.IndexOf(buffer,(byte)0,0,n)>=0) detect=false;
                    if (detect) automatic.Feed(buffer,n,pos+n==size);
                    if (pos<length) Buffer.BlockCopy(buffer,0,data,(int)pos,Math.Min(n,length-(int)pos));
                    sha?.TransformBlock(buffer,0,n,null,0);
                    pos+=n;
                }
                Fill(gzip,buffer,(int)padding);
                if (type=="pathname")
                {
                    member.path=new UTF8Encoding(false,true).GetString(data).TrimEnd('\0','\r','\n');
                    if (!Safe(member.path)) throw new InvalidDataException();
                    if (Scanner.KeyName(member.path)) member.path="Assets/Private license record.txt";
                    if (member.path.EndsWith(".cs",StringComparison.OrdinalIgnoreCase)) result.features.AddIfMissing("Custom Scripts");
                    if (member.path.EndsWith(".shader",StringComparison.OrdinalIgnoreCase)) result.features.AddIfMissing("Custom Shaders");
                }
                if (take) { model=data; return result; }
                if (sha!=null)
                {
                    sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    if (type=="asset.meta") member.metaHash=Store.Hex(sha.Hash);
                    else { member.hash=Store.Hex(sha.Hash); member.bytes=size; }
                }
                if (sample && Array.IndexOf(data,(byte)0)<0)
                {
                    string text=Encoding.UTF8.GetString(data);
                    foreach (Match reference in GuidRef.Matches(text))
                    {
                        if (++refs>500000) throw new InvalidDataException();
                        var id=reference.Groups[1].Value.ToLowerInvariant();
                        if (!id.StartsWith("0000000000000000") && member.references.Count<1024) member.references.AddIfMissing(id);
                    }
                    foreach (var tag in Indicators)
                        if (text.IndexOf(tag,StringComparison.OrdinalIgnoreCase)>=0)
                            result.features.AddIfMissing(tag=="PhysBone" ? "PhysBones" : tag=="VRCContact" ? "Contacts" : tag=="Constraint" ? "Constraints" : tag);
                    if (type=="asset" && result.declared.Count<256 && text.TrimStart().StartsWith("{") && text.Contains("\"dependencies\""))
                    {
                        try
                        {
                            var json=Store.Parse<JObject>(text);
                            if (json["dependencies"] is JObject deps && json["name"]!=null && json["version"]!=null)
                                foreach (var d in deps.Properties().Take(128))
                                    if (PackageId.IsMatch(d.Name) && d.Value.Type==JTokenType.String && d.Value.ToString().Length<64)
                                        result.declared.Add(new Dependency { package=d.Name,range=d.Value.ToString() });
                        }
                        catch { }
                    }
                }
            }
            if (map.Count==0 || map.Values.Any(f=>f.path==null) || map.Values.Sum(f=>(long)f.path.Length)>8_000_000) throw new InvalidDataException();
            result.files=map.Values.OrderBy(f=>f.path,Words.CI).ToList();
            automatic?.Complete(result);
            result.suggestions=result.files.SelectMany(f=>f.references).Where(id=>!map.ContainsKey(id)).Distinct().ToList();
            return result;
        }
    }
}
