using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    internal sealed class Listing
    {
        public Part main;
        public Product Data => main.data;
        public List<Part> parts = new();
        public List<Package> packages = new();
        public List<string> gallery = new();
        public List<Relation> relations = new();
        public List<Listing> incoming = new();
        public HashSet<string> tags = new(CI);
        public string search, status, dependency, installed, license;
        public bool update;
        public bool FuralitySource {get;private set;}
        public bool HasStoreLinks {get;private set;}
        public string[] warnings=Array.Empty<string>();
        public bool Sensitive=>Array.IndexOf(warnings,Filter.Adult)>=0;
        public bool Flashing=>Array.IndexOf(warnings,Filter.Flashing)>=0;
        public bool Obscure(Settings settings)=>(Sensitive && settings.blurAdult) ||
            (settings.blurWarnings && warnings.Length>(Sensitive?1:0));
        public string[] creators=Array.Empty<string>();
        public string CreditLine=>string.Join(", ",creators);
        public readonly HashSet<string> automatic=new(CI);
        public string motion, title, sortTitle, pickerSearch;
        public bool HasRestricted=>parts.Any(p=>p.packages.Any(pkg=>pkg.info.nsfw));
        public bool placeholder=>main.placeholder;
        public string Display=>title??Data.name;
        public void SetTitle(Settings settings)
        {
            creators=parts.SelectMany(p=>p.data.Credits()).Select(name=>settings?.Creator(name)??name).Distinct(CI).ToArray();
            title=Titles.Display(Data.name,settings);
            sortTitle=First(Data.sortTitle,Titles.Sort(title));
            pickerSearch=Titles.Search(string.Join(" ",parts.SelectMany(p=>new[]{p.data.name,p.data.matchName,p.data.sortTitle,p.data.creators}))+ " "+CreditLine);
        }
        public bool Present=>status=="Installed" || status==InstallReport.Modified;
        public string Classification=>main.Category+(main.Compatibility=="Universal"?"":"  ·  "+SDK(main.Compatibility));
        public List<Tutorial> videos=new();
        public string Placeholder(Catalog catalog)
        {
            if (gallery.Count>0 || videos.Count>0) return null;
            var bases=relations.Where(r=>r.kind is "Compatible With" or "Edit For" or "Material or Texture For")
                .Select(r=>catalog.Find(r.id)).Distinct().Take(2).ToArray();
            if (bases.Length!=1 || bases[0]==null || bases[0].warnings.Length!=0 || bases[0].main.Category!="Avatars") return null;
            return bases[0].PreferredImage;
        }
        string[] covers=Array.Empty<string>();
        int coverIndex=-1;
        public void RotateCover(Random random)
        {
            if (covers.Length>1)
                coverIndex=coverIndex<0?random.Next(covers.Length):(coverIndex+random.Next(1,covers.Length))%covers.Length;
        }
        public string PreferredImage => covers.Length>0?covers[Math.Max(0,coverIndex)]:gallery.FirstOrDefault();
        public ImageCrop Crop(string path)
        {
            foreach (var part in parts)
                foreach (var crop in part.data.crops)
                    if (CI.Equals(part.Resolve(crop.path),path)) return crop.enabled?crop:null;
            return null;
        }
        public IEnumerable<string> Folders => parts.SelectMany(p=>new[]{p.Folder}.Concat(p.data.locations.Select(p.Resolve))).Distinct(CI);
        public IEnumerable<Dependency> Requirements => parts.SelectMany(p=>p.data.dependencies);

        public void Combine(bool allowAdult=false)
        {
            // A warning on any location protects all media in the combined listing.
            var labels=new HashSet<string>(CI);
            foreach (var part in parts)
            {
                labels.UnionWith(Split(part.data.tags));
                labels.UnionWith(Split(part.defaults).Except(Split(part.data.suppressed),CI));
            }
            warnings=Filter.Warnings.Where(labels.Contains).ToArray();
            // A version family may contain distinct releases. Collapse only byte-identical
            // packages and leave every physical file editable in Files & Listings.
            var seenPackages=new HashSet<string>(CI);
            var preferred=main.Resolve(Data.preferred);
            packages=parts.SelectMany(p=>p.packages).Where(p=>allowAdult || !p.info.nsfw)
                .OrderByDescending(p=>CI.Equals(p.path,preferred)).ThenByDescending(p=>Versions.Parse(p.info.version))
                .ThenBy(p=>Titles.Sort(Path.GetFileName(p.path)),CI)
                .Where(p=>string.IsNullOrEmpty(p.sha256) || seenPackages.Add(p.sha256)).ToList();
            foreach (var pkg in packages)
                pkg.requirements=PackageRequirements.Resolve(pkg.owner,pkg.info,pkg.owner.data,pkg,allowAdult);
            var primary=main.Resolve(Data.thumbnail);
            var hidden=new HashSet<string>(Data.hidden.Concat(Data.removedImages).Select(main.Resolve),CI);
            gallery=parts.SelectMany(p=>p.data.ImageReferences().Select(p.Resolve).Where(File.Exists).Concat(p.images)
                .Where(f=>!p.data.hidden.Contains(p.Rel(f),CI) && !p.data.removedImages.Contains(p.Rel(f),CI))).Where(f=>f!="" && !Images.Icon(f) && !hidden.Contains(f)).Distinct(CI)
                .OrderByDescending(f=>CI.Equals(f,primary)).ToList();
            var known=parts.SelectMany(p=>p.imageHashes).GroupBy(k=>k.Key,CI).ToDictionary(g=>g.Key,g=>g.First().Value,CI);
            var seenHashes=new HashSet<string>();
            gallery.RemoveAll(path=>known.TryGetValue(path,out var hash) && !seenHashes.Add(hash));
            covers=Data.Covers().Select(main.Resolve).Where(f=>gallery.Contains(f,CI)).Distinct(CI).ToArray();
            coverIndex=-1;
            motion=gallery.FirstOrDefault(path=>parts.Any(p=>p.moving.Contains(path)));
            videos.Clear();
            foreach (var part in parts)
            {
                foreach (var t in part.data.tutorials)
                {
                    string url=Media.Linked(t.url)?t.url:part.Resolve(t.url);
                    if (!Media.Linked(url) && !Media.Video(url)) continue;
                    if (part.data.hidden.Contains(t.url,CI) || Data.hidden.Contains(t.url,CI) ||
                        (Media.Video(url) && (hidden.Contains(url) || part.data.hidden.Contains(part.Rel(url),CI)))) continue;
                    videos.Add(new Tutorial { title=First(t.title,Media.YouTube(url)!=null?"YouTube tutorial":Path.GetFileNameWithoutExtension(Media.Remote(url)?new Uri(url).AbsolutePath:url)),
                        url=url,subtitle=part.Resolve(t.subtitle) });
                }
                foreach (var f in part.videos.Where(f=>!part.data.hidden.Contains(part.Rel(f),CI) && !hidden.Contains(f) && !videos.Any(t=>CI.Equals(t.url,f))))
                    videos.Add(new Tutorial { title=Path.GetFileNameWithoutExtension(f),url=f });
            }
            relations=parts.SelectMany(p=>p.data.relations).ToList();
            foreach (var part in parts)
                if (!string.IsNullOrEmpty(part.parent) && !part.data.ignoreParent && !relations.Any(r=>CI.Equals(r.id,part.parent)))
                    relations.Add(new Relation { id=part.parent,kind="Compatible With" });
            Titles.Unique(relations);
        }
        public static string Presence(int total,int matched)
        {
            if (total<=0) return "Installation unknown";
            if (matched==0) return "Not installed";
            return matched==total ? "Installed" : "Partially installed";
        }
        public void Installation()
        {
            var confirmed=packages.Where(p=>p.exact).ToList();
            installed=confirmed.Select(p=>p.info.version).Where(s=>s!="").Distinct().Count()==1 ? confirmed.First(p=>p.info.version!="").info.version : "";
            update=installed!="" && confirmed.Any(a=>packages.Any(b=>!b.exact && Versions.Newer(b.info.version,a.info.version) &&
                CI.Equals(a.info.variant,b.info.variant) && CI.Equals(main.tagMap.Key(a.info.platform),main.tagMap.Key(b.info.platform)) && CI.Equals(a.info.avatar,b.info.avatar)));
            status=packages.Any(p=>p.status=="Installed") ? "Installed" :
                packages.Any(p=>p.status==InstallReport.Modified) ? InstallReport.Modified :
                packages.Any(p=>p.status=="Partially installed") ? "Partially installed" :
                packages.Count>0 && packages.All(p=>p.status=="Not installed") ? "Not installed" : "Installation unknown";
        }
        public void Index(Catalog catalog)
        {
            tags.Clear();
            // Product references can also point to shops without a metadata provider.
            HasStoreLinks=parts.Any(p=>p.data.links.Any(l=>l.type=="Product" && StoreLink.Web(l.url)!="" && StoreLink.Read(l)?.platform!="Discord"));
            var map=catalog.tagMap;

            tags.Add(main.Category);
            tags.Add(main.Compatibility);
            if (parts.Any(p=>p.data.favorite)) tags.Add("Favorites");
            if (DateTime.TryParseExact(Data.added,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var added)
                && added>=DateTime.UtcNow.Date.AddDays(-30)) tags.Add("Recently Added");
            bool source=false;
            FuralitySource=false;
            foreach (var p in parts)
            {
                var official=p.data.links.Any(l=>l.type=="Product" && Uri.TryCreate(StoreLink.Web(l.url),UriKind.Absolute,out var u)
                    && (u.Host=="furality.org" || u.Host=="www.furality.org" || u.Host=="furality.online")) ||
                    !string.IsNullOrEmpty(p.data.famId) || CI.Equals(p.data.MainCreator,"Furality") || Split(p.data.sources).Contains("Furality",CI);
                tags.UnionWith(Filter.EventTags(p.data.name,official));
                if (official) { FuralitySource=true; source=true; }
                var localTags=Split(p.data.tags).Select(map.Key).ToList();
                tags.UnionWith(Split(p.defaults).Select(map.Key).Except(Split(p.data.suppressed).Select(map.Key),CI));
                tags.UnionWith(Split(p.data.licenseLabels).Concat(Split(RyciaShop.LicenseName(p.data))).Select(Label));
                if (p.data.publicUploads!="") tags.Add(p.data.publicUploads);
                if (p.data.commercialUse!="") tags.Add(p.data.commercialUse);
                foreach (var value in Split(p.data.sources).Concat(p.data.links.Select(l=>l.platform)).Where(s=>s!=""))
                { tags.Add(value); if (CI.Equals(value,"Furality")) FuralitySource=true; source=true; }
                foreach (var purchase in p.data.purchases.Where(x=>x.platform!="")) tags.Add("Acquired · "+purchase.platform);
                if (p.docs.Count+p.data.documents.Count>0 || p.data.documentation!="") tags.Add("Documentation Included");
                if (p.files.Any(f=>Regex.IsMatch(f,@"(?i)\.(blend|fbx|spp|psd|obj|kra)$"))) tags.Add("Source Files Included");
                if (p.unavailable || p.missingPackages || p.data.packages.Any(v=>!p.packages.Any(pkg=>CI.Equals(pkg.info.path,v.path)))) tags.Add("Missing Files");
                if (p!=main) tags.UnionWith(localTags);
                foreach (var package in p.packages.Where(pkg=>catalog.allowAdult || !pkg.info.nsfw))
                {
                    if (package.inspection!=null) tags.UnionWith(package.inspection.features.Select(map.Key));
                    foreach (var hit in ArchiveDependencies.Detected(package,p.Category))
                    {
                        if (package.info.ignoredDetections.Any(key=>KnownAssets.Equivalent(key,hit.package))) continue;
                        tags.Add(map.Key(KnownAssets.Names[hit.package]));
                        if (hit.package==KnownAssets.Pro && package.inspection.detected.ContainsKey(KnownAssets.Toon))
                            tags.Add(map.Key(KnownAssets.Names[KnownAssets.Toon]));
                    }
                    if (package.info.platform!="") tags.Add(map.Key(package.info.platform));
                    else if (package.info.variant!="")
                    {
                        string target=map.Key(package.info.variant);
                        if (Filter.Targets.Contains(target)) tags.Add(target);
                    }
                }
            }
            if (!source) tags.Add("Unknown Source");
            if (main.Category!="Avatars") tags.Add("Performance unavailable");
            else foreach (string target in Filter.Targets)
                if (Filter.Measured(Data,target)) tags.Add(target);
            tags.ExceptWith(Split(Data.suppressed).Select(map.Key));
            tags.UnionWith(Split(Data.tags).Select(map.Key));
            tags.UnionWith(warnings);
            if (Data.hideListing) tags.Add(Filter.Hidden);
            if (catalog.allowAdult && HasRestricted) tags.Add(Filter.Adult);
            if (tags.Overlaps(Filter.Targets) || tags.Contains("Cross-platform")) tags.Remove("Platform Unknown");
            else tags.Add("Platform Unknown");
            if (!tags.Overlaps(new[]{"Built-in Render Pipeline","URP","HDRP"})) tags.Add("Rendering Compatibility Unknown");
            license=Data.license!="Auto" ? Data.license :
                parts.Any(p=>p.data.keys.Any(k=>!string.IsNullOrWhiteSpace(k.value)) || p.data.license=="Licensed") ? "Licensed" : "License Status Unknown";
            tags.Add(license);
            if (status==InstallReport.Modified) tags.Add(status);
            tags.Add(Present ? "In Project" : status=="Not installed" ? "Not In Project" : status);
            if (Present && installed=="") tags.Add("Installed Version Unknown");
            if (update) tags.Add("Update Available");
            var checks=Requirements.Where(d=>!d.optional && catalog.Applies(d,this)).Select(catalog.Check).ToList();
            if (Data.preferred=="" && Requirements.Any(d=>!d.optional && d.variants!="") &&
                packages.Select(p=>p.info.variant).Distinct(CI).Count()>1)
            {
                checks=Requirements.Where(d=>!d.optional && d.variants=="").Select(catalog.Check).ToList();
                checks.Add("Unknown");
            }
            if (packages.Count>0)
            {
                // Alternative package variants are independent. Prefer the selected package when specified.
                var chosen=packages.Where(p=>CI.Equals(p.path,main.Resolve(Data.preferred))).ToList();
                if (chosen.Count==0) chosen=packages.Where(p=>p.Present).ToList();
                if (chosen.Count==0 && packages.Count==1) chosen.Add(packages[0]);
                if (chosen.Count==0 && packages.Any(p=>p.requirements.guide!=null || p.requirements.rules!=null || p.requirements.prior!=null || p.inspection?.detected.Count>0))
                {
                    var latest=packages.Where(p=>PackageRequirements.Same(p.info.version,packages[0].info.version)).ToList();
                    if (latest.Count==1) chosen=latest;
                }
                foreach (var pkg in chosen)
                {
                    checks.AddRange(pkg.requirements.dependencies.Where(d=>!d.optional).Select(catalog.Check));
                    if (pkg.requirements.guide!=null && !pkg.requirements.dependencies.Any(d=>!d.optional)) checks.Add("Satisfied");
                }
                if (chosen.Count==0 && packages.Any(p=>p.requirements.dependencies.Any(d=>!d.optional))) checks.Add("Unknown");
            }
            dependency=checks.Any(s=>s=="Missing" || s=="Incompatible version") ? "Dependencies Missing" :
                checks.All(s=>s=="Satisfied") && (checks.Count>0 || Data.requirementsReviewed) ? "Dependencies Met" : "Dependencies Unknown";
            tags.Add(dependency);
            var keywords = parts.SelectMany(p=>new[]{p.data.name,p.data.matchName,p.data.sortTitle,p.data.creators,p.data.description,p.data.notes,p.Category,p.data.sources})
                .Concat(parts.SelectMany(p=>p.data.contributors.SelectMany(c=>new[]{c.name,c.role})))
                .Concat(creators).Concat(tags).Concat(map.SearchAliases(tags)).Concat(packages.SelectMany(p=>new[]{Path.GetFileName(p.path),p.info.avatar,p.info.variant}))
                .Concat(relations.Select(r=>catalog.Find(r.id)).Where(i=>i!=null && i.warnings.Length==0).Select(i=>i.Data.name));
            search=Titles.Search(string.Join("\n",keywords));
        }
    }

    internal static class Versions
    {
        public static Version Parse(string text)
        {
            var parts=(text??"").Trim().TrimStart('v','V').Split('.');
            return parts.Length<=4 && parts.All(s=>s.Length>0 && s.All(char.IsDigit)) &&
                Version.TryParse(string.Join(".",parts.Concat(Enumerable.Repeat("0",4-parts.Length))),out var version) ? version : null;
        }
        public static bool Newer(string a,string b) => Parse(a)!=null && Parse(b)!=null && Parse(a)>Parse(b);
        static string Minimum(string installed,string minimum)
        {
            (Version core,string[] pre) Parts(string value)
            {
                var parts=value.Split('+')[0].Split(new[]{'-'},2);
                return (Parse(parts[0]),parts.Length==1?Array.Empty<string>():parts[1].Split('.'));
            }
            var a=Parts(installed); var b=Parts(minimum);
            if (a.core==null || b.core==null) return "Unknown";
            const string ok="Satisfied",bad="Incompatible version";
            if (a.core!=b.core) return a.core>b.core?ok:bad;
            if (a.pre.Length==0) return ok;
            if (b.pre.Length==0) return bad;
            for (int i=0;i<Math.Min(a.pre.Length,b.pre.Length);i++)
            {
                bool x=int.TryParse(a.pre[i],out int m),y=int.TryParse(b.pre[i],out int n);
                int cmp=x && y?m.CompareTo(n):x?-1:y?1:string.CompareOrdinal(a.pre[i],b.pre[i]);
                if (cmp!=0) return cmp>0?ok:bad;
            }
            return a.pre.Length>=b.pre.Length?ok:bad;
        }
        public static string Check(string installed,string range)
        {
            if (string.IsNullOrWhiteSpace(range) || range=="*") return "Satisfied";
            if (string.IsNullOrWhiteSpace(installed)) return "Unknown";
            if (Regex.IsMatch(range,@"^>=v?[\d.]+(?:-[\w.-]+)?(?:\+[\w.-]+)?$"))
                return Minimum(installed,range.Substring(2));
            var value=Parse(installed);
            if (value==null) return "Unknown";
            foreach (string term in range.Split(new[]{' ',','},StringSplitOptions.RemoveEmptyEntries))
            {
                var m=Regex.Match(term,@"^(>=|<=|>|<|=|\^|~)?(v?[\d.]+)$");
                var required=Parse(m.Groups[2].Value);
                if (required==null) return "Unknown";
                bool ok=m.Groups[1].Value switch {
                    ">=" => value>=required, "<=" => value<=required, ">" => value>required, "<" => value<required,
                    "~" => value>=required && value.Major==required.Major && value.Minor==required.Minor,
                    "^" => value>=required && value.Major==required.Major && (required.Major!=0 ||
                        value.Minor==required.Minor && (required.Minor!=0 || value.Build==required.Build)), _=>value==required };
                if (!ok) return "Incompatible version";
            }
            return "Satisfied";
        }
    }

    internal sealed class Catalog
    {
        public readonly Dictionary<string,Listing> byId=new(CI);
        public readonly Dictionary<string,string> registry=new(CI);
        public readonly HashSet<string> legacyAssets=new(CI);
        public readonly Dictionary<string,Listing> owners=new(CI);
        public readonly List<Listing> items=new();
        readonly Dictionary<string,List<Listing>> byCreator=new(CI);
        public IEnumerable<Listing> MoreFrom(Listing current)=>current.creators
            .Where(byCreator.ContainsKey).SelectMany(c=>byCreator[c]).Where(item=>item!=current)
            .Distinct().OrderBy(i=>i.sortTitle,CI);
        public string project="Mixed / unknown";
        public Listing Find(string id) => id!=null && byId.TryGetValue(id,out var item) ? item : null;
        public bool allowAdult;
        public TagMap tagMap=TagMap.Default;
        public readonly List<Listing> placeholders=new();
        static IEnumerable<(string,string)> MatchKeys(Listing item,Settings settings)
        {
            var d=item.Data;
            if (item.main.unavailable || d.keepSeparate || d.selection.Count!=0) yield break;
            string creator=(settings?.Creator(d.MainCreator)??d.MainCreator).Trim();
            if (creator=="") yield break;
            foreach (var name in new[]{d.name,d.matchName})
                if (!string.IsNullOrWhiteSpace(name))
                    yield return (Regex.Replace(Titles.Display(name.Trim(),settings),@"\s+"," ").ToUpperInvariant(),creator.ToUpperInvariant());
        }

        void GroupTitles(Settings settings)
        {
            // The matching title adds an alias. Follow both keys, including bridges
            // between two existing groups, without promoting their manual children.
            var keys=items.ToDictionary(item=>item,item=>MatchKeys(item,settings).Distinct().ToArray());
            var matches=items.SelectMany(item=>keys[item].Select(key=>(key,item))).ToLookup(x=>x.key,x=>x.item);
            var visited=new HashSet<(string,string)>();
            foreach (var target in items)
            {
                if (Find(target.Data.id)!=target) continue;
                var pending=new Queue<(string,string)>(keys[target]);
                while (pending.Count!=0)
                {
                    var key=pending.Dequeue();
                    if (!visited.Add(key)) continue;
                    foreach (var other in matches[key])
                    {
                        if (Find(other.Data.id)==target) continue;
                        target.automatic.Add(other.Data.id);
                        target.parts.AddRange(other.parts);
                        foreach (var part in other.parts) byId[part.data.id]=target;
                        foreach (var alias in keys[other]) pending.Enqueue(alias);
                    }
                }
            }
            items.RemoveAll(item=>Find(item.Data.id)!=item);
        }

        public IEnumerable<Listing> MergeChoices(Product draft,Filter filter)
        {
            var current=Find(draft.id);
            return items.Where(i=>i!=current && !i.main.unavailable && filter.Allowed(i) &&
                !i.parts.Any(p=>draft.merged.Contains(p.data.id,CI)));
        }

        public void MergeInto(Product draft,string id,Filter filter)
        {
            var group=Find(id);
            if (group==null || !MergeChoices(draft,filter).Contains(group)) return;
            // Persist all independent roots so a later refresh cannot strand variants.
            draft.merged.AddIfMissing(group.Data.id);
            foreach (var part in group.parts)
                if (group.automatic.Contains(part.data.id)) draft.merged.AddIfMissing(part.data.id);
        }

        public void Build(Scan scan,Settings settings=null,bool showAdult=false)
        {
            allowAdult=showAdult;
            tagMap=settings==null ? TagMap.Default : new TagMap(settings.tagAliases,settings.tags);
            foreach (var part in scan.parts) part.tagMap=tagMap;
            byId.Clear(); byCreator.Clear(); items.Clear(); owners.Clear(); placeholders.Clear();
            foreach (var part in scan.placeholders)
            {
                var pending=new Listing {main=part,parts=new List<Part>{part}};
                pending.Combine(showAdult); pending.SetTitle(settings);
                placeholders.Add(pending);
            }
            var parts=scan.parts.ToDictionary(p=>p.data.id,CI);
            // Claim explicit groups first, even when a member has a group of its own.
            var children=new HashSet<string>(scan.parts.SelectMany(p=>p.data.merged),CI);
            foreach (var main in scan.parts.OrderBy(p=>children.Contains(p.data.id))
                .ThenByDescending(p=>p.data.merged.Count).ThenBy(p=>p.unavailable)
                .ThenBy(p=>p.data.matchName!="").ThenBy(p=>p.data.id,StringComparer.Ordinal))
            {
                if (byId.ContainsKey(main.data.id)) continue;
                var item=new Listing {main=main};
                items.Add(item); item.parts.Add(main); byId.Add(main.data.id,item);
                for (int i=0;i<item.parts.Count;i++)
                    foreach (string id in item.parts[i].data.merged)
                    {
                        if (!parts.TryGetValue(id,out var part)) continue;
                        if (byId.ContainsKey(id)) { scan.Warn("Conflicting merge ignored"); continue; }
                        item.parts.Add(part); byId.Add(id,item);
                    }
            }
            GroupTitles(settings);
            // A shared dependency or bonus archive alone is insufficient. Compare complete sets.
            var archives=new Dictionary<string,Listing>(StringComparer.Ordinal);
            foreach (var item in items.ToArray())
            {
                string key=PackageLinks.Identity(item.main);
                if (key=="" || item.parts.Any(p=>PackageLinks.Identity(p)!=key)) continue;
                if (!archives.TryGetValue(key,out var target)) { archives.Add(key,item); continue; }
                if (target.parts.Any(a=>item.parts.Any(b=>a.parent==b.data.id || b.parent==a.data.id))) continue;
                foreach (var part in item.parts)
                {
                    target.parts.Add(part);
                    target.automatic.Add(part.data.id);
                    byId[part.data.id]=target;
                }
                items.Remove(item);
            }
            foreach (var item in items)
            {
                item.SetTitle(settings);
                foreach (var creator in item.creators)
                {
                    if (!byCreator.TryGetValue(creator,out var list)) byCreator[creator]=list=new();
                    list.Add(item);
                }
                item.Combine(showAdult); item.Installation();
                foreach (var part in item.parts.Where(p=>!p.unavailable && p.data.selection.Count==0 && !string.IsNullOrEmpty(p.data.file)))
                {
                    string key=Titles.FolderKey(part.Folder);
                    if (!byId.ContainsKey(key)) byId.Add(key,item);
                }
                foreach (var pkg in item.packages) Map(pkg,item);
            }
            // Resolve a shared edge from either side without modifying another product's sidecar.
            var pairs=new Dictionary<(Listing,Listing),long>();
            foreach (var item in items)
            {
                foreach (var r in item.relations.Where(r=>r.kind=="Related To"))
                {
                    var other=Find(r.id);
                    if (other==null || other==item) continue;
                    var pair=string.CompareOrdinal(item.Data.id,other.Data.id)<0?(item,other):(other,item);
                    if (!pairs.TryGetValue(pair,out long old) || old<r.relatedAt) pairs[pair]=r.relatedAt;
                }
                item.relations.RemoveAll(r=>r.kind=="Related To" && Find(r.id)!=null);
            }
            foreach (var pair in pairs)
            {
                var (a,b)=pair.Key;
                if (Removed(a,b)>=pair.Value || Removed(b,a)>=pair.Value) continue;
                a.relations.Add(new Relation{kind="Related To",id=b.Data.id,relatedAt=pair.Value});
                b.relations.Add(new Relation{kind="Related To",id=a.Data.id,relatedAt=pair.Value});
            }
            foreach (var item in items)
            {
                var seen=new HashSet<(Listing,string)>();
                item.relations.RemoveAll(r=>Find(r.id) is Listing to && (to==item || !seen.Add((to,r.kind))));
                foreach (var r in item.relations) Find(r.id)?.incoming.AddIfMissing(item);
                item.Index(this);
            }
        }
        long Removed(Listing from,Listing to)=>from.parts.SelectMany(p=>p.data.removedRelated)
            .Where(v=>Find(v.Key)==to).Select(v=>v.Value).DefaultIfEmpty(-1).Max();
        public void EditRelated(Listing item,Product draft)
        {
            draft.relations.RemoveAll(r=>r.kind=="Related To" && Find(r.id)!=null);
            foreach (var edge in item.relations.Where(r=>r.kind=="Related To" && Find(r.id)!=null))
                draft.relations.Add(new Relation{kind=edge.kind,id=edge.id,relatedAt=edge.relatedAt});
        }
        public void SaveRelated(Listing item,Product draft)
        {
            var links=draft.relations.Where(r=>r.kind=="Related To").ToList();
            foreach (var old in item.relations.Where(r=>r.kind=="Related To"))
            {
                var other=Find(old.id);
                if (other!=null && !links.Any(r=>Find(r.id)==other))
                    draft.removedRelated[other.Data.id]=Math.Max(DateTime.UtcNow.Ticks,old.relatedAt+1);
            }
            foreach (var link in links)
            {
                var other=Find(link.id);
                if (other==null) continue;
                var existing=item.relations.FirstOrDefault(r=>r.kind=="Related To" && Find(r.id)==other);
                link.relatedAt=existing?.relatedAt??Math.Max(DateTime.UtcNow.Ticks,1+Math.Max(Removed(item,other),Removed(other,item)));
                draft.removedRelated.Remove(other.Data.id);
            }
        }
        public void Map(Package pkg,Listing item)
        {
            if (pkg.inspection==null) return;
            foreach (var f in pkg.inspection.files.Where(x=>x.hash!=null))
                owners[f.guid]=owners.TryGetValue(f.guid,out var prior) && prior!=item ? null : item;
        }
        public bool Applies(Dependency d,Listing listing) => d.variants=="" || listing.packages.Any(p=>
            Split(d.variants).Contains(p.info.variant,CI) && (listing.Data.preferred=="" || CI.Equals(listing.main.Resolve(listing.Data.preferred),p.path)));
        public string Family(Dependency d)=>First(KnownAssets.Key(d),KnownAssets.FromName(Find(d.id)?.Data.name));
        public string Check(Dependency d)
        {
            string family=Family(d);
            string alternative=KnownAssets.Alternative(family);
            string CheckOne(string id)
            {
                var item=Find(id);
                if (item!=null) return item.Present ? Versions.Check(item.installed,d.range) :
                    item.status=="Not installed" ? "Missing" : "Unknown";
                if (Guid.TryParse(id,out _) || string.IsNullOrEmpty(id)) return "Unknown";
                bool other=CI.Equals(id,alternative) || (d.unversionedAlternative && !CI.Equals(id,d.package));
                if (registry.TryGetValue(id,out string v)) return Versions.Check(v,other?"":d.range);
                if (legacyAssets.Contains(id)) return other || id==KnownAssets.Final || d.range=="" || d.range=="*"?"Satisfied":"Unknown";
                return "Missing";
            }
            var states=Split(First(d.id,d.package)+","+family+","+d.alternatives+","+alternative).Select(CheckOne).ToList();
            if (states.Contains("Satisfied")) return "Satisfied";
            if (states.Count==0 || states.Contains("Unknown")) return "Unknown";
            if (states.Contains("Incompatible version")) return "Incompatible version";
            return d.optional ? "Optional and missing" : "Missing";
        }
    }

    internal sealed class Filter
    {
        static readonly string[] Conventions=Split("2020,2000,Luma,Luma Festival,Legends,Aqua,Sylva,Umbra,Somna,Ultra,Flower Festival").ToArray();
        static readonly string[] Events=Split("Furality,Stage Flight,Virtual Market,Soaring Fitness,Furry Weekend Atlanta,VRChat New Year,Venues & Events Showcase,Furality Cyber,Furality Pixel,Furality F.Y.N.N.")
            .Concat(Conventions.Select(c=>"Furality "+c)).ToArray();
        // Registration history and exceptions are known only to FAM. Never authorize downloads here.
        internal static bool TierMatch(object required,object current,object supporter,object tier,bool registered)
        {
            bool Required(object value)=>value!=null && !CI.Equals(value.ToString(),"none");
            if (!Required(required) && !Required(supporter)) return false;
            return (!Required(required) || (registered && required.Equals(current))) &&
                (!Required(supporter) || supporter.Equals(tier));
        }
        internal static IEnumerable<string> EventTags(string title,bool official)
        {
            var normalized=Regex.Replace(title??"", @"(?i)(furality)(?=ultra|somna|umbra|sylva|aqua|legends|luma|20)", "$1 ");
            var words=" "+Regex.Replace(normalized,Wild," ").Trim().ToLowerInvariant()+" ";
            bool Has(string label)=>words.Contains(" "+label.ToLowerInvariant()+" ");
            if (official || Has("Furality"))
            {
                yield return "Furality";
                foreach (var name in Conventions)
                    if (Has(name) && !(name=="Luma" && Has("Luma Festival"))) yield return "Furality "+name;
                if (Has("Cyber")) yield return "Furality Cyber";
                if (Has("Pixel")) yield return "Furality Pixel";
                if (Has("fynn") || Has("f y n n")) yield return "Furality F.Y.N.N.";
            }
            if (Has("Stage Flight") || Has("StageFlight")) yield return "Stage Flight";
            if (Has("Virtual Market") || Regex.IsMatch(words,@" v ?ket\d* ")) yield return "Virtual Market";
            if (Has("Soaring Fitness") || Has("SoaringFitness")) yield return "Soaring Fitness";
            foreach (var label in new[]{"Furry Weekend Atlanta","VRChat New Year","Venues & Events Showcase"})
                if (Has(Regex.Replace(label,Wild," "))) yield return label;
        }
        const string Wild=@"[^\p{L}\p{N}]+";
        public const string StoreLinks="Store Links";
        public const string Visibility="Visibility",Hidden="Hidden",HiddenKey=Visibility+"|"+Hidden;
        [Newtonsoft.Json.JsonIgnore] public int hiddenState=-1;
        public const string Content="Content Warnings", Adult="NSFW", AdultKey=Content+"|"+Adult, Flashing="Epileptic";
        public static readonly string[] Warnings={Adult,Flashing,"Suggestive","Horror","Violent"};
        public static bool DefaultVisible(string tag)=>tag is Flashing or "Horror";
        public static string WarningText(string tag)=>tag switch {
            Adult=>"NSFW · 18+ content. Requires age confirmation.",
            Flashing=>"Epileptic · May contain flashes or rapid patterns. Hover previews stay still.",
            "Suggestive"=>"Suggestive · May contain suggestive themes or imagery.",
            "Horror"=>"Horror · May contain frightening or disturbing imagery.",
            "Violent"=>"Violent · May depict violence or injury.",
            _=>tag
        };
        public static readonly string[] LicenseTypes=Split(RyciaShop.License+","+RyciaShop.FuralityLicense+",VN3 License,MIT,Apache 2.0,BSD 2-Clause,BSD 3-Clause,GPL v3,CC0,CC BY,CC BY-SA,CC BY-NC,CC BY-ND,CC BY-NC-SA,CC BY-NC-ND,Unity Asset Store EULA,Personal License,Commercial License,Custom license").ToArray();
        public static readonly string[] Rights=Split("Fair use,Attribution required,Redistribution allowed,Redistribution denied,Modifications allowed,Modifications denied").ToArray();
        public static readonly string[] Commercial={"Commercial allowed","Commercial denied"};
        public static readonly string[] Uploads={"Public uploads allowed","Public uploads denied"};
        public static readonly string[] Ranks={"Excellent","Good","Medium","Poor","Very Poor","Unknown"};
        public static readonly string[] Compatibility={"Avatars only","Worlds only","Universal","Unknown"};
        public static readonly string[] Licenses={"Licensed","License Missing","License Not Required","License Status Unknown"};
        public const string Platforms="Booth,Jinxxy,Gumroad,Rycia,itch.io,Neffertity,VRCArena,VRCMods,AllVRC,Nexyy,Kayceecore,RedSim,shader.gay,Lemon Squeezy,Discord,Furality,Patreon,GitHub,Unity Asset Store,Other";
        public static readonly string[] Targets={"PC","Android","iOS"};
        static readonly string[] Thresholds=Ranks.Select((r,i)=>i<4 ? r+" or better" : r).ToArray();
        static readonly Dictionary<string,(string target,string threshold)> Performance=Targets
            .SelectMany(target=>Thresholds.Select(threshold=>(target,threshold)))
            .ToDictionary(pair=>pair.target+" · "+pair.threshold);
        public static Dictionary<string,string[]> Groups(Settings settings,TagMap map=null)
        {
            map??=new TagMap(settings.tagAliases,settings.tags);
            var groups=new Dictionary<string,string[]> {
                ["Compatibility"]=Compatibility, ["Product type"]=settings.Categories,
                ["Available from"]=Split(Platforms+",Unknown Source").ToArray(),
                ["Acquired from"]=Split(Platforms).Select(s=>"Acquired · "+s).ToArray(),
                ["Events"]=Events,
                [Visibility]=new[]{Hidden},
                [Content]=Warnings,
                ["Licensing"]=Licenses, ["License type"]=LicenseTypes, ["Usage terms"]=Rights,
                ["Commercial use"]=Commercial, ["Public uploads"]=Uploads,
                ["Features"]=Split("AudioLink,Particles,VRCFury,Modular Avatar,FinalIK,d4rkAvatarOptimizer,Poiyomi Toon,Poiyomi Pro,lilToon,Mochie,PhysBones,Contacts,Constraints,Face Tracking,Full Body Tracking,Editor Tool,Custom Scripts,Custom Shaders").ToArray(),
                ["Platforms"]=Targets.Concat(new[]{"Cross-platform","Platform Unknown"}).ToArray(),
                ["Rendering"]=Split("Built-in Render Pipeline,URP,HDRP,Rendering Compatibility Unknown").ToArray(),
                ["Performance"]=Performance.Keys.ToArray(),
                ["Installation"]=Split("In Project,Not In Project,Installed but modified,Partially installed,Installation unknown").ToArray(),
                ["Versions"]=Split("Update Available,Installed Version Unknown").ToArray(),
                ["Dependencies"]=Split("Dependencies Met,Dependencies Missing,Dependencies Unknown").ToArray(),
                ["Library"]=Split("Free,Paid,Favorites,Recently Added,Source Files Included,Documentation Included,Archived,Deprecated,Missing Files,Requires Setup").Append(StoreLinks).ToArray(),
            };
            groups["Features"]=groups["Features"].Select(map.Key).Distinct(CI)
                .Except(groups["Platforms"].Concat(groups["Rendering"]),CI).ToArray();
            groups["Custom"]=Split(settings.tags+","+string.Join(",",settings.roots.Select(x=>x.tags)))
                .Select(map.Key).Concat(map.PreferredKeys).Except(groups.Values.SelectMany(values=>values),CI).ToArray();
            return groups;
        }
        private static readonly HashSet<string> Exclusive=new(){"Licensing","Commercial use","Public uploads","Performance","Installation","Dependencies"};
        public Dictionary<string,int> states=new();
        public string query="", category="", scope="Auto", sort="Newest first";
        [Newtonsoft.Json.JsonProperty("platform")] string LegacyPlatform { set=>legacyTarget=TagMap.Default.Key(value); }
        TagMap aliases=TagMap.Default;
        public static string Display(TagMap map,string group,string tag)
        {
            if (group=="Performance" && Performance.TryGetValue(tag,out var rank))
                return map.Display(rank.target)+" · "+rank.threshold;
            return group is "Platforms" or "Features" or "Rendering" or "Custom" ? map.Display(tag) : Caption(tag);
        }
        string legacyTarget="PC";
        public bool all, adultOnly;
        [Newtonsoft.Json.JsonIgnore] public bool adultConfirmed;
        // Missing values use the profile defaults. A stored 0 explicitly allows a
        // normally hidden warning alongside ordinary products.
        public Dictionary<string,int> warningStates=new();
        public int WarningState(string tag)
        {
            if (tag==Adult && !adultConfirmed) return -1;
            return warningStates.TryGetValue(tag,out int value) ? value : DefaultVisible(tag)?0:-1;
        }
        public bool ShowAdult=>WarningState(Adult)>=0;
        public bool Allowed(Listing item)
        {
            if (item==null || (hiddenState<0 && item.Data.hideListing)) return false;
            foreach (string tag in item.warnings)
                if (WarningState(tag)<0) return false;
            return true;
        }
        public void Remove(string key)
        {
            if (key==HiddenKey) { hiddenState=0; return; }
            if (key.StartsWith(Content+"|",StringComparison.Ordinal))
            {
                var tag=key.Substring(Content.Length+1);
                if (tag!=Adult || adultConfirmed) warningStates[tag]=0;
            }
            else states.Remove(key);
        }
        public void Restore(bool confirmed,Settings settings=null)
        {
            if (string.IsNullOrWhiteSpace(scope)) scope="Auto";
            if (string.IsNullOrWhiteSpace(sort)) sort="Newest first";
            adultConfirmed=confirmed;
            // Migrate the original Content filter and the separate 1.9.2 Only buttons.
            if (states.TryGetValue("Content|NSFW",out int previous))
            {
                states.Remove("Content|NSFW");
                states[AdultKey]=previous;
            }
            foreach (string tag in Warnings)
            {
                string key=Content+"|"+tag, only="Only|"+tag;
                if (states.TryGetValue(key,out int old)) warningStates[tag]=old>0?0:-1;
                if (WarningState(tag)>=0 && (states.ContainsKey(only) || (tag==Adult && adultOnly)))
                    warningStates[tag]=1;
                states.Remove(key);
                states.Remove(only);
            }
            adultOnly=false;
            if (!confirmed) warningStates.Remove(Adult);
            category=Category(category);
            Bind(settings??new Settings());
        }
        public void Bind(Settings settings,TagMap map=null)
        {
            aliases=map??new TagMap(settings.tagAliases,settings.tags);
            var previousStates=states;
            states=new Dictionary<string,int>();
            var builtins=Groups(settings,aliases);
            foreach (var pair in previousStates)
            {
                var parts=pair.Key.Split(new[]{'|'},2);
                if (parts.Length!=2) continue;
                string group=parts[0],tag=parts[1];
                if (group=="Performance" && Thresholds.Contains(tag))
                    tag=(Targets.Contains(legacyTarget)?legacyTarget:"PC")+" · "+tag;
                else if (group=="Product type") tag=Category(tag);
                else if (group=="Events") tag=Words.Market(tag);
                else if (group is "Custom" or "Platforms" or "Features" or "Rendering")
                {
                    tag=aliases.Key(tag);
                    group="Custom";
                    foreach (string candidate in new[]{"Platforms","Features","Rendering","Library"})
                    {
                        var match=builtins[candidate].FirstOrDefault(t=>CI.Equals(t,tag));
                        if (match!=null) { group=candidate; tag=match; break; }
                    }
                }
                string key=group+"|"+Label(tag);
                // Preserve exclusions when multiple legacy names collapse into one.
                if (!states.ContainsKey(key) || pair.Value<0) states[key]=pair.Value;
            }
        }
        public void Cycle(string group,string tag)
        {
            if (group==Visibility) { hiddenState=hiddenState==1?-1:hiddenState+1; return; }
            if (group=="Content") group=Content;
            if (group==Content)
            {
                if (tag==Adult && !adultConfirmed) return;
                int current=WarningState(tag);
                warningStates[tag]=current==1?-1:current+1;
                return;
            }
            if (group=="Product type") tag=Category(tag);
            if (group is "Platforms" or "Features" or "Rendering" or "Custom") tag=aliases.Key(tag);
            var key=group+"|"+tag;
            int state=states.TryGetValue(key,out int n) ? n : 0;
            if (state==-1) { Remove(key); return; }
            if (state==0 && Exclusive.Contains(group))
            {
                string prefix=group+"|";
                if (group=="Performance" && Performance.TryGetValue(tag,out var choice)) prefix+=choice.target+" · ";
                foreach (var k in states.Where(x=>x.Key.StartsWith(prefix,StringComparison.Ordinal) &&
                    (x.Value==1 || group=="Performance")).Select(x=>x.Key).ToArray()) states.Remove(k);
            }
            if (group=="Compatibility") scope="All";
            if (group=="Product type") category="";
            states[key]=state==0 ? 1 : -1;
        }
        static string Rank(Product product,string target)=>target=="PC" ? product.rankPC : target=="iOS" ? product.rankIOS : product.rankAndroid;
        public static bool Measured(Product product,string target)
        {
            int rank=Array.IndexOf(Ranks,Rank(product,target));
            return rank>=0 && rank<Ranks.Length-1;
        }
        static bool MatchesRank(string rank,string tag)
        {
            int i=Array.IndexOf(Ranks,rank);
            return tag.EndsWith(" or better") ? i>=0 && i<=Array.IndexOf(Ranks,tag.Replace(" or better","")) : rank==tag;
        }

        // Inventory the library once per results update, independent of search, scope
        // and category selection. Keep the complete Groups list for product editing.
        public Dictionary<string,string[]> SidebarGroups(Catalog catalog,Settings settings)
        {
            var groups=Groups(settings,catalog.tagMap);
            var tags=new HashSet<string>(CI);
            var manual=new HashSet<string>(CI);
            var warnings=new HashSet<string>();
            var categories=new HashSet<string>();
            var compatibility=new HashSet<string>();
            var licenses=new HashSet<string>();
            var dependencies=new HashSet<string>();
            var ranks=Targets.ToDictionary(target=>target,target=>new HashSet<string>());
            foreach (var item in catalog.items)
            {
                // Keep controls to reveal hidden content, including restricted variants.
                warnings.UnionWith(item.warnings);
                if (item.Data.hideListing) tags.Add(Hidden);
                if (!warnings.Contains(Adult) && item.HasRestricted) warnings.Add(Adult);
                if (!Allowed(item)) continue;
                tags.UnionWith(item.tags);
                if (item.FuralitySource) tags.Add("Source · Furality");
                var category=item.main.Category;
                categories.Add(category);
                compatibility.Add(item.main.Compatibility);
                licenses.Add(item.license);
                dependencies.Add(item.dependency);
                if (category=="Avatars")
                    foreach (string target in Targets)
                        if (item.tags.Contains(target)) ranks[target].Add(Rank(item.Data,target));
                foreach (var part in item.parts)
                    if (!string.IsNullOrWhiteSpace(part.data.tags)) manual.UnionWith(Split(part.data.tags).Select(catalog.tagMap.Key));
            }
            // The negative filter is useful even when every visible product lacks a link.
            if (categories.Count>0) tags.Add(StoreLinks);
            manual.ExceptWith(groups.Values.SelectMany(g=>g));
            groups["Custom"]=groups["Custom"].Concat(manual.OrderBy(t=>t,CI)).ToArray();

            // These groups use structured fields in Has, even if a tag shares the same name.
            foreach (var key in groups.Keys.ToArray())
            {
                var present=key switch {
                    "Product type"=>categories, "Compatibility"=>compatibility,
                    "Licensing"=>licenses, "Dependencies"=>dependencies, Content=>warnings, _=>tags
                };
                groups[key]=key=="Performance"
                    ? groups[key].Where(t=>ranks[Performance[t].target].Any(rank=>MatchesRank(rank,Performance[t].threshold))).ToArray()
                    : groups[key].Where(t=>present.Contains(key=="Available from" && t=="Furality"?"Source · Furality":t)).ToArray();
            }
            return groups;
        }

        private bool Has(Listing item,string group,string tag)
        {
            if (group=="Available from" && tag=="Furality") return item.FuralitySource;
            if (group=="Library" && tag==StoreLinks) return item.HasStoreLinks;
            if (group=="Compatibility") return item.main.Compatibility==tag;
            if (group=="Licensing") return item.license==tag;
            if (group=="Dependencies") return item.dependency==tag;
            if (group=="Product type") return item.main.Category==tag;
            if (group=="Performance")
            {
                return Performance.TryGetValue(tag,out var choice) && item.main.Category=="Avatars" &&
                    item.tags.Contains(choice.target) && MatchesRank(Rank(item.Data,choice.target),choice.threshold);
            }
            return item.tags.Contains(tag);
        }
        public IEnumerable<Listing> Results(Catalog catalog,Dictionary<string,long> viewed)
        {
            var target=scope=="Auto" ? catalog.project : scope;
            var included=Warnings.Where(tag=>WarningState(tag)>0).ToArray();
            // Link presence and each performance target narrow other selections independently.
            static string Criterion(string group,string tag)
            {
                if (group=="Library" && tag==StoreLinks) return StoreLinks;
                return group=="Performance" && Performance.TryGetValue(tag,out var rule) ? rule.target : "";
            }
            var groups=states.Select(x=>(key:x.Key.Split(new[]{'|'},2),state:x.Value)).Where(x=>x.key.Length==2)
                .GroupBy(x=>(name:x.key[0],target:Criterion(x.key[0],x.key[1]))).ToArray();
            var tokens=Titles.Tokens(query);
            bool Matches(Listing item)
            {
                if (!Allowed(item) || (hiddenState>0 && !item.Data.hideListing)) return false;
                // A mixed product can match +NSFW without hiding its safe version under −NSFW.
                if (included.Length>0 && !included.Any(tag=>tag==Adult
                    ? item.Sensitive || item.HasRestricted : Array.IndexOf(item.warnings,tag)>=0)) return false;
                if ((target=="Avatars" || target=="Worlds") && item.main.Compatibility!="Universal" && item.main.Compatibility!=target+" only") return false;
                if (category=="Favorites" ? !item.tags.Contains("Favorites") : category!="" && category!=item.main.Category) return false;
                foreach (var group in groups)
                {
                    int yes=0,hits=0;
                    foreach (var term in group)
                    {
                        bool hit=Has(item,group.Key.name,term.key[1]);
                        if (term.state<0) { if (hit) return false; }
                        else { yes++; if (hit) hits++; }
                    }
                    if (yes>0 && (hits==0 || (all && (group.Key.name is "Custom" or "Features" or "Library") && hits!=yes))) return false;
                }
                return Titles.Matches(item.search,tokens);
            }
            var results=catalog.items.Where(Matches);
            static long Date(string s) => DateTime.TryParseExact(s,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var dt) ? dt.Ticks : 0;
            static decimal Price(Listing i) => i.Data.purchases.Select(p=>decimal.TryParse(p.price,NumberStyles.Number,CultureInfo.InvariantCulture,out var n) ? n : decimal.MaxValue).DefaultIfEmpty(decimal.MaxValue).Min();
            var ordered=sort switch {
                "Newest first"=>results.OrderByDescending(i=>Date(i.Data.release)),
                "Oldest first"=>results.OrderBy(i=>Date(i.Data.release)==0 ? long.MaxValue : Date(i.Data.release)),
                "Purchase date"=>results.OrderByDescending(i=>i.Data.purchases.Select(p=>Date(p.date)).DefaultIfEmpty().Max()),
                "Added"=>results.OrderByDescending(i=>Date(i.Data.added)), "Updated"=>results.OrderByDescending(i=>Date(i.Data.updated)),
                "Creator"=>results.OrderBy(i=>i.Data.MainCreator,CI), "Price"=>results.OrderBy(Price),
                "Installed"=>results.OrderBy(i=>i.status), "Recently viewed"=>results.OrderByDescending(i=>viewed.TryGetValue(i.Data.id,out long t)?t:0),
                _=>results.OrderBy(i=>i.sortTitle,CI) };
            return ordered.ThenBy(i=>i.sortTitle,CI);
        }
    }
}
