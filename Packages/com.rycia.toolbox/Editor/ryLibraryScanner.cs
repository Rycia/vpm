using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    internal sealed class Part
    {
        public Product data;
        public TagMap tagMap=TagMap.Default;
        public string category, compatibility, parent, defaults;
        public bool unavailable, missingPackages, placeholder;
        public bool Hidden(string relative,bool allow)=>!allow && data.packages.Any(v=>v.nsfw && CI.Equals(v.path,relative));
        public List<string> files = new();
        public List<ToolboxZip> archives=new();
        public List<Package> packages = new();
        public readonly List<Package> looseAssets=new();
        public Package looseFingerprint;
        public readonly List<ExportGuide> guides=new();
        public readonly Dictionary<string,string> imageHashes=new(CI);
        public HashSet<string> moving=new(CI);
        public List<string> videos = new(), images = new(), docs = new(), licenses = new(), candidates = new();
        public string Folder => Path.GetDirectoryName(data.file);
        public string DefaultCategory => Words.Category(First(category,"Miscellaneous"));
        public string DefaultCompatibility => First(compatibility,"Unknown");
        public string Category => Words.Category(First(data.category,DefaultCategory));
        public string Compatibility => First(data.compatibility,DefaultCompatibility);
        public string Resolve(string path) => Words.Resolve(Folder,path);
        public string Rel(string path) => Relative(Folder,path);
    }

    internal sealed class Package
    {
        public Part owner;
        public Package[] members;
        public Variant info;
        public PackageRequirements requirements=new();
        public string path, suggestedVersion, suggestedVariant, sha256, versionGroup;
        public long size, stamp;
        public string Signature => path + "|" + size + "|" + stamp;
        public Inspection inspection;
        public string problem;
        public string status = "Installation unknown";
        public bool exact;
        public InstallReport report;
        public bool Present => status=="Installed" || status==InstallReport.Modified;
        public bool Current()
        {
            if (members!=null) return members.All(m=>m.Current());
            var f = new FileInfo(path);
            return f.Exists && f.Length == size && f.LastWriteTimeUtc.Ticks == stamp;
        }
    }

    internal sealed class Scan
    {
        public readonly List<Part> parts = new(), placeholders=new();
        public RepoStatus repositories=new();
        public readonly Dictionary<string,int> warnings = new();
        public readonly List<string> repair = new();
        public void Warn(string text) => warnings[text] = warnings.TryGetValue(text,out int n) ? n+1 : 1;
    }

    internal sealed class Scanner
    {
        private static readonly Regex ProductName = new(@"^\[([^\]]+)\]\s*(.+)$");
        private static readonly Regex Version = new(@"(?i)(?:^|[\s_.(\-])(?:v(?:ersion)?\s*(\d+(?:\.\d+){0,3})|(\d+(?:\.\d+){1,3}))(?=$|[\s_)\-])");
        private static readonly Regex PossibleKey = new(@"^(?:[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}|[a-z0-9]{4,8}(?:-[a-z0-9]{4,8}){3,7}|(?:licen[cs]e|serial)[ _-]*key[ _:=\-]+[a-z0-9\-]{6,})$",RegexOptions.IgnoreCase);
        private static readonly Regex VariantName = new(@"(?i)\b(pc|android|quest|ios|mobile|vrcft|lite|full|vrm|patch|addon)\b");
        private readonly Scan result = new();
        private readonly Dictionary<string,Product> known = new(CI);
        private readonly Dictionary<string,Part> ids = new(CI);
        private readonly HashSet<string> emptyFolders = new(CI);
        private readonly List<Root> roots;
        private readonly Settings config;
        private readonly Dictionary<string,DirectoryInfo> unassigned=new(CI);
        private readonly List<Part> previous;
        private readonly CancellationToken cancel;
        private readonly bool rebuild;
        private readonly string scope, index;
        private readonly Action<string> progress;
        private int directories;
        private sealed class Entry { public string id, path, name, category, compatibility; }

        public Scanner(Settings settings, List<Part> previous, CancellationToken cancel, Action<string> progress,
            string scope = null, bool rebuild = false, string indexFile = null)
        {
            config=settings;
            this.previous = previous;
            this.cancel = cancel;
            this.progress = progress;
            this.scope = scope;
            this.rebuild = rebuild;
            index = indexFile ?? Store.Cached("LibraryIndex","catalog-v2");
            roots = settings.roots.Where(r => r.enabled && Local(r.path)).OrderByDescending(r => r.path.Length).ToList();
            foreach (var p in previous)
                if (!p.unavailable) known[p.data.file] = p.data;
        }
        private Root Owner(string folder) => roots.FirstOrDefault(r => Under(folder,r.path));
        public Scan Run()=>ScanFolders(true);
        private Scan ScanFolders(bool resolvePending)
        {
            result.repositories=RepoStatus.Read();
            foreach (var root in roots)
            {
                if (scope != null && Owner(scope)!=root) continue;
                if (Owner(root.path) != root) continue;
                if (!Allowed(root.path)) { result.Warn("Missing, inaccessible or unsafe library root"); continue; }
                string start=scope ?? root.path;
                var parent=previous.Where(p=>!p.unavailable && p.Folder!=start && Under(start,p.Folder) && Owner(p.Folder)==root &&
                    p.data.group=="" && p.data.selection.Count==0).OrderByDescending(p=>p.Folder.Length).FirstOrDefault();
                if (Allowed(start)) Walk(new DirectoryInfo(start),root,parent,start==root.path?0:1);
            }
            // A previously empty, plain folder might now contain only a loose prefab or
            // documents. Resolve after the walk so discovery order cannot hide a saved link.
            if (resolvePending && unassigned.Count!=0)
            {
                bool changed=false;
                var requested=result.parts.Concat(previous.Where(p=>scope!=null && !Under(p.Folder,scope)))
                    .SelectMany(p=>p.data.relations).Select(r=>r.id).Distinct(CI);
                foreach (string key in requested)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (!unassigned.TryGetValue(key,out var dir) || !Allowed(dir.FullName)) continue;
                    var owner=Owner(dir.FullName);
                    if (!HasContent(dir,owner,0)) continue;
                    var data=FromFolder(dir,dir.Name,"","Rycia.assetinfo");
                    data.id=key;
                    try { Store.Save(data); changed=true; }
                    catch { result.Warn("A placeholder could not be activated"); }
                }
                if (changed) return new Scanner(config,previous,cancel,progress,scope,rebuild,index).ScanFolders(false);
            }
            // Sidecars keep only package evidence. Supporting files and key candidates are discovered in memory.
            foreach (var part in result.parts)
            {
                cancel.ThrowIfCancellationRequested();
                PackageLinks.PrepareLooseFiles(part);
                ExportGuide.Discover(part,result,cancel);
                part.images=part.images.OrderBy(Images.Priority).ToList();
                foreach (var path in part.images.Concat(part.data.ImageReferences().Select(part.Resolve)).Where(Motion.Candidate))
                {
                    try { if (path.EndsWith(".gif",StringComparison.OrdinalIgnoreCase) || Motion.WebP(path)) part.moving.Add(path); }
                    catch { }
                }
                var found=part.packages.Select(p=>new FoundPackage { path=p.info.path, suggestedVersion=p.suggestedVersion,
                    suggestedVariant=p.suggestedVariant, bytes=p.size, modifiedUtcTicks=p.stamp }).OrderBy(p=>p.path,CI).ToList();
                var absent=part.data.inventory.Where(old=>!found.Any(p=>CI.Equals(p.path,old.path)) &&
                    !result.parts.Any(other=>other.Folder==part.Folder && other.data.selection.Contains(old.path,CI))).ToList();
                part.missingPackages=absent.Count>0;
                found.AddRange(absent);
                if (Store.Json(found)==Store.Json(part.data.inventory)) continue;
                try
                {
                    var update=Store.Copy(part.data);
                    update.inventory=found;
                    Store.Save(update);
                    part.data=update;
                }
                catch { result.Warn("Package inventory changed elsewhere or could not be saved"); }
            }
            // Only hash local images whose byte length occurs more than once in the scan.
            var sizes=new Dictionary<long,List<(Part part,string path)>>();
            foreach (var part in result.parts)
                foreach (string path in part.images.Concat(part.data.ImageReferences().Select(part.Resolve)).Distinct(CI))
                {
                    cancel.ThrowIfCancellationRequested();
                    try
                    {
                        var f=new FileInfo(path);
                        if (!f.Exists || f.Length>128L<<20 || (f.Attributes&FileAttributes.ReparsePoint)!=0) continue;
                        if (!sizes.TryGetValue(f.Length,out var group)) sizes[f.Length]=group=new List<(Part,string)>();
                        group.Add((part,path));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (ArgumentException) { }
                }
            foreach (var group in sizes.Values.Where(g=>g.Count>1))
                foreach (var entry in group)
                {
                    cancel.ThrowIfCancellationRequested();
                    try { entry.part.imageHashes[entry.path]=GalleryIndex.Hash(entry.path); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            foreach (var old in previous)
            {
                var owner = Owner(old.Folder);
                if (owner == null || ids.ContainsKey(old.data.id)) continue;
                if (scope != null && (!Under(old.Folder,scope) || Owner(scope)!=owner)) Add(old);
                else if (!File.Exists(old.data.file) || !Directory.Exists(old.Folder)) Missing(old.data.id,old.data.file,old.data.name,old.Category,old.Compatibility);
            }
            if (!rebuild && File.Exists(index))
            {
                try
                {
                    foreach (var item in Store.Parse<List<Entry>>(Store.Read(index,32<<20)))
                        if (!ids.ContainsKey(item.id) && Local(item.path) && Owner(Path.GetDirectoryName(item.path)) != null && !File.Exists(item.path))
                            Missing(item.id,item.path,item.name,item.category,item.compatibility);
                }
                catch { result.Warn("Unreadable generated index, rebuilding"); }
            }
            cancel.ThrowIfCancellationRequested();
            Store.CacheBytes(index,System.Text.Encoding.UTF8.GetBytes(Store.Json(result.parts.Select(p => new Entry {
                id=p.data.id,path=p.data.file,name=p.data.name,category=p.Category,compatibility=p.Compatibility }))));
            return result;
        }
        private void Missing(string id,string file,string name,string category,string compatibility)
        {
            if (!Guid.TryParse(id,out _) || emptyFolders.Contains(Path.GetDirectoryName(file))) return;
            Add(new Part { data = new Product { id=id,file=file,name=name,added="" },category=category,compatibility=compatibility,unavailable=true });
        }
        private bool Add(Part part)
        {
            if (ids.ContainsKey(part.data.id)) { result.Warn("Duplicate product ID, second copy skipped"); return false; }
            ids.Add(part.data.id,part);
            result.parts.Add(part);
            return true;
        }
        public static bool Allowed(string path)
        {
            try
            {
                if (!Local(path) || path.Length <= 3 || Under(path,Store.Cache) || Under(Full(path),Store.Receipts)) return false;
                var dir = new DirectoryInfo(path);
                if (!dir.Exists) return false;
                for (;dir != null;dir = dir.Parent)
                    if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                        File.Exists(Path.Combine(dir.FullName,"ProjectSettings","ProjectVersion.txt"))) return false;
                return true;
            }
            catch { return false; }
        }

        private static bool Excluded(FileSystemInfo f, Root root)
        {
            if ((f.Attributes & FileAttributes.ReparsePoint) != 0 || Images.Icon(f.Name) || CI.Equals(f.Name,"desktop.ini")) return true;
            var relative = Relative(root.path,f.FullName).Replace('\\','/');
            foreach (var glob in Split(root.exclude))
            {
                var pattern = "^" + Regex.Escape(glob.Replace('\\','/')).Replace(@"\*",".*").Replace(@"\?",".") + "$";
                if (Regex.IsMatch(glob.Contains("/") || glob.Contains("\\") ? relative : f.Name,pattern,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(50))) return true;
            }
            return false;
        }
        private bool Skip(DirectoryInfo dir,Root root,int depth) =>
            depth > 96 || Owner(dir.FullName) != root || CI.Equals(dir.FullName,Store.Cache) ||
            Under(dir.FullName,Store.Receipts) || File.Exists(Path.Combine(dir.FullName,"ProjectSettings","ProjectVersion.txt"));

        // Probe only when a product has no direct files. Sidecars must never keep themselves listed.
        private bool HasContent(DirectoryInfo dir,Root root,int depth)
        {
            cancel.ThrowIfCancellationRequested();
            if (emptyFolders.Contains(dir.FullName) || Skip(dir,root,depth)) return false;
            try
            {
                foreach (var entry in dir.EnumerateFileSystemInfos())
                {
                    cancel.ThrowIfCancellationRequested();
                    if (Excluded(entry,root)) continue;
                    if (entry is DirectoryInfo child ? HasContent(child,root,depth+1) : !CI.Equals(entry.Extension,".assetinfo")) return true;
                }
                emptyFolders.Add(dir.FullName);
            }
            catch (IOException) { } // Walk reports inaccessible folders individually.
            catch (UnauthorizedAccessException) { }
            return false;
        }
        private void Walk(DirectoryInfo dir,Root root,Part parent,int depth,List<Part> inherited=null)
        {
            cancel.ThrowIfCancellationRequested();
            if (Skip(dir,root,depth)) return;
            if ((directories++ % 20)==0) progress($"Scanning  ·  {directories:N0} folders  ·  {result.parts.Count:N0} products");
            try
            {
                var children = dir.GetFileSystemInfos().Where(f => !Excluded(f,root)).ToList();
                var files = children.OfType<FileInfo>().ToList();
                var metas = files.Where(f => CI.Equals(f.Extension,".assetinfo")).ToList();
                files.RemoveAll(f => CI.Equals(f.Extension,".assetinfo"));
                var bracket = ProductName.IsMatch(dir.Name);
                bool empty = files.Count==0 && (!root.recursive || !children.OfType<DirectoryInfo>().Any() ||
                    ((bracket || metas.Count>0) && !children.OfType<DirectoryInfo>().Any(child=>HasContent(child,root,depth+1))));
                if (empty) emptyFolders.Add(dir.FullName);
                var parts = new List<Part>();
                bool damaged = false;
                foreach (var meta in metas)
                {
                    try
                    {
                        Product data;
                        known.TryGetValue(meta.FullName,out var old);
                        if (!rebuild && old!=null && old.revision == Store.Hash(Store.Read(meta.FullName))) data=old;
                        else data=Store.Load<Product>(meta.FullName);
                        if (data!=old && data.RemoveIcons())
                        {
                            try { Store.Save(data); }
                            catch { result.Warn("Could not remove old icon references from a sidecar"); }
                        }
                        if (empty)
                        {
                            var pending=Make(data,root,parent);
                            pending.placeholder=true; result.placeholders.Add(pending);
                            continue;
                        }
                        var part=Make(data,root,parent);
                        if (Add(part)) parts.Add(part);
                        else { damaged=true; result.repair.Add(meta.FullName); }
                    }
                    catch { damaged=true; result.repair.Add(meta.FullName); result.Warn("Invalid, newer or unreadable .assetinfo preserved. See Settings for locations"); }
                }
                var folder = parts.FirstOrDefault(p => p.data.group.Length == 0 && p.data.selection.Count == 0);
                bool organizational = dir.Name.StartsWith("~") && !root.tildeProducts;
                if (empty && depth>0 && !organizational && metas.Count==0)
                {
                    var pending=Make(FromFolder(dir,dir.Name,"","Rycia.assetinfo"),root,parent);
                    pending.data.id=Titles.FolderKey(dir.FullName);
                    pending.placeholder=true; result.placeholders.Add(pending);
                }
                var archives=files.Where(f=>CI.Equals(f.Extension,".zip")).Select(ToolboxZip.Inspect)
                    .Where(a=>a!=null).ToDictionary(a=>a.path,CI);
                var packages = files.Where(f => CI.Equals(f.Extension,".unitypackage") || archives.ContainsKey(f.FullName)).ToList();
                var groups = packages.GroupBy(f => Group(f.Name),CI).ToList();
                if (!empty && !damaged && !organizational && folder == null && (bracket ||
                    (depth>0 && parent==null && parts.Count==0 &&
                     (groups.Count==1 || (groups.Count==0 && files.Any(PackageLinks.LooseAsset))))))
                    folder = Create(dir,root,parent,dir.Name,"","Rycia.assetinfo");
                if (folder != null) parts.AddIfMissing(folder);

                var selected = parts.Where(p => p.data.selection.Count>0).ToList();
                if (folder!=null)
                    foreach (var split in selected.Where(p=>!p.data.ignoreParent)) split.parent=folder.data.id;
                if (folder==null && !damaged && inherited!=null) selected.AddRange(inherited);
                var loose = parts.Where(p => p.data.group.Length>0).ToList();
                if (!damaged && folder==null && (parent==null || parts.Count>0 || organizational))
                    foreach (var group in groups)
                    {
                        if (loose.Any(p => CI.Equals(p.data.group,group.Key)) || group.All(f => selected.Any(p => p.data.selection.Contains(p.Rel(f.FullName),CI)))) continue;
                        var part=Create(dir,root,parent,group.Key,group.Key,"Rycia-" + Store.Hash(group.Key.ToUpperInvariant()).Substring(0,16) + ".assetinfo");
                        if (part!=null) { loose.Add(part); parts.Add(part); }
                    }
                if (depth>0 && !empty && !damaged && !organizational && parts.Count==0)
                    unassigned[Titles.FolderKey(dir.FullName)]=dir;
                var active = folder ?? (damaged || loose.Count>0 ? null : parent);
                foreach (var f in files)
                {
                    cancel.ThrowIfCancellationRequested();
                    Part target = selected.FirstOrDefault(p => p.data.selection.Contains(p.Rel(f.FullName),CI));
                    if (target==null && f.Name.StartsWith("Gallery-",StringComparison.OrdinalIgnoreCase))
                        target=selected.FirstOrDefault(p=>p.data.ImageReferences().Contains(p.Rel(f.FullName),CI));
                    string stem=ExportGuide.Stem(f.FullName);
                    if (target==null && stem!="")
                    {
                        string sibling=Path.Combine(dir.FullName,stem+".unitypackage");
                        target=selected.FirstOrDefault(p=>p.data.selection.Contains(p.Rel(sibling),CI)) ??
                            loose.FirstOrDefault(p=>CI.Equals(p.data.group,Group(stem+".unitypackage")));
                    }
                    if (target==null && (CI.Equals(f.Extension,".unitypackage") || archives.ContainsKey(f.FullName)))
                        target=loose.FirstOrDefault(p => CI.Equals(p.data.group,Group(f.Name)));
                    if (target==null && loose.Count>0)
                    {
                        var matches=loose.Where(p => Path.GetFileNameWithoutExtension(f.Name).StartsWith(p.data.group,StringComparison.OrdinalIgnoreCase)).ToList();
                        if (matches.Count==1) target=matches[0];
                        else if (loose.Count==1 && !CI.Equals(f.Extension,".unitypackage")) target=loose[0];
                    }
                    target ??= active;
                    if (target!=null)
                    {
                        Associate(target,f);
                        if (archives.TryGetValue(f.FullName,out var archive)) target.archives.Add(archive);
                    }
                }
                if (root.recursive)
                    foreach (var child in children.OfType<DirectoryInfo>()) Walk(child,root,active ?? loose.FirstOrDefault(p=>CI.Equals(p.data.group,Group(child.Name+".zip"))),depth+1,selected);
            }
            catch (OperationCanceledException) { throw; }
            catch { result.Warn("Folder or file could not be read"); }
        }

        internal static string FileVersion(string stem)
        {
            var version=Version.Match(stem);
            return First(version.Groups[1].Value,version.Groups[2].Value);
        }
        private static string Group(string file)
        {
            string name=Path.GetFileNameWithoutExtension(file);
            var m=Version.Match(name);
            return m.Success && m.Index>0 && name.Substring(m.Index+m.Length).Trim(' ',')','_','-').Length==0
                ? First(name.Substring(0,m.Index).Trim(),name) : name;
        }
        private Part Make(Product data,Root root,Part parent)
        {
            string tags = root.tags;
            if (root.inherit)
                tags=string.Join(",",roots.Where(r => Under(root.path,r.path)).Select(r => r.tags));
            bool child = parent!=null && parent.Category=="Avatars";
            return new Part { data=data, parent=parent?.data.id,
                category=child && root.category=="Avatars" ? "Accessories" : root.category,
                compatibility=root.inherit && root.compatibility=="Unknown" ? parent?.Compatibility ?? "Unknown" : root.compatibility,
                defaults=tags };
        }
        internal static string ResetTitle(Part part)
        {
            var title=Words.First(part.data.group,new DirectoryInfo(part.Folder).Name);
            var match=ProductName.Match(title);
            return match.Success?match.Groups[2].Value.Trim():title;
        }
        static Product FromFolder(DirectoryInfo dir,string title,string group,string sidecar)
        {
            var match=ProductName.Match(title);
            return new Product { name=match.Success ? match.Groups[2].Value.Trim() : title,
                creators=match.Success ? match.Groups[1].Value.Trim() : "",group=group,file=Path.Combine(dir.FullName,sidecar) };
        }
        private Part Create(DirectoryInfo dir,Root root,Part parent,string title,string group,string sidecar)
        {
            var data=FromFolder(dir,title,group,sidecar);
            try
            {
                try { Store.Save(data); }
                catch (Store.Conflict) { data=Store.Load<Product>(data.file); }
                var resultPart=Make(data,root,parent);
                return Add(resultPart) ? resultPart : null;
            }
            catch { result.Warn("Could not create a product sidecar"); return null; }
        }
        public static bool KeyName(string file) => CI.Equals(Path.GetExtension(file),".txt") && PossibleKey.IsMatch(Path.GetFileNameWithoutExtension(file));
        public static bool IsKey(FileInfo f) => KeyName(f.Name) && f.Length<=128;
        private static void Associate(Part part, FileInfo f)
        {
            if (KeyName(f.Name))
            {
                if (!IsKey(f)) return;
                part.candidates.Add(f.FullName);
                return;
            }
            part.files.Add(f.FullName);
            if (PackageLinks.LooseAsset(f))
                part.looseAssets.Add(new Package {owner=part,path=f.FullName,size=f.Length,stamp=f.LastWriteTimeUtc.Ticks,
                    info=new Variant {path=part.Rel(f.FullName)}});
            string stem=Path.GetFileNameWithoutExtension(f.Name);
            string ext=f.Extension.ToLowerInvariant();
            if (Media.Video(f.FullName)) part.videos.Add(f.FullName);
            else if (ext==".unitypackage")
            {
                string relative=part.Rel(f.FullName);
                var version=Version.Match(stem);
                var info=part.data.packages.Find(v => CI.Equals(v.path,relative)) ?? new Variant {
                    path=relative,version=First(version.Groups[1].Value,version.Groups[2].Value),
                    variant=VariantName.Match(stem.Replace('_',' ')).Value };
                part.packages.Add(new Package { owner=part,path=f.FullName,info=info,size=f.Length,stamp=f.LastWriteTimeUtc.Ticks,
                    suggestedVersion=First(version.Groups[1].Value,version.Groups[2].Value), suggestedVariant=VariantName.Match(stem.Replace('_',' ')).Value });
            }
            else if (Regex.IsMatch(ext,@"^\.(png|jpe?g|webp|bmp|gif|tiff?)$") &&
                !Regex.IsMatch(part.Rel(f.FullName),@"(?i)(^|[/\\_. -])(textures?|normal\w*|masks?|matcap\w*|roughness|metallic|albedo|occlusion|emission|height|ao|nrm|bump|diffuse)([/\\_. -]|$)"))
                part.images.Add(f.FullName);
            else if (Regex.IsMatch(ext,@"^(\.(txt|md|pdf|rtf|docx?|markdown))?$"))
            {
                if (Regex.IsMatch(stem,@"(?i)^(licen[cs]e(?![ _-]*key)|terms|tos\b|eula|copyright)")) part.licenses.Add(f.FullName);
                else if (Regex.IsMatch(stem,@"(?i)^(read[ _-]*me|instruction|install|manual|guide|setup|documentation|getting started|how to)")) part.docs.Add(f.FullName);
            }
        }
    }
    internal static class ListExtensions
    {
        public static void AddIfMissing<T>(this List<T> list,T value) { if (!list.Contains(value)) list.Add(value); }
    }
}
