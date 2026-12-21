using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Globalization;

namespace Rycia.Toolbox
{
    internal static class ListingTools
    {
        public static Product Split(Product source,HashSet<string> paths,string title,string category)
        {
            if (paths.Count==0 || source.selection.Count>0 || string.IsNullOrWhiteSpace(title) ||
                !paths.All(p=>source.inventory.Any(f=>Words.CI.Equals(p,f.path)))) throw new InvalidDataException();
            var child=new Product {
                name=title,creators=source.creators,contributors=source.contributors,selection=paths.ToList(),
                category=category=="Avatars"?"Prefabs & Systems":category,compatibility=source.compatibility,
                keepSeparate=true,ignoreParent=category!="Avatars",
                packages=source.packages.Where(v=>paths.Contains(v.path)).ToList(),
                inventory=source.inventory.Where(v=>paths.Contains(v.path)).ToList(),
                preferred=paths.Contains(source.preferred)?source.preferred:""
            };
            child.tags=string.Join(", ",Filter.Warnings.Intersect(Words.Split(source.tags),Words.CI));
            child.file=Path.Combine(Path.GetDirectoryName(source.file),"Rycia-"+child.id+".assetinfo");
            return child;
        }

        public static TimeSpan Remaining(string file,DateTime now)
        {
            if (!File.Exists(file)) return TimeSpan.Zero;
            if (!long.TryParse(Store.Read(file,64),NumberStyles.None,CultureInfo.InvariantCulture,out long ticks))
                throw new InvalidDataException();
            var remaining=new DateTime(ticks,DateTimeKind.Utc).AddHours(1)-now;
            return remaining>TimeSpan.Zero?remaining:TimeSpan.Zero;
        }
        public static bool Reserve(string path,DateTime now)
        {
            using var gate=new Mutex(false,"RyciaBulk"+Store.Hash(path.ToUpperInvariant()));
            try { if (!gate.WaitOne(0)) return false; } catch (AbandonedMutexException) { }
            try
            {
                if (Remaining(path,now)>TimeSpan.Zero) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Store.Atomic(path,System.Text.Encoding.ASCII.GetBytes(now.Ticks.ToString(CultureInfo.InvariantCulture)),File.Exists(path));
                return true;
            }
            finally { gate.ReleaseMutex(); }
        }
        // Every serialized field in a contribution is explicitly allowlisted. Never serialize a Product.
        public static SortedDictionary<string,string[]> Contributions(IEnumerable<Part> parts,bool showAdult,CancellationToken token,out int skipped)
        {
            var rows=new SortedDictionary<string,string[]>(StringComparer.Ordinal);
            var omit=new HashSet<string>();
            skipped=0;
            foreach (var part in parts.Where(p=>!p.unavailable && !p.placeholder))
            {
                var urls=part.data.links.Select(StoreLink.Read).Where(l=>l!=null && l.platform is not ("Discord" or "Patreon" or "RedSim")).Select(l=>l.url)
                    .Distinct(Words.CI).OrderBy(s=>s,StringComparer.Ordinal).ToArray();
                foreach (var p in part.packages.Where(p=>!PackageLinks.Bundled(p)))
                {
                    token.ThrowIfCancellationRequested();
                    bool excluded=p.info.omitFromExport || (!showAdult && p.info.nsfw);
                    if (!excluded && (urls.Length==0 || urls.Length>12)) { skipped++; continue; }
                    string hash;
                    try { hash=PackageLinks.Digest(p,token); }
                    catch (IOException) { hash=null; }
                    catch (UnauthorizedAccessException) { hash=null; }
                    if (hash==null) { skipped++; continue; }
                    // A shared file with conflicting listings may be a bundled dependency.
                    if (excluded || (rows.TryGetValue(hash,out var prior) && !prior.SequenceEqual(urls,Words.CI)))
                        omit.Add(hash);
                    else rows[hash]=urls;
                }
            }
            foreach (var hash in omit) rows.Remove(hash);
            skipped+=omit.Count;
            return rows;
        }
        public static void RefreshMissing(Product d,StoreLink source,StoreResult result)
        {
            if (result.adult || result.error!="") return;
            var values=result.values.Where(v=>!string.IsNullOrWhiteSpace(v.Value) &&
                (v.Key==Metadata.Description || v.Key=="Images" || v.Key=="Videos" || v.Key=="Thumbnail" ||
                (!d.storeFacts.Any(f=>f.field==v.Key) && (!Metadata.Maps(v.Key) || string.IsNullOrWhiteSpace(Metadata.LocalValue(d,v.Key))))))
                .ToDictionary(v=>v.Key,v=>v.Value);
            if (values.Count>0) Metadata.Record(d,source.platform,source.url,values,fillOnly:true);
        }
    }
}
