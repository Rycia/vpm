using System;
using System.IO;
using System.Threading.Tasks;
using static Rycia.Toolbox.Words;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Rycia.Toolbox
{
    public sealed partial class ryToolbox
    {
        [NonSerialized] string googleInput="",jinxxyInput="",gumroadInput="",itchInput="";
        readonly Dictionary<string,StoreResult> fetchReports=new();
        readonly Dictionary<string,StoreFact> reading=new();
        Link manualLink;
        string manualValue="";
        readonly HashSet<Link> openLinks=new();
        int manualField;

        void StoreSettings(Settings s)
        {
            if (!Fold("storeKeys","Store Connections  ·  API Credentials")) return;
            Text("Refresh store info requests listing data and supported previews. Automatic import lookup requests text only for matched products. Credentials are encrypted for this Windows account in the local config shown above. Leave a field blank to keep the saved key.");
            Heading("Jinxxy  ·  your own store");
            Text("Open your creator dashboard, create an API key with products_read only, and paste it below. Paste your description as Markdown under References.");
            if (Button("Jinxxy setup guide")) Application.OpenURL("https://support.jinxxy.com/hc/en-us/articles/28052364650637-How-can-I-access-the-Creator-API");
            Credential("Jinxxy API key",ref jinxxyInput,ref s.jinxxyProtected);
            Heading("Gumroad  ·  your own store");
            Text("In Settings > Advanced, create an application for your account. Use http://127.0.0.1 for the redirect URI, then Generate access token. Paste the token here. Keep the application secret private.");
            if (Button("Gumroad setup guide")) Application.OpenURL("https://gumroad.com/help/article/280-create-application-api");
            Credential("Gumroad token",ref gumroadInput,ref s.gumroadProtected);
            Heading("itch.io  ·  creator & owned projects");
            Text("Create a personal key under Settings > API keys. Keep it private. Refresh checks your projects, owned keys and file lists. Downloads require a separate click.");
            if (Button("itch.io API keys")) Application.OpenURL("https://itch.io/user/settings/api-keys");
            Credential("itch.io API key",ref itchInput,ref s.itchProtected);
            Heading("Rycia  ·  rycia-soulblight.net");
            Text("For credited Rycia products, Refresh store info checks the public shop by title. An explicit /shop/ product link overrides the match. No key required.");
            Heading("BOOTH  ·  public listings");
            Text("No key required. Uses a limited, unofficial public JSON lookup. Some products may be unavailable.");
            if (Button("BOOTH guidelines")) Application.OpenURL("https://booth.pm/guidelines");
        }
        void Credential(string title,ref string input,ref string stored)
        {
            using var row=new EditorGUILayout.HorizontalScope();
            input=ryToolbox.Hint(EditorGUILayout.PasswordField(Tip(title,"Paste to replace. Save settings to apply."),input??""),EditorGUIUtility.labelWidth);
            if (stored!="" && Button("Clear saved","Remove this credential when settings are saved.",90))
            { input=stored=""; Changed(); }
        }
        bool SaveCredentials(Settings s)
        {
            try
            {
                string Seal(string input,string existing)
                {
                    input=(input??"").Trim();
                    if (input=="") return existing;
                    if (input.Length>4096 || input.Any(c=>c<33 || c>126)) throw new ArgumentException();
                    return StoreCredentials.Seal(input);
                }
                var j=Seal(jinxxyInput,s.jinxxyProtected);
                var g=Seal(gumroadInput,s.gumroadProtected);
                var itch=Seal(itchInput,s.itchProtected);
                s.googleProtected=Seal(googleInput,s.googleProtected);
                s.itchProtected=itch; s.jinxxyProtected=j; s.gumroadProtected=g;
                return true;
            }
            catch { Info("Could not protect the credential. Check the token and Windows account. Settings were not saved."); return false; }
        }

        void LinkSection(Product d,string kind,string title,string help)
        {
            var links=d.links.Where(l=>l.type==kind).ToArray();
            var stores=kind=="Creator"?StoreLink.InferredStores(d):Array.Empty<string>();
            GUILayout.Space(5);
            using var section=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            GUILayout.Space(3);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(4);
                GUILayout.Label(Tip(title+"   ·   "+(links.Length+stores.Length),help),EditorStyles.boldLabel,GUILayout.Height(22));
                GUILayout.FlexibleSpace();
                if (kind=="Creator" && Button(folds.Contains("storeNames")?"Hide names":"Names…","Edit extra platform names used by search filters when a shop has no URL.",90))
                {
                    if (!folds.Add("storeNames")) folds.Remove("storeNames");
                    GUI.FocusControl(null); GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(Tip("+","Add a link. "+help),W(30),GUILayout.Height(22)))
                {
                    var link=new Link { type=kind };
                    d.links.Add(link); openLinks.Add(link); Changed(); GUI.FocusControl(null); GUIUtility.ExitGUI();
                }
            }
            if (kind=="Product")
            {
                GUILayout.Space(3);
                using var actions=new EditorGUILayout.HorizontalScope();
                if (Button("Paste links","Paste direct product URLs separated by spaces, commas or new lines."))
                {
                    int count=d.links.Count;
                    if (!StoreLink.AddProducts(d,EditorGUIUtility.systemCopyBuffer)) Info("Copy one or more product URLs first.");
                    else if (count==d.links.Count) Info("These product links are already listed.");
                    else { Changed(); GUI.FocusControl(null); GUIUtility.ExitGUI(); }
                }
                if (Button("Fetch store links","Check the latest index. GitHub Pages sees the full hash for possible matches. Only missing URLs are appended."))
                    FetchPackageLinks();
                if (Button(position.width<430?"Refresh":"Refresh store info","Read linked product pages and supported previews. Save to keep the changes."))
                    RefreshStores();
                GUILayout.FlexibleSpace();
            }
            foreach (var url in stores)
            {
                using var row=new EditorGUILayout.HorizontalScope();
                GUI.Label(GUILayoutUtility.GetRect(0,10000,20,20,GUILayout.ExpandWidth(true)),Tip(url,"Derived from a direct product link. Edit the product URL to change this store."),EditorStyles.miniLabel);
                if (Button("Copy","Copy storefront address",52)) EditorGUIUtility.systemCopyBuffer=url;
                if (Button("Open","Visit this storefront",52)) Application.OpenURL(url);
            }
            if (kind=="Product" && !string.IsNullOrEmpty(d.famId))
            {
                using var famRow=new EditorGUILayout.HorizontalScope();
                Text("Furality Asset Manager · "+d.famId);
                if (Button("Unlink","Forget this FAM match and source. Keep imported text, tags and images.",65))
                {
                    d.famId="";
                    d.sources=string.Join(", ",Split(d.sources).Where(x=>!CI.Equals(x,"Furality")));
                    Changed(); GUIUtility.ExitGUI();
                }
            }
            if (kind=="Creator" && folds.Contains("storeNames"))
                Field("Store names",ref d.sources,"Optional comma-separated platforms for filtering when no URL is available.");
            GUILayout.Space(3);
            foreach (var l in links)
            {
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                bool expanded=openLinks.Contains(l);
                using (new EditorGUILayout.HorizontalScope())
                {
                    var source=StoreLink.Read(l);
                    string name=Words.First(source?.platform,l.platform);
                    string address=Words.First(l.url,"New link");
                    string summary=(string.IsNullOrEmpty(name)?"":name+"   ·   ")+address;
                    var rect=GUILayoutUtility.GetRect(0,10000,20,20,GUILayout.ExpandWidth(true));
                    bool changed=GUI.changed;
                    // EditorGUI.Foldout constrains labels to EditorGUIUtility.labelWidth.
                    bool next=GUI.Toggle(rect,expanded,Tip(summary,address),EditorStyles.foldoutHeader);
                    GUI.changed=changed;
                    if (next!=expanded)
                    {
                        if (next) openLinks.Add(l); else openLinks.Remove(l);
                        GUI.FocusControl(null); GUIUtility.ExitGUI();
                    }
                    if (Button("−","Remove this link from the draft. Saved source history stays available.",27))
                    {
                        openLinks.Remove(l); d.links.Remove(l);
                        if (kind=="Product" && !d.links.Any(x=>x.type=="Product")) d.skipAutoLinks=true;
                        if (manualLink==l) { manualLink=null; manualValue=""; }
                        Changed(); GUI.FocusControl(null); GUIUtility.ExitGUI();
                    }
                }
                if (expanded) LinkFields(d,l);
            }
        }

        void ItchDownloads(StoreResult report)
        {
            Text(report.access+"  ·  Check creator terms for usage rights. File comparisons use names and sizes only.");
            foreach (var file in report.downloads)
            {
                using var row=new EditorGUILayout.HorizontalScope();
                Text(file.name+"  ·  "+file.version+"  "+file.updated+"  ·  "+file.Local(editingPart.files));
                using var disabled=new EditorGUI.DisabledScope(Busy);
                if (!Button("Download…","Save this file without importing it. Choose a new filename outside the project.",90)) continue;
                string target=EditorUtility.SaveFilePanel("Save itch.io download",editingPart.Folder,file.name,"");
                if (target=="") continue;
                if (File.Exists(target) || Under(Path.GetFullPath(target),Directory.GetCurrentDirectory()) ||
                    !CI.Equals(Path.GetExtension(target),Path.GetExtension(file.name)))
                { Info("Use a new file outside the Unity project with the original extension."); continue; }
                var config=Store.Copy(settings);
                Begin("Downloading from itch.io",token=>{
                    using var client=new StoreClient(config);
                    try { client.Download(file,target,token).GetAwaiter().GetResult(); }
                    catch (Exception) when (!token.IsCancellationRequested)
                    { return ()=>Info("Download unavailable or incomplete. Check account permissions or use the product page."); }
                    return ()=>Info("Download saved. Rescan after editing to find new files in the library.");
                });
                GUIUtility.ExitGUI();
            }
        }

        void LinkFields(Product d,Link l)
        {
            using (new EditorGUI.DisabledScope(manualLink==l))
                Field("URL",ref l.url,l.type=="Product"?"Use the direct product page, such as jinxxy.com/Shop/Item. Keep private order and download URLs out of this field.":"Paste the web address for this link.");
            var source=StoreLink.Read(l);
            if (source==null)
            {
                Field(l.type=="Product"?"Platform":"Label",ref l.platform,"Optional display name for this link.");
                if (l.type=="Product" && l.url!="") Text("Store refresh supports BOOTH, Jinxxy, Gumroad, Rycia, itch.io, Neffertity, AllVRC and Nexyy. Paste a Discord channel, thread or message URL here as a private reference.");
                return;
            }
            fetchReports.TryGetValue(source.url,out var report);
            if (report!=null) Text(report.error==""?"Refreshed in this draft.":report.error);
            if (source.platform=="itch.io" && report?.access.Length>0) ItchDownloads(report);
            if (source.ReferenceOnly)
            {
                Text(source.platform=="Discord"?"Private reference. Opens in Discord when you choose. Excluded from store requests and database exports.":
                    "Reference only. Enter your own details below and add direct purchase URLs as separate Product entries.");
                if (Button("Open on "+source.platform)) Application.OpenURL(source.url);
            }
            if (source.platform=="Jinxxy")
            {
                Text("Copy the product ID from your Jinxxy creator dashboard to refresh listing details. For the description, paste Markdown below.");
                Field("Jinxxy product ID",ref l.jinxxyId,"Optional on first refresh. Choose from your authorized products if the link uses a custom slug.");
                if (report!=null && report.choices.Count>0)
                {
                    var labels=report.choices.Select(x=>x.name+"  ·  "+x.id).Prepend("Choose your product…").ToArray();
                    int chosen=EditorGUILayout.Popup("My products",report.choices.FindIndex(x=>x.id==l.jinxxyId)+1,labels);
                    if (chosen>0) l.jinxxyId=report.choices[chosen-1].id;
                }
            }
            if (manualLink!=l)
            {
                using var row=new EditorGUILayout.HorizontalScope();
                using var disabled=new EditorGUI.DisabledScope(manualLink!=null);
                if (Button("Paste Markdown","Paste the description from the clipboard for review."))
                {
                    manualLink=l; manualField=Array.IndexOf(Metadata.Editable,Metadata.Description);
                    folds.Remove("previewTextsource"); manualValue=EditorGUIUtility.systemCopyBuffer??""; Changed();
                    GUIUtility.ExitGUI();
                }
                if (Button("Enter source details","Record information manually, even without creator access."))
                { folds.Remove("previewTextsource"); manualLink=l; manualField=0; manualValue=""; GUIUtility.ExitGUI(); }
            }
            else
            {
                Text("Use only information you have permission to save. Dates use YYYY-MM-DD.");
                manualField=EditorGUILayout.Popup("Source field",manualField,Metadata.Editable);
                if (Metadata.Editable[manualField]==Metadata.Description) EditDescription(ref manualValue,"source");
                else manualValue=ryToolbox.Hint(EditorGUILayout.TextArea(manualValue,EditorStyles.textArea,GUILayout.MinHeight(65)));
                using var row=new EditorGUILayout.HorizontalScope();
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(manualValue)))
                    if (Button("Add to draft"))
                    {
                        string field=Metadata.Editable[manualField];
                        try
                        {
                            if ((field=="Released" || field=="Updated") && !DateTime.TryParseExact(manualValue.Trim(),"yyyy-MM-dd",
                                System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))
                                throw new ArgumentException();
                            Metadata.Record(d,source.platform,source.url,new Dictionary<string,string>{{field,manualValue}},true);
                            manualValue=""; manualLink=null; reading.Remove(d.id+field); Changed();
                            Info("Added to the store comparison. Save to keep changes.");
                        }
                        catch { Info("Check the source text and try again."); }
                        GUIUtility.ExitGUI();
                    }
                if (Button("Discard entry")) { manualLink=null; manualValue=""; GUIUtility.ExitGUI(); }
            }
        }

        void StorePanel(Product d)
        {
            LinkSection(d,"Product","Product","Direct purchase or download pages for this product. Use one entry per listing. Refresh reads supported pages.");
            foreach (var report in fetchReports.Where(p=>p.Key.StartsWith(RyciaShop.Catalog,StringComparison.Ordinal) && p.Value.error!=""))
                Text(report.Value.error);
            LinkSection(d,"Documentation","Documentation","Setup instructions, manuals, tutorials and support articles.");
            LinkSection(d,"Creator","Store","Creator storefronts are inferred from supported product URLs. Add a shop manually if needed.");
            LinkSection(d,"License","License","Terms of use or licensing details for this product.");
            LinkSection(d,"Other","Other","Additional references, community pages or support channels.");
            if (d.storeFacts.Count>0 && Fold("storeHistory","Compare Store Information",true))
            {
                Text("Default order   Jinxxy  ›  Gumroad  ›  BOOTH  ›  Rycia  ›  itch.io  ›  Neffertity. Release dates use the most sources, then the earliest date. Use a version to keep it selected across refreshes. Auto restores store priority.");
                foreach (string field in Fields(d))
                {
                    var count=d.storeFacts.Count(f=>f.field==field && f.origins.Count>0);
                    if (!Fold("compare"+d.id+field,field+"   ·   "+(count==1?"1 value":count+" versions")+"   ·   "+Attribution(Metadata.Preferred(d,field)),field==Metadata.Description)) continue;
                    using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                    var selected=Compare(d,field,true);
                    var preferred=Metadata.Preferred(d,field);
                    string local=Metadata.LocalValue(d,field);
                    bool different=Metadata.Maps(field) && local!=selected.value;
                    if (different) Text(field==Metadata.Description?"The product description differs from this version.":"Current product value   ·   "+(local==""?"Blank":local));
                    using var row=new EditorGUILayout.HorizontalScope();
                    if (Button("Use this version",Metadata.Maps(field)?"Replace the draft product field and pin this version.":"Pin this value in Information."))
                    {
                        Metadata.Select(d,field,selected); Changed(); GUIUtility.ExitGUI();
                    }
                    if ((preferred.pinned || different) && Button("Auto","Return to the highest priority source and update this field."))
                    {
                        Metadata.Select(d,field,null); reading.Remove(d.id+field); Changed(); GUIUtility.ExitGUI();
                    }
                }
            }
        }

        static IEnumerable<string> Fields(Product d)=>d.storeFacts.Where(f=>f.origins.Count!=0).Select(f=>f.field).Distinct()
            .OrderBy(f=>f==Metadata.Description?0:1).ThenBy(f=>f);
        static string Attribution(StoreFact fact)=>string.Join(" + ",fact.origins.OrderBy(o=>o.Rank)
            .Select(o=>o.platform+(o.manual?" (manual)":"")+(o.current?"":" (previous)")).Distinct());

        readonly Dictionary<string,string> markdownCache=new();
        void Markdown(string source)
        {
            if (string.IsNullOrEmpty(source)) return;
            if (!markdownCache.TryGetValue(source,out var rich))
            {
                if (markdownCache.Count>=8) markdownCache.Clear();
                markdownCache[source]=rich=StoreMarkdown.Preview(source);
            }
            GUILayout.Label(rich,new GUIStyle(EditorStyles.wordWrappedLabel){richText=true});
        }
        void EditDescription(ref string value,string id)
        {
            bool preview=folds.Contains("previewText"+id);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Description",EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();
                if (Button(preview?"Edit text":"Preview","Switch between Markdown source and formatted preview.",75))
                {
                    if (preview) folds.Remove("previewText"+id); else folds.Add("previewText"+id);
                    GUI.FocusControl(null); GUIUtility.ExitGUI();
                }
                if (Button("Copy Markdown","Copy the complete description with its original formatting.",110)) EditorGUIUtility.systemCopyBuffer=value;
            }
            if (preview) Markdown(value);
            else value=ryToolbox.Hint(EditorGUILayout.TextArea(value??"",new GUIStyle(EditorStyles.textArea){wordWrap=true,richText=false},GUILayout.MinHeight(68)));
        }
        readonly Dictionary<string,Task<string>> translations=new();
        readonly HashSet<string> originals=new();
        readonly HashSet<Task<string>> waitingTranslations=new();
        Texture2D translationBadge;
        void TranslationBadge()
        {
            if (translationBadge==null)
            {
                translationBadge=new Texture2D(2,2){hideFlags=HideFlags.HideAndDontSave};
                translationBadge.LoadImage(Convert.FromBase64String(GoogleBadgePng),true);
            }
            var rect=GUILayoutUtility.GetRect(translationBadge.width+8,translationBadge.height+8);
            EditorGUI.DrawRect(rect,Color.white);
            GUI.DrawTexture(new Rect(rect.x+4,rect.y+4,translationBadge.width,translationBadge.height),translationBadge);
            if (GUI.Button(rect,GUIContent.none,GUIStyle.none)) Application.OpenURL("https://translate.google.com/");
        }
        // Official color-regular.png from Google's Cloud Translation attribution kit.
        const string GoogleBadgePng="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";
        string Translated(string value)
        {
            if (string.IsNullOrWhiteSpace(settings.googleProtected) || Editing) return value;
            if (value.Length>32000)
            {
                Text("Description exceeds the translation limit.");
                return value;
            }
            string language=ToolboxLanguage.Codes[uiLanguage+1];
            string key=Store.Hash(language+"\n"+value);
            if (!translations.TryGetValue(key,out var task))
            {
                if (translations.Count>=48)
                {
                    var done=translations.FirstOrDefault(x=>x.Value.IsCompleted).Key;
                    if (done==null) return value;
                    translations.Remove(done); originals.Remove(done);
                }
                translations[key]=task=StoreClient.TranslateDescription(settings.googleProtected,value,language);
            }
            if (!task.IsCompleted || waitingTranslations.Contains(task))
            {
                waitingTranslations.Add(task);
                GUILayout.Label("Translating…",EditorStyles.miniLabel);
                return value;
            }
            bool original=originals.Contains(key);
            bool failed=task.IsFaulted || task.IsCanceled || string.IsNullOrWhiteSpace(task.Result);
            using var row=new EditorGUILayout.HorizontalScope();
            if (!failed && !original) TranslationBadge();
            GUILayout.Label(failed?"Check Google key, billing, quota or connection":original?"Original":"Automatic · "+language,EditorStyles.miniLabel);
            if (Button(failed?"Retry":original?"Show translation":"Show original","The original Markdown stays unchanged.",125))
            {
                if (failed) translations.Remove(key);
                else if (original) originals.Remove(key); else originals.Add(key);
                GUIUtility.ExitGUI();
            }
            return failed || original?value:task.Result;
        }
        void DescriptionView(string value,string id)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var source=value;
            value=Translated(value);
            bool full=value.Length<=550 || folds.Contains("full"+id);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (value.Length>550 && Button(full?"Show less…":"Full description…","Toggle the full description.",122))
                {
                    if (full) folds.Remove("full"+id); else folds.Add("full"+id);
                    GUIUtility.ExitGUI();
                }
                GUILayout.FlexibleSpace();
                if (Button("Copy Markdown","Copy the full source, including links and formatting.",110)) EditorGUIUtility.systemCopyBuffer=source;
            }
            Markdown(full?value:value.Substring(0,550)+"…");
        }

        StoreFact Compare(Product d,string field,bool editing)
        {
            string key=d.id+field;
            var options=Metadata.Choices(d,field).ToList();
            var preferred=Metadata.Preferred(d,field);
            if (!reading.TryGetValue(key,out var selected) || !options.Contains(selected)) selected=preferred;
            string Label(StoreFact fact)=>Attribution(fact)+(fact==preferred?(fact.pinned?"  ·  Pinned":"  ·  Default"):"");
            if (options.Count>1)
            {
                var labels=options.Select((f,i)=>(i+1)+"   "+Label(f)).ToArray();
                bool changed=GUI.changed;
                int index=EditorGUILayout.Popup(editing || field==Metadata.Description?"Source":field,options.IndexOf(selected),labels);
                GUI.changed=changed;
                selected=reading[key]=options[index];
            }
            else if (!editing) GUILayout.Label((field==Metadata.Description?"":field+"   ·   ")+Label(selected),EditorStyles.miniBoldLabel);
            if (field==Metadata.Description) DescriptionView(selected.value,key);
            else
            {
                if (field=="Videos")
                {
                    foreach (string url in selected.value.Split('\n'))
                        if (StoreLink.Web(url)!="") LinkButton("Open video preview in browser",StoreLink.Web(url));
                }
                else Text(selected.value);
                if (editing && Button("Copy value","Copy the selected store value as plain text.",90)) EditorGUIUtility.systemCopyBuffer=selected.value;
            }
            if (editing || field!=Metadata.Description || selected.origins.Any(o=>!string.IsNullOrEmpty(o.markdown)))
                foreach (var src in selected.origins)
                {
                    using var row=new EditorGUILayout.HorizontalScope();
                    Text(src.url+"   "+src.seen.Split('T')[0]);
                    if (!string.IsNullOrEmpty(src.markdown) && src.markdown!=selected.value &&
                        Button("Copy "+src.platform,"Same words, original source formatting.",110))
                        EditorGUIUtility.systemCopyBuffer=src.markdown;
                }
            return selected;
        }

        void RefreshStores(bool mediaOnly=false)
        {
            if (Busy) return;
            var draft=edit;
            var sources=RyciaShop.Sources(draft).Where(s=>!s.ReferenceOnly).ToArray();
            if (sources.Length==0 || sources.Length>12)
            { Info("Provide 1–12 supported product links for this location."); return; }
            if (sources.Any(s=>s.platform=="Nexyy") && !EditorUtility.DisplayDialog("Nexyy requires age 18+",
                "Confirm you are 18 or older to request public listing metadata from Nexyy.","I am 18 or older","Skip Nexyy"))
            {
                sources=sources.Where(s=>s.platform!="Nexyy").ToArray();
                if (sources.Length==0) return;
            }
            Settings config;
            try { config=Store.Configuration(); }
            catch { Info("Could not read local API settings."); return; }
            fetchReports.Clear();
            Begin("Reading linked stores",token=>{
                using var client=new StoreClient(config);
                var reports=new List<(StoreLink source,StoreResult result)>();
                foreach (var source in sources)
                {
                    token.ThrowIfCancellationRequested();
                    activity="Reading "+source.platform+"  ·  "+(reports.Count+1)+" / "+sources.Length;
                    reports.Add((source,client.Fetch(source,token).GetAwaiter().GetResult()));
                }
                return ()=>{
                    if (draft!=edit) return;
                    reading.Clear();
                    int loaded=0,videoSources=0;
                    var media=new List<string>();
                    foreach (var (source,result) in reports)
                    {
                        fetchReports[source.url]=result;
                        if (result.error!="" || result.choices.Count>0)
                            foreach (var link in draft.links.Where(l=>StoreLink.Read(l)?.url==source.url)) openLinks.Add(link);
                        if (result.values.Count==0) continue;
                        if (result.adult)
                        {
                            if (!SessionState.GetBool(AgeKey,false))
                            {
                                if (!EditorUtility.DisplayDialog(Title,source.platform+" flags this product as potentially sensitive. Are you 18 or older?","Yes, I’m 18 or older","No"))
                                { result.error="Adult content skipped."; continue; }
                                SessionState.SetBool(AgeKey,true);
                                filter.adultConfirmed=true;
                            }
                            if (!Words.Split(draft.tags).Contains(Filter.Adult,Words.CI))
                                draft.tags=string.Join(", ",Words.Split(draft.tags+","+Filter.Adult));
                        }
                        try
                        {
                            if (mediaOnly)
                            {
                                if (result.values.TryGetValue("Videos",out string videos) && !string.IsNullOrWhiteSpace(videos))
                                {
                                    Metadata.Record(draft,source.platform,source.url,new Dictionary<string,string>{{"Videos",videos}},fillOnly:true);
                                    videoSources++; SyncDirty();
                                }
                                media.AddRange(GalleryIndex.MediaUrls(source.platform,result));
                                loaded++;
                                continue;
                            }
                            Metadata.Record(draft,source.platform,source.url,result.values);
                            if (source.platform==RyciaShop.Platform && !draft.links.Any(l=>StoreLink.Read(l)?.url==source.url))
                                draft.links.Add(new Link { platform=RyciaShop.Platform,url=source.url });
                            foreach (var link in draft.links.Where(l=>StoreLink.Read(l)?.url==source.url))
                            {
                                link.platform=source.platform=="BOOTH"?"Booth":source.platform;
                                if (source.platform=="Jinxxy") link.jinxxyId=result.values["Product ID"];
                            }
                            var urls=GalleryIndex.MediaUrls(source.platform,result);
                            if (source.platform==RyciaShop.Platform) media.InsertRange(0,urls);
                            else media.AddRange(urls);
                            loaded++; Changed();
                        }
                        catch { result.error="Could not compare this store’s text."; }
                    }
                    scroll=Vector2.zero;
                    Info($"Loaded {loaded} of {reports.Count} links. "+(reports.Any(x=>x.result.error!="")?"Check the messages by each link. ":"")+
                        (loaded>0?"Review the draft and save to keep changes.":""));
                    if (mediaOnly && media.Count==0) Info(videoSources>0?"Video preview links available under References. Save to keep them.":"No accessible previews found. Check product URLs and store connections under References.");
                    else FetchGallery(media,true);
                };
            });
        }
    }
}
