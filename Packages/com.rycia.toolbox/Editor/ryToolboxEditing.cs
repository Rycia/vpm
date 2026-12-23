using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    public sealed partial class ryToolbox
    {
        string splitName="";
        readonly HashSet<Key> revealed=new();
        readonly HashSet<string> split=new(CI);
        int editTab;
        internal static void Hover(string help)
        {
            if (Event.current.type!=EventType.Repaint) return;
            var rect=GUILayoutUtility.GetLastRect();
            if (rect.Contains(Event.current.mousePosition))
                GUI.Label(rect,new GUIContent("",help),GUIStyle.none);
        }

        internal static string Hint(string value,float offset,string example,string help)
        {
            if (Event.current.type==EventType.Repaint && string.IsNullOrEmpty(value))
            {
                var rect=GUILayoutUtility.GetLastRect();
                rect.xMin+=offset+5;
                rect.xMax-=offset==15?16:3; // Leave room for the search field’s clear button.
                rect.height=EditorGUIUtility.singleLineHeight;
                if (rect.width>12) GUI.Label(rect,example,new GUIStyle(EditorStyles.centeredGreyMiniLabel)
                    {alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip});
            }
            Hover(help);
            return value;
        }
        static void Field(string label,ref string value,string help="",string example="")
        {
            help=First(help,Help(label));
            value=Hint(EditorGUILayout.TextField(Tip(label,help),value??""),EditorGUIUtility.labelWidth,
                First(example,ProductLayout.Example(label)),help);
        }
        static void Area(string label,ref string value)
        {
            string help=Help(label);
            GUILayout.Label(Tip(label,help),EditorStyles.miniBoldLabel);
            value=Hint(EditorGUILayout.TextArea(value??"",EditorStyles.textArea,GUILayout.MinHeight(50)),0,ProductLayout.Example(label),help);
        }
        static void Pick(string label,ref string value,IEnumerable<string> items,string inherited=null)
        {
            using var row=new EditorGUILayout.HorizontalScope();
            EditorGUILayout.PrefixLabel(Tip(label,Help(label)));
            if (label=="Category" || label=="Default category") value=Category(value);
            // The blank key means follow the folder or leave a permission unspecified.
            string emptyLabel=inherited==null ? Tr("Unknown") : Tr(Caption(inherited)).Replace("&","＆")+" (Default)";
            value=ChoiceWithLabel(value,items,emptyLabel,GUILayout.ExpandWidth(true));
            Hover(Help(label));
        }
        static void DateField(string label,ref string value) => Field(label,ref value,Help(label)+" Use YYYY-MM-DD or leave empty if unknown.");
        string baseline;
        string Snapshot()=>Store.Json((Record)edit??preferences);
        void SyncDirty()
        {
            if (!Editing) return;
            if (cropDraft!=null || !string.IsNullOrWhiteSpace(creatorInput) || !string.IsNullOrWhiteSpace(categoryEntry) || !string.IsNullOrWhiteSpace(tagEntry) ||
                pendingImages.Count>0 || (manualLink!=null && !string.IsNullOrWhiteSpace(manualValue)) ||
                !string.IsNullOrWhiteSpace(jinxxyInput+gumroadInput+itchInput+patreonInput+translationEmail) ||
                (edit?.purchases.Any(p=>p.attachments.Any(a=>a.pending!=""))??false) || Snapshot()!=baseline)
                Changed();
            else hasUnsavedChanges=dirty=false;
        }
        void Changed()
        {
            dirty=true;
            hasUnsavedChanges=true;
            saveChangesMessage="Save changes to Rycia's Toolbox?";
        }
        public override void SaveChanges() { if (Commit()) base.SaveChanges(); }
        public override void DiscardChanges() { EndEdit(); base.DiscardChanges(); }
        bool Discard()
        {
            SyncDirty();
            if (dirty && !EditorUtility.DisplayDialog(Title,"Discard unsaved changes?","Discard","Keep editing")) return false;
            EndEdit(); return true;
        }
        static void DropFocus()
        {
            if (Event.current!=null) GUI.FocusControl(null);
            GUIUtility.keyboardControl=0;
            EditorGUIUtility.editingTextField=false;
        }
        void EndEdit()
        {
            DropFocus();
            creatorInput=manualSearch="";
            pressedMedia=lastMedia=null;
            hasUnsavedChanges=dirty=false;
            translationEmail=jinxxyInput=gumroadInput=itchInput=patreonInput=manualValue=imageAddress="";
            ClearDownloads();
            expandedEntries.Clear(); baseline=null;
            openLinks.Clear(); folds.Remove("previewTextsource"); folds.Remove("previewTextlocal"); markdownCache.Clear();
            manualLink=null; fetchReports.Clear(); reading.Clear();
            openAliases.Clear();
            cropDraft=null;
            categoryEntry=tagEntry=focusDefinition="";
            preferences=null; edit=null; editingPart=null;
            revealed.Clear(); split.Clear(); scroll=Vector2.zero;
            documents.Clear();
        }
        void SettingsPage()
        {
            if (Busy) return;
            ReadSettings(); if (blocked) return;
            expandedRoots.Clear(); preferences=Store.Copy(settings); baseline=Snapshot(); scroll=Vector2.zero;
            viewer.Dispose();
        }
        void Edit(Part part)
        {
            if (Busy || part.unavailable) return;
            // The card context menu can start editing without a product page open.
            var listing=VisibleProduct(part.data.id);
            if (listing==null) return;
            if (page!=listing) Navigate(listing);
            viewer.Dispose();
            DropFocus();
            reading.Clear(); primarySelected=false; editingPart=part; edit=Store.Copy(part.data);
            edit.category=Category(edit.category);
            foreach (var legacy in edit.SplitCreators().Skip(1))
                if (!edit.contributors.Any(c=>CI.Equals(c.name,legacy))) edit.contributors.Add(new Credit {name=legacy,role="Creator"});
            edit.creators=edit.MainCreator;
            foreach (var pkg in part.packages)
                if (!edit.packages.Any(v=>CI.Equals(v.path,pkg.info.path))) edit.packages.Add(Store.Parse<Variant>(Store.Json(pkg.info)));
            scroll=Vector2.zero; editTab=0; splitName=""; expandedEntries.Clear();
            foreach (var r in edit.relations)
                if (catalog.Find(r.id) is Listing found && !found.main.unavailable && found.parts.All(p=>!CI.Equals(p.data.id,r.id)))
                    r.id=found.Data.id;
            catalog.EditRelated(listing,edit);
            Titles.Unique(edit.relations); baseline=Snapshot();
            revealed.Clear();
        }
        bool PrepareLinks(Product draft)
        {
            if (manualLink!=null && draft.links.Contains(manualLink) && !string.IsNullOrWhiteSpace(manualValue))
            { openLinks.Add(manualLink); Info("In References, choose Add to draft or Discard entry for the source text before saving."); return false; }
            draft.links.RemoveAll(l=>string.IsNullOrWhiteSpace(l.url) && string.IsNullOrWhiteSpace(l.platform) && string.IsNullOrWhiteSpace(l.jinxxyId));
            foreach (var link in draft.links) StoreLink.Normalize(link);
            return true;
        }
        bool Commit(bool stayOpen=false)
        {
            if (preferences!=null)
            {
                AddDefinitions(ref preferences.categories,ref categoryEntry,false);
                AddDefinitions(ref preferences.tags,ref tagEntry,true);
                var tagMap=new TagMap(preferences.tagAliases);
                if (tagMap.error!="") { Info(tagMap.error); return false; }
                try
                {
                    var seen=new HashSet<string>(CI);
                    foreach (var root in preferences.roots)
                    {
                        if (!Local(root.path)) throw new InvalidDataException();
                        root.path=Full(root.path);
                        if (!seen.Add(root.path) || root.path.Length<4 || (root.enabled && Directory.Exists(root.path) && !Scanner.Allowed(root.path)))
                            throw new InvalidDataException();
                    }
                    preferences.Validate();
                }
                catch { Info("Choose distinct absolute local folders outside Unity projects. Drive roots and junctions are excluded."); return false; }
                if (!SaveCredentials(preferences) || !TrySave(preferences)) return false;
                if (settings.translateDescriptions!=preferences.translateDescriptions || settings.translationEmailProtected!=preferences.translationEmailProtected)
                    ResetTranslations();
                settings=preferences;
                EndEdit(); Refresh(); return true;
            }
            if (edit==null) return true;
            ApplyCropDraft();
            AddCreators(creatorInput);
            creatorInput="";
            if ((edit.sortTitle??"").Trim()==(edit.name??"").Trim()) edit.sortTitle="";
            edit.relations.RemoveAll(r=>r.id=="");
            Titles.Unique(edit.relations);
            if (!PrepareLinks(edit)) return false;
            if (edit.tutorials.Any(t=>!Media.Video(t.url) && !Media.Linked(t.url)))
            { Info("Enter a direct HTTPS video link, a YouTube URL or a local video file for each tutorial."); return false; }
            if (string.IsNullOrWhiteSpace(edit.name)) { Info("Enter a product name."); return false; }
            edit.contributors.RemoveAll(c=>string.IsNullOrWhiteSpace(c.name));
            catalog.SaveRelated(page,edit);
            if (!SaveWithImages()) return false;
            // Leave controls bound to the same draft so expanded rows and scroll position survive.
            // The catalog must own a separate snapshot or Cancel would leak later edits.
            editingPart.data=stayOpen?Store.Copy(edit):edit;
            foreach (var path in pendingImages.Keys.Where(Motion.Candidate)) editingPart.moving.Add(editingPart.Resolve(path));
            foreach (var pkg in editingPart.packages)
                pkg.info=editingPart.data.packages.FirstOrDefault(v=>CI.Equals(v.path,pkg.info.path)) ?? pkg.info;
            if (edit.merged.Contains(selectedId)) selectedId=edit.id;
            editingPart.missingPackages=edit.inventory.Any(v=>!editingPart.packages.Any(p=>CI.Equals(p.info.path,v.path)));
            photo=mediaStart=0;
            if (stayOpen)
            {
                ClearDownloads();
                primarySelected=false;
                DropFocus();
                Rebuild();
                var current=catalog.Find(edit.id);
                if (current==null || current.warnings.Any(t=>filter.WarningState(t)<0)) EndEdit();
                else
                {
                    page=current; selectedId=edit.id;
                    baseline=Snapshot(); hasUnsavedChanges=dirty=false;
                }
            }
            else { EndEdit(); Rebuild(); }
            Info("Product saved.");
            return true;
        }
        double nextUsage=-1;
        bool usageEmail;
        string translationUsage;
        void SettingsGUI()
        {
            var s=preferences;
            int language=Math.Max(0,Array.IndexOf(ToolboxLanguage.Codes,s.language));
            s.language=ToolboxLanguage.Codes[EditorGUILayout.Popup(Tip("Language","Choose the Toolbox language. Auto follows your system language."),language,ToolboxLanguage.Names.Select(n=>new GUIContent(n)).ToArray())];
            Heading("Description Translation");
            s.translateDescriptions=EditorGUILayout.ToggleLeft(Tip("Automatically translate descriptions with MyMemory","Send descriptions needing translation to MyMemory. Results are cached locally. Leave off to keep descriptions offline."),s.translateDescriptions);
            Text("Opening a description sends its text to MyMemory in segments. Translations are cached on this PC. No account or billing required.");
            Text("5,000 characters per day anonymously or 50,000 with a valid contact email. MyMemory receives that address with each request. Saved addresses are encrypted for this Windows account.");
            Credential("Optional email",ref translationEmail,ref s.translationEmailProtected);
            if (EditorApplication.timeSinceStartup>=nextUsage || usageEmail!=(s.translationEmailProtected!=""))
            {
                usageEmail=s.translationEmailProtected!="";
                translationUsage=MyMemory.UsageLabel(usageEmail);
                nextUsage=EditorApplication.timeSinceStartup+2;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(translationUsage,EditorStyles.miniLabel);
                if (Button("Usage limits","Open MyMemory's free usage policy.",105)) Application.OpenURL("https://mymemory.translated.net/doc/usagelimits.php");
            }
            Heading("Shared Library");
            Text(Store.Config);
            BatchSettings();
            StoreSettings(s);
            AliasRules(s,false);
            AliasRules(s,true);
            LibraryPaths(s);
            Heading("Categories & Tags");
            Text("Press Enter or type a comma to add an entry. Click × to remove it. Custom tags use lowercase letters, numbers and spaces.");
            DefinitionField("Custom categories",ref s.categories,ref categoryEntry,false);
            DefinitionField("Custom tags",ref s.tags,ref tagEntry,true);
            Heading("Browsing & Scanning");
            s.blurAdult=EditorGUILayout.ToggleLeft(Tip("Blur NSFW thumbnails until hovered","Applies after age confirmation, including related cards. Does not enable NSFW content."),s.blurAdult);
            s.blurWarnings=EditorGUILayout.ToggleLeft(Tip("Blur other content warnings until hovered","Blur Epileptic, Suggestive, Horror and Violent thumbnails. Applies independently of the NSFW setting."),s.blurWarnings);
            s.lookupPackageLinks=EditorGUILayout.ToggleLeft(Tip("Find product links automatically","Check short hash prefixes locally. GitHub Pages sees the full SHA-256 in requests for possible matches. Store responses stay in memory."),s.lookupPackageLinks);
            using (new EditorGUI.DisabledScope(!s.lookupPackageLinks))
                s.fillAfterImport=EditorGUILayout.ToggleLeft(Tip("Fill blank fields after import","Contact matched stores after successful package imports. Uses your configured connections and preserves existing values."),s.fillAfterImport);
            s.refreshMinutes=EditorGUILayout.IntField(Tip("Refresh minutes","0 disables automatic refresh"),s.refreshMinutes);
            s.cardSize=EditorGUILayout.IntSlider(Tip("Card width","Preferred width in pixels. The grid adapts to available space."),s.cardSize,160,360);
            s.imageSize=EditorGUILayout.IntSlider(Tip("Thumbnail pixels","Resolution of generated card images. Larger thumbnails use more memory."),s.imageSize,96,512);
            s.capitalizeTitles=EditorGUILayout.ToggleLeft(Tip("Auto-Capitalize Titles","Uppercase word initials in displayed product titles. Original spelling stays in the record."),s.capitalizeTitles);
            s.ampersandTitles=EditorGUILayout.ToggleLeft(Tip("Auto Replace \"And\" with \"&\" In Titles","Display the word and as & without renaming folders or changing store matches."),s.ampersandTitles);
            s.list=EditorGUILayout.Toggle(Tip("List view","Open the browser in compact rows instead of a grid."),s.list);
            s.sidebarRight=EditorGUILayout.Popup(Tip("Sidebar position","Choose which edge holds the collapsible category and filter panel."),s.sidebarRight?1:0,new[]{"Left","Right"})==1;
            if (Fold("limits","Inspection & Preview Limits"))
            {
                var l=s.limits;
                l.archiveMB=EditorGUILayout.IntField(Tip("Archive MB","Maximum compressed package size in MB."),l.archiveMB);
                l.expandedMB=EditorGUILayout.IntField(Tip("Expanded MB","Maximum total unpacked data per package in MB."),l.expandedMB);
                l.fileMB=EditorGUILayout.IntField(Tip("Single file MB","Maximum size of a single archive entry or local media image in MB."),l.fileMB);
                l.entries=EditorGUILayout.IntField(Tip("Archive entries","Maximum number of archive records, including metadata."),l.entries);
                l.vertices=EditorGUILayout.IntField(Tip("Vertices","Maximum combined preview vertex count."),l.vertices);
                l.texture=EditorGUILayout.IntField(Tip("Texture edge","Maximum input image width or height in pixels."),l.texture);
                l.objects=EditorGUILayout.IntField(Tip("Mesh objects","Maximum meshes in one preview."),l.objects);
                l.memoryMB=EditorGUILayout.IntField(Tip("Preview memory MB","Estimated memory budget for preview processing in MB."),l.memoryMB);
                l.seconds=EditorGUILayout.IntField(Tip("Seconds per pass","Time budget per archive or geometry processing pass."),l.seconds);
            }
            if (scan.repair.Count>0)
            {
                Heading("Sidecars Requiring Attention");
                Text("Back up each file before correcting its JSON or duplicate id. Refresh to retry. The scanner leaves these files untouched.");
                foreach (var file in scan.repair.Take(40)) if (Button("Reveal  ·  "+Path.GetDirectoryName(file))) Reveal(file);
            }
            Maintenance();
        }
        void Clear(params string[] groups)
        {
            images.Dispose(); viewer.Dispose();
            try { Store.Clear(groups); Info("Generated cache cleared."); }
            catch { Warn("Some cache entries are in use or inaccessible."); }
        }
        readonly HashSet<object> expandedEntries=new();
        string SelectedName(string id)=>VisibleProduct(id)?.Display ??
            catalog.placeholders.FirstOrDefault(i=>filter.Allowed(i) && CI.Equals(i.Data.id,id))?.Display;
        string EntryName(object entry)=>entry switch {
            Relation r=>r.kind+"   ·   "+First(SelectedName(r.id),"Choose product…"),
            Dependency d=>(d.optional?"Optional":"Required")+"   ·   "+First(SelectedName(d.id),d.name,d.package,"New dependency")+"  "+d.range,
            _=>""
        };
        void Rows<T>(List<T> list,string title,Action<T> fields,bool showCount=true) where T:class,new()
        {
            GUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(showCount?title+"   "+list.Count:title,EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(Tip("+","Add to "+title),EditorStyles.toolbarButton,W(28)))
                { var entry=new T(); list.Add(entry); expandedEntries.Add(entry); Changed(); GUIUtility.ExitGUI(); }
            }
            foreach (var entry in list.ToArray())
            {
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                if (entry is Relation || entry is Dependency)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool was=expandedEntries.Contains(entry), changed=GUI.changed;
                        var bounds=GUILayoutUtility.GetRect(0,10000,21,21,GUILayout.ExpandWidth(true));
                        bool next=EditorGUI.Foldout(bounds,was,Tip(EntryName(entry),was?"Collapse this entry without losing changes.":"Expand this entry to review or edit its fields."),true);
                        GUI.changed=changed;
                        if (next!=was)
                        {
                            if (next) expandedEntries.Add(entry); else expandedEntries.Remove(entry);
                            GUI.FocusControl(null); GUIUtility.ExitGUI();
                        }
                        int i=list.IndexOf(entry);
                        void Move(int delta)
                        {
                            int to=i+delta;
                            using var state=new EditorGUI.DisabledScope(to<0 || to>=list.Count);
                            if (!Button(delta<0?"↑":"↓",delta<0?"Move earlier":"Move later",25)) return;
                            list.RemoveAt(i); list.Insert(to,entry); Changed(); GUIUtility.ExitGUI();
                        }
                        Move(-1); Move(1);
                        if (Button("−","Remove this entry",27)) { list.Remove(entry); expandedEntries.Remove(entry); Changed(); GUIUtility.ExitGUI(); }
                    }
                    if (expandedEntries.Contains(entry)) fields(entry);
                    continue;
                }
                using var line=new EditorGUILayout.HorizontalScope();
                using (new EditorGUILayout.VerticalScope()) fields(entry);
                if (Button("−","Remove from "+title,27)) { list.Remove(entry); Changed(); GUIUtility.ExitGUI(); }
            }
        }
        void EditTabs()
        {
            string[] sections={"Basic Information","Media","Purchases & Licensing","References","Files & Listings"};
            int next=GUILayout.SelectionGrid(editTab,sections.Select(Tr).ToArray(),position.width>=890?sections.Length:position.width>=485?3:2,EditorStyles.miniButton);
            if (next!=editTab)
            {
                editTab=next; scroll=Vector2.zero; revealed.Clear(); DropFocus(); GUIUtility.ExitGUI();
            }
        }
        void Pair(Action left,Action right)
        {
            if (position.width<740) { left(); right(); return; }
            float previous=EditorGUIUtility.labelWidth;
            try
            {
                EditorGUIUtility.labelWidth=112;
                using var row=new EditorGUILayout.HorizontalScope();
                using (new EditorGUILayout.VerticalScope(W((position.width-44)*.5f))) left();
                GUILayout.Space(8);
                using (new EditorGUILayout.VerticalScope()) right();
            }
            finally { EditorGUIUtility.labelWidth=previous; }
        }
        string manualSearch="",creatorInput="";
        void Chips(string[] labels,float extra,Action<int,Rect> draw)
        {
            if (labels.Length==0) { Text("No matches"); return; }
            var widths=labels.Select(t=>EditorStyles.miniButton.CalcSize(new GUIContent(t)).x+extra).ToArray();
            var cells=ProductLayout.Tags(widths,Mathf.Max(80,position.width-45),true,out _,false);
            float h=25*(cells.Last().line+1);
            var area=GUILayoutUtility.GetRect(0,10000,h,h,GUILayout.ExpandWidth(true));
            for (int i=0;i<cells.Count;i++)
            {
                var c=cells[i];
                draw(i,new Rect(area.x+c.x,area.y+25*c.line,c.width,22));
            }
        }
        void TagButtons(Product d,string[] choices,bool warnings)
        {
            var map=catalog.tagMap;
            var labels=choices.Select(t=>warnings?t:map.Display(t)).ToArray();
            var tags=Split(d.tags).ToList();
            Chips(labels,10,(i,r)=>{
                string tag=choices[i];
                bool Matches(string value)=>CI.Equals(warnings?value:map.Key(value),tag);
                bool active=tags.Any(Matches);
                if (GUI.Toggle(r,active,Tip(labels[i],warnings?Filter.WarningText(tag):"Add or remove "+labels[i]+" from this product’s manual tags."),EditorStyles.miniButton)==active) return;
                if (active) tags.RemoveAll(Matches); else tags.Add(tag);
                d.tags=string.Join(", ",tags); DropFocus(); Changed(); GUIUtility.ExitGUI();
            });
        }
        void AddCreators(string text)
        {
            foreach (var name in Split(text))
            {
                if (edit.Credits().Contains(name,CI)) continue;
                if (edit.MainCreator=="") edit.creators=name;
                else edit.contributors.Add(new Credit{name=name,role="Creator"});
            }
        }
        void CreatorEditor(Product d)
        {
            var e=Event.current;
            string key="Creators."+d.id;
            GUI.SetNextControlName(key);
            bool enter=e.type==EventType.KeyDown && e.keyCode==KeyCode.Return && GUI.GetNameOfFocusedControl()==key && Input.compositionString=="";
            if (enter) e.Use();
            creatorInput=Hint(EditorGUILayout.TextField(Tip("Creators","First credit is the main creator. Drag names to reorder."),creatorInput),
                EditorGUIUtility.labelWidth,"Add a creator with comma or Enter…","The first creator is used for grouping. Drag names to change their order.").Replace('，',',').Replace('、',',');
            int cut=enter?creatorInput.Length:creatorInput.LastIndexOf(',');
            if (cut>=0)
            {
                AddCreators(creatorInput.Substring(0,cut));
                creatorInput=enter?"":creatorInput.Substring(cut+1);
                DropFocus(); EditorGUI.FocusTextInControl(key); Changed(); GUIUtility.ExitGUI();
            }
            var names=d.Credits().ToList();
            if (names.Count==0) return;
            void SaveOrder()
            {
                var old=d.contributors;
                d.creators=names.FirstOrDefault()??"";
                d.contributors=names.Skip(1).Select(n=>old.FirstOrDefault(c=>CI.Equals(c.name,n))??new Credit{name=n,role="Creator"}).ToList();
                // A promoted contributor can still have a specific credit such as rigging.
                d.contributors.AddRange(old.Where(c=>CI.Equals(c.name,d.creators) && c.role!="" && c.role!="Creator"));
                DropFocus(); Changed(); GUIUtility.ExitGUI();
            }
            Chips(names.ToArray(),39,(i,r)=>{
                string name=names[i];
                var grip=new Rect(r.x,r.y,r.width-20,r.height);
                GUI.Box(grip,Tip("≡  "+name,i==0?"Main creator":"Drag onto another name to reorder"),EditorStyles.miniButtonLeft);
                if (GUI.Button(new Rect(grip.xMax,r.y,20,r.height),"×",EditorStyles.miniButtonRight))
                { names.RemoveAt(i); SaveOrder(); }
                EditorGUIUtility.AddCursorRect(grip,MouseCursor.Pan);
                if (!grip.Contains(e.mousePosition)) return;
                if (e.type==EventType.MouseDown && e.button==0)
                {
                    DragAndDrop.PrepareStartDrag(); DragAndDrop.SetGenericData(key,name);
                    DragAndDrop.StartDrag(name); e.Use();
                }
                if ((e.type==EventType.DragUpdated || e.type==EventType.DragPerform) &&
                    DragAndDrop.GetGenericData(key) is string from && names.Contains(from))
                {
                    DragAndDrop.visualMode=DragAndDropVisualMode.Move;
                    if (e.type==EventType.DragPerform)
                    { DragAndDrop.AcceptDrag(); e.Use(); names.Remove(from); names.Insert(i,from); SaveOrder(); }
                    else e.Use();
                }
            });
        }
        void EditGUI()
        {
            var d=edit;
            switch (editTab)
            {
                case 0:
                    Heading("Basic Information");
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUI.SetNextControlName("title."+d.id);
                        Field("Title",ref d.name);
                        if (Button("Reset","Restore the title from the source folder or file name.",60))
                        { DropFocus(); d.name=Scanner.ResetTitle(editingPart); Changed(); GUIUtility.ExitGUI(); }
                    }
                    Field("Sort Title",ref d.sortTitle,"Leave blank for automatic sorting. Leading dates, A and The move to the end.");
                    CreatorEditor(d);
                    Pair(()=>Pick("Category",ref d.category,new[]{""}.Concat(settings.Categories),editingPart.DefaultCategory),
                         ()=>Pick("Compatibility",ref d.compatibility,new[]{""}.Concat(Filter.Compatibility),editingPart.DefaultCompatibility));
                    Pair(()=>Field("Version",ref d.version),()=>d.favorite=EditorGUILayout.Toggle(Tip("Favorite","Show this product in Favorites across projects."),d.favorite));
                    d.hideListing=EditorGUILayout.Toggle(Tip("Hidden","Exclude this listing by default. Reveal it with Visibility → Hidden."),d.hideListing);
                    EditDescription(ref d.description,"local");
                    Heading("Tags");
                    Field("Manual tags",ref d.tags,"Separate tags with commas. Settings → Tag Aliases groups equivalent names without changing these spellings.");
                    Field("Suppress tags",ref d.suppressed,"Hide inherited or detected tags, e.g. AudioLink, PC");
                    Heading(Filter.Content);
                    TagButtons(d,Filter.Warnings,true);
                    Heading("Choose Manual Tags");
                    manualSearch=Hint(EditorGUILayout.TextField(manualSearch,EditorStyles.toolbarSearchField),15,"Find manual tags…","Narrow the available tags without changing the current selection.");
                    var map=catalog.tagMap;
                    var available=Filter.Groups(settings,map).Where(g=>g.Key is "Custom" or "Events" or "Features" or "Platforms" or "Rendering" or "Library")
                        .SelectMany(g=>g.Value).Where(t=>t!=Filter.StoreLinks && !Filter.Warnings.Contains(t,CI))
                        .Distinct(CI).Where(t=>map.Display(t).IndexOf(manualSearch,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                    TagButtons(d,available,false);
                    Heading("Release Dates");
                    {
                        Pair(()=>DateField("Released",ref d.release),()=>DateField("Updated",ref d.updated));
                        DateField("Added",ref d.added);
                    }
                    Heading("Performance");
                    {
                        if (First(d.category,editingPart.category)=="Avatars")
                        {
                            Pick(catalog.tagMap.Display("PC")+" rank",ref d.rankPC,Filter.Ranks);
                            Pick(catalog.tagMap.Display("Android")+" rank",ref d.rankAndroid,Filter.Ranks);
                            Pick(catalog.tagMap.Display("iOS")+" rank",ref d.rankIOS,Filter.Ranks);
                        }
                        Area("Performance metrics",ref d.metrics);
                    }
                    Heading("Documentation & Private Notes");
                        Pair(()=>Area("Documentation",ref d.documentation),()=>Area("Private notes",ref d.notes));
                    break;
                case 1: EditMedia(); break;
                case 2:
                    Heading("Licensing");
                    Pick("Status",ref d.license,new[]{"Auto"}.Concat(Filter.Licenses));
                    LicenseFields(d);
                    Field("Terms URL",ref d.licenseUrl);
                    if (RyciaShop.Furality(d)) LinkButton(RyciaShop.FuralityLicense,RyciaShop.FuralityTerms);
                    if (RyciaShop.LicenseName(d)==RyciaShop.License && d.licenseUrl=="")
                        LinkButton("Default · Rycia's License · Latest personal terms",RyciaShop.Terms);
                    Area("Recorded terms",ref d.terms); Area("Your licensing notes",ref d.licenseNotes);
                    Text("Keys and purchase records are stored locally in readable .assetinfo JSON. Keep sidecars private.");
                    foreach (var f in editingPart.candidates)
                    {
                        var path=editingPart.Rel(f);
                        if (d.ignoredKeys.Contains(path,CI) || d.keys.Any(k=>k.source==path)) continue;
                        using var row=new EditorGUILayout.HorizontalScope();
                        GUILayout.Label("Possible key  ••••••••");
                        if (Button("Confirm")) { d.keys.Add(new Key {value=DetectedKey(f),source=path}); Changed(); }
                        if (Button("Ignore")) { d.ignoredKeys.Add(path); Changed(); }
                    }
                    if (d.ignoredKeys.Count>0 && Button("Restore ignored candidates")) { d.ignoredKeys.Clear(); Changed(); }
                    Rows(d.keys,"License keys",k=>{
                        KeyGUI(k,true); Field("Variant or purchase",ref k.association);
                    });
                    GUILayout.Space(8);
                    Text("Order attachments are copied locally on Save. Detaching keeps the saved file. No files are sent to stores.");
                    Rows(d.purchases,"Purchase records",p=>{
                        Pair(()=>Field("Acquired from",ref p.platform),()=>DateField("Purchased",ref p.date));
                        p.gift=EditorGUILayout.Toggle(Tip("Received as a gift","Includes items a client purchased for a commission."),p.gift);
                        Pick("Purchase license",ref p.tier,new[]{"","Personal","Commercial"});
                        Area("Purchase note",ref p.note);
                        Pair(()=>Field("Price",ref p.price,"Decimal amount, e.g. 12.50"),()=>Field("Currency",ref p.currency));
                        Field("Reference",ref p.reference);
                        PurchaseFiles(p,true);
                    });
                    break;
                case 3: StorePanel(d); break;
                case 4:
                    using (new EditorGUI.DisabledScope(dirty))
                        if (Button("Rescan this product","Save edits first. Refresh this product folder and its children."))
                        {
                            string folder=editingPart.Folder;
                            EndEdit(); Refresh(folder); GUIUtility.ExitGUI();
                        }
                    if (Fold("fileListings","Package Versions & Files",true)) EditFiles();
                    if (Fold("groupListings","Merge Listings & Automatic Grouping")) MergeGUI();
                    if (!Fold("connections","Relationships & Dependencies",true)) break;
                    if (!string.IsNullOrEmpty(editingPart.parent) && !d.relations.Any(r=>CI.Equals(r.id,editingPart.parent)))
                    {
                        string label=First(SelectedName(editingPart.parent),"parent product");
                        d.ignoreParent=!EditorGUILayout.ToggleLeft(Tip("Automatic compatibility with "+label,"Use the enclosing product unless you add an explicit relationship."),!d.ignoreParent);
                    }
                    Rows(d.relations,"Relationships",r=>{
                        Pick("Relationship",ref r.kind,new[]{"Compatible With","Material or Texture For","Edit For","Remaster Of","Recommended With","Alternative To","Included With","Related To","Parent"});
                        Selector(r.id,id=>r.id=id,r);
                        if (r.id!="" && d.relations.Any(other=>other!=r && other.id==r.id && other.kind==r.kind))
                            Text("This relationship already exists. Save keeps one copy.");
                    });
                    GUILayout.Space(6);
                    d.requirementsReviewed=EditorGUILayout.ToggleLeft(Tip("Requirements reviewed, including products with none","Confirm you have checked the required assets. An empty list then counts as dependencies met."),d.requirementsReviewed);
                    Rows(d.dependencies,"Dependencies   ·   All versions",DependencyFields);
                    if (Fold("perRelease","Version-Specific Dependencies")) EditVersionRules(d); break;
            }
        }

        static void ToggleTag(ref string csv,string tag,string help)
        {
            var tags=Split(csv).ToList();
            bool was=tags.Contains(tag,CI);
            if (EditorGUILayout.ToggleLeft(Tip(tag,help),was)==was) return;
            if (was) tags.RemoveAll(t=>CI.Equals(t,tag));
            else
            {
                string opposite=tag.EndsWith(" allowed")?tag.Replace(" allowed"," denied"):
                    tag.EndsWith(" denied")?tag.Replace(" denied"," allowed"):"";
                tags.RemoveAll(t=>CI.Equals(t,opposite));
                tags.Add(tag);
            }
            csv=string.Join(", ",tags);
        }
        void LicenseFields(Product d)
        {
            var current=RyciaShop.LicenseName(d);
            var choice=current;
            Pick("License type",ref choice,new[]{""}.Concat(Filter.LicenseTypes));
            if (choice!=current) d.licenseType=choice;
            Field("Custom license",ref d.licenseType,"Edit the selected license or enter an unlisted license name, including its version.");
            Pick("Commercial use",ref d.commercialUse,new[]{""}.Concat(Filter.Commercial));
            Pick("Public uploads",ref d.publicUploads,new[]{""}.Concat(Filter.Uploads));
            Text("Choose Unknown when the terms are unclear. Fair use is a separate usage note.");
            foreach (string term in Filter.Rights) ToggleTag(ref d.licenseLabels,term,"Add a searchable usage note. Verify the terms before relying on it.");
        }
        void Selector(string id,Action<string> set,Relation relation=null)
        {
            using var row=new EditorGUILayout.HorizontalScope();
            if (Button(SelectedName(id) ?? (id==""?"Choose product…":"Unavailable product"),"Search library by name or creator"))
            {
                var popup=CreateInstance<ProductPicker>();
                var current=edit;
                var options=catalog.items.AsEnumerable();
                if (relation!=null)
                {
                    // Inherited parent links can be promoted to explicit relationships.
                    var used=new HashSet<string>(edit.relations.Where(r=>r!=relation).Select(r=>r.id),CI);
                    foreach (var other in page.parts.Where(p=>p!=editingPart)) used.UnionWith(other.data.relations.Select(r=>r.id));
                    var usedItems=new HashSet<Listing>(used.Select(catalog.Find).Where(i=>i!=null));
                    options=options.Concat(catalog.placeholders).Where(i=>!usedItems.Contains(i) && !i.parts.Any(p=>used.Contains(p.data.id)));
                }
                popup.Init(options.Where(i=>i!=page && filter.Allowed(i)),choice=>{
                    if (edit==current) { set(choice); SyncDirty(); Repaint(); }
                });
            }
            if (id!="" && Button("×","Clear",23)) { set(""); Changed(); }
        }
        void DependencyFields(Dependency d)
        {
            Selector(d.id,id=>d.id=id);
            if (d.id=="") Field("Package ID",ref d.package,"Example com.vrcfury.vrcfury. A selected product takes priority.");
            Field("Version range",ref d.range,"Leave empty to accept any version. Use 1.2.0 for an exact release or >=1.5 <2 for a range.");
            d.optional=EditorGUILayout.Toggle(Tip("Optional","An absent optional dependency does not count as a missing requirement."),d.optional);
            if (!Fold("advanced"+d.GetHashCode(),"Details, alternatives & notes")) return;
            Field("Display name",ref d.name);
            Field("OR alternatives",ref d.alternatives,"Comma-separated product IDs or package IDs. Any one can satisfy this requirement.");
            if (Button("+  Alternative product"))
            {
                var picker=CreateInstance<ProductPicker>();
                var current=edit;
                picker.Init(catalog.items.Where(i=>i!=page && filter.Allowed(i)),id=>{ if (edit==current) { d.alternatives=string.Join(", ",Split(d.alternatives+","+id)); Changed(); Repaint(); } });
            }
            Field("Variants",ref d.variants,"Comma-separated applicable variant names. Blank for all.");
            Field("Source URL",ref d.url); Area("Installation notes",ref d.notes);
        }
    }

    internal sealed class ProductPicker : EditorWindow
    {
        static readonly List<string> recent=new();
        Listing[] items, matches;
        void FindMatches()
        {
            var tokens=Titles.Tokens(query);
            matches=items.Where(i=>Titles.Matches(i.pickerSearch,tokens)).ToArray();
            scroll=Vector2.zero;
        }
        Action<string> select;
        string query="";
        Vector2 scroll;
        bool merging;
        public void Init(IEnumerable<Listing> options,Action<string> callback,bool merging=false)
        {
            this.merging=merging;
            items=options.OrderBy(i=>recent.Contains(i.Data.id)?recent.IndexOf(i.Data.id):int.MaxValue)
                .ThenByDescending(i=>i.main.Category=="Avatars").ThenBy(i=>i.sortTitle,CI).ThenBy(i=>i.CreditLine,CI).ToArray();
            FindMatches();
            minSize=new Vector2(310,250);
            select=callback; titleContent=new GUIContent(merging?"Choose listing to merge":"Choose product"); ShowUtility();
        }
        void OnGUI()
        {
            if (items==null) { Close(); return; }
            var next=ryToolbox.Hint(EditorGUILayout.TextField(query,EditorStyles.toolbarSearchField),15,"Search by product or creator…","Combine product and creator words in any order. Clear to see all available listings.");
            if (next!=query) { query=next; FindMatches(); }
            if (matches.Length==0) { GUILayout.Label("No matches",EditorStyles.centeredGreyMiniLabel); return; }
            var bounds=GUILayoutUtility.GetRect(0,10000,0,10000,GUILayout.ExpandHeight(true),GUILayout.ExpandWidth(true));
            float width=Mathf.Max(1,bounds.width-18);
            const float row=25;
            scroll=GUI.BeginScrollView(bounds,scroll,new Rect(0,0,width,matches.Length*row));
            var style=new GUIStyle(EditorStyles.miniButton){alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
            for (int n=Math.Max(0,(int)(scroll.y/row)-1);n<Math.Min(matches.Length,(int)((scroll.y+bounds.height)/row)+2);n++)
            {
                var item=matches[n];
                string label=(item.placeholder?"Empty folder   ·   ":"")+item.Display+"   ·   "+item.CreditLine;
                if (merging && item.parts.Count>1) label=item.parts.Count+" locations   ·   "+label;
                if (!GUI.Button(new Rect(0,n*row,width,row-2),new GUIContent(label,item.main.Folder),style)) continue;
                recent.Remove(item.Data.id); recent.Insert(0,item.Data.id);
                if (recent.Count>12) recent.RemoveAt(12);
                select(item.Data.id); Close(); GUIUtility.ExitGUI();
            }
            GUI.EndScrollView();
        }
    }
}
