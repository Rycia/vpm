using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    public sealed partial class ryToolbox : EditorWindow
    {
        const string AgeKey="Rycia.AssetToolbox.AgeConfirmed";
        const string Title="Rycia's Toolbox";
        readonly Catalog catalog=new();
        readonly HashSet<string> reported=new(), folds=new();
        readonly Queue<Package> inspectionQueue=new();
        readonly Dictionary<string,long> viewed=new();
        List<Listing> visible=new();
        Scan scan=new();
        Settings settings,preferences;
        Product edit;
        Listing page;
        Part editingPart;
        Filter filter=new();
        string notice="", prefsKey, selectedId;
        Dictionary<string,string[]> sidebarGroups=new();
        bool blocked, dirty, refreshProject, forceInspect;
        double nextScan, nextPrefs;
        Vector2 scroll, browserScroll, sideScroll;
        int photo;
        Task<Action> task;
        CancellationTokenSource stop;
        volatile string activity;
        string scanSummary="";
        double summaryUntil;
        readonly Thumbnails images=new();
        readonly ModelView viewer=new();
        bool Busy => task!=null || checking!=null || inspectionQueue.Count!=0;
        bool Editing => edit!=null || preferences!=null;
        static GUILayoutOption W(float n) => GUILayout.Width(n);
        static GUILayoutOption H(float n) => GUILayout.Height(n);
        static int uiLanguage;
        static string Tr(string label)=>ToolboxLanguage.Translate(label,uiLanguage);
        static GUIContent Tip(string text,string help) => new(Tr(text),help);
        static bool Button(string label,string tip="",float width=0) => width>0 ?
            GUILayout.Button(Tip(label,tip),W(width)) : GUILayout.Button(Tip(label,tip));
        static GUIStyle SectionTitle=>new GUIStyle(EditorStyles.boldLabel) {
            fontSize=14, fixedHeight=0, alignment=TextAnchor.MiddleLeft, clipping=TextClipping.Clip
        };
        static void SectionDivider()
        {
            GUILayout.Space(8);
            var line=GUILayoutUtility.GetRect(0,10000,1,1,GUILayout.ExpandWidth(true));
            if (Event.current.type==EventType.Repaint)
                EditorGUI.DrawRect(line,new Color(.5f,.5f,.5f,.36f));
            GUILayout.Space(3);
        }
        static void Heading(string label)
        {
            SectionDivider();
            GUILayout.Label(Tip(label,label),SectionTitle,H(22));
        }
        static void Text(string text)
        {
            if (!string.IsNullOrWhiteSpace(text)) GUILayout.Label(text,EditorStyles.wordWrappedLabel);
        }
        static string Choice(string value,IEnumerable<string> items,params GUILayoutOption[] options)
            => ChoiceWithLabel(value,items,null,options);

        static string ChoiceWithLabel(string value,IEnumerable<string> items,string emptyLabel,params GUILayoutOption[] options)
        {
            var names=items.Distinct().ToList();
            if (!names.Contains(value)) names.Add(value);
            string LabelFor(string n)=>string.IsNullOrWhiteSpace(n) ? emptyLabel : Tr(n)==n ? Caption(n) : Tr(n);
            var labels=names.Select(n=>ProductLayout.OptionLabel(LabelFor(n),Tr("Unknown"))).ToArray();
            return names[EditorGUILayout.Popup(names.IndexOf(value),labels,options)];
        }
        bool Fold(string id,string label,bool open=false,bool section=false)
        {
            bool was=folds.Contains(id)^open;
            float height=section?25:21;
            var rect=GUILayoutUtility.GetRect(0,10000,height,height,GUILayout.ExpandWidth(true));
            bool changed=GUI.changed;
            var style=section?new GUIStyle(EditorStyles.foldoutHeader){fontSize=14,fixedHeight=0}:EditorStyles.foldoutHeader;
            bool now=GUI.Toggle(rect,was,Tip(label,was?"Collapse "+label:"Expand "+label),style);
            GUI.changed=changed;
            if (now!=was && !folds.Add(id)) folds.Remove(id);
            return now;
        }
        [MenuItem("Rycia/Toolbox")]
        public static void Open() => GetWindow<ryToolbox>().Show();
        void OnEnable()
        {
            wantsMouseMove=true;
            wantsMouseEnterLeaveWindow=true;
            titleContent=new GUIContent(Title);
            minSize=new Vector2(360,310);
            prefsKey="Rycia.AssetToolbox."+Store.Hash(Application.dataPath);
            try
            {
                filter=Store.Parse<Filter>(EditorPrefs.GetString(prefsKey,"{}")) ?? new Filter();
                collapsed=EditorPrefs.GetBool(prefsKey+".collapsed",false);
                foreach (var kv in Store.Parse<Dictionary<string,long>>(EditorPrefs.GetString(prefsKey+".history","{}"))) viewed[kv.Key]=kv.Value;
            }
            catch { filter=new Filter(); }
            ReadSettings();
            filter.Restore(SessionState.GetBool(AgeKey,false),settings);
            filter.hiddenState=SessionState.GetInt(prefsKey+".hidden",-1);
            EditorApplication.update+=Tick;
            EditorApplication.projectChanged+=ProjectChanged;
            Project();
            if (!blocked && settings.roots.Any(r=>r.enabled)) Refresh();
        }
        void ReadSettings()
        {
            try { settings=Store.Configuration(); blocked=false; }
            catch { settings??=new Settings(); blocked=true; Warn("Cannot read shared settings. Repair or restore the config and retry. Writes are disabled."); }
        }
        void ProjectChanged() => refreshProject=true;
        void Project()
        {
            refreshProject=false;
            catalog.registry.Clear();
            foreach (var p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages() ?? Array.Empty<UnityEditor.PackageManager.PackageInfo>())
                catalog.registry[p.name]=p.version;
            // A .unitypackage import (including FinalIK Stub) need not have a VPM registration.
            catalog.legacyAssets.Clear();
            foreach (var pair in KnownAssets.Ids)
            {
                string key=pair.Value;
                if (catalog.registry.ContainsKey(key) || catalog.legacyAssets.Contains(key)) continue;
                string path=AssetDatabase.GUIDToAssetPath(pair.Key);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(KnownAssets.Shaders.Contains(key)?".shader":".cs",StringComparison.OrdinalIgnoreCase)) continue;
                if (AssetDatabase.AssetPathToGUID(path,AssetPathToGUIDOptions.OnlyExistingAssets)==pair.Key)
                    catalog.legacyAssets.Add(key);
            }
            bool avatar=catalog.registry.ContainsKey("com.vrchat.avatars"),world=catalog.registry.ContainsKey("com.vrchat.worlds");
            catalog.project=avatar==world ? "Mixed / unknown" : avatar ? "Avatars" : "Worlds";
        }
        void OnDisable()
        {
            StopBatch();
            afterCancel=null;
            StopFingerprints();
            ClearDownloads();
            EditorApplication.update-=Tick;
            EditorApplication.projectChanged-=ProjectChanged;
            stop?.Cancel(); task=null; pendingImport=null; inspectionQueue.Clear(); checking=null;
            viewer.Dispose(); images.Dispose();
            ResetTranslations();
            if (prefsKey!=null) Remember();
        }
        void Remember()
        {
            EditorPrefs.SetBool(prefsKey+".collapsed",collapsed);
            EditorPrefs.SetString(prefsKey,Store.Json(filter));
            EditorPrefs.SetString(prefsKey+".history",Store.Json(viewed));
            nextPrefs=0;
        }
        void Info(string message) { notice=message; Repaint(); }
        void Warn(string message)
        {
            Info(message);
            if (reported.Add(message)) Debug.LogWarning("["+Title+"] "+message);
        }
        bool TrySave(Record record)
        {
            try { Store.Save(record); return true; }
            catch (Store.Conflict) { Warn("Another editor changed this record. Cancel and refresh before editing again."); }
            catch { Warn("Could not save. Check the location, write access and metadata format."); }
            return false;
        }
        void Begin(string label,Func<CancellationToken,Action> job)
        {
            stop=new CancellationTokenSource();
            var token=stop.Token;
            activity=label;
            task=Task.Run(()=>job(token),token);
        }
        void Refresh(string root=null,bool rebuild=false)
        {
            if (Busy || Editing) return;
            ReadSettings();
            if (blocked) return;
            StopBatch();
            StopFingerprints();
            verifyExternal=null;
            notice=scanSummary="";
            summaryUntil=0;
            var snapshot=Store.Copy(settings);
            var old=scan.parts;
            Begin("Reading library",token=>
            {
                var result=new Scanner(snapshot,old,token,s=>activity=s,root,rebuild).Run();
                return ()=>
                {
                    var known=old.SelectMany(p=>p.packages).Where(p=>p.inspection!=null || p.sha256!=null)
                        .GroupBy(p=>p.Signature).ToDictionary(g=>g.Key,g=>g.First());
                    foreach (var p in result.parts.SelectMany(i=>i.packages))
                        if (!rebuild && known.TryGetValue(p.Signature,out var source))
                        { p.sha256=source.sha256; p.versionGroup=settings.lookupPackageLinks?source.versionGroup:null; p.inspection=source.inspection; p.status=source.status; p.exact=source.exact; p.report=source.report; }
                    tree=null; branches=null; documents.Clear(); viewer.Dispose();
                    if (root!=null) result.placeholders.AddRange(scan.placeholders.Where(p=>!Under(p.Folder,root)));
                    scan=result;
                    Rebuild();
                    if (result.warnings.Count>0) Warn(string.Join("  ·  ",result.warnings.Select(w=>w.Key+" ("+w.Value+")")));
                    scanSummary=$"Indexed {catalog.items.Count:N0} products in {scan.parts.Count:N0} locations.";
                    images.Dispose();
                    nextScan=EditorApplication.timeSinceStartup+settings.refreshMinutes*60;
                    QueueCached();
                    StartFingerprints(rebuild);
                };
            });
        }
        void Rebuild()
        {
            catalog.Build(scan,settings,filter.ShowAdult);
            filter.Bind(settings,catalog.tagMap);

            page=catalog.Find(selectedId);
            if (page!=null && !filter.Allowed(page)) { page=null; selectedId=null; viewer.Dispose(); }
            Results(false);
        }
        readonly System.Random coverRandom=new();
        void Results(bool reset=true,bool updateSidebar=true)
        {
            SessionState.SetInt(prefsKey+".hidden",filter.hiddenState);
            if (reset) { gridWheel.Stop(); pendingCard=null; }
            if (catalog.allowAdult!=filter.ShowAdult) { Rebuild(); if (reset) browserScroll=Vector2.zero; return; }
            if (updateSidebar) sidebarGroups=filter.SidebarGroups(catalog,settings);
            visible=filter.Results(catalog,viewed).ToList();
            if (reset || updateSidebar) foreach (var item in visible) item.RotateCover(coverRandom);
            if (reset) browserScroll=Vector2.zero;
            nextPrefs=EditorApplication.timeSinceStartup+1;
            Repaint();
        }
        void Tick()
        {
            if (waitingTranslations.Any(t=>t.IsCompleted)) Repaint();
            if (iconWarning) { iconWarning=false; Warn("Product saved. Could not set the Windows folder icon. Check the image and folder permissions."); }
            if (pageWheel.Active || gridWheel.Active || sideWheel.Active) Repaint();
            if (images.Tick() | images.MotionTick()) Repaint();
            if (sidebarAnimating && page==null && !Editing && !blocked && settings.roots.Count!=0) Repaint();
            var now=EditorApplication.timeSinceStartup;
            CompleteCardClick(now);
            // Wait for the cached manifest and installation checks queued by Refresh.
            if (scanSummary!="")
            {
                if (summaryUntil==0 && !Busy) { summaryUntil=now+10; Repaint(); }
                else if (summaryUntil!=0 && now>=summaryUntil) { scanSummary=""; Repaint(); }
            }
            if (nextPrefs!=0 && now>=nextPrefs) Remember();
            if (task!=null)
            {
                if (!task.IsCompleted) { Repaint(); return; }
                var completed=task;
                task=null;
                try
                {
                    if (!stop.IsCancellationRequested) completed.GetAwaiter().GetResult()?.Invoke();
                    else Cancelled();
                }
                catch (OperationCanceledException) { Cancelled(); }
                catch { pendingImport=null; Warn("Operation failed. Check file access, archive format and safety limits."); }
                Repaint();
                return;
            }
            if (checking!=null) { CheckBatch(); return; }
            if (inspectionQueue.Count>0) { InspectNext(); return; }
            if (afterCancel!=null)
            {
                var action=afterCancel; afterCancel=null; action(); Repaint(); return;
            }
            if (Editing) return;
            if (!blocked) BatchTick();
            if (!blocked && UpdatePackageLinks(now)) return;
            if (refreshProject)
            {
                Project();
                foreach (var pkg in scan.parts.SelectMany(p=>p.packages).Where(p=>p.inspection!=null && (!p.info.nsfw || filter.ShowAdult)))
                { pkg.status="Installation unknown"; pkg.exact=false; pkg.report=null; inspectionQueue.Enqueue(pkg); }
                forceInspect=false;
                Rebuild();
            }
            else if (batch==null && fingerprints==null && !blocked && nextScan>0 && now>=nextScan && settings.refreshMinutes>0 && page==null)
            { nextScan=0; Refresh(); }
        }
        void Cancelled()
        {
            scanSummary="Cancelled.";
            summaryUntil=EditorApplication.timeSinceStartup+10;
            Repaint();
        }
        void CancelTasks()
        {
            stop?.Cancel();
            if (task==null) Cancelled();
            checking=null; pendingImport=null; verifyExternal=null; inspectionQueue.Clear();
            foreach (var listing in catalog.items) listing.Installation();
            foreach (var listing in catalog.items) listing.Index(catalog);
            Results(false);
            nextScan=EditorApplication.timeSinceStartup+Math.Max(1,settings.refreshMinutes)*60;
        }
        Action afterCancel;
        void NavigateWhenReady(Action action)
        {
            if (!Busy) action();
            else
            {
                CancelTasks();
                if (task==null) action();
                else { afterCancel=action; activity="Stopping background work…"; }
            }
            GUIUtility.ExitGUI();
        }
        void SetFolderIcon(string folder,string source)
        {
            try { FolderIcon.Set(folder,source,settings.limits); }
            catch { iconWarning=true; }
        }
        bool iconWarning;
        void OnGUI()
        {
            if (settings==null) return;
            if (Event.current.type==EventType.Layout) waitingTranslations.RemoveWhere(t=>t.IsCompleted);
            uiLanguage=ToolboxLanguage.Resolve((preferences??settings).language,
                System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            if (Event.current.rawType is EventType.MouseDown or EventType.ScrollWheel or EventType.KeyDown) pendingCard=null;
            if (Event.current.rawType==EventType.MouseDown)
            {
                gridWheel.Stop(); sideWheel.Stop(); pageWheel.Stop();
            }
            if (Editing || page!=null) { gridWheel.Stop(); sideWheel.Stop(); }
            else pageWheel.Stop();
            if (Event.current.type==EventType.MouseMove || Event.current.type==EventType.MouseLeaveWindow) Repaint();
            if (Event.current.type==EventType.Repaint) images.BeginFrame();
            EditorGUIUtility.labelWidth=Mathf.Clamp(position.width*.29f,105,172);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (Editing)
                {
                    string heading=edit==null?Tr("Library Settings"):"Editing "+Words.First(edit.name,"Untitled")+
                        (edit.MainCreator==""?"":" By "+edit.MainCreator);
                    GUILayout.Label(new GUIContent(FitLabel(heading,EditorStyles.boldLabel,Mathf.Max(10,position.width-200)),heading),
                        EditorStyles.boldLabel,GUILayout.MinWidth(1));
                    GUILayout.FlexibleSpace();
                    if (Button(edit!=null && !dirty?"Done":"Cancel",edit!=null && !dirty?"Return to the product":"Discard changes",82)) { if (Discard()) { if (Busy) CancelTasks(); GUIUtility.ExitGUI(); } }
                    using (new EditorGUI.DisabledScope(Busy))
                        if (Button("Save","Save to disk",82)) { Commit(stayOpen:true); GUIUtility.ExitGUI(); }
                }
                else
                {
                    if (page!=null && GUILayout.Button("‹  "+Tr("Library"),EditorStyles.toolbarButton)) { Navigate(null); GUIUtility.ExitGUI(); }
                    GUILayout.Label(page==null ? Title : page.main.Category,EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (page==null && !blocked && settings.roots.Count>0)
                    {
                        using var disabled=new EditorGUI.DisabledScope(Busy);
                        if (GUILayout.Button(Tip("Check installations ▾","Compare packages with this Unity project."),EditorStyles.toolbarButton))
                        {
                            var menu=new GenericMenu();
                            void Option(string label,IEnumerable<Listing> listings)
                            {
                                var packages=listings.SelectMany(i=>i.packages).Where(p=>filter.ShowAdult || !p.info.nsfw).Distinct().ToArray();
                                var entry=new GUIContent(Tr(label)+" ("+packages.Length+" packages)");
                                if (packages.Length==0) menu.AddDisabledItem(entry);
                                else menu.AddItem(entry,false,()=>{ if (!Busy) Queue(packages,true); });
                            }
                            Option("Current results",visible);
                            Option("Entire library",catalog.items.Where(filter.Allowed));
                            menu.ShowAsContext();
                        }
                    }
                    if (page!=null && !page.main.unavailable && GUILayout.Button(Tr("Edit Mode"),EditorStyles.toolbarButton))
                    {
                        var selected=page.main;
                        NavigateWhenReady(()=>Edit(selected));
                    }
                    if (GUILayout.Button(new GUIContent(EditorGUIUtility.IconContent("Refresh").image,"Stop current work and refresh the library"),EditorStyles.toolbarButton,W(28)))
                        NavigateWhenReady(()=>Refresh());
                    if (GUILayout.Button(new GUIContent(EditorGUIUtility.IconContent("SettingsIcon").image,"Shared settings"),EditorStyles.toolbarButton,W(28)))
                        NavigateWhenReady(SettingsPage);
                }
            }
            if (!Busy && notice!="")
            {
                using var row=new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                Text(notice);
                GUILayout.FlexibleSpace();
                if (Button("×","Dismiss",22)) notice="";
            }
            if (Editing)
            {
                if (edit!=null) using (new EditorGUI.DisabledScope(Busy)) EditTabs();
                BeginPane(ref scroll,pageWheel);
                EditorGUI.BeginChangeCheck();
                using (new EditorGUI.DisabledScope(Busy))
                    if (preferences!=null) SettingsGUI(); else EditGUI();
                if (EditorGUI.EndChangeCheck()) SyncDirty();
                EndPane(scroll,pageWheel,ref pageView);
            }
            else if (page!=null) Detail();
            else Browser();
            if ((!Editing && page==null) || Busy || batch!=null || scanSummary!="") Footer();
            if (Event.current.type==EventType.Repaint) images.EndFrame();
        }
        void Footer()
        {
            var row=GUILayoutUtility.GetRect(0,100000,20,20,GUILayout.ExpandWidth(true));
            if (Event.current.type==EventType.Layout) return;
            GUI.Box(row,GUIContent.none,EditorStyles.toolbar);
            row.xMin+=5; row.xMax-=5;
            var style=new GUIStyle(EditorStyles.miniLabel){clipping=TextClipping.Clip,wordWrap=false};
            float Width(string text)=>Mathf.Ceil(style.CalcSize(new GUIContent(text)).x)+2;
            string count=$"{visible.Count:N0} / {catalog.items.Count:N0} products";
            string mode=catalog.project+"  ·  "+filter.scope;
            string status=Busy?activity:batch!=null?(Editing?"Store fetch paused":batch.Status):fingerprints!=null?fingerprints.status:scanSummary;
            if (Busy || batch!=null || fingerprints!=null)
            {
                var cancel=new Rect(row.xMax-54,row.y+1,54,18);
                if (GUI.Button(cancel,Tip("Cancel","Stop background work"),EditorStyles.toolbarButton))
                { if (Busy) { afterCancel=null; CancelTasks(); } else if (batch!=null) { StopBatch(); Rebuild(); Info("Store fetch stopped. Saved changes were kept."); } else StopFingerprints(); GUIUtility.ExitGUI(); }
                row.xMax=cancel.x-6;
            }
            float left=Mathf.Min(Width(count),row.width*.46f);
            float right=Mathf.Min(Width(mode),row.width*.4f);
            GUI.Label(new Rect(row.x,row.y,left,row.height),Tip(count,count),style);
            style.alignment=TextAnchor.MiddleRight;
            GUI.Label(new Rect(row.xMax-right,row.y,right,row.height),Tip(mode,mode),style);
            row.xMin+=left+8; row.xMax-=right+8;
            if (string.IsNullOrEmpty(status) || row.width<28) return;
            style.alignment=TextAnchor.MiddleCenter;
            string label=status;
            if (Width(label)>row.width)
            {
                int lo=0,hi=label.Length;
                while (lo<hi)
                {
                    int mid=(lo+hi+1)/2;
                    if (Width(status.Substring(0,mid)+"…")<=row.width) lo=mid;
                    else hi=mid-1;
                }
                label=status.Substring(0,lo).TrimEnd()+"…";
            }
            GUI.Label(row,Tip(label,status),style);
        }
        Listing VisibleProduct(string id)
        {
            var found=catalog.Find(id);
            return filter.Allowed(found)?found:null;
        }
        void Navigate(Listing destination)
        {
            if (destination!=null && !filter.Allowed(destination)) return;
            famSession=null; famListing=null; famFiles=Array.Empty<object>();
            pendingCard=null; pageWheel.Stop();
            viewer.Dispose(); previewMessage=""; tree=null; branches=null; revealed.Clear(); documents.Clear(); versionFilter="All versions"; tagsExpanded=false; mediaStart=photo=0; galleryAlpha=0; galleryHover=false; scroll=Vector2.zero;
            reading.Clear(); selectedId=destination?.Data.id; page=destination;
            if (page!=null)
            {
                photo=Math.Max(0,page.gallery.IndexOf(page.PreferredImage));
                mediaStart=photo;
                viewed[selectedId]=DateTime.UtcNow.Ticks;
                nextPrefs=EditorApplication.timeSinceStartup+1;
            }
            else Results(false);
            if (Event.current!=null) GUI.FocusControl(null);
        }
        void Favorite(Listing item)
        {
            var copy=Store.Copy(item.Data);
            copy.favorite=!copy.favorite;
            if (TrySave(copy)) { item.main.data=copy; item.Index(catalog); Results(false); }
        }
    }
}
