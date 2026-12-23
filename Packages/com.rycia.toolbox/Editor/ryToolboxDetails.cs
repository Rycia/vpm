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
        Package tree;
        string treeSearch="", versionFilter="All versions";
        Dictionary<string,List<Member>> branches;
        readonly Dictionary<string,string> documents=new(CI);
        bool fitPhoto,blockExpand,galleryHover;
        float galleryAlpha;
        double hoverSince,fadeTick;
        float galleryBottom,flowWidth;
        string overflowText;
        bool focusDescription;
        void GalleryToggle(Rect rect)
        {
            if (page.gallery.Count==0) return;
            var e=Event.current;
            var hotspot=new Rect(rect.xMax-66,rect.yMax-27,60,21);
            if (e.type==EventType.Repaint)
            {
                double now=EditorApplication.timeSinceStartup;
                bool hover=mouseOverWindow==this && rect.Contains(e.mousePosition);
                if (hover!=galleryHover) { galleryHover=hover; hoverSince=now; }
                float goal=hover?1:0;
                if (now-hoverSince>=.5) galleryAlpha=Mathf.MoveTowards(galleryAlpha,goal,Mathf.Min(.1f,(float)(now-fadeTick))*5);
                fadeTick=now;
                if (galleryAlpha!=goal) Repaint();
            }
            blockExpand=galleryAlpha>0 && hotspot.Contains(e.mousePosition);
        }
        int mediaStart;
        void Gallery(float width)
        {
            if (photo>=page.gallery.Count) photo=0;
            var rect=GUILayoutUtility.GetRect(width,Mathf.Clamp(width*.66f,190,620),W(width));
            GalleryToggle(rect);
            try { Picture(page,rect,page.gallery.ElementAtOrDefault(photo),1024,fitPhoto); }
            finally { blockExpand=false; }
            if (galleryAlpha>0 && page.gallery.Count>0)
            {
                var color=GUI.color;
                GUI.color=new Color(color.r,color.g,color.b,color.a*galleryAlpha);
                if (GUI.Button(new Rect(rect.xMax-66,rect.yMax-27,60,21),fitPhoto?"Fill":"Fit",EditorStyles.miniButton)) fitPhoto=!fitPhoto;
                GUI.color=color;
            }
            int count=page.gallery.Count+page.videos.Count;
            if (count<2 && page.videos.Count==0) return;
            int slots=Math.Max(1,(int)((width-68)/82));
            if (count*82<=width) slots=count;
            mediaStart=Mathf.Clamp(mediaStart,0,Math.Max(0,count-slots));
            GUILayout.Space(4);
            using var row=new EditorGUILayout.HorizontalScope(W(width));
            bool pages=count>slots;
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(mediaStart==0))
                if (pages && GUILayout.Button(Tip("‹","Previous thumbnails"),W(26),H(56))) mediaStart=Math.Max(0,mediaStart-slots);
            for (int i=mediaStart;i<Math.Min(count,mediaStart+slots);i++)
            {
                var thumb=GUILayoutUtility.GetRect(76,56,W(76),H(56));
                if (i<page.gallery.Count)
                {
                    if (i==photo)
                    {
                        var accent=new Color(.25f,.63f,.96f);
                        EditorGUI.DrawRect(new Rect(thumb.x,thumb.y,thumb.width,2),accent);
                        EditorGUI.DrawRect(new Rect(thumb.x,thumb.yMax-2,thumb.width,2),accent);
                        EditorGUI.DrawRect(new Rect(thumb.x,thumb.y+2,2,thumb.height-4),accent);
                        EditorGUI.DrawRect(new Rect(thumb.xMax-2,thumb.y+2,2,thumb.height-4),accent);
                    }
                    Picture(page,new Rect(thumb.x+2,thumb.y+2,72,52),page.gallery[i],160);
                    if (GUI.Button(thumb,GUIContent.none,GUIStyle.none)) photo=i;
                }
                else
                {
                    var video=page.videos[i-page.gallery.Count];
                    var remote=Media.YouTube(video.url)!=null;
                    EditorGUI.DrawRect(thumb,remote?new Color(.49f,.09f,.1f):new Color(.12f,.2f,.27f));
                    var label=new GUIStyle(EditorStyles.whiteMiniLabel){alignment=TextAnchor.MiddleCenter,clipping=TextClipping.Clip};
                    GUI.Label(new Rect(thumb.x,thumb.y+3,76,26),"▶",new GUIStyle(label){fontSize=20});
                    GUI.Label(new Rect(thumb.x+3,thumb.y+29,70,22),remote?"YouTube":video.title,label);
                    if (GUI.Button(thumb,Tip("",video.title+(remote?" · Opens YouTube in your browser":"")),GUIStyle.none)) ToolboxPlayer.Open(video);
                }
            }
            using (new EditorGUI.DisabledScope(mediaStart+slots>=count))
                if (pages && GUILayout.Button(Tip("›","Next thumbnails"),W(26),H(56))) mediaStart+=slots;
            GUILayout.FlexibleSpace();
        }
        // The same compact header works for a whole section and an individual archive.
        sealed class DetailStyles
        {
            public readonly bool dark=EditorGUIUtility.isProSkin;
            public readonly GUIStyle title,heading,summary,meta,chip,status,source;
            public readonly GUIStyle inset=new GUIStyle(GUIStyle.none){padding=new RectOffset(9,9,9,9)};
            public readonly GUIStyle hero=new GUIStyle(EditorStyles.helpBox){padding=new RectOffset(7,7,7,7)};
            public readonly Color warning,muted;
            public DetailStyles()
            {
                Color ink=dark?new Color(.9f,.9f,.9f):new Color(.12f,.12f,.12f);
                muted=dark?new Color(.76f,.76f,.76f):new Color(.24f,.24f,.24f);
                warning=dark?new Color(1,.76f,.4f):new Color(.63f,.26f,0);
                GUIStyle Label(GUIStyle basis,Color color,TextAnchor anchor=TextAnchor.MiddleLeft)
                {
                    var s=new GUIStyle(basis){alignment=anchor,clipping=TextClipping.Clip,wordWrap=false,fixedHeight=0};
                    s.normal.textColor=s.hover.textColor=s.active.textColor=s.focused.textColor=color;
                    return s;
                }
                title=Label(EditorStyles.boldLabel,ink);
                title.wordWrap=true; title.fontSize=20;
                heading=Label(EditorStyles.boldLabel,ink);
                summary=Label(EditorStyles.miniLabel,muted,TextAnchor.MiddleRight);
                source=Label(EditorStyles.miniLabel,muted);
                meta=Label(EditorStyles.label,muted); meta.wordWrap=true;
                chip=Label(EditorStyles.miniLabel,muted,TextAnchor.MiddleCenter);
                status=Label(EditorStyles.miniBoldLabel,ink);
            }
        }
        DetailStyles details;
        bool DetailFold(string id,string title,string summary,bool initiallyOpen=false,string tooltip="")
        {
            string key="detail/"+page.Data.id+"/"+id;
            bool open=folds.Contains(key)^initiallyOpen;
            var row=GUILayoutUtility.GetRect(0,10000,22,22,GUILayout.ExpandWidth(true));
            bool changed=GUI.changed;
            bool next=EditorGUI.BeginFoldoutHeaderGroup(row,open,GUIContent.none);
            EditorGUI.EndFoldoutHeaderGroup();
            GUI.changed=changed;
            if (next!=open)
            {
                if (!folds.Add(key)) folds.Remove(key);
                Repaint();
            }
            if (Event.current.type==EventType.Repaint)
            {
                row.xMin+=Mathf.Max(17,EditorStyles.foldoutHeader.padding.left);
                row.xMax-=7;
                var name=new GUIContent(title);
                var info=new GUIContent(summary);
                float size=Mathf.Ceil(details.summary.CalcSize(info).x);
                if (summary!="" && ProductLayout.ShowSummary(row.width,details.heading.CalcSize(name).x,size))
                {
                    GUI.Label(new Rect(row.xMax-size,row.y,size,row.height),info,details.summary);
                    row.xMax-=size+12;
                }
                string hint=tooltip!=""?tooltip:title+(summary==""?"":"  ·  "+summary);
                GUI.Label(row,new GUIContent(FitLabel(title,details.heading,row.width),hint),details.heading);
            }
            return open;
        }

        void Detail()
        {
            if (!filter.Allowed(page)) { Navigate(null); GUIUtility.ExitGUI(); }
            if (details==null || details.dark!=EditorGUIUtility.isProSkin) details=new DetailStyles();
            BeginPane(ref scroll,pageWheel);
            using (new EditorGUILayout.VerticalScope(details.inset))
            {
                if (page.warnings.Length>0) EditorGUILayout.HelpBox(string.Join("\n",page.warnings.Select(Filter.WarningText)),MessageType.Warning);
                Overview();
                if (page.HasRestricted && !filter.ShowAdult)
                    EditorGUILayout.HelpBox("An NSFW package is available. Set NSFW to neutral or positive under Content Warnings to show it.",MessageType.Info);
                ProductSections();
                RelatedCards();
            }
            EndPane(scroll,pageWheel,ref pageView);
        }

        void Overview()
        {
            bool media=page.gallery.Count+page.videos.Count>0 || page.Placeholder(catalog)!=null;
            var columns=ProductLayout.Columns(position.width,media);
            bool wide=position.width>=760;
            overflowText=null;
            flowWidth=0;
            using var hero=new EditorGUILayout.VerticalScope(details.hero);
            using (wide?new EditorGUILayout.HorizontalScope():null)
            {
                if (media)
                {
                    using var gallery=new EditorGUILayout.VerticalScope(W(columns.gallery+4));
                    Gallery(columns.gallery);
                    if (page.videos.Count>0 && Fold("tutorials"+page.Data.id,"Videos & Tutorials  ("+page.videos.Count+")"))
                        foreach (var video in page.videos)
                            if (Button("▶   "+video.title,Media.YouTube(video.url)!=null?"Play on YouTube":"Open video player")) ToolboxPlayer.Open(video);
                }
                else if (wide) Picture(page,GUILayoutUtility.GetRect(82,82,W(82)),null,128);
                if (wide && media && Event.current.type==EventType.Repaint) galleryBottom=GUILayoutUtility.GetLastRect().yMax;
                if (wide) GUILayout.Space(12);
                using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                {
                    OverviewTitle(columns.details);
                    TagChips(columns.details);
                    flowWidth=wide && media?columns.details:0;
                    ProductDescription(page.Data);
                    flowWidth=0;
                }
            }
            if (!string.IsNullOrEmpty(overflowText)) Markdown(overflowText);
        }

        void OverviewTitle(float width)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                string suffix=ForBase(page);
                if (suffix!="" && details.title.CalcSize(new GUIContent(page.Display)).x+details.source.CalcSize(new GUIContent(suffix)).x+62<width)
                {
                    GUILayout.Label(page.Display,details.title,GUILayout.ExpandWidth(false));
                    GUILayout.Label(suffix,details.source,GUILayout.ExpandWidth(false),H(26));
                    GUILayout.FlexibleSpace();
                }
                else GUILayout.Label(page.Display,details.title,GUILayout.MinWidth(1));
                using (new EditorGUI.DisabledScope(Busy || page.main.unavailable))
                    if (Button(page.Data.favorite?"★":"☆","Favorite",29)) Favorite(page);
            }
            GUILayout.Label(string.Join("  ·  ",new[]{page.CreditLine,page.Classification}.Where(x=>x!="")),details.meta);
            foreach (var credit in page.parts.SelectMany(p=>p.data.contributors).Where(c=>c.role!="")
                .Select(c=>c.role+"  ·  "+c.name).Distinct(CI)) GUILayout.Label(credit,details.meta);
            GUILayout.Space(5);
            string status=page.main.unavailable?"Unavailable":Tr(page.status)+(page.installed!=""?"  v"+page.installed:"")+(page.update?"  ·  Update available":"");
            bool warning=page.main.unavailable || page.update || page.status==InstallReport.Modified || page.status=="Partially installed";
            details.status.normal.textColor=warning?details.warning:page.status=="Installed"?InstalledGreen:details.muted;
            float folder=Mathf.Ceil(GUI.skin.button.CalcSize(Tip("Open folder","")).x)+10;
            float check=page.packages.Count==0?0:Mathf.Ceil(GUI.skin.button.CalcSize(Tip("Check installation","")).x)+12;
            bool inline=details.status.CalcSize(new GUIContent(status)).x+folder+check+32<width;
            if (!inline) GUILayout.Label(new GUIContent(FitLabel(status,details.status,width),status),details.status,H(19));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (inline) GUILayout.Label(status,details.status,H(20),GUILayout.ExpandWidth(false));
                if (inline) GUILayout.Space(8);
                if (Button("Open folder","Show the product in Explorer.",folder)) Explorer(page);
                using (new EditorGUI.DisabledScope(Busy))
                    if (check>0 && Button("Check installation","Find moved files and compare package contents.",check)) Queue(page.packages,true);
                GUILayout.FlexibleSpace();
            }
            FuralityPanel();
        }

        void ProductSections()
        {
            GUILayout.Space(6);
            var versions=page.packages.Select(p=>First(p.info.version,"Unknown")).Distinct().ToArray();
            if (!versions.Contains(versionFilter)) versionFilter="All versions";
            if (versions.Length>1)
            {
                using var row=new EditorGUILayout.HorizontalScope();
                GUILayout.Label("Package version",details.heading,GUILayout.ExpandWidth(false));
                versionFilter=Choice(versionFilter,new[]{"All versions"}.Concat(versions),GUILayout.MaxWidth(190));
                Hover("Limit packages and their requirements to a release. All versions restores the full list.");
                GUILayout.FlexibleSpace();
            }
            var selected=page.packages.Where(p=>versionFilter=="All versions" || First(p.info.version,"Unknown")==versionFilter).ToList();
            var pending=selected.Where(p=>p.inspection==null).ToArray();
            string dependency=page.dependency switch { "Dependencies Missing"=>"Missing", "Dependencies Met"=>"Met", _=>"Unknown" };
            bool missing=dependency=="Missing";
            string state=pending.Length>0?pending.Length+" to inspect":dependency=="Unknown"?"Status unknown":"";
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                bool expanded;
                using (new EditorGUILayout.HorizontalScope())
                {
                    expanded=DetailFold("dependencies",Tr("Dependencies"),state,false,
                        "Product status includes required packages, guides and local edits. Archive references are suggestions.");
                    if (missing || dependency=="Met")
                    {
                        details.status.normal.textColor=missing?details.warning:InstalledGreen;
                        GUILayout.Label(dependency,details.status,H(22),GUILayout.ExpandWidth(false));
                    }
                }
                if (expanded) Dependencies(selected,pending);
            }
            GUILayout.Space(3);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                bool expanded;
                using (new EditorGUILayout.HorizontalScope())
                {
                    string count=selected.Count==0?"":"  ("+selected.Count+")";
                    expanded=DetailFold("packages",Tr("Packages")+count,"",true);
                    using (new EditorGUI.DisabledScope(Busy))
                        if (page.packages.Count>0 && Button("Inspect all","Read all package manifests and compare with this project.",92)) Queue(page.packages,false);
                }
                if (expanded)
                {
                    Packages(selected);
                    InstallationControls();
                }
            }
            GUILayout.Space(3);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                if (DetailFold("preview",Tr("3D Model Preview"),viewer.Ready?"Preview ready":"")) PreviewGUI();
            GUILayout.Space(3);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                if (DetailFold("info",Tr("Information"),page.license=="License Status Unknown"?"Stores, licensing & files":page.license)) Information();
        }

        void ProductDescription(Product d)
        {
            productDescription=true;
            try { DrawDescription(d); }
            finally { productDescription=false; }
        }
        void DrawDescription(Product d)
        {
            var preferred=Metadata.Preferred(d,Metadata.Description);
            string value=d.description;
            bool fromStore=preferred!=null && (string.IsNullOrWhiteSpace(value) || value==preferred.value);
            float width=flowWidth>0?flowWidth:position.width-56;
            SectionDivider();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Tr("Description"),details.heading,H(20),GUILayout.ExpandWidth(false));
                if (fromStore)
                {
                    string key=d.id+Metadata.Description;
                    var options=Metadata.Choices(d,Metadata.Description).ToList();
                    if (!reading.TryGetValue(key,out var selected) || !options.Contains(selected)) selected=preferred;
                    string Source(StoreFact f)=>Attribution(f)+(f==preferred && options.Count>1?(f.pinned?"  ·  Pinned":"  ·  Default"):"");
                    if (options.Count>1)
                    {
                        var choices=options.Select((f,i)=>new GUIContent(ProductLayout.OptionLabel((i+1)+"   "+Source(f)))).ToArray();
                        int index=EditorGUILayout.Popup(options.IndexOf(selected),choices,W(Mathf.Min(235,width-208)));
                        Hover("Read another store’s description without changing the saved default.");
                        selected=reading[key]=options[index];
                    }
                    else if (width>370)
                    {
                        string source=Source(selected);
                        float room=Mathf.Min(width-232,270);
                        GUILayout.Label(new GUIContent(FitLabel(source,details.source,room),source),details.source,H(20),W(room));
                    }
                    value=selected.value;
                }
                GUILayout.FlexibleSpace();
                if (!string.IsNullOrWhiteSpace(value) && GUILayout.Button(Tip("Copy Markdown","Copy the full source, including links and formatting."),EditorStyles.miniButton,W(106)))
                    EditorGUIUtility.systemCopyBuffer=value;
            }
            if (!string.IsNullOrWhiteSpace(value)) DescriptionView(value,d.id);
            else
            {
                using var row=new EditorGUILayout.HorizontalScope();
                Text("This doesn't have a description yet!");
                using var disabled=new EditorGUI.DisabledScope(Busy || page.main.unavailable);
                if (GUILayout.Button("Add one?",EditorStyles.linkLabel,W(72)))
                { Edit(page.main); focusDescription=true; GUIUtility.ExitGUI(); }
                GUILayout.FlexibleSpace();
            }
        }

        bool tagsExpanded;
        void TagChips(float width)
        {
            var all=page.tags.Select(catalog.tagMap.Display).Distinct(CI).OrderBy(s=>s,CI).ToArray();
            if (all.Length==0) return;
            var labels=tagsExpanded?all:page.tags.Where(t=>ProductLayout.OverviewTag(t,page))
                .Select(catalog.tagMap.Display).Distinct(CI).OrderBy(s=>s,CI).ToArray();
            var sizes=labels.Select(t=>Mathf.Ceil(details.chip.CalcSize(new GUIContent(t)).x)+14).ToArray();
            bool toggle=tagsExpanded || labels.Length<all.Length;
            var positions=ProductLayout.Tags(sizes,width,tagsExpanded,out bool overflow,reserveToggle:toggle);
            int lines=positions.Count==0?1:positions.Last().line+1;
            if (toggle && lines==1 && positions.Count>0 && positions.Last().x+positions.Last().width>width-100) lines=2;
            GUILayout.Space(6);
            var bounds=GUILayoutUtility.GetRect(0,10000,22*lines,22*lines,GUILayout.ExpandWidth(true));
            for (int i=0;i<positions.Count;i++)
            {
                var p=positions[i];
                var rect=new Rect(bounds.x+p.x,bounds.y+22*p.line,p.width,19);
                EditorGUI.DrawRect(rect,details.dark?new Color(1,1,1,.065f):new Color(0,0,0,.078f));
                GUI.Label(rect,new GUIContent(FitLabel(labels[i],details.chip,p.width-6),labels[i]),details.chip);
            }
            if ((overflow || toggle) && GUI.Button(new Rect(bounds.x+width-95,bounds.y+(lines>1?22:0),95,19),
                Tip(tagsExpanded?"Show less…":"All tags ("+all.Length+")","Show or hide the full set, including status and library tags."),EditorStyles.miniButton))
            { tagsExpanded=!tagsExpanded; GUIUtility.ExitGUI(); }
        }

        // Only read public SDK members after the user requests a check. FAM owns authentication.
        const string FamMenu="Furality/Show Furality Asset Manager";
        static readonly Type FamWindow=AppDomain.CurrentDomain.GetAssemblies()
            .Select(a=>a.GetType("Furality.SDK.Editor.Pages.MainWindow")).FirstOrDefault(t=>t!=null);
        static object Member(object obj,string name)=>obj?.GetType().GetProperty(name)?.GetValue(obj)
            ??obj?.GetType().GetField(name)?.GetValue(obj);
        static object CallFam(object obj,string method,params object[] args)=>
            obj?.GetType().GetMethod(method,args.Select(a=>a.GetType()).ToArray())?.Invoke(obj,args);
        string famListing,famNote,famQuery="";
        object famSession;
        bool requestingFam;
        async void InstallPublicFam(object file,string label)
        {
            if (requestingFam || !EditorUtility.DisplayDialog("Install through FAM?",label+
                "\nFAM may change packages or overwrite existing files in this project. Back up local edits first.","Continue in FAM","Cancel")) return;
            requestingFam=true;
            try
            {
                var manager=FamWindow.Assembly.GetType("Furality.SDK.Editor.Helpers.DependencyManager");
                var upgrade=manager?.GetMethods().FirstOrDefault(m=>m.IsStatic && m.Name=="UpgradeOrInstall" &&
                    m.GetParameters().Length==2 && m.GetParameters()[0].ParameterType.IsInstanceOfType(file) &&
                    m.GetParameters()[1].ParameterType==typeof(bool) && typeof(System.Threading.Tasks.Task).IsAssignableFrom(m.ReturnType));
                if (upgrade==null) { Info("Use Open FAM to install with this SDK version."); return; }
                await (System.Threading.Tasks.Task)upgrade.Invoke(null,new object[]{file,true});
                if (this) Info("FAM finished the request. Check the version in FAM after Unity finishes importing.");
            }
            catch { if (this) Info("Check FAM for the status of this installation."); }
            finally { requestingFam=false; }
        }

        object[] famFiles=Array.Empty<object>();
        void FuralityPanel()
        {
            if (!page.FuralitySource && !page.tags.Contains("Furality")) return;
            if (FamWindow==null)
            {
                if (Button("Get Furality Asset Manager…","Download the official installer in your browser. Import it yourself if desired."))
                    Application.OpenURL("https://media.cdn.furality.online/files/sdk/Furality_Asset_Manager-Bootstrapper.unitypackage");
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (Button("Open FAM","Sign in or download through Furality Asset Manager."))
                    if (!EditorApplication.ExecuteMenuItem(FamMenu)) Info("Open Furality Asset Manager from Unity’s Furality menu.");
                if (Button("Check FAM versions","Read the signed-in manager’s current catalog. Match by title or choose an entry."))
                {
                    famListing=page.Data.id; famSession=null; famQuery=page.Data.name; famFiles=Array.Empty<object>();
                    famNote="Open FAM and sign in, then check again after the catalog loads.";
                    try
                    {
                        var api=FamWindow.GetField("Api")?.GetValue(null);
                        if (Member(api,"IsLoggedIn") is true)
                        {
                            famSession=Member(Member(api,"UsersApi"),"CurrentUser");
                            var files=Member(api,"FilesApi");
                            if (famSession!=null && CallFam(files,"GetPackages") is System.Collections.IEnumerable list)
                            {
                                famFiles=list.Cast<object>().Where(x=>x!=null).ToArray();
                                var saved=famFiles.FirstOrDefault(x=>!string.IsNullOrEmpty(page.Data.famId) && page.Data.famId==Member(x,"Id") as string);
                                if (saved!=null) famQuery=Member(saved,"Name") as string??famQuery;
                                var level=CallFam(famSession,"GetLevel");
                                var tier=CallFam(Member(famSession,"patreon"),"GetTier");
                                famNote=famFiles.Length==0?"No assets reported. Check again after FAM loads.":"FAM registration · "+(level??"Unknown")+"   Supporter · "+(tier??"None")+
                                    "\nCompare the requirements below. FAM confirms access when you download.";
                            }
                        }
                    }
                    catch { famNote="Unable to read this SDK version. Check the catalog in FAM."; }
                    GUIUtility.ExitGUI();
                }
            }
            if (famListing!=page.Data.id) return;
            if (famFiles.Length==0) { Text(famNote); return; }
            try { DrawFamFiles(); }
            catch (ExitGUIException) { throw; }
            catch { famFiles=Array.Empty<object>(); famNote="FAM catalog changed. Open FAM and check again."; }
        }
        void DrawFamFiles()
        {
            var api=FamWindow.GetField("Api")?.GetValue(null);
            if (!(Member(api,"IsLoggedIn") is true) || !ReferenceEquals(famSession,Member(Member(api,"UsersApi"),"CurrentUser")))
            {
                famFiles=Array.Empty<object>(); famSession=null; famNote="Account changed. Check FAM again."; return;
            }
            Text(famNote);
            famQuery=ryToolbox.Hint(EditorGUILayout.TextField("Find in FAM",famQuery),EditorGUIUtility.labelWidth,"Asset name or event…","Search Furality Asset Manager by file name or convention ID.");
            var terms=Titles.Tokens(famQuery);
            string Name(object file)=>Member(file,"Name") as string??"";
            string EventName(object file)=>Member(file,"ConventionId")?.ToString()??"";
            var matches=famFiles.Where(f=>terms.All(t=>Titles.Search(Name(f)+" "+EventName(f)).Contains(t)))
                .OrderByDescending(f=>CI.Equals(Name(f),page.Data.name)).ThenBy(Name).ToList();
            if (matches.Count==0) Text("No match. Shorten the search or check the asset in FAM.");
            if (matches.Count>12) Text("Showing 12 of "+matches.Count+". Refine the search to see more.");
            foreach (var file in matches.Take(12))
            {
                string id=Member(file,"Id") as string;
                if (string.IsNullOrEmpty(id)) continue;
                var available=Member(file,"Version");
                var installed=CallFam(Member(api,"FilesApi"),"GetInstalledPackage",id);
                using var box=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                Text((id==page.Data.famId?"Linked · ":"")+Name(file)+"  ·  "+EventName(file)+"  ·  "+Member(file,"Category"));
                string status=installed==null?"No installed version reported":"Installed "+installed;
                if (Version.TryParse(available?.ToString(),out var next) && Version.TryParse(installed?.ToString(),out var current))
                    status+=next>current?"  ·  Update available":"  ·  Up to date";
                Text("FAM "+(available??"unknown")+"  ·  "+status);
                var required=Member(file,"AttendanceLevel");
                var supporter=Member(file,"PatreonLevel");
                bool unrestricted=Member(file,"IsPublic") is true;
                if (unrestricted) Text("Public");
                else
                {
                    bool tierMatches=Filter.TierMatch(required,CallFam(famSession,"GetLevel"),supporter,
                        CallFam(Member(famSession,"patreon"),"GetTier"),Member(famSession,"registered") is true);
                    Text("Registration · "+required+"   Supporter · "+supporter+
                        (tierMatches?"   ·   Account tier matches":"   ·   Verify access in FAM"));
                }
                using var disabled=new EditorGUI.DisabledScope(Busy || requestingFam || page.main.unavailable);
                if (unrestricted)
                {
                    if (Button(installed==null?"Install with FAM…":"Update or reinstall with FAM…"))
                        InstallPublicFam(file,Name(file)+" · "+EventName(file)+" · "+available);
                }
                else if (Button("Check access & download in FAM","FAM checks your registration and supporter benefits."))
                    EditorApplication.ExecuteMenuItem(FamMenu);
                if (Button("Use details from this entry…","Review the exact asset, event and tier before adding missing information."))
                {
                    if (!EditorUtility.DisplayDialog("Match FAM asset?",Name(file)+" ("+EventName(file)+") → "+page.Display+
                        "\nAdd source, event tags, missing description and any public Furality preview to an editable draft?","Review draft","Cancel")) continue;
                    Edit(page.main);
                    if (edit==null) return;
                    edit.famId=id;
                    edit.sources=string.Join(", ",Split(edit.sources).Append("Furality").Distinct(CI));
                    if (string.IsNullOrWhiteSpace(edit.description)) edit.description=Member(file,"Description") as string??"";
                    var labels=Filter.EventTags(Name(file)+" "+EventName(file)+" "+Member(file,"PatreonLevel")+" "+Member(file,"AttendanceLevel"),true);
                    edit.tags=string.Join(", ",Split(edit.tags).Concat(labels).Distinct(CI));
                    Changed();
                    if (Uri.TryCreate(Member(file,"ImageUrl") as string,UriKind.Absolute,out var url) &&
                        url.Scheme=="https" && url.IsDefaultPort && url.UserInfo=="" && url.Query=="" && url.Fragment=="" &&
                        (url.Host=="furality.org" || url.Host.EndsWith(".furality.org") || url.Host.EndsWith(".furality.online")))
                        FetchGallery(new[]{url.AbsoluteUri},true);
                    GUIUtility.ExitGUI();
                }
            }
        }
        void RelatedCards()
        {
            var groups=new Dictionary<string,List<Listing>>();
            var seen=new HashSet<Listing> { page };
            void Add(Listing item,string kind,bool incoming)
            {
                if (!filter.Allowed(item) || !seen.Add(item)) return;
                string title=ProductLayout.Relationship(kind,incoming);
                if (!groups.TryGetValue(title,out var list)) groups[title]=list=new List<Listing>();
                list.Add(item);
            }
            foreach (var other in page.incoming)
                foreach (var relation in other.relations.Where(r=>catalog.Find(r.id)==page)) Add(other,relation.kind,true);
            foreach (var relation in page.relations) Add(catalog.Find(relation.id),relation.kind,false);
            float width=position.width-56;
            int columns=Math.Max(1,(int)(width/settings.cardSize));
            float cell=width/columns,height=Mathf.Clamp(cell*.68f,120,265)+88;
            if (page.creators.Length>0)
            {
                var more=catalog.MoreFrom(page).Where(i=>filter.Allowed(i) && !seen.Contains(i)).ToList();
                if (more.Count>0) groups[page.creators.Length==1?"More from this creator":"More from these creators"]=more;
            }
            foreach (var group in groups)
            {
                var list=group.Value;
                Heading(group.Key+"   ·   "+list.Count);
                float total=height*((list.Count+columns-1)/columns);
                var grid=GUILayoutUtility.GetRect(0,10000,total,total,GUILayout.ExpandWidth(true));
                int first=Math.Max(0,(int)((scroll.y-grid.y)/height)-1)*columns;
                int last=Math.Min(list.Count,((int)((scroll.y+position.height-grid.y)/height)+2)*columns);
                for (int i=first;i<last;i++)
                    Card(list[i],new Rect(grid.x+(i%columns)*cell+3,grid.y+(i/columns)*height+3,cell-6,height-6),mouseOverWindow==this,true);
            }
        }

        void ProductButton(Listing target,string label)
        {
            if (target!=null && !filter.Allowed(target)) return;
            if (target==null) { Text(label+"  ·  Unavailable"); return; }
            string text=label+"  ·  "+target.Display+"   ›";
            if (GUILayout.Button(new GUIContent(FitLabel(text,EditorStyles.linkLabel,position.width-96),text),EditorStyles.linkLabel,GUILayout.ExpandWidth(false)))
            { Navigate(target); GUIUtility.ExitGUI(); }
        }

        void Packages(List<Package> selected)
        {
            foreach (var part in page.parts.Where(p=>p.missingPackages))
                foreach (var missing in part.data.inventory.Where(v=>!part.Hidden(v.path,filter.ShowAdult) && !part.packages.Any(p=>CI.Equals(p.info.path,v.path))))
                    EditorGUILayout.HelpBox("Missing  ·  "+missing.path,MessageType.Warning);
            var archives=page.parts.SelectMany(p=>p.archives).ToArray();
            foreach (var archive in archives)
            {
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                bool expanded;
                using (new EditorGUILayout.HorizontalScope())
                {
                    expanded=DetailFold("zip"+archive.path,"ZIP  ·  "+Path.GetFileName(archive.path),
                        archive.names.Length+" package or ZIP file(s)",false,archive.path);
                    using (new EditorGUI.DisabledScope(Busy))
                        if (Button("Extract ZIP…","Verify every file before removing the original ZIP.",98) &&
                            EditorUtility.DisplayDialog(Title,"Extract all files to a new folder?\n"+archive.Target+
                                "\n\nAfter verification the original ZIP will be deleted. Nothing will be imported.","Extract and delete ZIP","Cancel"))
                            Begin("Extracting and verifying ZIP",token=>{
                                try { archive.Extract(token); }
                                catch (Exception) when (!token.IsCancellationRequested)
                                { return ()=>Warn("ZIP retained. Check available space, archive integrity and whether the destination already exists."); }
                                return ()=>Refresh();
                            });
                }
                Text("Compressed. Extract before inspecting or importing.");
                if (expanded) foreach (var name in archive.names.Take(8)) Text(name);
            }
            var loose=page.parts.Where(part=>part.looseFingerprint!=null).ToArray();
            foreach (var part in loose)
            {
                var asset=part.looseFingerprint;
                var files=asset.members??new[]{asset};
                using var row=new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                Text($"Local assets  ·  {files.Length} {Path.GetExtension(files[0].path).TrimStart('.').ToUpperInvariant()} file(s)");
                GUILayout.FlexibleSpace();
                if (Button("Reveal","Show the source folder in Explorer or Finder.",70)) EditorUtility.RevealInFinder(part.Folder);
            }
            if (page.packages.Count==0) { if (loose.Length==0 && !page.HasRestricted && archives.Length==0) Text("No Unity packages found. See Information for local files."); return; }
            bool compact=position.width<620;
            foreach (var p in selected)
            {
                var v=p.info;
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                string name=(PackageLinks.Bundled(p)?"Bundled dependency  ·  ":"")+(v.nsfw?"NSFW  ·  ":"")+(CI.Equals(page.main.Resolve(page.Data.preferred),p.path)?"★  ":"")+Path.GetFileName(p.path);
                string size=EditorUtility.FormatBytes(p.size);
                string summary=(v.version==""?"":"v"+v.version+"  ·  ")+size;
                string action=p.exact?"Reinstall…":page.update && Versions.Newer(v.version,page.installed)?"Update…":p.Present?"Reinstall…":"Import…";
                bool risk=p.report?.Risk==true || p.status==InstallReport.Modified;
                details.status.normal.textColor=risk?details.warning:p.status=="Installed"?InstalledGreen:details.muted;
                var status=Tip(p.status,p.report?.Summary??p.status);
                bool expanded;
                using (new EditorGUILayout.HorizontalScope())
                {
                    expanded=DetailFold("package"+p.path,name,compact?"":summary,false,p.path+"\n"+summary);
                    if (!compact) GUILayout.Label(status,details.status,W(148),H(22));
                    using (new EditorGUI.DisabledScope(Busy))
                        if (Button(action,"Verify files before opening Unity’s importer",94)) RequestImport(p);
                }
                if (compact)
                {
                    using var row=new EditorGUILayout.HorizontalScope();
                    GUILayout.Label(status,details.status,H(19),GUILayout.ExpandWidth(false));
                    GUILayout.FlexibleSpace();
                    float room=Mathf.Clamp(position.width-232,90,260);
                    GUILayout.Label(new GUIContent(FitLabel(summary,EditorStyles.miniLabel,room),summary),EditorStyles.miniLabel,H(20),GUILayout.MaxWidth(room));
                }
                if (!string.IsNullOrWhiteSpace(p.problem)) EditorGUILayout.HelpBox(p.problem,MessageType.Warning);
                // A variant can have missing prerequisites even when the preferred package is ready.
                var requirements=p.requirements.dependencies.Where(d=>catalog.Find(d.id)==null || VisibleProduct(d.id)!=null);
                if (!expanded)
                {
                    if (risk && p.report!=null) Text(p.report.Summary);
                    var missing=requirements.Where(d=>!d.optional && catalog.Check(d) is "Missing" or "Incompatible version")
                        .Select(d=>First(d.name,catalog.Find(d.id)?.Data.name,d.package,"Unresolved product")).Distinct(CI).ToList();
                    if (missing.Count>0) GUILayout.Label("Missing or incompatible  ·  "+string.Join(", ",missing),EditorStyles.wordWrappedMiniLabel);
                    continue;
                }
                if (page.parts.Count>1) Text("Location  ·  "+First(VisibleProduct(p.owner.parent)?.Display,p.owner.data.name));
                Text(string.Join("  ·  ",new[]{v.version==""?"Version unknown":"v"+v.version,v.variant,v.avatar,catalog.tagMap.Display(catalog.tagMap.Key(v.platform)),v.date,size,
                    p.versionGroup==null?"":$"{1+p.versionGroup.Count(ch=>ch==',')} matched product links",p.exact?"Content match":""}.Where(s=>s!="")));
                if (p.report!=null)
                {
                    Text(p.report.Summary);
                    if (p.report.details.Count>0 && Fold("report"+p.path,"File Comparison"))
                        foreach (var detail in p.report.details) Text(detail);
                }
                Text(v.notes);
                if (p.requirements.dependencies.Count>0)
                    Text(string.Join("  ·  ",requirements.Select(d=>First(d.name,catalog.Find(d.id)?.Data.name,d.package,"Dependency")+"  "+catalog.Check(d))));
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (Button("Reveal","Show the package in its folder",62)) Reveal(p.path);
                    if (Button("Copy path","Copy the package file path",82)) EditorGUIUtility.systemCopyBuffer=p.path;
                    using (new EditorGUI.DisabledScope(Busy))
                        if (Button(p.inspection==null?"Inspect":"Contents","Inspect the archive or toggle its file tree",80))
                        {
                            if (p.inspection==null) Queue(new[]{p},true);
                            tree=tree==p && p.inspection!=null ? null : p;
                            branches=null; treeSearch="";
                        }
                    GUILayout.FlexibleSpace();
                }
                if (tree==p && p.inspection!=null) Contents(p);
            }
        }

        void Contents(Package pkg)
        {
            if (branches==null)
            {
                branches=new Dictionary<string,List<Member>>();
                foreach (var m in pkg.inspection.files)
                {
                    string folder="";
                    var nodes=m.path.Split('/');
                    for (int i=0;i<nodes.Length;i++)
                    {
                        if (!branches.TryGetValue(folder,out var list)) branches[folder]=list=new List<Member>();
                        string next=folder=="" ? nodes[i] : folder+"/"+nodes[i];
                        if (i==nodes.Length-1 && m.hash!=null) list.Add(m);
                        else if (!branches.ContainsKey(next))
                        { list.Add(new Member {path=next}); branches[next]=new List<Member>(); }
                        folder=next;
                    }
                }
            }
            Heading(pkg.inspection.files.Count+" package entries");
            treeSearch=ryToolbox.Hint(EditorGUILayout.TextField(treeSearch,EditorStyles.toolbarSearchField),15,"Search package files…","Filter the inspected package tree by asset path without importing files.");
            int budget=250;
            void Node(Member f,int depth)
            {
                if (--budget<0 || depth>48) return;
                using var row=new EditorGUILayout.HorizontalScope();
                GUILayout.Space(Math.Min(depth*12,100));
                using var column=new EditorGUILayout.VerticalScope();
                if (f.hash==null)
                {
                    if (Fold("tree"+f.path,Path.GetFileName(f.path),depth==0))
                        foreach (var child in branches[f.path]) { if (budget<=0) break; Node(child,depth+1); }
                }
                else
                {
                    using var leaf=new EditorGUILayout.HorizontalScope();
                    var icon=EditorGUIUtility.IconContent(f.Model ? "Mesh Icon" : Path.GetExtension(f.path).ToLowerInvariant() switch {
                        ".prefab"=>"Prefab Icon",".mat"=>"Material Icon",".shader"=>"Shader Icon",".cs"=>"cs Script Icon",
                        ".controller"=>"AnimatorController Icon",".anim"=>"AnimationClip Icon",".asset"=>"ScriptableObject Icon",
                        ".png" or ".jpg" or ".tga"=>"Texture Icon",_=>"TextAsset Icon"});
                    GUILayout.Label(new GUIContent(Path.GetFileName(f.path),icon.image,f.path),EditorStyles.miniLabel,H(19));
                    if (f.Model && !Busy && Button("3D","Generate approximate geometry",35))
                    {
                        folds.Add("detail/"+page.Data.id+"/preview");
                        Generate(pkg,f);
                        GUIUtility.ExitGUI();
                    }
                }
            }
            if (treeSearch=="") foreach (var folder in branches[""]) Node(folder,0);
            else foreach (var f in pkg.inspection.files.Where(x=>x.hash!=null && x.path.IndexOf(treeSearch,StringComparison.OrdinalIgnoreCase)>=0).Take(250)) Node(f,0);
            if (budget<=0) Text("Showing the first 250 entries. Narrow the search or collapse folders.");
        }
        void Dependencies(List<Package> selected,Package[] pending)
        {
            if (pending.Length>0 && !Busy && Button("Inspect remaining packages ("+pending.Length+")","Read materials and prefab components without importing.",215))
                Queue(pending,false);
            int rowIndex=0;
            bool hasGroup=false;
            void Requirement(Dependency d)
            {
                var item=catalog.Find(d.id);
                if (item!=null && !filter.Allowed(item)) return;
                string status=catalog.Check(d);
                string title=First(d.name,item?.Data.name,d.package,"Unresolved product")+"  "+d.range+"  ·  "+status+(d.optional?"  ·  Optional":"");
                if (!Fold("requirement"+page.Data.id+versionFilter+(rowIndex++)+title,title,status!="Satisfied" && !d.optional)) return;
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                if (item!=null) ProductButton(item,"Open");
                string PackageLabel(string id)
                {
                    string label=id==KnownAssets.Stub?"FinalIK Stub":id;
                    if (catalog.registry.TryGetValue(id,out var version)) return label+"  ·  Project "+version;
                    if (catalog.legacyAssets.Contains(id)) return id==KnownAssets.Final?
                        "FinalIK / Stub · Shared component found":label+"  ·  Project asset found";
                    return label;
                }
                string family=catalog.Family(d);
                string primary=First(d.package,family);
                if (primary!="") Text(PackageLabel(primary));
                foreach (var alt in Split(d.alternatives+","+KnownAssets.Alternative(family)))
                    if (catalog.Find(alt)!=null) ProductButton(catalog.Find(alt),"OR"); else Text("OR  "+PackageLabel(alt));
                Text(d.variants); Text(d.notes);
                using (new EditorGUILayout.HorizontalScope())
                {
                    LinkButton("Source",d.url);
                    GUILayout.FlexibleSpace();
                }
            }
            foreach (var d in page.Requirements)
                if (filter.ShowAdult || !page.HasRestricted || d.variants=="" || page.packages.Any(p=>Split(d.variants).Contains(p.info.variant,CI)))
                    Requirement(d);
            foreach (var orphan in page.parts.SelectMany(part=>part.guides).Where(g=>(filter.ShowAdult || !page.HasRestricted) && !page.packages.Any(p=>p.requirements.guide==g || p.requirements.list==g)))
            {
                if (versionFilter!="All versions" && !PackageRequirements.Same(versionFilter,orphan.version)) continue;
                hasGroup=true;
                Heading("Unmatched Export · "+orphan.stem);
                GuideDetails(orphan.guide==""?null:orphan,orphan.list==""?null:orphan,"");
                foreach (var d in orphan.entries) Requirement(d);
            }
            foreach (var p in selected)
            {
                var set=p.requirements;
                hasGroup=true;
                GUILayout.Space(4);
                GUILayout.Label(Path.GetFileName(p.path),EditorStyles.wordWrappedLabel);
                GuideDetails(set.guide,set.list,p.info.version);
                if (set.prior!=null) Text("Using file requirements from "+Path.GetFileName(set.prior.path));
                if (set.rules!=null && !PackageRequirements.Same(set.rules.version,p.info.version))
                    Text("Using dependency changes from version "+set.rules.version);
                foreach (var d in set.dependencies) Requirement(d);
                if (p.inspection==null) Text(First(p.problem,Busy?"Reading archive…":"Archive not yet inspected."));
                else if (set.dependencies.Count==0) Text(set.guide==null?"No package requirements recorded.":"No additional requirements for this package.");
                if (p.inspection==null) continue;
                if (p.inspection.declared.Count+p.inspection.suggestions.Count==0 ||
                    !Fold("suggestions"+p.path,"Archive suggestions & references")) continue;
                if (p.inspection.declared.Count>0)
                {
                    Heading("Manifest Suggestions  ·  "+Path.GetFileName(p.path));
                    foreach (var d in p.inspection.declared.Take(50)) Requirement(d);
                }
                var found=p.inspection.suggestions.Select(id=>catalog.owners.TryGetValue(id,out var match)?match:null).Where(i=>i!=null && i!=page).Distinct();
                foreach (var other in found) ProductButton(other,"Suggested by GUID");
                if (p.inspection.suggestions.Count>0 && Fold("refs"+p.path,p.inspection.suggestions.Count+" external GUIDs"))
                    foreach (var id in p.inspection.suggestions.Take(100)) Text(First(AssetDatabase.GUIDToAssetPath(id),id+"  ·  Unresolved"));
            }
            if (rowIndex==0 && !hasGroup) Text("No dependencies recorded for this product.");
        }
        void ReferenceButtons(Product d,string kind,string heading)
        {
            var links=d.links.Where(l=>l.type==kind).ToList();
            if (kind=="Creator") links.AddRange(StoreLink.InferredStores(d).Select(u=>new Link{url=u,type=kind}));
            var urls=links.Select(l=>(link:l,url:StoreLink.Web(l.url))).Where(x=>!string.IsNullOrEmpty(x.url))
                .GroupBy(x=>x.url.TrimEnd('/'),CI).Select(g=>g.First()).ToList();
            if (urls.Count==0) return;
            GUILayout.Label(heading,EditorStyles.miniBoldLabel);
            int columns=Math.Max(1,(int)((position.width-82)/176));
            for (int i=0;i<urls.Count;i+=columns)
            {
                using var row=new EditorGUILayout.HorizontalScope();
                foreach (var entry in urls.Skip(i).Take(columns))
                {
                    if (!Uri.TryCreate(entry.url,UriKind.Absolute,out var uri) || (uri.Scheme!="https" && uri.Scheme!="http")) continue;
                    string label=First(entry.link.platform,StoreLink.Read(entry.link)?.platform,uri.Host);
                    if (kind=="Documentation" && uri.Host=="docs.shader.gay") label=uri.AbsolutePath.Contains("public-avatars")?"Public avatars":"Documentation";
                    float width=Mathf.Min(171,position.width-96);
                    if (GUILayout.Button(new GUIContent(FitLabel(label,GUI.skin.button,width-4),entry.url),W(width))) Application.OpenURL(entry.url);
                }
                GUILayout.FlexibleSpace();
            }
        }
        void Information()
        {
            foreach (var part in page.parts)
            {
                var d=part.data;
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                if (page.parts.Count>1)
                {
                    Heading(d.name+"  ·  "+string.Join(", ",d.Credits()));
                    if (part!=page.main && !Busy && !part.unavailable && Button("Edit this location’s metadata")) Edit(part);
                }
                Text(string.Join("  ·  ",new[]{d.release==""?"":"Released "+d.release,d.updated==""?"":"Updated "+d.updated,d.added==""?"":"Added "+d.added,d.version==""?"":"v"+d.version}.Where(v=>v!="")));
                Text(d.metrics);
                if (part.Category=="Avatars") Text($"{catalog.tagMap.Display("PC")} {d.rankPC}  ·  {catalog.tagMap.Display("Android")} {d.rankAndroid}  ·  {catalog.tagMap.Display("iOS")} {d.rankIOS}");
                Text(d.sources);
                ReferenceButtons(d,"Product","Available from");
                ReferenceButtons(d,"Creator","Creators’ Stores");
                ReferenceButtons(d,"Documentation","Documentation");
                ReferenceButtons(d,"License","License");
                ReferenceButtons(d,"Other","Other");
                if (d.storeFacts.Count>0 && Fold("stores"+d.id,"Store"))
                    foreach (string field in Fields(d).Where(f=>f!=Metadata.Description)) Compare(d,field,false);
                if (d.purchases.Count>0 && Fold("purchase"+d.id,"Acquisition History"))
                    foreach (var p in d.purchases)
                    {
                        Text(string.Join("  ·  ",new[]{p.platform,p.date,p.gift?"Gift":"",p.tier==""?"":p.tier+" license",
                            p.price==""?"":(p.price+" "+p.currency).Trim(),p.reference}.Where(x=>!string.IsNullOrWhiteSpace(x))));
                        Text(p.note);
                        PurchaseFiles(p,false);
                    }
                if (d.notes!="") { Heading("Notes"); Text(d.notes); }
                if (Fold("license"+d.id,"Licensing"))
                {
                    Text(RyciaShop.LicenseName(d));
                    Text(string.Join("  ·  ",new[]{d.commercialUse,d.publicUploads,d.licenseLabels}.Where(t=>t!="")));
                    foreach (var key in d.keys) { Text(key.association); KeyGUI(key,false); }
                    if (part.candidates.Any(f=>!d.keys.Any(k=>k.source==part.Rel(f)) && !d.ignoredKeys.Contains(part.Rel(f)))) Text("Possible key detected. Confirm or ignore it in Edit Mode.");
                    foreach (var doc in part.licenses) Document(doc);
                    if (d.terms!="") { Heading("Recorded Terms"); Text(d.terms); }
                    if (d.licenseNotes!="") { Heading("Your Licensing Notes"); Text(d.licenseNotes); }
                    using var links=new EditorGUILayout.HorizontalScope();
                    LinkButton("Licensing terms",RyciaShop.LicenseTerms(d));
                    if (RyciaShop.Furality(d) && RyciaShop.LicenseTerms(d)!=RyciaShop.FuralityTerms)
                        LinkButton(RyciaShop.FuralityLicense,RyciaShop.FuralityTerms);
                    GUILayout.FlexibleSpace();
                }
                if (part.docs.Count+d.documents.Count>0 || d.documentation!="")
                {
                    Heading("Documentation");
                    Text(d.documentation);
                    foreach (var file in part.docs.Concat(d.documents.Select(part.Resolve)).Distinct(CI)) Document(file);
                }
                Heading("Location"); Text(part.Folder);
                foreach (var location in d.locations.Select(part.Resolve)) Text(location+(Directory.Exists(location)?"":"  ·  Missing"));
                var visibleFiles=part.files.Where(f=>!part.Hidden(part.Rel(f),filter.ShowAdult)).ToList();
                if (Fold("files"+d.id,visibleFiles.Count+" associated files"))
                    foreach (var file in visibleFiles.Take(200)) if (Button(part.Rel(file))) Reveal(file);
            }
        }
        void PurchaseFiles(Purchase purchase,bool editable)
        {
            foreach (var file in purchase.attachments.ToArray())
            {
                string path=file.pending!=""?file.pending:file.Location();
                bool exists=File.Exists(path);
                bool picture=Regex.IsMatch(path,@"(?i)\.(png|jpe?g|gif|webp|bmp|tiff?)$");
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                Text(file.name+(exists?(file.pending!=""?"  ·  Pending save":""):"  ·  Missing"));
                if (picture && exists)
                {
                    var image=images.Get(path,512,settings.limits,true);
                    var area=GUILayoutUtility.GetRect(0,10000,130,130,GUILayout.ExpandWidth(true));
                    if (image!=null) GUI.DrawTexture(area,image,ScaleMode.ScaleToFit,true);
                    ExpandImage(area,path);
                }
                using var row=new EditorGUILayout.HorizontalScope();
                if (exists && (picture || Regex.IsMatch(path,@"(?i)\.(pdf|txt)$")) && Button("Open")) EditorUtility.OpenWithDefaultApp(path);
                if (exists && Button("Reveal","Show this file in Explorer")) Reveal(path);
                if (editable && Button("Detach","Remove from the record. The original file and previously saved copies stay on disk."))
                { purchase.attachments.Remove(file); Changed(); GUIUtility.ExitGUI(); }
            }
            if (!editable) return;
            void Attach(IEnumerable<string> paths)
            {
                foreach (var path in paths)
                {
                    try
                    {
                        string full=Full(path);
                        if (purchase.attachments.Any(a=>CI.Equals(a.pending,full) || CI.Equals(a.Location(),full))) continue;
                        purchase.attachments.Add(Receipt.Stage(full));
                        Changed();
                    }
                    catch { Info("Select readable local files. Folders and links are skipped."); }
                }
                GUIUtility.ExitGUI();
            }
            var drop=EditorGUILayout.GetControlRect(false,32);
            if (GUI.Button(drop,Tip("+  Attach files or drop here","Save copies into "+Store.Receipts+". Only your local purchase record references these files.")))
            {
                string chosen=EditorUtility.OpenFilePanel("Attach order screenshot or file","","");
                if (chosen!="") Attach(new[]{chosen});
            }
            var e=Event.current;
            if (GUI.enabled && drop.Contains(e.mousePosition) && (e.type==EventType.DragUpdated || e.type==EventType.DragPerform))
            {
                DragAndDrop.visualMode=DragAndDropVisualMode.Copy;
                if (e.type==EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    e.Use();
                    Attach(DragAndDrop.paths);
                }
                e.Use();
            }
        }

        void Document(string path)
        {
            if (!Local(path) || !File.Exists(path)) { Text("Document unavailable"); return; }
            if (Scanner.IsKey(new FileInfo(path))) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (Button("Reveal","Show in Explorer",58)) Reveal(path);
                if (Regex.IsMatch(path,@"(?i)\.(pdf|docx?|rtf)$") && Button("Open file","Open in the system viewer",85)) EditorUtility.OpenWithDefaultApp(path);
                Text(Path.GetFileName(path));
            }
            if (Regex.IsMatch(path,@"(?i)\.(pdf|docx?|rtf)$") || !Fold("doc"+path,"Read document")) return;
            if (!documents.TryGetValue(path,out var content))
            {
                try { content=Store.Read(path,256*1024); }
                catch { content="Document too large or unreadable. Reveal it in Explorer."; }
                documents[path]=content;
            }
            Text(content);
        }
    }
}
