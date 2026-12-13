using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    // Only user changes live in the sidecar. Re-read the exporter's files on each discovery pass.
    internal sealed class VersionRules
    {
        public string version="";
        public List<Dependency> added=new();
        public List<string> removed=new();
        public static string Key(Dependency d)=>First(d.package,d.id,d.name);
    }

    internal sealed class ExportGuide
    {
        const string TextSuffix=" Dependencies.txt", RepoSuffix=".alcomrepositories", Header="Package dependencies for ";
        public string stem="", guide="", list="", unity="", exported="", version="", family="";
        public bool prerelease;
        public readonly List<Dependency> entries=new();
        public readonly List<string> repos=new(),listedRepos=new();
        static readonly Regex Release=new(@"(?i)(?:^|[\s_.(\-])(?:v(?:ersion)?\s*\d+(?:\.\d+){0,3}|\d+(?:\.\d+){1,3})(?=$|[\s_)\-])");
        static readonly Regex Numbered=new(@"^\d+\. (.+)$");
        static readonly Regex Minimum=new(@"^(.+?) [vV]?(\d+(?:\.\d+){0,3}(?:-[\w.-]+)?(?:\+[\w.-]+)?)$");
        static readonly Regex Identifier=new(@"^[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)+$");
        public static string Family(string name)=>Release.Replace(name," ",1).Trim(' ','_','-','.');
        public static string Stem(string path)
        {
            string name=Path.GetFileName(path);
            foreach (var suffix in new[]{TextSuffix,RepoSuffix})
                if (name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)) return name.Substring(0,name.Length-suffix.Length);
            return "";
        }

        static string[] Lines(string path)
        {
            var lines=Store.Read(path,1<<20).Replace("\r","").Split('\n');
            if (lines.Length>10000 || lines.Any(x=>x.Length>4096)) throw new InvalidDataException();
            return lines;
        }
        void AddRepo(string value,bool fromList=false)
        {
            string url=RepoStatus.Canonical(value);
            var target=fromList?listedRepos:repos;
            if (url!="" && !target.Contains(url)) target.Add(url);
        }
        void ReadText(string path)
        {
            var lines=Lines(path);
            if (!CI.Equals(lines[0],Header+stem+".unitypackage")) throw new InvalidDataException();
            bool required=false, section=false, ended=false, empty=false;
            Dependency row=null;
            foreach (string line in lines.Skip(1))
            {
                if (line=="ALCOM SETUP") { ended=true; break; }
                if (line=="REQUIRED DEPENDENCIES") { section=required=true; continue; }
                if (!section)
                {
                    if (line.StartsWith("Unity ")) unity=line.Substring(6);
                    if (line.StartsWith("Exported ")) exported=line.Substring(9);
                    if (line=="PRERELEASE PACKAGES") prerelease=true;
                    continue;
                }
                if (line=="OPTIONAL DEPENDENCIES") { required=false; row=null; continue; }
                if (line=="None listed.") { empty=true; continue; }
                var start=Numbered.Match(line);
                if (start.Success)
                {
                    if (entries.Count>=500) throw new InvalidDataException();
                    string title=start.Groups[1].Value.Replace(" (prerelease)","").Replace(" or Poiyomi Toon","");
                    var minimum=Minimum.Match(title);
                    row=new Dependency {optional=!required,name=minimum.Success?minimum.Groups[1].Value:title,
                        range=minimum.Success?">="+minimum.Groups[2].Value:""};
                    entries.Add(row);
                    continue;
                }
                if (row==null || !line.StartsWith("   ")) continue;
                string value=line.Trim();
                if (value=="com.poiyomi.pro or com.poiyomi.toon")
                {
                    row.package="com.poiyomi.pro"; row.alternatives="com.poiyomi.toon";
                    row.unversionedAlternative=true;
                }
                else if (Identifier.IsMatch(value) && row.package=="") row.package=value;
                else
                {
                    int sep=value.IndexOf(" - ",StringComparison.Ordinal);
                    string source=sep<0?"":value.Substring(sep+3);
                    if (source.StartsWith("https://",StringComparison.OrdinalIgnoreCase) && StoreLink.Web(source)!="")
                    {
                        row.url=source;
                        if (value.StartsWith("VPM")) AddRepo(source);
                        value=value.Substring(0,sep);
                    }
                    row.notes=string.Join("\n",new[]{row.notes,value}.Where(x=>x!=""));
                }
            }
            if (!section || !ended || (entries.Count==0 && !empty)) throw new InvalidDataException();
            guide=path;
        }

        public static void Discover(Part part,Scan scan,CancellationToken token)
        {
            foreach (var group in part.files.Where(f=>Stem(f)!="").GroupBy(f=>Path.Combine(Path.GetDirectoryName(f),Stem(f)),CI))
            {
                token.ThrowIfCancellationRequested();
                string stem=Path.GetFileName(group.Key);
                var report=new ExportGuide {stem=stem,version=Scanner.FileVersion(stem),family=Family(stem)};
                foreach (string file in group)
                {
                    try
                    {
                        if (file.EndsWith(RepoSuffix,StringComparison.OrdinalIgnoreCase))
                        {
                            var lines=Lines(file);
                            foreach (string line in lines) report.AddRepo(line.Trim(),true);
                            report.list=file;
                        }
                        else report.ReadText(file);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is ArgumentException)
                    {
                        if (file.EndsWith(TextSuffix,StringComparison.OrdinalIgnoreCase)) report.entries.Clear();
                        scan.Warn("Unreadable or unrecognized Package Exporter file");
                    }
                }
                if (report.guide!="" || report.list!="") part.guides.Add(report);
            }
        }

        // Prefer a file alongside this exact archive, then a unique release for the same product.
        public static ExportGuide Match(Part part,Variant v,bool repositories)
        {
            if (part.guides.Count==0) return null;
            string stem=Path.GetFileNameWithoutExtension(v.path),family=Family(stem);
            var candidates=part.guides.Where(g=>repositories?g.list!="":g.guide!="").ToList();
            var exact=candidates.Where(g=>CI.Equals(g.stem,stem)).ToList();
            if (exact.Count>0)
                return exact.FirstOrDefault(g=>CI.Equals(Path.GetDirectoryName(First(g.guide,g.list)),Path.GetDirectoryName(part.Resolve(v.path))))
                    ?? (exact.Count==1?exact[0]:null);
            var target=Versions.Parse(v.version);
            if (target==null) return null;
            var usable=candidates.Where(g=>Versions.Parse(g.version)!=null && Versions.Parse(g.version)<=target &&
                (CI.Equals(g.family,family) || CI.Equals(g.family,part.data.name) ||
                 (!string.IsNullOrWhiteSpace(g.family) && family.StartsWith(g.family+" ",StringComparison.OrdinalIgnoreCase))))
                .OrderByDescending(g=>Versions.Parse(g.version)).ThenByDescending(g=>CI.Equals(g.family,family)).ToList();
            if (usable.Count>1 && Versions.Parse(usable[0].version)==Versions.Parse(usable[1].version) &&
                !CI.Equals(usable[0].family,family)) return null;
            return usable.FirstOrDefault();
        }
    }

    internal sealed class PackageRequirements
    {
        public ExportGuide guide,list;
        public VersionRules rules;
        public Variant prior;
        public List<Dependency> dependencies=new();
        public static bool Same(string a,string b)=>CI.Equals(a,b) || (Versions.Parse(a)!=null && Versions.Parse(a)==Versions.Parse(b));
        public static PackageRequirements Resolve(Part part,Variant v,Product draft,Package archive=null,bool allowAdult=false)
        {
            var result=new PackageRequirements{guide=ExportGuide.Match(part,v,false),list=ExportGuide.Match(part,v,true)};
            var guide=result.guide;
            // A new guide supersedes the previous repository list, even if it declares zero sources.
            if (guide!=null && result.list!=null && Versions.Newer(guide.version,result.list.version)) result.list=null;
            var rules=draft.versionRules.FirstOrDefault(r=>Same(r.version,v.version));
            if (rules==null && Versions.Parse(v.version)!=null)
                rules=draft.versionRules.Where(r=>Versions.Newer(v.version,r.version) &&
                    (guide==null || (Versions.Parse(guide.version)!=null && !Versions.Newer(guide.version,r.version))))
                    .OrderByDescending(r=>Versions.Parse(r.version)).FirstOrDefault();
            result.rules=rules;
            if (guide!=null) result.dependencies.AddRange(guide.entries.Where(d=>rules==null || !rules.removed.Contains(VersionRules.Key(d),CI)));
            // Old libraries may have requirements entered only under Files. Never inherit
            // another build's platform-specific edits or override an explicit empty guide.
            if (guide==null && v.dependencies.Count==0 && draft.packages.Count>0 && Versions.Parse(v.version)!=null)
            {
                string family=ExportGuide.Family(Path.GetFileNameWithoutExtension(v.path));
                result.prior=draft.packages.Where(p=>(allowAdult || !p.nsfw) && p.dependencies.Count>0 && Versions.Newer(v.version,p.version) &&
                    CI.Equals(v.variant,p.variant) && CI.Equals(v.avatar,p.avatar) && CI.Equals(part.tagMap.Key(v.platform),part.tagMap.Key(p.platform)) &&
                    CI.Equals(family,ExportGuide.Family(Path.GetFileNameWithoutExtension(p.path))))
                    .OrderByDescending(p=>Versions.Parse(p.version)).FirstOrDefault();
                if (result.prior!=null)
                    result.dependencies.AddRange(result.prior.dependencies.Where(d=>rules==null || !rules.removed.Contains(VersionRules.Key(d),CI)));
            }
            if (rules!=null) result.dependencies.AddRange(rules.added.Where(d=>d.variants=="" || Split(d.variants).Contains(v.variant,CI)));
            result.dependencies.AddRange(v.dependencies);
            if (archive?.inspection!=null)
            {
                foreach (var detected in ArchiveDependencies.Detected(archive,part.Category))
                {
                    string key=detected.package;
                    if (v.ignoredDetections.Any(k=>KnownAssets.Equivalent(k,key)) ||
                        (rules!=null && rules.removed.Any(k=>KnownAssets.Equivalent(k,key))) ||
                        result.dependencies.Concat(draft.dependencies).Any(d=>KnownAssets.Equivalent(KnownAssets.Key(d),key))) continue;
                    result.dependencies.Add(detected);
                }
            }
            return result;
        }
    }

    // VCC and ALCOM share userRepos. Keep only normalized URLs, never request headers or credentials.
    internal sealed class RepoStatus
    {
        const string Official="https://vrchat.github.io/packages/index.json", Curated="https://vrchat-community.github.io/vpm-listing-curated/index.json";
        readonly HashSet<string> configured=new(StringComparer.Ordinal);
        bool known;
        public static string Canonical(string address)
        {
            if (!address.StartsWith("https://",StringComparison.OrdinalIgnoreCase) || address.Contains("?") || address.Contains("#")) return "";
            return StoreLink.Web(address).TrimEnd('/');
        }
        public string Describe(string url)=>!known?"Settings unavailable":configured.Contains(Canonical(url))?"Configured":"Not configured";
        public static RepoStatus Read(string directory=null)
        {
            directory??=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VRChatCreatorCompanion");
            var result=new RepoStatus();
            try
            {
                var doc=Store.Parse<JObject>(Store.Read(Path.Combine(directory,"settings.json"),8<<20));
                if (!(doc["userRepos"] is JArray repos)) return result;
                foreach (var repo in repos.OfType<JObject>())
                {
                    var url=Canonical((string)repo["url"]??"");
                    if (url!="") result.configured.Add(url);
                }
                var path=Path.Combine(directory,"vrc-get","settings.json");
                var flags=File.Exists(path)?Store.Parse<JObject>(Store.Read(path,2<<20)):new JObject();
                if ((bool?)flags["ignoreOfficialRepository"]!=true) result.configured.Add(Official);
                if ((bool?)flags["ignoreCuratedRepository"]!=true) result.configured.Add(Curated);
                result.known=true;
            }
            catch { /* VCC is optional. Unknown is different from an empty list. */ }
            return result;
        }
    }
}
