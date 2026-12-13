using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    public sealed partial class ryToolbox
    {
        static string DetectedKey(string path) => Regex.Replace(Path.GetFileNameWithoutExtension(path),
            @"(?i)^(?:licen[cs]e|serial)[ _-]*key[ _:=\-]+","");
        void KeyGUI(Key key,bool writable)
        {
            bool show=revealed.Contains(key);
            if (writable)
                key.value=show ? EditorGUILayout.TextField("Key",key.value) : EditorGUILayout.PasswordField("Key",key.value);
            else if (show) EditorGUILayout.SelectableLabel(key.value,H(19));
            else GUILayout.Label("••••  ••••  ••••  ••••");
            using var row=new EditorGUILayout.HorizontalScope();
            if (Button(show ? "Hide" : "Reveal")) { if (show) revealed.Remove(key); else revealed.Add(key); }
            if (Button("Copy License Key","Copy to the system clipboard")) EditorGUIUtility.systemCopyBuffer=key.value;
        }
        [NonSerialized] string imageAddress="";
        readonly Dictionary<string,GalleryDownload> pendingImages=new(CI);
        readonly Dictionary<string,Texture2D> pendingPreviews=new(CI);
        void ClearDownloads()
        {
            foreach (var texture in pendingPreviews.Values) DestroyImmediate(texture);
            pendingPreviews.Clear();
            pendingImages.Clear();
        }
        bool SaveWithImages()
        {
            try { return GalleryDownload.Save(editingPart.Folder,pendingImages.Values,()=>TrySave(edit)); }
            catch { Warn("Could not write the gallery image. Check the product folder and available disk space."); return false; }
        }
        void StageImage(GalleryDownload item)
        {
            var bytes=item.preview;
            var texture=new Texture2D(BitConverter.ToInt32(bytes,0),BitConverter.ToInt32(bytes,4),TextureFormat.RGBA32,false)
                {hideFlags=HideFlags.HideAndDontSave};
            texture.LoadRawTextureData(bytes.Skip(8).ToArray());
            texture.Apply(false,true);
            pendingPreviews.Add(item.name,texture);
            pendingImages.Add(item.name,item);
            edit.images.AddIfMissing(item.name);
        }

        void FetchImage()=>FetchGallery(new[]{imageAddress},false);
        void FetchGallery(IEnumerable<string> addresses,bool store)
        {
            var urls=addresses.Distinct(StringComparer.Ordinal).Take(24).ToArray();
            if (urls.Length==0) return;
            var draft=edit;
            var owner=editingPart;
            var limits=settings.limits;
            var pending=pendingImages.Values.ToArray();
            var local=draft.images.Concat(page.gallery.Select(owner.Rel)).Concat(draft.hidden)
                .Where(p=>!pendingImages.ContainsKey(p)).Distinct(CI).ToList();
            string summary=store?notice+" ":"";
            Begin("Checking gallery images",token=>{
                var index=new GalleryIndex();
                foreach (var path in local)
                {
                    token.ThrowIfCancellationRequested();
                    index.Add(path,owner.Resolve(path),limits);
                }
                foreach (var item in pending) index.Match(item);
                var added=new List<GalleryDownload>();
                var order=new List<string>();
                int failed=0,used=pending.Sum(image=>image.bytes.Length);
                for (int i=0;i<urls.Length;i++)
                {
                    token.ThrowIfCancellationRequested();
                    activity="Downloading gallery image  "+(i+1)+" / "+urls.Length;
                    try
                    {
                        var item=GalleryDownload.Fetch(urls[i],limits,token);
                        var match=index.Match(item);
                        if (match!=null) { order.AddIfMissing(match); continue; }
                        if ((used+=item.bytes.Length)>64<<20) { failed+=urls.Length-i; break; }
                        added.Add(item); order.Add(item.name);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch { failed++; }
                }
                return ()=>{
                    if (edit!=draft) return;
                    foreach (var item in added) StageImage(item);
                    if (store)
                    {
                        // Preserve an explicit Primary, hidden images and local files. Prefer the shop's
                        // first visible preview over incidental pictures found elsewhere in the folder.
                        string first=order.FirstOrDefault(p=>!draft.hidden.Contains(p,CI));
                        if (first!=null && (draft.thumbnail=="" || (!pendingImages.ContainsKey(draft.thumbnail) && !File.Exists(owner.Resolve(draft.thumbnail)))) && draft.images.FirstOrDefault()!=first)
                        { draft.images.RemoveAll(p=>CI.Equals(p,first)); draft.images.Insert(0,first); }
                    }
                    else imageAddress="";
                    SyncDirty();
                    Info(summary+added.Count+" new images, "+(urls.Length-failed-added.Count)+" duplicates, "+failed+" unavailable."+
                        (added.Count>0?" Review Media and save to update the gallery.":"")+
                        (failed>0?" Use direct image URLs up to 16 MB each, 64 MB per draft.":""));
                };
            });
        }
        void EditMedia()
        {
            var d=edit;
            Field("Preview model",ref d.model,"Relative model file or an inspected package member path.");
            if (Button("Choose local OBJ or FBX…"))
            {
                var file=EditorUtility.OpenFilePanelWithFilters("Preview model",editingPart.Folder,new[]{"Models","obj,fbx"});
                if (file!="") { d.model=editingPart.Rel(Full(file)); Changed(); }
            }
            Rows(d.tutorials,"Videos and YouTube tutorials",t=>{
                Field("Title",ref t.title);
                Field("Video",ref t.url,"YouTube watch, shorts or youtu.be URL, or a local video file");
                if (Button("Choose video…"))
                {
                    var file=EditorUtility.OpenFilePanelWithFilters("Video",editingPart.Folder,new[]{"Videos","mp4,m4v,mov,mkv,webm,avi,wmv,ogv,mpg,mpeg"});
                    if (file!="") { t.url=editingPart.Rel(Full(file)); Changed(); }
                }
                Field("Subtitle file",ref t.subtitle,"Optional SRT or WebVTT file for subtitles and the pop-out transcript");
                if (Button("Choose SRT or VTT…"))
                {
                    var file=EditorUtility.OpenFilePanelWithFilters("Subtitles",editingPart.Folder,new[]{"Subtitles","srt,vtt"});
                    if (file!="") { t.subtitle=editingPart.Rel(Full(file)); Changed(); }
                }
            });
            Text("Local videos are also discovered automatically. YouTube loads in a browser only when you choose to play it.");
            Heading("Gallery");
            using (new EditorGUILayout.HorizontalScope())
            {
                Field("Image URL",ref imageAddress,"Direct public image address. Save keeps the image locally without the URL.");
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(imageAddress)))
                    if (Button("Add from URL","Download and preview a local copy. Up to 16 MB.",104)) { GUI.FocusControl(null); FetchImage(); }
            }
            if (Button("+  Associate image…"))
            {
                var file=EditorUtility.OpenFilePanelWithFilters("Image",editingPart.Folder,new[]{"Images","jpg,jpeg,png,ico,webp,gif,bmp,tiff"});
                if (file!="") { d.images.AddIfMissing(editingPart.Rel(Full(file))); Changed(); }
            }
            var paths=d.images.Concat((editingPart==page.main ? page.gallery : editingPart.images).Select(editingPart.Rel))
                .Concat(d.hidden).Distinct(CI).ToList();
            for (int i=0;i<paths.Count;i++)
            {
                string path=paths[i];
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                Text(path);
                using var row=new EditorGUILayout.HorizontalScope();
                var rect=GUILayoutUtility.GetRect(50,50,W(50),H(50));
                if (pendingPreviews.TryGetValue(path,out var preview))
                {
                    GUI.DrawTexture(rect,preview,ScaleMode.ScaleToFit);
                    if (Button("Remove","Discard this pending download",68))
                    {
                        DestroyImmediate(preview); pendingPreviews.Remove(path); pendingImages.Remove(path);
                        d.images.Remove(path); d.hidden.Remove(path);
                        if (d.thumbnail==path) d.thumbnail="";
                        Changed(); GUIUtility.ExitGUI();
                    }
                }
                else Picture(page,rect,editingPart.Resolve(path),96);
                if (Button("↑","Move earlier",24) && i>0)
                { paths.RemoveAt(i); paths.Insert(i-1,path); d.images=paths; Changed(); GUIUtility.ExitGUI(); }
                if (Button("↓","Move later",24) && i+1<paths.Count)
                { paths.RemoveAt(i); paths.Insert(i+1,path); d.images=paths; Changed(); GUIUtility.ExitGUI(); }
                if (Button(d.thumbnail==path ? "★ Primary":"Primary"))
                { d.thumbnail=path; d.hidden.Remove(path); Changed(); }
                bool hidden=d.hidden.Contains(path,CI);
                if (Button(hidden ? "Restore" : "Hide"))
                {
                    if (hidden) d.hidden.Remove(path);
                    else { d.hidden.Add(path); if (d.thumbnail==path) d.thumbnail=""; }
                    Changed();
                }
            }
        }
        void Paths(List<string> paths,bool folder)
        {
            foreach (string path in paths.ToArray())
            {
                using var row=new EditorGUILayout.HorizontalScope();
                Text(path);
                if (Button("Remove","Remove reference only",72)) { paths.Remove(path); Changed(); GUIUtility.ExitGUI(); }
            }
            if (Button(folder ? "Associate folder…" : "Associate document…"))
            {
                var file=folder ? EditorUtility.OpenFolderPanel("Additional location",editingPart.Folder,"") :
                    EditorUtility.OpenFilePanelWithFilters("Document",editingPart.Folder,new[]{"Documents","txt,md,rtf,pdf,doc,docx"});
                if (file!="" && (folder || !Scanner.KeyName(file))) { paths.AddIfMissing(editingPart.Rel(Full(file))); Changed(); }
            }
        }
        void EditFiles()
        {
            Heading("Locations");
            Text(editingPart.Folder);
            Paths(edit.locations,true);
            Text("To include files from another indexed product, use Merge / split.");
            Heading("Documentation");
            Paths(edit.documents,false);
            Heading("Package versions");
            foreach (var old in edit.inventory.Where(v=>!editingPart.Hidden(v.path,filter.ShowAdult) && !editingPart.packages.Any(p=>CI.Equals(v.path,p.info.path))).ToArray())
            {
                Text("Missing  ·  "+old.path);
                if (Button("Forget missing inventory entry")) { edit.inventory.Remove(old); Changed(); GUIUtility.ExitGUI(); }
            }
            if (page.HasRestricted && !filter.ShowAdult) Text("Enable NSFW products under Content to manage hidden packages.");
            foreach (var v in edit.packages.Where(p=>!editingPart.Hidden(p.path,filter.ShowAdult)).ToArray())
            {
                if (!Fold("editpkg"+v.path,(v.nsfw?"NSFW   ·   ":"")+Path.GetFileName(v.path))) continue;
                var pkg=editingPart.packages.Find(p=>CI.Equals(p.info.path,v.path));
                if (pkg==null)
                {
                    Text("Missing file. Reassign its metadata to a renamed package below.");
                    foreach (var other in editingPart.packages.Where(p=>filter.ShowAdult || !p.info.nsfw))
                        if (Button("Use "+Path.GetFileName(other.path)) &&
                            EditorUtility.DisplayDialog(Title,"Replace the selected file’s package metadata with this record?","Reassign","Cancel"))
                        {
                            edit.packages.RemoveAll(a=>a.path==other.info.path);
                            v.path=other.info.path; Changed(); GUIUtility.ExitGUI();
                        }
                    if (Button("Forget missing file")) { edit.packages.Remove(v); Changed(); GUIUtility.ExitGUI(); }
                }
                v.nsfw=EditorGUILayout.ToggleLeft(Tip("NSFW package","Hide this file until NSFW products are enabled. Takes effect on Save."),v.nsfw);
                Field("Version",ref v.version); Field("Variant",ref v.variant);
                DateField("Release date",ref v.date); Field("Avatar",ref v.avatar);
                Pick("Platform",ref v.platform,new[]{"","PC","Android / Quest","iOS","Cross-platform"});
                Area("Package notes",ref v.notes);
                if (Button(edit.preferred==v.path ? "Clear preference" : "Use as preferred package"))
                { edit.preferred=edit.preferred==v.path ? "" : v.path; Changed(); }
                foreach (var detected in ArchiveDependencies.Detected(pkg,First(edit.category,editingPart.Category)))
                {
                    using var block=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                    bool ignored=v.ignoredDetections.Any(key=>KnownAssets.Equivalent(key,detected.package));
                    Text(detected.name+(ignored?" · Ignored":" · "+catalog.Check(detected)));
                    Text(detected.notes);
                    if (Button(ignored?"Restore detection":"Ignore detection","Apply only to this archive. Explicit guide and manual requirements stay in place."))
                    {
                        if (ignored) v.ignoredDetections.RemoveAll(key=>KnownAssets.Equivalent(key,detected.package));
                        else v.ignoredDetections.Add(detected.package);
                        Changed(); GUIUtility.ExitGUI();
                    }
                }
                Rows(v.dependencies,"Package dependencies",DependencyFields);
            }
        }
        void MergeGUI()
        {
            Heading("Automatic grouping");
            edit.keepSeparate=EditorGUILayout.ToggleLeft(Tip("Keep this product separate","Disable automatic matching for this record. Explicit manual merges still apply."),edit.keepSeparate);
            Field("Matching title",ref edit.matchName,"Optional shared title for variants. Leave blank to match the product name and main creator exactly.");
            if (page.automatic.Count>0)
            {
                Text("Matched by title and main creator or by identical or linked package versions. To detach another location, open Information, edit that location and select Keep this product separate.");
                foreach (var part in page.parts.Where(p=>page.automatic.Contains(p.data.id))) Text(part.data.name+"  ·  "+part.Folder);
            }
            if (editingPart!=page.main) { Text("Manage the group from its primary product."); return; }
            Heading("Merge listings");
            Text("This listing keeps its identity. Select other products, choose the metadata to display and Save. Original records and files stay in place. Remove a member and save to restore its listing.");
            foreach (var id in edit.merged.ToArray())
            {
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                var part=scan.parts.Find(p=>p.data.id==id);
                Text(part?.data.name ?? "Unavailable product");
                if (part!=null && !part.unavailable)
                {
                    var source=part.data;
                    if (Button("Use name and creators")) { edit.name=source.name; edit.creators=source.MainCreator; edit.contributors=Store.Parse<List<Credit>>(Store.Json(source.contributors)); Changed(); }
                    if (Button("Use description, category and compatibility"))
                    { edit.description=source.description; edit.category=part.Category; edit.compatibility=part.Compatibility; Changed(); }
                    string image=First(part.Resolve(source.thumbnail),part.images.FirstOrDefault());
                    if (image!="" && Button("Use thumbnail")) { edit.thumbnail=image; Changed(); }
                }
                if (Button("Restore independent listing")) { edit.merged.Remove(id); Changed(); GUIUtility.ExitGUI(); }
            }
            lookup=EditorGUILayout.TextField(lookup,EditorStyles.toolbarSearchField);
            var lookupTokens=Titles.Tokens(lookup);
            foreach (var item in catalog.items.Where(i=>i!=page && filter.Allowed(i) && !i.main.unavailable && i.parts.Count==1 &&
                !edit.merged.Contains(i.Data.id) && Titles.Matches(i.search,lookupTokens)).Take(12))
                if (Button("+  "+item.Display+"  ·  "+item.CreditLine)) { edit.merged.Add(item.Data.id); Changed(); GUIUtility.ExitGUI(); }
            Heading("Split packages");
            Text("Select files from this folder. Split saves the current edits and creates a separate sidecar with a copy of this product’s metadata.");
            foreach (var pkg in editingPart.packages.Where(p=>(filter.ShowAdult || !p.info.nsfw) && CI.Equals(Path.GetDirectoryName(p.path),editingPart.Folder)))
            {
                bool selected=split.Contains(pkg.info.path);
                if (EditorGUILayout.ToggleLeft(Path.GetFileName(pkg.path),selected)!=selected)
                { if (selected) split.Remove(pkg.info.path); else split.Add(pkg.info.path); }
            }
            using (new EditorGUI.DisabledScope(split.Count==0 || edit.selection.Count>0))
                if (Button("Split selected packages…") && EditorUtility.DisplayDialog(Title,"Save edits and create an independent listing for the selected files?","Save and split","Cancel"))
                {
                    if (!PrepareLinks(edit)) return;
                    if (pendingImages.Count>0 || edit.purchases.Any(p=>p.attachments.Any(f=>f.pending!="")))
                    {
                        if (!SaveWithImages()) return;
                        ClearDownloads();
                    }
                    var child=Store.Copy(edit);
                    child.id=Guid.NewGuid().ToString("N"); child.revision=null;
                    child.name=Path.GetFileNameWithoutExtension(split.First());
                    child.file=Path.Combine(editingPart.Folder,"Rycia-"+child.id+".assetinfo");
                    child.group=""; child.keepSeparate=true; child.merged.Clear(); child.selection=split.ToList();
                    child.packages.RemoveAll(p=>!split.Contains(p.path));
                    child.inventory.RemoveAll(p=>!split.Contains(p.path));
                    if (TrySave(child))
                    {
                        edit.packages.RemoveAll(p=>split.Contains(p.path));
                        edit.inventory.RemoveAll(p=>split.Contains(p.path));
                        if (!TrySave(edit)) { Info("Split sidecar created. Refresh to reconcile the original record after a save conflict."); return; }
                        editingPart.data=edit; EndEdit(); Refresh(); GUIUtility.ExitGUI();
                    }
                }
        }
        void Explorer(Listing item)
        {
            var folders=item.Folders.ToList();
            if (folders.Count==1) { OpenFolder(folders[0]); return; }
            var menu=new GenericMenu();
            foreach (var path in folders)
            {
                var label=new GUIContent(path.Replace('/','\\'));
                if (Directory.Exists(path)) menu.AddItem(label,false,()=>OpenFolder(path));
                else menu.AddDisabledItem(new GUIContent("Missing · "+label.text));
            }
            menu.ShowAsContext();
        }
        void OpenFolder(string path)
        {
            if (Local(path) && Directory.Exists(path)) EditorUtility.OpenWithDefaultApp(path);
            else Info("Folder unavailable.");
        }
        void Reveal(string path)
        {
            if (Local(path) && File.Exists(path)) EditorUtility.RevealInFinder(path);
            else Info("File unavailable.");
        }
        static void LinkButton(string title,string url)
        {
            if (Uri.TryCreate(url,UriKind.Absolute,out var uri) && (uri.Scheme=="https" || uri.Scheme=="http") &&
                Button(title,uri.Host)) Application.OpenURL(uri.AbsoluteUri);
        }
    }
}
