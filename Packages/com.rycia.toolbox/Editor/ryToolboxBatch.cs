using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Rycia.Toolbox
{
    public sealed partial class ryToolbox
    {
        static string CooldownFile=>Path.Combine(Store.ProfileDirectory,"last-library-fetch.utc");
        DateTime nextFetch;
        double readCooldown;
        Batch batch;
        sealed class Batch
        {
            public CancellationTokenSource cancel=new();
            public Queue<Part> queue;
            public int total,updated,skipped,failures,images,links;
            public Settings config;
            public StoreClient client;
            public PackageLinks directory;
            public Task<Action> current;
            public bool showAdult,linksOnly;
            public string Status=>$"Fetching stores  ·  {total-queue.Count:N0} / {total:N0}  ·  {updated:N0} saved";
        }
        void BatchSettings()
        {
            Heading("Database Sync & Contribution");
            EditorGUILayout.HelpBox("The community database on GitHub matches package hashes to product links. Sync Package Info adds missing links. Sync & Download also uses those links to fill missing details and add new previews. Both sync options share a one-hour limit.\n\nToolbox uses supported APIs and permitted sources, and skips scraping where a store disallows it. Enter unavailable details manually. Export saves a local file for review without uploading it.",MessageType.Info);
            if (EditorApplication.timeSinceStartup>=readCooldown)
            {
                readCooldown=EditorApplication.timeSinceStartup+1;
                try { nextFetch=DateTime.UtcNow+ListingTools.Remaining(CooldownFile,DateTime.UtcNow); }
                catch { nextFetch=DateTime.MaxValue; }
            }
            bool cooling=nextFetch>DateTime.UtcNow;
            ActionGrid(new (string label,string tip,Action run)[] {
                ("Sync Package Info with GitHub","Compare hashes and add missing product links only. GitHub Pages receives the full hash for possible matches.",()=>StartBatch(true)),
                ("Sync & Download Data from Store Info","Also contact linked stores for missing details, descriptions and new media.",()=>StartBatch()),
                ("Export Database File for Data Contribution","Save a local text file of eligible package hashes and direct product links. Nothing is uploaded.",ExportContributions)
            },i=>dirty || scan.parts.Count==0 || (i<2 && (batch!=null || cooling)));
            if (dirty) Text("Save changes before syncing or exporting.");
            if (batch!=null) Text("Store fetch paused while editing. Close settings to continue.");
            else if (cooling) Text(nextFetch==DateTime.MaxValue?"Cannot read the last fetch time.":"Next library fetch at "+nextFetch.ToLocalTime().ToString("t")+".");
            Text("Review every match before sharing. Exclude extras and private files with Omit from database export under Files & Listings.");
        }
        IEnumerable<Part> IncludedParts()=>scan.parts.Where(p=>!p.unavailable && !p.placeholder && filter.Allowed(catalog.Find(p.data.id)));
        void ExportContributions()
        {
            var path=EditorUtility.SaveFilePanel("Export public package links","","Toolbox-package-links","txt");
            if (path=="") return;
            if (!path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase) || File.Exists(path))
            { Info("Choose a new .txt file to avoid replacing existing data."); return; }
            var parts=IncludedParts().ToArray();
            bool adult=filter.ShowAdult;
            Begin("Preparing package hashes",token=>{
                var rows=ListingTools.Contributions(parts,adult,token,out int skipped);
                token.ThrowIfCancellationRequested();
                if (rows.Count>0) Store.Atomic(path,System.Text.Encoding.UTF8.GetBytes(Store.Json(rows)),false);
                return ()=>Info((rows.Count==0?"No eligible hash matches. No file written.":$"Saved {rows.Count} hashes. Review the text file before sharing.")+
                    $" Skipped {skipped} omitted, conflicting, unlinked or unreadable entries.");
            });
        }
        void StartBatch(bool linksOnly=false)
        {
            if (batch!=null || !EditorUtility.DisplayDialog(Title,
                linksOnly?"Compare eligible package hashes with the GitHub directory and save missing links? Matching requests include the hash. Shares the hourly limit with store refresh.":
                "Look up eligible packages on GitHub Pages and contact their linked stores? Matching requests include the package hash. Saves missing fields, alternate descriptions and new gallery images. Existing values are kept. You can run this once per hour. Cancelling keeps completed changes and the cooldown.",
                "Fetch and save","Cancel")) return;
            var parts=IncludedParts().ToArray();
            if (parts.Length==0) { Info("No eligible products."); return; }
            readCooldown=0;
            try { if (!ListingTools.Reserve(CooldownFile,DateTime.UtcNow)) { Info("A bulk lookup already started within the last hour."); return; } }
            catch { Info("Could not record the last fetch time. Check your Toolbox profile folder."); return; }
            StopFingerprints();
            var config=Store.Copy(settings);
            batch=new Batch {linksOnly=linksOnly,queue=new Queue<Part>(parts),total=parts.Length,showAdult=filter.ShowAdult,
                client=new StoreClient(config),config=config};
            EndEdit();
            Repaint();
        }
        void StopBatch()
        {
            var job=batch;
            if (job==null) return;
            batch=null;
            job.cancel.Cancel();
            if (job.current!=null) job.current.ContinueWith(t=>{ _=t.Exception; job.client.Dispose(); job.cancel.Dispose(); });
            else { job.client.Dispose(); job.cancel.Dispose(); }
        }
        void BatchTick()
        {
            var job=batch;
            if (job==null || Editing || Busy) return;
            if (job.current!=null)
            {
                if (!job.current.IsCompleted) return;
                try { job.current.GetAwaiter().GetResult()?.Invoke(); }
                catch { job.failures++; }
                job.current=null;
                Repaint();
            }
            if (job.queue.Count==0)
            {
                StopBatch();
                Rebuild();
                string result=$"Store fetch finished. {job.updated} locations updated, {job.links} links, {job.images} images, {job.skipped} skipped.";
                if (job.failures>0 || job.directory?.stale==true)
                    Info(result+$" {job.failures} unavailable requests or conflicts."+(job.directory?.stale==true?" Some directory requests failed.":""));
                else { scanSummary=result; summaryUntil=0; Repaint(); }
                return;
            }
            var part=job.queue.Dequeue();
            if (!filter.Allowed(catalog.Find(part.data.id))) return;
            var original=part.data;
            var copy=Store.Copy(original);
            var packages=PackageLinks.LookupFiles(part).Where(p=>!p.info.nsfw || job.showAdult).ToArray();
            var gallery=part.images.Concat(copy.ImageReferences().Concat(copy.hidden).Select(part.Resolve))
                .Concat(catalog.Find(copy.id)?.gallery??new List<string>()).Distinct(Words.CI).ToArray();
            job.current=Task.Run(()=>FetchPart(job,part,original,copy,packages,gallery));
        }
        Action FetchPart(Batch job,Part part,Product original,Product d,Package[] packages,string[] gallery)
        {
            var token=job.cancel.Token;
            var limits=job.config.limits;
            var hashes=new List<string>();
            var checkedFiles=new List<(Package package,string hash,string group)>();
            void ApplyHashes()
            {
                foreach (var entry in checkedFiles)
                    if (entry.package.Current())
                    {
                        entry.package.sha256=entry.hash;
                        entry.package.versionGroup=entry.group;
                    }
            }
            if (!d.skipAutoLinks && packages.Length>0)
            {
                job.directory??=PackageLinks.Load(true,token);
                foreach (var p in packages)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        var hash=p.sha256??PackageLinks.Digest(p,token);
                        if (hash==null || !p.Current()) continue;
                        var record=job.directory.Resolve(hash,token);
                        checkedFiles.Add((p,hash,record?.VersionKey(hash)));
                        if (record!=null) hashes.Add(hash);
                    }
                    catch (IOException) { job.failures++; }
                    catch (UnauthorizedAccessException) { job.failures++; }
                }
            }
            int added=job.directory?.Append(d,hashes,false)??0;
            var urls=new HashSet<string>(StringComparer.Ordinal);
            var sources=d.links.Select(StoreLink.Read).Where(s=>s!=null).GroupBy(s=>s.url,Words.CI)
                .Select(g=>g.First()).OrderBy(s=>new StoreOrigin {platform=s.platform}.Rank);
            foreach (var source in sources.Where(s=>!job.linksOnly && !s.ReferenceOnly && !s.Directory))
            {
                token.ThrowIfCancellationRequested();
                if ((source.platform=="Jinxxy" && (string.IsNullOrEmpty(job.config.jinxxyProtected) ||
                    (source.id=="" && !source.slug.All(char.IsDigit)))) ||
                    (source.platform=="Gumroad" && string.IsNullOrEmpty(job.config.gumroadProtected)) ||
                    (source.platform=="itch.io" && string.IsNullOrEmpty(job.config.itchProtected))) continue;
                var result=job.client.Fetch(source,token).GetAwaiter().GetResult();
                if (result.error!="") { job.failures++; continue; }
                if (result.adult) { job.skipped++; continue; }
                ListingTools.RefreshMissing(d,source,result);
                urls.UnionWith(GalleryIndex.MediaUrls(source.platform,result));
            }
            var downloads=new List<GalleryDownload>();
            if (urls.Count>0)
            {
                var index=new GalleryIndex();
                foreach (var path in gallery)
                {
                    token.ThrowIfCancellationRequested();
                    if (!Media.Video(path)) index.Add(part.Rel(path),path,limits);
                }
                int bytes=0;
                foreach (var url in urls.Take(24))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        var image=GalleryDownload.Fetch(url,limits,token);
                        if (index.Match(image)!=null) continue;
                        if ((bytes+=image.bytes.Length)>64<<20) { job.failures++; break; }
                        downloads.Add(image); d.images.AddIfMissing(image.name);
                    }
                    catch when (!token.IsCancellationRequested) { job.failures++; }
                }
            }
            if (Store.Json(original)==Store.Json(d)) return ()=>{ ApplyHashes(); job.skipped++; };
            return ()=>{
                ApplyHashes();
                if (checkedFiles.Any(e=>!e.package.Current())) { job.failures++; return; }
                if (part.data!=original || !GalleryDownload.Save(part.Folder,downloads,()=>TrySave(d)))
                { job.failures++; return; }
                part.data=d; job.updated++; job.images+=downloads.Count; job.links+=added;
                foreach (var file in downloads.Where(f=>f.moving)) part.moving.Add(part.Resolve(file.name));
                if (catalog.Find(d.id)==page || job.updated%20==0) Rebuild();
            };
        }
    }
}
