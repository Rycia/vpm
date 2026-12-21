using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;

namespace Rycia.Toolbox
{
    // Unity can reload scripts during an import. SessionState survives that reload.
    [InitializeOnLoad]
    internal static class ImportLookup
    {
        const string Pending="Rycia.Toolbox.ImportPath", Done="Rycia.Toolbox.ImportDone";
        static ImportLookup()
        {
            AssetDatabase.importPackageCompleted+=name=>{
                var signature=SessionState.GetString(Pending,"");
                Clear();
                if (string.IsNullOrWhiteSpace(name)) return;
                var queue=Store.Parse<List<string>>(SessionState.GetString(Done,"[]"));
                string file=Path.GetFileName(name);
                if (file.EndsWith(".unitypackage",StringComparison.OrdinalIgnoreCase))
                    file=Path.GetFileNameWithoutExtension(file);
                if (signature!="" && !Words.CI.Equals(Path.GetFileNameWithoutExtension(signature.Split('|')[0]),file)) signature="";
                queue.Add(signature==""?file:signature);
                SessionState.SetString(Done,Store.Json(queue.Distinct().Reverse().Take(32).Reverse().ToList()));
            };
            AssetDatabase.importPackageCancelled+=_=>Clear();
            AssetDatabase.importPackageFailed+=(_,__)=>Clear();
        }
        static void Clear()=>SessionState.EraseString(Pending);
        public static void Import(Package p)
        {
            SessionState.SetString(Pending,p.Signature);
            try { AssetDatabase.ImportPackage(p.path,true); }
            catch { Clear(); throw; }
        }
        public static string Next()
        {
            string json=SessionState.GetString(Done,"");
            if (json=="") return null;
            var queue=Store.Parse<List<string>>(json);
            SessionState.SetString(Done,queue.Count<=1?"":Store.Json(queue.Skip(1).ToList()));
            return queue.FirstOrDefault();
        }
    }

