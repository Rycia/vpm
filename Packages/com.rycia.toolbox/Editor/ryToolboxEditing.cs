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
        string lookup="";
        readonly HashSet<Key> revealed=new();
        readonly HashSet<string> split=new(CI);
        int editTab;
        static void Field(string label,ref string value,string help="") => value=EditorGUILayout.TextField(Tip(label,First(help,Help(label))),value??"");
        static void Area(string label,ref string value)
        {
            GUILayout.Label(Tip(label,Help(label)),EditorStyles.miniBoldLabel);
            value=EditorGUILayout.TextArea(value??"",EditorStyles.textArea,GUILayout.MinHeight(50));
        }
        static void Pick(string label,ref string value,IEnumerable<string> items)
        {
            using var row=new EditorGUILayout.HorizontalScope();
            EditorGUILayout.PrefixLabel(Tip(label,Help(label)));
            if (label=="Category" || label=="Default category") value=Category(value);
            value=Choice(value,items,GUILayout.ExpandWidth(true));
        }
        static void DateField(string label,ref string value) => Field(label,ref value,"YYYY-MM-DD. Leave empty if unknown.");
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
            if (dirty && !EditorUtility.DisplayDialog(Title,"Discard unsaved changes?","Discard","Keep editing")) return false;
            EndEdit(); return true;
        }
        void EndEdit()
        {
            hasUnsavedChanges=dirty=false;
            jinxxyInput=gumroadInput=manualValue=imageAddress="";
            ClearDownloads();
            openLinks.Clear(); folds.Remove("previewTextsource"); folds.Remove("previewTextlocal"); markdownCache.Clear();
            manualLink=null; fetchReports.Clear(); reading.Clear();
            preferences=null; edit=null; editingPart=null;
            revealed.Clear(); split.Clear(); scroll=Vector2.zero;
            documents.Clear();
        }
        void SettingsPage()
        {
            if (Busy) return;
            ReadSettings(); if (blocked) return;
            expandedRoots.Clear(); preferences=Store.Copy(settings); scroll=Vector2.zero;
            viewer.Dispose();
        }
        void Edit(Part part)
        {
            if (Busy || part.unavailable) return;
            viewer.Dispose();
            reading.Clear(); editingPart=part; edit=Store.Copy(part.data);
            foreach (var legacy in edit.SplitCreators().Skip(1))
                if (!edit.contributors.Any(c=>CI.Equals(c.name,legacy))) edit.contributors.Add(new Credit {name=legacy,role="Creator"});
            edit.creators=edit.MainCreator;
            foreach (var pkg in part.packages)
                if (!edit.packages.Any(v=>CI.Equals(v.path,pkg.info.path))) edit.packages.Add(Store.Parse<Variant>(Store.Json(pkg.info)));
            scroll=Vector2.zero; editTab=0; lookup="";
            revealed.Clear();
        }
        bool PrepareLinks(Product draft)
        {
            if (manualLink!=null && draft.links.Contains(manualLink) && !string.IsNullOrWhiteSpace(manualValue))
            { openLinks.Add(manualLink); Info("In Links, choose Add to draft or Discard entry for the source text before saving."); return false; }
            draft.links.RemoveAll(l=>string.IsNullOrWhiteSpace(l.url) && string.IsNullOrWhiteSpace(l.platform) && string.IsNullOrWhiteSpace(l.jinxxyId));
            foreach (var link in draft.links) StoreLink.Normalize(link);
            return true;
        }
        bool Commit()
        {
            if (preferences!=null)
            {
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
                settings=preferences;
                EndEdit(); Refresh(); return true;
            }
            if (edit==null) return true;
            if (!PrepareLinks(edit)) return false;
            if (edit.tutorials.Any(t=>!Media.Video(t.url) && Media.YouTube(t.url)==null))
            { Info("Enter a YouTube video URL or choose a local video for each tutorial."); return false; }
            if (string.IsNullOrWhiteSpace(edit.name)) { Info("Enter a product name."); return false; }
            edit.contributors.RemoveAll(c=>string.IsNullOrWhiteSpace(c.name));
            if (!SaveWithImages()) return false;
            editingPart.data=edit;
            foreach (var path in pendingImages.Keys.Where(Motion.Candidate)) editingPart.moving.Add(editingPart.Resolve(path));
            foreach (var pkg in editingPart.packages)
                pkg.info=edit.packages.FirstOrDefault(v=>CI.Equals(v.path,pkg.info.path)) ?? pkg.info;
            if (edit.merged.Contains(selectedId)) selectedId=edit.id;
            editingPart.missingPackages=edit.inventory.Any(v=>!editingPart.packages.Any(p=>CI.Equals(p.info.path,v.path)));
            EndEdit(); Rebuild(); Info("Product saved.");
            return true;
        }
        void SettingsGUI()
        {
            var s=preferences;
            Heading("Shared library");
            Text(Store.Config);
            StoreSettings(s);
            LibraryPaths(s);
            Heading("Categories & tags");
            Field("Custom categories",ref s.categories,"Comma separated, e.g. Hair, Vehicles");
            Field("Custom tags",ref s.tags,"Comma separated, e.g. Winter, Dance");
            Heading("Browsing & scanning");
            s.refreshMinutes=EditorGUILayout.IntField(Tip("Refresh minutes","0 disables automatic refresh"),s.refreshMinutes);
            s.cardSize=EditorGUILayout.IntSlider(Tip("Card width","Preferred width in pixels. The grid adapts to available space."),s.cardSize,160,360);
            s.imageSize=EditorGUILayout.IntSlider(Tip("Thumbnail pixels","Resolution of generated card images. Larger thumbnails use more memory."),s.imageSize,96,512);
            s.list=EditorGUILayout.Toggle(Tip("List view","Open the browser in compact rows instead of a grid."),s.list);
            s.sidebarRight=EditorGUILayout.Popup(Tip("Sidebar position","Choose which edge holds the collapsible category and filter panel."),s.sidebarRight?1:0,new[]{"Left","Right"})==1;
            if (Fold("limits","Inspection and preview limits"))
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
                Heading("Sidecars requiring attention");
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
        void Rows<T>(List<T> list,string title,Action<T> fields) where T:class,new()
        {
            GUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(title+"   "+list.Count,EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(Tip("+","Add to "+title),EditorStyles.toolbarButton,W(28)))
                { list.Add(new T()); Changed(); GUIUtility.ExitGUI(); }
            }
            foreach (var entry in list.ToArray())
            {
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using var line=new EditorGUILayout.HorizontalScope();
                using (new EditorGUILayout.VerticalScope()) fields(entry);
                if (Button("−","Remove from "+title,27)) { list.Remove(entry); Changed(); GUIUtility.ExitGUI(); }
            }
        }
        void EditTabs()
        {
            string[] sections={"Product","Media","Licensing","Links","Files","Relationships","Dependencies","Merge / split","Purchases"};
            int next=GUILayout.SelectionGrid(editTab,sections,position.width>=930?sections.Length:3,EditorStyles.miniButton);
            if (next!=editTab)
            {
                editTab=next; scroll=Vector2.zero; revealed.Clear(); GUI.FocusControl(null); GUIUtility.ExitGUI();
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
        void EditGUI()
        {
            var d=edit;
            switch (editTab)
            {
                case 0:
                    GUILayout.Space(5);
                    Pair(()=>Field("Product",ref d.name),()=>Field("Main creator",ref d.creators,"Primary credit used to match listings. Add collaborators separately below."));
                    if (Fold("credits","Additional creators & contributors  ("+d.contributors.Count+")"))
                        Rows(d.contributors,"Credits",credit=>{
                            Field("Name",ref credit.name,"Searchable contributor or co-creator name. Leave blank to omit.");
                            Field("Role",ref credit.role,"Optional credit, for example Creator, Textures, Rigging or Port.");
                        });
                    Pair(()=>Pick("Category",ref d.category,new[]{""}.Concat(settings.Categories)),
                         ()=>Pick("Compatibility",ref d.compatibility,new[]{""}.Concat(Filter.Compatibility)));
                    if (d.category=="" || d.compatibility=="") Text("Library defaults   ·   "+editingPart.category+"   ·   "+SDK(editingPart.compatibility));
                    Pair(()=>Field("Version",ref d.version),()=>d.favorite=EditorGUILayout.Toggle(Tip("Favorite","Show this product in Favorites across projects."),d.favorite));
                    EditDescription(ref d.description,"local");
                    Heading("Tags");
                    Field("Manual tags",ref d.tags,"Comma separated, e.g. PC, VRCFury, Paid");
                    Field("Suppress tags",ref d.suppressed,"Hide inherited or detected tags, e.g. AudioLink, PC");
                    ToggleTag(ref d.tags,Filter.Adult,"Suggestive content. Hidden until the viewer confirms they are at least 18. Applies to the whole merged listing.");
                    if (Fold("tagpicker","Choose manual tags"))
                    {
                        foreach (var group in Filter.Groups(settings).Where(g=>g.Key is "Custom" or "Features" or "Platforms" or "Rendering" or "Library"))
                            foreach (string tag in group.Value)
                            {
                                var tags=Split(d.tags).ToList();
                                bool has=tags.Contains(tag,CI);
                                if (EditorGUILayout.ToggleLeft(tag,has)!=has)
                                { if (has) tags.RemoveAll(t=>CI.Equals(t,tag)); else tags.Add(tag); d.tags=string.Join(", ",tags); }
                            }
                    }
                    if (Fold("dates","Release dates"))
                    {
                        Pair(()=>DateField("Released",ref d.release),()=>DateField("Updated",ref d.updated));
                        DateField("Added",ref d.added);
                    }
                    if (Fold("ranks","Performance"))
                    {
                        if (First(d.category,editingPart.category)=="Avatars")
                        {
                            Pick("PC rank",ref d.rankPC,Filter.Ranks);
                            Pick("Quest rank",ref d.rankAndroid,Filter.Ranks);
                            Pick("iOS rank",ref d.rankIOS,Filter.Ranks);
                        }
                        Area("Performance metrics",ref d.metrics);
                    }
                    if (Fold("notes","Documentation & private notes"))
                        Pair(()=>Area("Documentation",ref d.documentation),()=>Area("Private notes",ref d.notes));
                    break;
                case 1: EditMedia(); break;
                case 2:
                    Pick("Status",ref d.license,new[]{"Auto"}.Concat(Filter.Licenses));
                    LicenseFields(d);
                    Field("Terms URL",ref d.licenseUrl);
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
                    break;
                case 3:
                    StorePanel(d); break;
                case 8:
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
                case 4: EditFiles(); break;
                case 5:
                    d.ignoreParent=EditorGUILayout.ToggleLeft(Tip("Ignore automatic parent association","Do not link this location to its enclosing avatar. Manual links remain."),d.ignoreParent);
                    Rows(d.relations,"Product relationships",r=>{
                        Pick("Relationship",ref r.kind,new[]{"Compatible With","Recommended With","Alternative To","Add-on For","Included With","Related To","Parent","Associated"});
                        Selector(r.id,id=>r.id=id);
                    });
                    Text("Use Dependencies for required and optional products.");
                    break;
                case 6:
                    d.requirementsReviewed=EditorGUILayout.ToggleLeft(Tip("Requirements reviewed, including products with none","Confirm you have checked the required assets. An empty list then counts as dependencies met."),d.requirementsReviewed);
                    Rows(d.dependencies,"All versions · Required and optional dependencies",DependencyFields);
                    EditVersionRules(d); break;
                case 7: MergeGUI(); break;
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
            Text("Blank means unspecified. Record permissions from the original terms. Fair use is recorded as a separate usage note.");
            foreach (string term in Filter.Rights) ToggleTag(ref d.licenseLabels,term,"Add a searchable usage note. Verify the terms before relying on it.");
        }
        void Selector(string id,Action<string> set)
        {
            using var row=new EditorGUILayout.HorizontalScope();
            if (Button(VisibleProduct(id)?.Data.name ?? "Choose product…","Search library by name or creator"))
            {
                var popup=CreateInstance<ProductPicker>();
                var current=edit;
                popup.Init(catalog.items.Where(i=>i!=page && filter.Allowed(i)),choice=>{ if (edit==current) { set(choice); Changed(); Repaint(); } });
            }
            if (id!="" && Button("×","Clear",23)) { set(""); Changed(); }
        }
        void DependencyFields(Dependency d)
        {
            Selector(d.id,id=>d.id=id);
            Field("Display name",ref d.name); Field("Package ID",ref d.package,"Example com.vrcfury.vrcfury. A selected product takes priority.");
            Field("Version range",ref d.range,"Examples 1.2.0, >=1.5 <2, ^1.0.0");
            d.optional=EditorGUILayout.Toggle(Tip("Optional","An absent optional dependency does not count as a missing requirement."),d.optional);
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
        IEnumerable<Listing> items;
        Action<string> select;
        string query="";
        Vector2 scroll;
        public void Init(IEnumerable<Listing> options,Action<string> callback)
        {
            items=options; select=callback; titleContent=new GUIContent("Choose product"); ShowUtility();
        }
        void OnGUI()
        {
            if (items==null) { Close(); return; }
            query=EditorGUILayout.TextField(query,EditorStyles.toolbarSearchField);
            scroll=EditorGUILayout.BeginScrollView(scroll);
            foreach (var item in items.Where(i=>i.search.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).Take(100))
                if (GUILayout.Button(item.Data.name+"   ·   "+item.CreditLine)) { select(item.Data.id); Close(); GUIUtility.ExitGUI(); }
            EditorGUILayout.EndScrollView();
        }
    }
}
