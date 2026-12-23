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
            {
                const string help="Stored in readable form in the local .assetinfo file. Keep it private. Reveal shows the full key.";
                var label=Tip("Key",help);
                key.value=Hint(show ? EditorGUILayout.TextField(label,key.value) : EditorGUILayout.PasswordField(label,key.value),
                    EditorGUIUtility.labelWidth,"Paste a license key…",help);
            }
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
            edit.removedImages.RemoveAll(x=>CI.Equals(x,item.name));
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
            var local=draft.ImageReferences().Concat(page.gallery.Select(owner.Rel)).Concat(draft.hidden).Concat(draft.removedImages)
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
                        string first=order.FirstOrDefault(p=>!draft.hidden.Contains(p,CI) && !draft.removedImages.Contains(p,CI));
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
            var gallery=new GalleryDraft(editingPart,d,page);
            var paths=gallery.images;
            Heading(gallery.Heading);
            if (Button("Fetch missing media from metadata...","Check the direct product pages in References and add new image previews to this draft.")) RefreshStores(true);
            using (new EditorGUILayout.HorizontalScope())
            {
                Field("Image URL",ref imageAddress,"Direct public image address. Save keeps the image locally without the URL.");
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(imageAddress)))
                    if (Button("Add from URL","Download and preview a local copy. Up to 16 MB.",104)) { GUI.FocusControl(null); FetchImage(); }
            }
            if (Button("Add Image from Files..."))
            {
                var file=EditorUtility.OpenFilePanelWithFilters("Image",editingPart.Folder,new[]{"Images","jpg,jpeg,png,webp,gif,bmp,tiff"});
                if (file!="" && !Images.Icon(file)) { var added=editingPart.Rel(Full(file)); d.removedImages.RemoveAll(x=>CI.Equals(x,added)); d.images.AddIfMissing(added); Changed(); }
            }
            if (gallery.Count==0)
                Text(page.Placeholder(catalog)!=null
                    ? "The card uses a grayscale preview from its avatar base. Add an image to give this product its own cover."
                    : "No images or videos yet. Add an image or add a tutorial below.");
            if (paths.Count>0)
            {
                using var zoomRow=new EditorGUILayout.HorizontalScope();
                GUILayout.Label(Tr("Preview size"),W(90));
                mediaSize=GUILayout.HorizontalSlider(mediaSize,52,192,GUILayout.MaxWidth(210));
                Hover("Resize the media previews in this editor without changing the source images.");
            }
            var primary=d.Covers().Select(editingPart.Rel).Where(p=>gallery.shown.Contains(p,CI)).Distinct(CI).ToList();
            if (primary.Count==0 && gallery.Primary(editingPart,d) is string fallback) primary.Add(fallback);
            if (primary.Count>0)
            {
                Heading(primary.Count==1?"Primary image":"Primary images");
                foreach (var path in primary) MediaImage(path,false,null,paths);
            }
            foreach (bool hidden in new[]{false,true})
            {
                var group=(hidden?gallery.hidden:gallery.shown).Where(p=>!primary.Contains(p,CI)).ToList();
                SectionDivider();
                bool expanded;
                using (new EditorGUILayout.HorizontalScope())
                {
                    expanded=Fold("mediaGroup"+hidden,(hidden?"Hidden":"Shown")+"   ·   "+group.Count,true,true);
                    using var disabled=new EditorGUI.DisabledScope((hidden?gallery.hidden:gallery.shown).Count==0);
                    if (GUILayout.Button(Tip(hidden?"Show all":"Hide all",hidden?"Restore all images and videos.":"Hide all images and videos, including the primary image."),W(85),H(24)))
                    {
                        if (hidden) d.hidden.Clear();
                        else d.hidden=gallery.hidden.Concat(gallery.shown).Distinct(CI).ToList();
                        Changed(); GUIUtility.ExitGUI();
                    }
                }
                if (!expanded) continue;
                var sortable=group.Where(p=>paths.Contains(p,CI)).ToList();
                foreach (string path in group)
                {
                    if (sortable.Contains(path,CI)) MediaImage(path,hidden,sortable,paths);
                    else
                    {
                        using var videoRow=new EditorGUILayout.HorizontalScope();
                        Text("Video   ·   "+path);
                        Visibility(d,path,hidden);
                    }
                }
            }
            Rows(d.tutorials,"Videos & Tutorials",t=>{
                Field("Title",ref t.title,"Name shown for this tutorial in the gallery.","Tutorial title");
                Field("Video",ref t.url,"YouTube, direct HTTPS video URL (MP4, WebM, AV1, etc.) or local file. Playback depends on installed codecs.");
                if (Button("Choose video…"))
                {
                    var file=EditorUtility.OpenFilePanelWithFilters("Video",editingPart.Folder,new[]{"Videos","mp4,m4v,mov,mkv,webm,avi,wmv,ogv,mpg,mpeg,av1,m2ts,ogm"});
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
            SectionDivider();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Tip("3D Model Preview","Relative path to an OBJ or FBX file, or a model inside an inspected package."),SectionTitle,W(139),H(22));
                d.model=ryToolbox.Hint(EditorGUILayout.TextField(d.model??"",GUILayout.MinWidth(30),H(21)),0,"Models/Avatar.fbx","Choose a local OBJ or FBX file or enter its path relative to the product folder.");
                if (GUILayout.Button(Tip("Choose model file...","Select a local OBJ or FBX model."),W(132),H(21)))
                {
                    var file=EditorUtility.OpenFilePanelWithFilters("Choose model file",editingPart.Folder,new[]{"Models","obj,fbx"});
                    if (file!="") { GUI.FocusControl(null); d.model=editingPart.Rel(Full(file)); Changed(); }
                }
            }
        }
        [SerializeField] float mediaSize=82;
        const string RemoveUntil="Rycia.Toolbox.MediaRemoveUntil";
        bool ConfirmRemove(string path)
        {
            if (long.TryParse(SessionState.GetString(RemoveUntil,""),out var until) && DateTime.UtcNow.Ticks<until) return true;
            int choice=EditorUtility.DisplayDialogComplex("Remove image?",
                "Remove "+Path.GetFileName(path)+" from the gallery? Existing files stay on disk. Save to apply.",
                "Yes","No","Don't ask again for the next 10 minutes");
            if (choice==2) SessionState.SetString(RemoveUntil,DateTime.UtcNow.AddMinutes(10).Ticks.ToString());
            return choice==0 || choice==2;
        }
        ImageCrop cropDraft;
        void ApplyCropDraft()
        {
            if (cropDraft==null) return;
            edit.crops.RemoveAll(v=>CI.Equals(v.path,cropDraft.path));
            edit.crops.Add(cropDraft);
            cropDraft=null;
        }
        void CropPanel(string path,Texture2D pending)
        {
            var c=cropDraft;
            using var box=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            var rect=GUILayoutUtility.GetRect(100,10000,220,220,GUILayout.ExpandWidth(true));
            rect.x+=Mathf.Max(0,(rect.width-330)/2);
            rect.width=Mathf.Min(330,rect.width);
            var e=Event.current;
            int id=GUIUtility.GetControlID(FocusType.Passive);
            EditorGUIUtility.AddCursorRect(rect,MouseCursor.Pan);
            if (e.type==EventType.MouseDown && e.button==0 && rect.Contains(e.mousePosition))
            { GUIUtility.hotControl=id; e.Use(); }
            if (GUIUtility.hotControl==id)
            {
                if (e.type==EventType.MouseDrag)
                {
                    c.x=Mathf.Clamp(c.x-2*e.delta.x/rect.width,-1,1);
                    c.y=Mathf.Clamp(c.y-2*e.delta.y/rect.height,-1,1);
                    Repaint(); e.Use();
                }
                if (e.rawType==EventType.MouseUp) { GUIUtility.hotControl=0; e.Use(); }
            }
            Picture(page,rect,editingPart.Resolve(path),768,previewCrop:c,pending:pending);
            c.zoom=EditorGUILayout.Slider(Tip("Zoom","Enlarge the image inside the thumbnail crop. The original file stays unchanged."),c.zoom,1,10);
            c.x=EditorGUILayout.Slider(Tip("Horizontal","Adjust the horizontal crop position."),c.x,-1,1);
            c.y=EditorGUILayout.Slider(Tip("Vertical","Adjust the vertical crop position."),c.y,-1,1);
            using var buttons=new EditorGUILayout.HorizontalScope();
            bool apply=Button("Apply","Use this framing after saving the product. The source image stays intact.");
            bool reset=Button("Reset","Remove framing and restore the default preview.");
            if (Button("Cancel") || apply || reset)
            {
                if (apply || reset)
                {
                    edit.crops.RemoveAll(v=>CI.Equals(v.path,path));
                    if (apply) ApplyCropDraft();
                    Changed();
                }
                cropDraft=null; GUIUtility.ExitGUI();
            }
        }

        void MediaImage(string path,bool hidden,List<string> group,List<string> paths)
        {
            var d=edit;
            var crop=d.crops.FirstOrDefault(v=>CI.Equals(v.path,path));
            pendingPreviews.TryGetValue(path,out var preview);
            bool editingCrop=CI.Equals(cropDraft?.path,path);
            if (editingCrop) CropPanel(path,preview);
            using var panel=new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
            var e=Event.current;
            float size=Mathf.Clamp(mediaSize,36,Mathf.Max(36,(position.width-280)/(crop==null?1:2)));
            string key="Rycia.Toolbox.Media."+d.id;
            void Move(string from,string target,bool after)
            {
                d.images=GalleryDraft.Move(paths,from,target,after);
                Changed(); GUIUtility.ExitGUI();
            }
            if (group!=null)
            {
                var grip=GUILayoutUtility.GetRect(21,size,W(21),H(size));
                GUI.Label(grip,Tip("≡","Drag to reorder within this section"),EditorStyles.centeredGreyMiniLabel);
                EditorGUIUtility.AddCursorRect(grip,MouseCursor.Pan);
                if (e.type==EventType.MouseDown && e.button==0 && grip.Contains(e.mousePosition))
                {
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.SetGenericData(key,path);
                    DragAndDrop.StartDrag(Path.GetFileName(path)); e.Use();
                }
                if (DragAndDrop.GetGenericData(key) is string from && group.Contains(from) && from!=path && panel.rect.Contains(e.mousePosition))
                {
                    bool below=e.mousePosition.y>panel.rect.center.y;
                    if (e.type==EventType.Repaint)
                        EditorGUI.DrawRect(new Rect(panel.rect.x,below?panel.rect.yMax-2:panel.rect.y,panel.rect.width,2),new Color(.25f,.65f,1));
                    if (e.type==EventType.DragUpdated || e.type==EventType.DragPerform)
                    {
                        DragAndDrop.visualMode=DragAndDropVisualMode.Move;
                        if (e.type==EventType.DragPerform) { DragAndDrop.AcceptDrag(); e.Use(); Move(from,path,below); }
                        else { e.Use(); Repaint(); }
                    }
                }
            }
            void Sample(bool cropped)
            {
                var rect=GUILayoutUtility.GetRect(size,size,W(size),H(size));
                if (Event.current.type==EventType.Repaint && cropped==(crop?.enabled??false))
                {
                    var blue=new Color(.23f,.61f,1f);
                    EditorGUI.DrawRect(new Rect(rect.x,rect.y,size,2),blue);
                    EditorGUI.DrawRect(new Rect(rect.x,rect.yMax-2,size,2),blue);
                    EditorGUI.DrawRect(new Rect(rect.x,rect.y,2,size),blue);
                    EditorGUI.DrawRect(new Rect(rect.xMax-2,rect.y,2,size),blue);
                }
                var inside=new Rect(rect.x+2,rect.y+2,size-4,size-4);
                // Avoid continuously evicting visible previews in large galleries.
                if (Event.current.type==EventType.Repaint && (inside.yMax<scroll.y || inside.yMin>scroll.y+position.height)) return;
                if (preview!=null) ExpandImage(inside,path,pendingImages[path]);
                Picture(page,inside,editingPart.Resolve(path),Mathf.CeilToInt(size*EditorGUIUtility.pixelsPerPoint*2),
                    fit:!cropped,previewCrop:cropped?crop:null,original:!cropped,pending:preview);
            }
            Sample(false);
            if (crop!=null) Sample(true);
            using var controls=new EditorGUILayout.VerticalScope();
            GUILayout.Label(Tip(Path.GetFileName(path),path),EditorStyles.miniLabel,GUILayout.MinWidth(20));
            using (new EditorGUILayout.HorizontalScope())
            {
                Visibility(d,path,hidden);
                if (group==null && d.Covers().Count()>1 && Button("Unpin","Keep in gallery but stop rotating this cover.",70))
                {
                    d.covers.RemoveAll(v=>CI.Equals(editingPart.Rel(v),path));
                    if (CI.Equals(editingPart.Rel(d.thumbnail),path)) d.thumbnail=d.covers.FirstOrDefault()??"";
                    Changed(); GUIUtility.ExitGUI();
                }
                if (group!=null && Button("Make Primary","Show this image first and use it for the card and folder icon on Save.",100))
                {
                    if (d.thumbnail!="") d.covers.AddIfMissing(d.thumbnail);
                    d.covers.AddIfMissing(path);
                    d.thumbnail=path; d.hidden.RemoveAll(x=>CI.Equals(editingPart.Rel(x),path)); primarySelected=true;
                    Changed(); GUIUtility.ExitGUI();
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (Button("Crop","Drag or adjust the preview without changing the file.",66))
                {
                    if (!editingCrop) ApplyCropDraft();
                    else { cropDraft=null; GUIUtility.ExitGUI(); }
                    cropDraft=new ImageCrop {path=path,x=crop?.x??0,y=crop?.y??0,zoom=crop?.zoom??1};
                    GUIUtility.ExitGUI();
                }
                GUILayout.FlexibleSpace();
                if (group!=null)
                {
                    int index=group.IndexOf(path);
                    using (new EditorGUI.DisabledScope(index==0))
                        if (Button("↑","Move earlier",25)) Move(path,group[index-1],false);
                    using (new EditorGUI.DisabledScope(index==group.Count-1))
                        if (Button("↓","Move later",25)) Move(path,group[index+1],true);
                }
                if (Button("Remove","Detach this image without deleting local files.",72) && ConfirmRemove(path))
                {
                    if (pendingImages.Remove(path))
                    { if (preview!=null) DestroyImmediate(preview); pendingPreviews.Remove(path); }
                    else d.removedImages.AddIfMissing(path);
                    d.images.RemoveAll(x=>CI.Equals(editingPart.Rel(x),path));
                    d.hidden.RemoveAll(x=>CI.Equals(editingPart.Rel(x),path));
                    d.crops.RemoveAll(v=>CI.Equals(v.path,path));
                    d.covers.RemoveAll(v=>CI.Equals(editingPart.Rel(v),path));
                    if (CI.Equals(cropDraft?.path,path)) cropDraft=null;
                    if (CI.Equals(editingPart.Rel(d.thumbnail),path)) d.thumbnail=d.covers.FirstOrDefault()??"";
                    Changed(); GUIUtility.ExitGUI();
                }
            }
            if (crop!=null && Button(crop.enabled?"Switch to Uncropped":"Switch to Cropped"))
            { crop.enabled=!crop.enabled; Changed(); GUIUtility.ExitGUI(); }
        }
        string pressedMedia, lastMedia;
        double lastMediaTime;
        void Visibility(Product d,string path,bool hidden)
        {
            var e=Event.current;
            var rect=GUILayoutUtility.GetRect(0,10000,22,22,GUILayout.ExpandWidth(true));
            string key=(hidden?"show:":"hide:")+path;
            if (e.type==EventType.MouseDown && e.button==0 && rect.Contains(e.mousePosition)) pressedMedia=key;
            if (!GUI.Button(rect,Tip(hidden?"Show":"Hide","Change visibility without deleting this file."))) return;
            if (pressedMedia!=key) return;
            pressedMedia=null;
            double now=EditorApplication.timeSinceStartup;
            if (CI.Equals(path,lastMedia) && now-lastMediaTime<.32) return;
            lastMedia=path; lastMediaTime=now;
            GalleryDraft.SetHidden(editingPart,d,path,!hidden);
            DropFocus(); Changed(); Repaint(); GUIUtility.ExitGUI();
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
                int picked=EditorGUILayout.Popup("Platform",current,platforms.Select(t=>ProductLayout.OptionLabel(map.Display(t),Tr("Unknown"))).ToArray());
                Hover("Target platform for this package. Unknown leaves the platform tag unset.");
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
            Field("Matching title",ref edit.matchName,"Additional title for matching variants by main creator. The product title still matches automatically.");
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
            if (Button("+  Choose listing to merge…","Search by title or creator. Choosing a group includes all its locations."))
            {
                var current=edit;
                var picker=CreateInstance<ProductPicker>();
                picker.Init(catalog.MergeChoices(current,filter),id=>{
                        if (current!=edit) return;
                        catalog.MergeInto(current,id,filter); SyncDirty(); Repaint();
                    },merging:true);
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
