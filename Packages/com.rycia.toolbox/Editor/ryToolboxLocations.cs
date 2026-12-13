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
            if (Button("Copy license key","Copy to the system clipboard")) EditorGUIUtility.systemCopyBuffer=key.value;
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
            try
            {
                bool icon=edit.thumbnail!="" && (!CI.Equals(edit.thumbnail,editingPart.data.thumbnail) || primarySelected);
                edit.RemoveIcons();
                if (!GalleryDownload.Save(editingPart.Folder,pendingImages.Values,()=>TrySave(edit))) return false;
                if (icon) SetFolderIcon(editingPart.Folder,editingPart.Resolve(edit.thumbnail));
                return true;
            }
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
            var local=draft.ImageReferences().Concat(page.gallery.Select(owner.Rel)).Concat(draft.hidden)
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
        bool primarySelected;
        void EditMedia()
        {
            var d=edit;
            Field("Preview model",ref d.model,"Relative model file or an inspected package member path.");
            if (Button("Choose local OBJ or FBX…"))
            {
                var file=EditorUtility.OpenFilePanelWithFilters("Preview model",editingPart.Folder,new[]{"Models","obj,fbx"});
                if (file!="") { d.model=editingPart.Rel(Full(file)); Changed(); }
            }
            var gallery=new GalleryDraft(editingPart,d,page);
            var paths=gallery.images;
            Heading(gallery.Heading);
            if (Button("Fetch media from stores","Check the direct product pages in References and add new image previews to this draft.")) RefreshStores(true);
            using (new EditorGUILayout.HorizontalScope())
            {
                Field("Image URL",ref imageAddress,"Direct public image address. Save keeps the image locally without the URL.");
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(imageAddress)))
                    if (Button("Add from URL","Download and preview a local copy. Up to 16 MB.",104)) { GUI.FocusControl(null); FetchImage(); }
            }
            if (Button("+  Associate image…"))
            {
                var file=EditorUtility.OpenFilePanelWithFilters("Image",editingPart.Folder,new[]{"Images","jpg,jpeg,png,webp,gif,bmp,tiff"});
                if (file!="" && !Images.Icon(file)) { d.images.AddIfMissing(editingPart.Rel(Full(file))); Changed(); }
            }
            if (gallery.Count==0)
                Text(page.Placeholder(catalog)!=null
                    ? "The card uses a grayscale preview from its avatar base. Add an image to give this product its own cover."
                    : "No images or videos yet. Associate an image or add a tutorial below.");
            else using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(gallery.hidden.Count==0))
                    if (Button("Show all","Restore all gallery images and videos."))
                    { d.hidden.Clear(); Changed(); GUIUtility.ExitGUI(); }
                using (new EditorGUI.DisabledScope(gallery.shown.Count==0))
                    if (Button("Hide all","Hide every preview without deleting files."))
                    { d.hidden=gallery.hidden.Concat(gallery.shown).Distinct(CI).ToList(); Changed(); GUIUtility.ExitGUI(); }
            }
            foreach (bool hidden in new[]{false,true})
            {
                var group=hidden?gallery.hidden:gallery.shown;
                if (group.Count==0) continue;
                Heading((hidden?"Hidden":"Shown")+"   ·   "+group.Count);
                foreach (string path in group)
                {
                    int i=paths.FindIndex(p=>CI.Equals(p,path));
                    using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                    if (i<0)
                    {
                        using var videoRow=new EditorGUILayout.HorizontalScope();
                        Text("Video   ·   "+path);
                        Visibility(d,path,hidden);
                        continue;
                    }
                    Text(path);
                    using var row=new EditorGUILayout.HorizontalScope();
                    var rect=GUILayoutUtility.GetRect(50,50,W(50),H(50));
                    if (pendingPreviews.TryGetValue(path,out var preview))
                    {
                        ExpandImage(rect,path,pendingImages[path]);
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
                    if (Button(CI.Equals(editingPart.Rel(d.thumbnail),path) ? "★ Primary":"Primary","Use this image for the card and set a square Windows icon for this folder on Save. Listings in the same folder share one Explorer icon."))
                    { d.thumbnail=path; d.hidden.RemoveAll(x=>CI.Equals(editingPart.Rel(x),path)); primarySelected=true; Changed(); GUIUtility.ExitGUI(); }
                    Visibility(d,path,hidden);
                }
            }
            Rows(d.tutorials,"Manual Videos & YouTube Tutorials",t=>{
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
            },showCount:false);
            Text("Local videos are also discovered automatically. YouTube loads in a browser only when you choose to play it.");
        }
        void Visibility(Product d,string path,bool hidden)
        {
            if (!Button(hidden?"Show":"Hide","Change visibility without deleting this file.",63)) return;
            if (hidden) d.hidden.RemoveAll(x=>CI.Equals(editingPart.Rel(x),path));
            else d.hidden.Add(path);
            Changed(); GUIUtility.ExitGUI();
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
            if (Fold("listingPaths","Locations & Documents"))
            {
            Text(editingPart.Folder);
            Paths(edit.locations,true);

            Heading("Documentation");
            Paths(edit.documents,false);
            }
            if (edit.selection.Count==0 && editingPart.packages.Count>1)
                Text("Select one or more packages to split into a separate product. Files stay in this folder.");
            if (split.Count>0)
            {
                Field("New product name",ref splitName,"Separate listing in this folder. The current product keeps the remaining packages.");
                using (new EditorGUI.DisabledScope(split.Count>=editingPart.packages.Count || string.IsNullOrWhiteSpace(splitName)))
                    if (Button("Split "+split.Count+" into a new listing…")) SplitListing();
            }
            foreach (var old in edit.inventory.Where(v=>!editingPart.Hidden(v.path,filter.ShowAdult) && !editingPart.packages.Any(p=>CI.Equals(v.path,p.info.path))).ToArray())
            {
                Text("Missing  ·  "+old.path);
                if (Button("Forget missing inventory entry")) { edit.inventory.Remove(old); Changed(); GUIUtility.ExitGUI(); }
            }
            if (page.HasRestricted && !filter.ShowAdult) Text("Set NSFW to neutral or positive under Content Warnings to manage hidden packages.");
            foreach (var v in edit.packages.Where(p=>!editingPart.Hidden(p.path,filter.ShowAdult)).ToArray())
            {
                bool open;
                using (new EditorGUILayout.HorizontalScope())
                {
                    open=Fold("editpkg"+v.path,(v.nsfw?"NSFW   ·   ":"")+Path.GetFileName(v.path));
                    if (edit.selection.Count==0 && editingPart.packages.Count>1 && editingPart.packages.Any(p=>CI.Equals(p.info.path,v.path)) &&
                        Button(split.Contains(v.path)?"Selected":"Split…","Select or deselect this package for a new listing.",76))
                    {
                        if (!split.Add(v.path)) split.Remove(v.path);
                        if (split.Count==1) splitName=Path.GetFileNameWithoutExtension(split.First()).Replace('_',' ');
                        GUIUtility.ExitGUI();
                    }
                }
                if (!open) continue;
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
                v.omitFromExport=EditorGUILayout.ToggleLeft(Tip("Omit from database export","Exclude this package’s hash and its store links from contribution files. Does not disable local matching."),v.omitFromExport);
                v.nsfw=EditorGUILayout.ToggleLeft(Tip("NSFW package","Hide this file until NSFW products are enabled. Takes effect on Save."),v.nsfw);
                Field("Version",ref v.version); Field("Variant",ref v.variant);
                DateField("Release date",ref v.date); Field("Avatar",ref v.avatar);
                // Show the preferred label, but keep the original value until the user changes it.
                var map=catalog.tagMap;
                var platforms=new[]{""}.Concat(Filter.Targets).Append("Cross-platform").Append(map.Key(v.platform)).Distinct(CI).ToList();
                int current=platforms.FindIndex(t=>CI.Equals(t,map.Key(v.platform)));
                int picked=EditorGUILayout.Popup("Platform",current,platforms.Select(t=>map.Display(t).Replace("/","∕")).ToArray());
                if (picked!=current) v.platform=platforms[picked];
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
            Heading("Automatic Grouping");
            edit.keepSeparate=EditorGUILayout.ToggleLeft(Tip("Keep this product separate","Disable automatic matching for this record. Explicit manual merges still apply."),edit.keepSeparate);
            Field("Matching title",ref edit.matchName,"Optional shared title for variants. Leave blank to match the product name and main creator exactly.");
            if (page.automatic.Count>0)
            {
                Text("Matched by title and main creator or by identical or linked package versions. To detach another location, open Information, edit that location and select Keep this product separate.");
                foreach (var part in page.parts.Where(p=>page.automatic.Contains(p.data.id))) Text(part.data.name+"  ·  "+part.Folder);
            }
            if (editingPart!=page.main) { Text("Manage the group from its primary product."); return; }
            Heading("Merge Listings");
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
            if (Button("+  Choose listing to merge…","Search independent listings by product name or creator."))
            {
                var current=edit;
                var picker=CreateInstance<ProductPicker>();
                picker.Init(catalog.items.Where(i=>i!=page && filter.Allowed(i) && !i.main.unavailable && i.parts.Count==1 &&
                    !current.merged.Contains(i.Data.id)),id=>{
                        if (current!=edit) return;
                        current.merged.AddIfMissing(id); SyncDirty(); Repaint();
                    });
            }
        }
        void SplitListing()
        {
            if (!EditorUtility.DisplayDialog(Title,"Save edits and split the selected packages into “"+splitName.Trim()+
                "”? Package settings and credits follow them. Store references, purchases and media stay with the original.","Save and split","Cancel")) return;
            if (split.Any(path=>!edit.inventory.Any(v=>CI.Equals(path,v.path)) || !editingPart.packages.Any(p=>CI.Equals(path,p.info.path) && p.Current())))
            { Info("A package changed. Refresh before splitting."); return; }
            if (!PrepareLinks(edit) || !SaveWithImages()) return;
            ClearDownloads();
            var child=ListingTools.Split(edit,split,splitName.Trim(),editingPart.Category);
            if (!TrySave(child)) return;
            edit.packages.RemoveAll(p=>split.Contains(p.path));
            edit.inventory.RemoveAll(p=>split.Contains(p.path));
            if (split.Contains(edit.preferred)) edit.preferred="";
            if (!TrySave(edit)) { Info("The new listing was saved. Refresh to reconcile the original record."); return; }
            editingPart.data=edit; selectedId=child.id; EndEdit(); Refresh(); GUIUtility.ExitGUI();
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