    public sealed partial class ryToolbox
    {
        sealed class Fingerprints
        {
            public readonly CancellationTokenSource stop=new();
            public readonly ConcurrentQueue<(Package package,string hash,string group)> ready=new();
            public volatile string status="Checking package hashes";
            public PackageLinks directory;
            public Task work;
            public double updateAt;
            public int skipped;
            public HashSet<long> possibleDuplicates;
            public readonly HashSet<Part> pending=new();
            public readonly HashSet<Package> checkedFiles=new();
        }
        Fingerprints fingerprints;
        Package verifyExternal;
        void StopFingerprints()
        {
            fingerprints?.stop.Cancel();
            fingerprints=null;
        }
        void StartFingerprints(bool force)
        {
            // Read same-size candidates first. Large first scans never block browsing or editing.
            var packages=scan.parts.Where(p=>!p.unavailable).SelectMany(PackageLinks.LookupFiles)
                .GroupBy(p=>p.size).OrderByDescending(g=>g.Count()).SelectMany(g=>g).ToArray();
            if (packages.Length==0) return;
            bool lookup=settings.lookupPackageLinks;
            var eligible=new HashSet<Package>(packages.Where(p=>!p.owner.data.skipAutoLinks &&
                (!p.info.nsfw || filter.ShowAdult) && filter.Allowed(catalog.Find(p.owner.data.id))));
            var sizes=packages.GroupBy(p=>p.size).Where(g=>g.Skip(1).Any()).Select(g=>g.Key);
            var job=fingerprints=new Fingerprints { possibleDuplicates=new HashSet<long>(sizes) };
            if (!lookup) packages=packages.Where(p=>job.possibleDuplicates.Contains(p.size)).ToArray();
            var token=job.stop.Token;
            job.work=Task.Run(()=>{
                if (lookup) job.directory=PackageLinks.Load(false,token);
                int count=0;
                foreach (var p in packages)
                {
                    token.ThrowIfCancellationRequested();
                    job.status=$"Checking package hashes  ·  {++count:N0} / {packages.Length:N0}";
                    try
                    {
                        string hash=force?PackageLinks.Digest(p,token,true):p.sha256??PackageLinks.Digest(p,token);
                        if (hash==null) { job.skipped++; continue; }
                        var record=eligible.Contains(p)?job.directory?.Resolve(hash,token):null;
                        job.ready.Enqueue((p,hash,record?.VersionKey(hash)));
                    }
                    catch (IOException) { job.skipped++; }
                    catch (UnauthorizedAccessException) { job.skipped++; }
                }
            },token);
        }
        void ApplyFingerprints(double now)
        {
            var job=fingerprints;
            if (job==null || (!job.work.IsCompleted && now<job.updateAt)) return;
            job.updateAt=now+4;
            bool done=job.work.IsCompleted, changed=false;
            var found=job.pending;
            while (job.ready.TryDequeue(out var entry))
            {
                var p=entry.package;
                if (!p.Current()) continue;
                if (p.versionGroup!=entry.group) { p.versionGroup=entry.group; changed=true; }
                if (p.sha256!=entry.hash)
                {
                    changed|=p.sha256!=null || job.possibleDuplicates.Contains(p.size);
                    p.sha256=entry.hash;
                }
                if (job.directory!=null) { job.checkedFiles.Add(p); found.Add(p.owner); }
            }
            foreach (var part in found.ToArray())
            {
                var hashes=PackageLinks.LookupFiles(part).Where(p=>job.checkedFiles.Contains(p) && (!p.info.nsfw || filter.ShowAdult)).Select(p=>p.sha256).ToArray();
                if (part.data.skipAutoLinks || part.data.links.Any(l=>l.type=="Product" && !string.IsNullOrWhiteSpace(l.url)) ||
                    !filter.Allowed(catalog.Find(part.data.id))) { found.Remove(part); continue; }
                // A cached SHA can predate this lookup. Wait until all files in this location
                // have been checked, so a first match cannot suppress later product links.
                if (!done && PackageLinks.LookupFiles(part).Any(p=>!job.checkedFiles.Contains(p))) continue;
                found.Remove(part);
                if (!job.directory.Lookup(hashes).Any()) continue;
                var copy=Store.Copy(part.data);
                if (job.directory.Append(copy,hashes,true)>0 &&
                    TrySave(copy)) { part.data=copy; changed=true; }
            }
            if (changed) Rebuild();
            if (done)
            {
                fingerprints=null;
                if (job.work.Exception!=null) Warn("Some package hashes could not be checked.");
                scanSummary=$"Indexed {catalog.items.Count:N0} products"+(job.skipped>0?$"  ·  {job.skipped} unreadable packages":"")+
                    (job.directory?.stale==true?"  ·  Store directory offline":"");
                summaryUntil=now+10;
            }
            Repaint();
        }
        bool UpdatePackageLinks(double now)
        {
            ApplyFingerprints(now);
            if (scan.parts.Count==0) return false;
            Package p=verifyExternal;
            verifyExternal=null;
            if (p!=null && !p.exact) return false;
            if (p==null)
            {
                string key=ImportLookup.Next();
                if (key==null || !settings.lookupPackageLinks || !settings.fillAfterImport) return false;
                bool tracked=key.Contains("|");
                var candidates=scan.parts.SelectMany(part=>part.packages).Where(x=>tracked?x.Signature==key:
                    Words.CI.Equals(Path.GetFileNameWithoutExtension(x.path),key)).Take(2).ToArray();
                if (candidates.Length!=1) return false;
                p=candidates[0];
                if (!tracked)
                {
                    if (!filter.Allowed(catalog.Find(p.owner.data.id)) || (p.info.nsfw && !filter.ShowAdult)) return false;
                    verifyExternal=p;
                    Queue(new[]{p},true);
                    return true;
                }
            }
            if (!settings.lookupPackageLinks || !settings.fillAfterImport || PackageLinks.Bundled(p) || !p.Current() ||
                (p.info.nsfw && !filter.ShowAdult) || !filter.Allowed(catalog.Find(p.owner.data.id))) return false;
            var config=Store.Copy(settings);
            var copy=Store.Copy(p.owner.data);
            if (copy.skipAutoLinks && !copy.links.Any(l=>l.type=="Product")) return false;
            Begin("Checking imported package",token=>{
                var hash=PackageLinks.Digest(p,token,true);
                if (hash==null) return null;
                var directory=PackageLinks.Load(false,token);
                if (directory.Resolve(hash,token)==null) return null;
                var urls=directory.Lookup(new[]{hash}).ToArray();
                if (urls.Length==0) return null;
                int added=directory.Append(copy,new[]{hash},false);
                int before=copy.storeFacts.Count;
                using var client=new StoreClient(config);
                foreach (var source in copy.links.Select(StoreLink.Read).Where(s=>s!=null && !s.ReferenceOnly && !s.Directory && urls.Contains(s.url,Words.CI))
                    .OrderBy(s=>s.platform=="Jinxxy"?0:s.platform=="Gumroad"?1:s.platform=="BOOTH"?2:3))
                {
                    token.ThrowIfCancellationRequested();
                    if ((source.platform=="Jinxxy" && (string.IsNullOrEmpty(config.jinxxyProtected) || (source.id=="" && !source.slug.All(char.IsDigit)))) ||
                        (source.platform=="Gumroad" && string.IsNullOrEmpty(config.gumroadProtected)) ||
                        (source.platform=="itch.io" && string.IsNullOrEmpty(config.itchProtected))) continue;
                    activity="Reading "+source.platform+" for missing details";
                    PackageLinks.FillBlanks(copy,source,client.Fetch(source,token).GetAwaiter().GetResult());
                }
                return ()=>{
                    if (!p.Current() || (added==0 && before==copy.storeFacts.Count) || !TrySave(copy)) return;
                    p.owner.data=copy;
                    p.sha256=hash;
                    Rebuild();
                    Info($"Added {added} product links and {copy.storeFacts.Count-before} missing fields for {copy.name}.");
                };
            });
            return true;
        }

        void FetchPackageLinks()
        {
            if (Busy) return;
            var draft=edit;
            var packages=PackageLinks.LookupFiles(editingPart).Where(p=>!p.info.nsfw || filter.ShowAdult).ToArray();
            if (packages.Length==0) { Info("No visible packages, FBX models or PNG sets to match in this location."); return; }
            Begin("Fetching store links",token=>{
                var directory=PackageLinks.Load(true,token);
                var hashes=packages.Select(p=>PackageLinks.Digest(p,token,true)).Where(h=>h!=null).ToArray();
                foreach (var hash in hashes.Distinct()) directory.Resolve(hash,token);
                return ()=>{
                    if (edit!=draft) return;
                    int count=directory.Append(draft,hashes,false);
                    if (count>0) { draft.skipAutoLinks=false; Changed(); }
                    Info((directory.stale?"Directory offline. ":"")+(directory.stale && directory.Count==0?"Try again when connected.":
                        count>0?$"Added {count} product links to the draft. Save to keep them.":
                        directory.Lookup(hashes).Any()?"All matching product links are already listed.":"No matching packages found."));
                };
            });
        }
    }
}
