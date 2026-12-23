using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Rycia.Toolbox
{
    internal sealed class Thumbnails : IDisposable
    {
        readonly Dictionary<string,Texture2D> cache=new();
        readonly LinkedList<string> recent=new();
        readonly Dictionary<string,Task<byte[]>> requests=new();
        public Texture2D Get(string path,int edge,Limits limits,bool privateImage=false,bool gray=false,bool blur=false)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var id=(blur?"blur|":"")+(gray?"gray|":"")+(privateImage?"private|":"")+edge+"|"+path;
            if (cache.TryGetValue(id,out var image))
            {
                recent.Remove(id); recent.AddLast(id);
                return image;
            }
            if (requests.Count<2 && !requests.ContainsKey(id))
                requests[id]=Task.Run(()=>{
                    try
                    {
                        var bytes=Images.Load(path,edge,limits,!privateImage);
                        if (gray) Images.Gray(bytes);
                        return blur?Images.Blur(bytes):bytes;
                    }
                    catch { return null; }
                });
            return null;
        }
        // Only cards easing in or out need state. Key by product, since different
        // cards can share the same image or move to another row during a resize.
        readonly List<(string id,float progress)> zooms=new();
        string zoomTarget;
        double lastZoomTick;
        public float CardScale(string id,bool over)
        {
            if (over) zoomTarget=id;
            foreach (var zoom in zooms)
                if (zoom.id==id) return Mathf.SmoothStep(1f,1.055f,zoom.progress);
            if (over)
            {
                if (zooms.Count==0) lastZoomTick=EditorApplication.timeSinceStartup;
                zooms.Add((id,0));
            }
            return 1f;
        }
        bool ZoomTick()
        {
            if (zooms.Count==0) return false;
            double now=EditorApplication.timeSinceStartup;
            float step=(float)(now-lastZoomTick)/.16f;
            lastZoomTick=now;
            bool changed=false;
            for (int i=zooms.Count-1;i>=0;i--)
            {
                var (id,progress)=zooms[i];
                bool over=id==zoomTarget;
                float next=Mathf.MoveTowards(progress,over?1f:0f,step);
                if (!over && next==0) zooms.RemoveAt(i);
                else zooms[i]=(id,next);
                changed|=next!=progress;
            }
            return changed;
        }
        // Keep the reveal separate from card zoom. Only start it once both
        // textures are ready. Reversing direction retains the current opacity.
        readonly Dictionary<string,float> fades=new();
        readonly List<string> fading=new();
        string revealTarget;
        double lastFadeTick;
        public bool Revealing(string id)=>fades.ContainsKey(id);
        public float Reveal(string id,bool over)
        {
            if (over)
            {
                revealTarget=id;
                if (fades.Count==0) lastFadeTick=EditorApplication.timeSinceStartup;
                if (!fades.ContainsKey(id)) { fades.Add(id,0); fading.Add(id); }
            }
            return fades.TryGetValue(id,out float value)?Mathf.SmoothStep(0,1,value):0;
        }
        bool FadeTick()
        {
            if (fading.Count==0) return false;
            double now=EditorApplication.timeSinceStartup;
            float delta=Mathf.Clamp((float)(now-lastFadeTick),0,.05f);
            lastFadeTick=now;
            bool changed=false;
            for (int i=fading.Count-1;i>=0;i--)
            {
                string id=fading[i];
                bool show=id==revealTarget;
                float value=fades[id];
                float next=Mathf.MoveTowards(value,show?1f:0f,delta/(show ? .27f : .16f));
                if (!show && next==0) { fades.Remove(id); fading.RemoveAt(i); }
                else fades[id]=next;
                changed|=value!=next;
            }
            return changed;
        }
        public bool Tick()
        {
            bool resized=ZoomTick() | FadeTick();
            if (requests.Count==0) return resized;
            var pair=requests.FirstOrDefault(p=>p.Value.IsCompleted);
            if (pair.Key==null) return resized;
            requests.Remove(pair.Key);
            var bytes=pair.Value.Result;
            Texture2D texture=null;
            if (Images.Valid(bytes,1024))
            {
                texture=new Texture2D(BitConverter.ToInt32(bytes,0),BitConverter.ToInt32(bytes,4),TextureFormat.RGBA32,false)
                    { hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp };
                var pixels=new byte[bytes.Length-8];
                Buffer.BlockCopy(bytes,8,pixels,0,pixels.Length);
                texture.LoadRawTextureData(pixels);
                texture.Apply(false,true);
            }
            cache[pair.Key]=texture;
            recent.AddLast(pair.Key);
            while (cache.Count>72)
            {
                string id=recent.First.Value;
                if (cache[id]!=null) UnityEngine.Object.DestroyImmediate(cache[id]);
                cache.Remove(id); recent.RemoveFirst();
            }
            return true;
        }
        string hovered;
        bool touched;
        double started;
        int last=-1;
        Texture2D moving;
        sealed class Playback { public volatile Motion available; }
        Playback animation;
        System.Threading.CancellationTokenSource cancel;
        public void BeginFrame() { touched=false; zoomTarget=null; revealTarget=null; }
        public void EndFrame() { if (!touched && hovered!=null) Stop(); }
        public bool MotionTick()
        {
            var clip=animation?.available;
            if (clip==null || clip.frames.Count<2) return false;
            if (last<0) started=EditorApplication.timeSinceStartup;
            int ms=(int)(((EditorApplication.timeSinceStartup-started)*1000)%clip.Duration);
            int index=clip.ends.FindIndex(end=>end>ms);
            if (index<0 || index==last) return false;
            last=index;
            var bytes=clip.frames[index];
            if (moving==null) moving=new Texture2D(BitConverter.ToInt32(bytes,0),BitConverter.ToInt32(bytes,4),TextureFormat.RGBA32,false)
                { hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp };
            moving.SetPixelData(bytes,0,8);
            moving.Apply(false,false);
            return true;
        }
        public Texture2D Hover(string path,int edge,Limits limits)
        {
            if (string.IsNullOrEmpty(path) || !Motion.Candidate(path)) return null;
            if (hovered!=path)
            {
                Stop(); hovered=path;
                cancel=new System.Threading.CancellationTokenSource();
                var token=cancel.Token;
                var playback=animation=new Playback();
                _=Task.Run(async ()=>{
                    try
                    {
                        await Task.Delay(65,token).ConfigureAwait(false);
                        playback.available=Motion.Read(path,Math.Min(edge,384),limits,token,
                            progress:frames=>playback.available=frames);
                    }
                    catch { /* Keep the still preview for unsupported or cancelled images. */ }
                });
            }
            touched=true;
            return moving;
        }
        void Stop()
        {
            cancel?.Cancel(); cancel?.Dispose(); cancel=null;
            if (moving!=null) UnityEngine.Object.DestroyImmediate(moving);
            moving=null; hovered=null; animation=null; last=-1;
        }
        public void Dispose()
        {
            Stop();
            zooms.Clear(); zoomTarget=null;
            fades.Clear(); fading.Clear(); revealTarget=null;
            foreach (var v in cache.Values) if (v!=null) UnityEngine.Object.DestroyImmediate(v);
            cache.Clear(); recent.Clear(); requests.Clear();
        }
    }

    public sealed partial class ryToolbox
    {
        static readonly string[] Sorts={"Newest first","Oldest first","Purchase date","Added","Updated","Name","Creator","Price","Installed","Recently viewed"};
        static readonly string[] Scopes={"Auto","All","Avatars","Worlds"};
        bool collapsed, drawer, sidebarAnimating;
        float slide=-1, sidebarHeight;
        double slideTime;
        string tagQuery="";
        GUIStyle sidebarButton;
        string scrollingTitle;
        double scrollStarted;
        static string FitLabel(string text,GUIStyle style,float width)
        {
            float Size(string s)=>style.CalcSize(new GUIContent(s)).x;
            if (Size(text)<=width) return text;
            int lo=0,hi=text.Length;
            while (hi-lo>1)
            {
                int mid=(lo+hi)/2;
                if (Size(text.Substring(0,mid)+"…")<=width) lo=mid; else hi=mid;
            }
            if (lo>0 && char.IsHighSurrogate(text[lo-1])) lo--;
            return text.Substring(0,lo)+"…";
        }
        bool ConfirmAdult()
        {
            if (!SessionState.GetBool(AgeKey,false))
            {
                if (!EditorUtility.DisplayDialog(Title,"These products may contain suggestive imagery. Are you 18 or older?",
                    "Yes, I’m 18 or older","No")) return false;
                SessionState.SetBool(AgeKey,true);
            }
            filter.adultConfirmed=true;
            return true;
        }
        void CycleTag(string group,string tag)
        {
            if (group==Filter.Content && tag==Filter.Adult && !filter.ShowAdult && !ConfirmAdult()) return;
            filter.Cycle(group,tag);
            Results();
        }
        void ActiveFilters()
        {
            // One permanent row. Extra filters stay accessible without pushing down either pane.
            var row=EditorGUILayout.GetControlRect(false,20,GUILayout.ExpandWidth(true));
            if (Event.current.type==EventType.Layout) return;
            var labels=new List<(string key,string title)>();
            if (filter.category!="") labels.Add((null,filter.category));
            foreach (var kv in filter.states)
            {
                int separator=kv.Key.IndexOf('|');
                labels.Add((kv.Key,(kv.Value>0?"+ ":"− ")+Filter.Display(catalog.tagMap,kv.Key.Substring(0,separator),kv.Key.Substring(separator+1))));
            }
            if (filter.hiddenState>0 || (filter.hiddenState<0 && sidebarGroups.TryGetValue(Filter.Visibility,out var hidden) && hidden.Length>0))
                labels.Add((Filter.HiddenKey,(filter.hiddenState>0?"+ ":"− ")+Filter.Hidden));
            foreach (string tag in Filter.Warnings)
            {
                int value=filter.WarningState(tag);
                // Keep a positive filter removable if its last match was deleted.
                if (value>0 || (value<0 && sidebarGroups.TryGetValue(Filter.Content,out var present) && present.Contains(tag)))
                    labels.Add((Filter.Content+"|"+tag,(value>0?"+ ":"− ")+tag));
            }
            if (labels.Count==0)
            {
                GUI.Label(row,Tr("All Assets"),EditorStyles.centeredGreyMiniLabel);
                return;
            }
            void ClearOne(string key)
            {
                if (key==Filter.AdultKey && !filter.ShowAdult && !ConfirmAdult()) return;
                if (key==null) filter.category="";
                else filter.Remove(key);
                Results();
            }
            float x=row.x;
            for (int i=0;i<labels.Count;i++)
            {
                var chip=labels[i];
                var content=Tip(chip.title+"  ×","Remove "+chip.title+" and return it to neutral.");
                float width=EditorStyles.miniButton.CalcSize(content).x+7;
                if (x+width>row.xMax-(i+1<labels.Count?78:0))
                {
                    if (GUI.Button(new Rect(x,row.y,74,19),Tip("+"+(labels.Count-i)+" more","Choose a filter to remove"),EditorStyles.miniButton))
                    {
                        var menu=new GenericMenu();
                        foreach (var rest in labels.Skip(i))
                            menu.AddItem(new GUIContent(rest.title.Replace("/","∕")),false,()=>ClearOne(rest.key));
                        menu.ShowAsContext();
                    }
                    break;
                }
                if (GUI.Button(new Rect(x,row.y,width,19),content,EditorStyles.miniButton)) ClearOne(chip.key);
                x+=width+4;
            }
        }
        void Browser()
        {
            if (settings.roots.Count==0 || blocked)
            {
                gridWheel.Stop(); sideWheel.Stop();
                GUILayout.FlexibleSpace();
                GUILayout.Label("Your local library",EditorStyles.centeredGreyMiniLabel);
                GUILayout.Space(8);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (blocked) { if (Button("Retry configuration")) Refresh(); }
                    else if (Button("Choose library folders…","No default folders are added",210)) SettingsPage();
                    GUILayout.FlexibleSpace();
                }
                GUILayout.Space(6);
                GUILayout.Label("Choose a folder to start indexing local products.",EditorStyles.centeredGreyMiniLabel);
                GUILayout.FlexibleSpace();
                return;
            }
            bool narrow=position.width<620;
            bool show=narrow?drawer:!collapsed;
            // Budget one third of the row for controls, including spacing. Keep the
            // same layout for this event even if the user switches Grid/List below.
            bool showSize=!narrow && !settings.list;
            const int clearSearch=20, viewMode=70, scopeWidth=74, sortWidth=108, clearFilters=78;
            const int gap=4, minSlider=52, maxSlider=92;
            float budget=Mathf.Floor((position.width-8)/3f);
            int fixedWidth=clearSearch+viewMode+scopeWidth+sortWidth+clearFilters+gap*(showSize?6:5);
            bool oneRow=budget>=fixedWidth+(showSize?minSlider:0);
            GUILayout.Space(5);
            var previousFilter=filter;
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                filter.query=ryToolbox.Hint(EditorGUILayout.TextField(filter.query,EditorStyles.toolbarSearchField,GUILayout.ExpandWidth(true)),15,"Search products, creators and tags…","Search your library within the active filters. Clear the search to keep just the filters.");
                if (Button("×","Clear search",oneRow?clearSearch:22)) { filter.query=""; GUI.FocusControl(null); GUI.changed=true; }
                int mode=GUILayout.Toolbar(settings.list ? 1 : 0,new[]{Tip("Grid","Browse thumbnail cards."),Tip("List","Browse compact product rows.")},W(oneRow?viewMode:83));
                if ((mode==1)!=settings.list) { settings.list=mode==1; TrySave(settings); }
                if (oneRow) FilterControls();
            }
            if (!oneRow)
            {
                using var row=new EditorGUILayout.HorizontalScope();
                FilterControls();
            }

            void FilterControls()
            {
                var scope=Choice(filter.scope,Scopes,W(oneRow?scopeWidth:85));
                Hover("Auto follows the current project SDK. Changing scope clears individual compatibility filters.");
                if (scope!=filter.scope)
                {
                    filter.scope=scope;
                    foreach (var k in filter.states.Keys.Where(s=>s.StartsWith("Compatibility|")).ToArray()) filter.states.Remove(k);
                }
                filter.sort=Choice(filter.sort,Sorts,W(oneRow?sortWidth:116));
                Hover("Choose the order of the current results without changing your filters.");
                if (showSize)
                {
                    float sliderWidth=oneRow?Mathf.Min(maxSlider,budget-fixedWidth):maxSlider;
                    int size=Mathf.RoundToInt(GUILayout.HorizontalSlider(settings.cardSize,160,360,W(sliderWidth)));
                    Hover("Change the preferred width of grid cards. The number of columns adapts to the window.");
                    if (size!=settings.cardSize) { settings.cardSize=size; sizeChanged=true; }
                }
                if (!oneRow) GUILayout.FlexibleSpace();
                if (Button("Clear filters","Reset search, project scope and filters, including the default content warnings.",oneRow?clearFilters:85))
                { filter=new Filter {sort=filter.sort,adultConfirmed=SessionState.GetBool(AgeKey,false)}; filter.Bind(settings,catalog.tagMap); GUI.FocusControl(null); GUI.changed=true; }
            }
            if (sizeChanged && Event.current.rawType==EventType.MouseUp) { TrySave(settings); sizeChanged=false; }
            ActiveFilters();
            // Search, sort and size changes reuse the inventory. Clear filters resets warning visibility.
            if (EditorGUI.EndChangeCheck()) Results(updateSidebar:filter!=previousFilter);
            BrowserPanes(narrow,show);
        }
        bool sizeChanged;
        void BrowserPanes(bool narrow,bool show)
        {
            // Advance only on Layout. All events in a pass must see the same control tree.
            float target=show?1:0;
            if (Event.current.type==EventType.Layout)
            {
                double now=EditorApplication.timeSinceStartup;
                slide=slide<0?target:Mathf.MoveTowards(slide,target,(float)(now-slideTime)/.2f);
                slideTime=now;
                sidebarAnimating=slide!=target;
            }
            var body=GUILayoutUtility.GetRect(0,100000,0,100000,GUILayout.ExpandHeight(true),GUILayout.ExpandWidth(true));
            if (Event.current.type==EventType.Repaint && sidebarHeight!=body.height)
            {
                sidebarHeight=body.height;
                Repaint();
            }
            const float rail=30;
            bool right=settings.sidebarRight;
            float width=narrow?position.width-rail:Mathf.Clamp(position.width*.19f,238,286);
            float full=Mathf.Max(0,body.width-rail);
            float reveal=Mathf.Round(Mathf.SmoothStep(0,narrow?full:width,slide));
            if (slide<=0) sideWheel.Stop();
            if (slide>0)
            {
                // Slide a full-width panel behind the window edge. Labels never squeeze or wrap during motion.
                GUI.BeginGroup(new Rect(right?body.xMax-reveal:body.x,body.y,reveal,body.height));
                GUI.BeginGroup(new Rect(right?0:reveal-width,0,width,body.height));
                GUILayout.BeginArea(new Rect(0,0,width,sidebarHeight>0?sidebarHeight:position.height));
                Sidebar(width);
                GUILayout.EndArea();
                GUI.EndGroup();
                GUI.EndGroup();
            }
            float height=Mathf.Min(body.height,Mathf.Max(40,Mathf.Round(body.height*.2f)));
            var handle=new Rect(right?body.xMax-reveal-rail:body.x+reveal,body.center.y-height*.5f,rail,height);
            // Use the same skin as the category buttons, with a separately centered chevron.
            var face=new Rect(handle.x+2,handle.y,rail-4,height);
            sidebarButton??=new GUIStyle(EditorStyles.miniButton) { fixedHeight=0,fixedWidth=0,padding=new RectOffset() };
            bool toggle=GUI.Button(face,Tip("",show?"Collapse sidebar":"Expand sidebar"),sidebarButton);
            if (Event.current.type==EventType.Repaint && height>=24)
            {
                Vector3 center=face.center;
                float dx=show==right?5:-5;
                using var ink=new Handles.DrawingScope(EditorStyles.label.normal.textColor);
                Handles.DrawAAPolyLine(3.5f,center+new Vector3(-dx,-9),center+new Vector3(dx,0),center+new Vector3(-dx,9));
            }
            if (toggle)
            {
                if (narrow) drawer=!drawer; else collapsed=!collapsed;
                sidebarAnimating=true;
                slideTime=EditorApplication.timeSinceStartup;
                GUI.FocusControl(null);
                Remember(); Repaint(); GUIUtility.ExitGUI();
            }
            if (full<=reveal && Event.current.type==EventType.Repaint) gridWheel.Stop();
            if (Event.current.type==EventType.Layout || full<=reveal) return;
            // A narrow drawer slides the entire grid aside instead of reducing cards to slivers.
            var viewport=new Rect(right?body.x:handle.xMax,body.y,full-reveal,body.height);
            bool overGrid=mouseOverWindow==this && viewport.Contains(Event.current.mousePosition);
            GUI.BeginGroup(viewport);
            Grid(new Rect(narrow && right?-reveal:0,0,narrow?full:full-reveal,body.height),overGrid);
            GUI.EndGroup();
        }
        readonly WheelScroll gridWheel=new(),sideWheel=new(),pageWheel=new();
        Rect sideView,pageView;
        void ScrollWheel(WheelScroll wheel,Vector2 offset,Rect area,float content)
        {
            var e=Event.current;
            float max=Mathf.Max(0,content-area.height);
            if (e.type==EventType.ScrollWheel && e.delta.y!=0 && area.Contains(e.mousePosition) && GUIUtility.hotControl==0 && max>0)
            {
                wheel.Push(offset.y,e.delta.y,max,EditorApplication.timeSinceStartup);
                e.Use();
                Repaint();
            }
        }
        // Let embedded controls like the 3D preview consume wheel events first.
        void BeginPane(ref Vector2 offset,WheelScroll wheel,bool sidebar=false)
        {
            if (Event.current.type==EventType.Repaint)
                offset.y=wheel.Advance(offset.y,float.MaxValue,EditorApplication.timeSinceStartup);
            offset=sidebar ? GUILayout.BeginScrollView(offset,false,true,GUIStyle.none,GUI.skin.verticalScrollbar)
                : EditorGUILayout.BeginScrollView(offset);
            EditorGUILayout.BeginVertical();
        }
        void EndPane(Vector2 offset,WheelScroll wheel,ref Rect viewport,bool sidebar=false)
        {
            EditorGUILayout.EndVertical();
            var content=GUILayoutUtility.GetLastRect();
            if (Event.current.type==EventType.ScrollWheel)
                ScrollWheel(wheel,offset,new Rect(offset,viewport.size),content.yMax);
            if (sidebar) GUILayout.EndScrollView(); else EditorGUILayout.EndScrollView();
            if (Event.current.type==EventType.Repaint)
            {
                viewport=GUILayoutUtility.GetLastRect();
                if (content.yMax<=viewport.height) wheel.Stop();
            }
        }
        void Sidebar(float width)
        {
            using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox,W(width));
            sideScroll.x=0;
            BeginPane(ref sideScroll,sideWheel,true);
            using (new EditorGUILayout.VerticalScope(W(width-29)))
            {
            var button=new GUIStyle(EditorStyles.miniButton){ alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip,
                padding=new RectOffset(9,4,1,1),fixedHeight=22,stretchWidth=true };
            tagQuery=ryToolbox.Hint(EditorGUILayout.TextField(tagQuery,EditorStyles.toolbarSearchField,W(width-33)),15,"Find a filter…","Narrow the sidebar choices without filtering the products.");
            GUI.Label(GUILayoutUtility.GetLastRect(),Tip("","Search filter options by name, such as VN3, Android or NSFW."),GUIStyle.none);
            var groups=sidebarGroups;
            if (tagQuery=="" && Fold("categories","Browse",true))
            {
                var browse=new List<string>{"All Assets"};
                if (groups.TryGetValue("Library",out var attributes) && attributes.Contains("Favorites")) browse.Add("Favorites");
                if (groups.TryGetValue("Product type",out var categories)) browse.AddRange(categories);
                foreach (var label in browse)
                {
                    var category=label=="All Assets" ? "" : label;
                    using var categoryRow=new EditorGUILayout.HorizontalScope(W(width-33));
                    bool type=category!="" && category!="Favorites";
                    if (GUILayout.Toggle(filter.category==category,Tip(label,"Browse "+label+" within the active filters."),button,W(width-(type?66:33))) && filter.category!=category)
                    {
                        filter.category=category;
                        foreach (var k in filter.states.Keys.Where(s=>s.StartsWith("Product type|")).ToArray()) filter.states.Remove(k);
                        Results();
                    }
                    if (type)
                    {
                        filter.states.TryGetValue("Product type|"+category,out int state);
                        if (GUILayout.Button(Tip(state==0?"·":state==1?"+":"−","Cycle category include / exclude / neutral"),EditorStyles.miniButton,W(28),H(22)))
                        { filter.Cycle("Product type",category); Results(); }
                    }
                }
            }
            GUILayout.Space(5);
            bool licenseOpen=false;
            var map=catalog.tagMap;
            string tagSearch=map.Display(map.Key(tagQuery));
            foreach (var group in groups)
            {
                if (group.Value.Length==0 || (group.Key=="Product type" && tagQuery=="")) continue;
                string TitleFor(string t)=>Tr(Filter.Display(map,group.Key,t));
                var matches=group.Value.Where(t=>TitleFor(t).IndexOf(tagQuery,StringComparison.OrdinalIgnoreCase)>=0 ||
                    TitleFor(t).IndexOf(tagSearch,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                bool subLicense=group.Key is "License type" or "Usage terms" or "Commercial use" or "Public uploads";
                string heading=group.Key=="Library"?"Attributes":Words.Caption(group.Key);
                if (tagQuery=="")
                {
                    if (group.Key=="Licensing") licenseOpen=Fold("filtersLicensing","Licensing");
                    if (group.Key=="Licensing" || subLicense)
                    {
                        if (!licenseOpen) continue;
                        GUILayout.Label(group.Key=="Licensing"?"License Status":heading,EditorStyles.miniBoldLabel);
                    }
                    else if (!Fold("filters"+group.Key,heading)) continue;
                }
                else if (matches.Length==0) continue;
                else Heading(heading);
                foreach (var tag in matches)
                {
                    bool warning=group.Key==Filter.Content;
                    filter.states.TryGetValue(group.Key+"|"+tag,out int value);
                    if (warning) value=filter.WarningState(tag);
                    if (group.Key==Filter.Visibility) value=filter.hiddenState;
                    string tip=group.Key==Filter.Visibility?"− Exclude hidden products   · Show all   + Only hidden products. Resets on Unity restart.":warning
                        ? Filter.WarningText(tag)+"\n− Hide   · Show alongside other results   + Match this warning"
                        : group.Key=="Library" && tag==Filter.StoreLinks
                            ? "Checks References → Product across all merged locations.\n+ Has a product link   − Missing product links   · Any"
                        : group.Key=="Performance" ? TitleFor(tag)+"\nSelect one rank per platform. Different platforms must all match."
                        : TitleFor(tag)+"  ·  Include → Exclude → Neutral";
                    var old=GUI.backgroundColor;
                    if (value!=0) GUI.backgroundColor=value>0 ? new Color(.48f,.9f,.73f) : new Color(1f,.55f,.44f);
                    if (GUILayout.Button(Tip((value==1 ? "+  " : value<0 ? "−  " : "·  ")+TitleFor(tag),tip),button,W(width-33)))
                    { CycleTag(group.Key,tag); }
                    GUI.backgroundColor=old;
                }
            }
            if (Fold("matching","Matching Options"))
            {
                bool matchAll=EditorGUILayout.ToggleLeft(Tip("Match all features","Require every included feature, custom tag or attribute within each group."),filter.all,W(width-33));
                if (matchAll!=filter.all) { filter.all=matchAll; Results(); }
                Text("Click to include, exclude or clear. Exclusions always win.");
            }
            }
            EndPane(sideScroll,sideWheel,ref sideView,true);
        }
        void Grid(Rect bounds,bool overGrid)
        {
            if (visible.Count==0)
            {
                gridWheel.Stop();
                GUI.Label(bounds,Busy ? "Reading library…" : "No results. Clear filters or check enabled folders.",EditorStyles.centeredGreyMiniLabel);
                return;
            }
            float width=Math.Max(100,bounds.width-17);
            int columns=settings.list ? 1 : Math.Max(1,(int)(width/settings.cardSize));
            float cell=width/columns, height=settings.list ? 66 : Mathf.Clamp(cell*.68f,120,265)+88;
            int rows=(visible.Count+columns-1)/columns;
            if (overGrid) ScrollWheel(gridWheel,browserScroll,bounds,rows*height);
            if (Event.current.type==EventType.Repaint)
                browserScroll.y=gridWheel.Advance(browserScroll.y,rows*height-bounds.height,EditorApplication.timeSinceStartup);
            browserScroll=GUI.BeginScrollView(bounds,browserScroll,new Rect(0,0,width,rows*height));
            int start=Math.Max(0,(int)(browserScroll.y/height)-1)*columns;
            int end=Math.Min(visible.Count,((int)((browserScroll.y+bounds.height)/height)+2)*columns);
            for (int i=start;i<end;i++)
                Card(visible[i],new Rect((i%columns)*cell+3,(i/columns)*height+3,cell-6,height-6),overGrid);
            GUI.EndScrollView();
        }
        static Texture CategoryIcon(string category) => EditorGUIUtility.IconContent(category switch {
            "Avatars"=>"Avatar Icon","Worlds"=>"SceneAsset Icon","Animations"=>"AnimationClip Icon","Audio"=>"AudioClip Icon",
            Words.Surfaces=>"Material Icon","Shaders"=>"Shader Icon","Tools"=>"cs Script Icon",_=>"Prefab Icon" }).image;
        string pendingCard;
        double cardDeadline;
        void CompleteCardClick(double now)
        {
            if (pendingCard==null || now<cardDeadline) return;
            var target=VisibleProduct(pendingCard);
            pendingCard=null;
            if (target==null || Editing || focusedWindow!=this) return;
            Navigate(target); Repaint();
        }
        void ExpandImage(Rect rect,string path,GalleryDownload draft=null,bool gray=false)
        {
            var e=Event.current;
            if (!GUI.enabled || string.IsNullOrEmpty(path)) return;
            if (e.type==EventType.Repaint)
                GUI.Label(rect,Tip("","Double-click to open in the image viewer."),GUIStyle.none);
            if (e.type!=EventType.MouseDown || e.button!=0 || e.clickCount!=2 || !rect.Contains(e.mousePosition)) return;
            e.Use();
            ToolboxImageViewer.Open(path,settings.limits,draft,gray);
            GUIUtility.ExitGUI();
        }
        void Picture(Listing item,Rect rect,string path,int size,bool fit=false,string motion=null,bool? cardHover=null,ImageCrop previewCrop=null,bool original=false,Texture2D pending=null)
        {
            if (!cardHover.HasValue && pending==null && previewCrop==null && !blockExpand)
                ExpandImage(rect,path??item.Placeholder(catalog),gray:string.IsNullOrEmpty(path));
            if (Event.current.type!=EventType.Repaint) return;
            bool over=cardHover ?? (mouseOverWindow==this && rect.Contains(Event.current.mousePosition));
            float scale=cardHover.HasValue?images.CardScale(item.Data.id,over):1f;
            bool gray=string.IsNullOrEmpty(path);
            if (gray) path=item.Placeholder(catalog);
            bool blur=item.Obscure(settings);
            if (pending!=null)
            {
                if (blur && !over) { EditorGUI.DrawRect(rect,Color.gray); return; }
                blur=false;
            }
            var soft=blur?images.Get(path,96,settings.limits,gray:gray,blur:true):null;
            string key=blur?item.Data.id+"|"+(cardHover.HasValue?"card":size.ToString())+"|"+path:null;
            var sharp=!blur || (soft!=null && (over || images.Revealing(key)))
                ?pending??images.Get(path,size,settings.limits,gray:gray):null;
            float reveal=blur?(sharp==null?0:images.Reveal(key,over)):1;
            var crop=original || fit || gray?null:previewCrop??item.Crop(path);
            if (over && !gray && !item.Flashing && reveal>=1 && pending==null && previewCrop==null && !original)
                sharp=images.Hover(path.EndsWith(".gif",StringComparison.OrdinalIgnoreCase) || crop!=null?path:motion??path,size,settings.limits)??sharp;

            void Draw(Texture2D image,float alpha)
            {
                if (alpha<=0 || image==null) return;
                Color tint=GUI.color;
                GUI.color=new Color(tint.r,tint.g,tint.b,tint.a*alpha);
                if (crop!=null)
                {
                    var uv=crop.Region(rect.width*image.height/(rect.height*image.width),scale);
                    GUI.DrawTextureWithTexCoords(rect,image,new Rect(uv.x,uv.y,uv.w,uv.h),true);
                }
                else if (scale>1f)
                {
                    float aspect=rect.width*image.height/(rect.height*image.width);
                    float w=Mathf.Min(1f,aspect)/scale, h=Mathf.Min(1f,1f/aspect)/scale;
                    GUI.DrawTextureWithTexCoords(rect,image,new Rect((1-w)*.5f,(1-h)*.5f,w,h),true);
                }
                else GUI.DrawTexture(rect,image,fit ? ScaleMode.ScaleToFit : ScaleMode.ScaleAndCrop,true);
                GUI.color=tint;
            }
            // Never show a clear frame while the blurred thumbnail is loading.
            if (blur?soft!=null:sharp!=null)
            {
                // Keep the background bright through the dissolve, then remove
                // it at the end so transparent edges return to their original alpha.
                Draw(soft,Mathf.Clamp01((1-reveal)*8));
                Draw(sharp,reveal);
            }
            else
            {
                EditorGUI.DrawRect(rect,EditorGUIUtility.isProSkin ? new Color(.14f,.145f,.16f) : new Color(.77f,.78f,.8f));
                var icon=CategoryIcon(item.main.Category);
                float radius=16*scale;
                if (icon!=null) GUI.DrawTexture(new Rect(rect.center.x-radius,rect.center.y-radius,2*radius,2*radius),icon);
            }
        }
        static Color InstalledGreen => EditorGUIUtility.isProSkin ? new Color(.39f,.91f,.57f) : new Color(.05f,.42f,.18f);
        string ForBase(Listing item)
        {
            var bases=item.relations.Where(r=>r.kind is "Compatible With" or "Material or Texture For").Select(r=>catalog.Find(r.id))
                .Where(filter.Allowed).Distinct().Take(2).ToArray();
            return bases.Length==1?"For "+bases[0].Display:"";
        }
        void Card(Listing item,Rect rect,bool overGrid,bool forceGrid=false)
        {
            var data=item.Data;
            bool compact=settings.list && !forceGrid;
            var e=Event.current;
            var star=new Rect(rect.xMax-28,rect.y+5,23,22);
            if (rect.Contains(e.mousePosition) && e.type==EventType.ContextClick)
            {
                var menu=new GenericMenu();
                menu.AddItem(new GUIContent(Tr("View product")),false,()=>Navigate(item));
                if (!Busy && !item.main.unavailable)
                    menu.AddItem(new GUIContent(data.hideListing?"Show product":"Hide product"),false,()=>{
                        if (Busy || item.Data!=data) return;
                        var copy=Store.Copy(data);
                        copy.hideListing=!data.hideListing;
                        if (TrySave(copy)) { item.main.data=copy; Rebuild(); }
                    });
                var check=new GUIContent(Tr("Check installation status"));
                if (!Busy && item.packages.Any(p=>!p.info.nsfw || filter.ShowAdult))
                    menu.AddItem(check,false,()=>{ if (!Busy) Queue(item.packages,true); });
                else menu.AddDisabledItem(check);
                menu.AddItem(new GUIContent(Tr("Open in Explorer")),false,()=>Explorer(item));
                if (!item.main.unavailable && !Busy) menu.AddItem(new GUIContent(Tr("Edit metadata")),false,()=>Edit(item.main));
                menu.ShowAsContext(); e.Use();
            }
            var cover=new Rect(rect.x+2,rect.y+2,compact?56:rect.width-4,compact?56:rect.height-81);
            if (e.type==EventType.MouseDown && e.button==0 && rect.Contains(e.mousePosition) && !star.Contains(e.mousePosition))
            {
                string path=item.PreferredImage??item.Placeholder(catalog);
                if (path!=null && cover.Contains(e.mousePosition))
                {
                    // Only delay navigation over an expandable image. Titles remain immediate.
                    ExpandImage(cover,path,gray:item.PreferredImage==null);
                    pendingCard=data.id;
                    cardDeadline=EditorApplication.timeSinceStartup+.32;
                    e.Use();
                }
                else { Navigate(item); e.Use(); GUIUtility.ExitGUI(); }
            }
            GUI.Box(rect,Tip("",item.Display+(item.PreferredImage==null?"":"  ·  Double-click image to expand")+"\n"+item.CreditLine+"\n"+item.status+"  ·  "+item.dependency),EditorStyles.helpBox);
            Picture(item,cover,
                item.PreferredImage,settings.imageSize,false,item.motion,overGrid && rect.Contains(e.mousePosition));
            if (item.warnings.Length>0)
            {
                string warningLabel=item.warnings[0]+(item.warnings.Length>1?" +"+(item.warnings.Length-1):"");
                string tooltip=string.Join("\n",item.warnings.Select(Filter.WarningText));
                var style=EditorStyles.whiteBoldLabel;
                float space=compact?52:rect.width-38;
                if (style.CalcSize(new GUIContent(warningLabel)).x+10>space)
                    warningLabel=(item.Sensitive?"NSFW":"! "+item.warnings.Length);
                float width=Mathf.Min(space,style.CalcSize(new GUIContent(warningLabel)).x+10);
                var warning=new Rect(rect.x+4,rect.y+5,width,19);
                EditorGUI.DrawRect(warning,item.Sensitive?new Color(.62f,.16f,.13f,.96f):new Color(.48f,.27f,.06f,.96f));
                warning.x+=4; warning.width-=4;
                GUI.Label(warning,Tip(warningLabel,tooltip),style);
            }
            if (data.hideListing)
            {
                var flag=new Rect(rect.x+4,rect.y+(item.warnings.Length>0?26:5),51,18);
                EditorGUI.DrawRect(flag,new Color(.21f,.24f,.32f,.96f));
                GUI.Label(flag,"Hidden",new GUIStyle(EditorStyles.whiteMiniLabel){alignment=TextAnchor.MiddleCenter});
            }
            using (new EditorGUI.DisabledScope(Busy || item.main.unavailable))
                if (GUI.Button(star,Tip(data.favorite?"★":"☆","Toggle favorite"),EditorStyles.miniButton)) { Favorite(item); GUIUtility.ExitGUI(); }
            float x=rect.x+(compact?67:9), y=compact?rect.y+3:rect.yMax-76;
            if (e.type!=EventType.Repaint) return;
            GUIStyle CardStyle(GUIStyle basis,float light)
            {
                var s=new GUIStyle(basis){ clipping=TextClipping.Clip,wordWrap=false,richText=false };
                float tone=EditorGUIUtility.isProSkin?light:1-light;
                s.normal.textColor=s.hover.textColor=new Color(tone,tone,tone);
                return s;
            }
            var cardName=CardStyle(EditorStyles.boldLabel,.94f);
            var muted=CardStyle(EditorStyles.miniLabel,.78f);
            void Line(string text,GUIStyle style)
            {
                var bounds=new Rect(x,y,Mathf.Max(1,rect.xMax-x-(compact?30:7)),18);
                float length=style.CalcSize(new GUIContent(text)).x;
                if (style==cardName && length>bounds.width && overGrid && rect.Contains(e.mousePosition))
                {
                    double now=EditorApplication.timeSinceStartup;
                    if (scrollingTitle!=data.id) { scrollingTitle=data.id; scrollStarted=now; }
                    float travel=length-bounds.width;
                    float offset=Mathf.Clamp(((float)((now-scrollStarted)%(travel/28+1.45))-.45f)*28,0,travel);
                    GUI.BeginGroup(bounds);
                    GUI.Label(new Rect(-offset,0,length+1,18),text,style);
                    GUI.EndGroup();
                    Repaint();
                }
                else
                {
                    if (style==cardName && scrollingTitle==data.id) scrollingTitle=null;
                    GUI.Label(bounds,FitLabel(text,style,bounds.width),style);
                }
                y+=18;
            }
            string suffix=ForBase(item);
            if (suffix!="")
            {
                float after=x+cardName.CalcSize(new GUIContent(item.Display)).x+5;
                float size=EditorStyles.centeredGreyMiniLabel.CalcSize(new GUIContent(suffix)).x+2;
                if (after+size<rect.xMax-(compact?30:7))
                    GUI.Label(new Rect(after,y+1,size,17),suffix,EditorStyles.centeredGreyMiniLabel);
            }
            Line(item.Display,cardName);
            if (!compact) Line(Words.First(item.CreditLine,"Unknown creator"),CardStyle(EditorStyles.label,.83f));
            var classification=item.Classification;
            if (!compact && item.main.Compatibility!="Universal")
            {
                var sdk="  ·  "+Words.SDK(item.main.Compatibility);
                float room=rect.xMax-x-9-muted.CalcSize(new GUIContent(sdk)).x;
                if (room>24) classification=FitLabel(item.main.Category,muted,room)+sdk;
            }
            Line((compact ? item.CreditLine+"  ·  " : "")+classification,muted);
            var badge=new GUIStyle(muted);
            bool modified=item.status==InstallReport.Modified;
            if (modified || item.main.unavailable) badge.normal.textColor=EditorGUIUtility.isProSkin ? new Color(1,.72f,.34f) : new Color(.65f,.26f,0);
            else if (item.status=="Installed") badge.normal.textColor=InstalledGreen;
            string status=item.main.unavailable?"Unavailable":item.status=="Installation unknown"?"Not installed":item.status;
            Line(Tr(status)+(item.update?"  ·  Update":"")+(item.dependency=="Dependencies Missing"?"  ·  Missing dependencies":""),badge);
        }
    }
}
