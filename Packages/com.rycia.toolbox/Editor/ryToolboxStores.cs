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
        [NonSerialized] string translationEmail="",jinxxyInput="",gumroadInput="",itchInput="",patreonInput="";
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
            Heading("Patreon  ·  authorized posts");
            Text("Register a v2 client and paste your Creator’s Access Token, or an OAuth access token with campaigns.posts. Membership checks also use identity and identity.memberships. Keep tokens private. Never paste a client secret, refresh token or browser cookie.");
            if (Button("Patreon developer portal","Create or manage a v2 API client.",194)) Application.OpenURL("https://www.patreon.com/portal/registration/register-clients");
            Credential("Patreon token",ref patreonInput,ref s.patreonProtected);
            Text("Refresh reads individual linked posts. Restricted text stays in the current draft view. Access depends on Patreon permissions.");
            Heading("RedSim  ·  sim.red");
            Text("Paste an English or Japanese asset page in References. No key required.");
            if (Button("Browse RED_SIM assets","Open the official catalog.",194)) Application.OpenURL("https://sim.red/en/");
            Heading("Rycia  ·  rycia-soulblight.net");
            Text("For credited Rycia products, Refresh store info checks the public shop by title. An explicit /shop/ product link overrides the match. No key required.");
            Heading("BOOTH  ·  public listings");
            Text("No key required. Uses a limited, unofficial public JSON lookup. Some products may be unavailable.");
            if (Button("BOOTH guidelines")) Application.OpenURL("https://booth.pm/guidelines");
        }
        void Credential(string title,ref string input,ref string stored)
        {
            using var row=new EditorGUILayout.HorizontalScope();
            bool email=title=="Optional email";
            string help=(email?"MyMemory receives this contact email with translation requests for a higher daily allowance."
                :"Use your own "+title+". Save settings to apply it locally.")+" Leave empty to keep the saved value.";
            string hint=stored!=""?"Saved · enter a replacement…":email?"you@example.com":"Paste "+title+"…";
            input=Hint(EditorGUILayout.PasswordField(Tip(title,help),input??""),EditorGUIUtility.labelWidth,hint,help);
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
                var patreon=Seal(patreonInput,s.patreonProtected);
                var itch=Seal(itchInput,s.itchProtected);
                if (!string.IsNullOrWhiteSpace(translationEmail) && !MyMemory.ValidEmail(translationEmail.Trim()))
                { Info("Enter a valid MyMemory email address or leave the field empty."); return false; }
                s.translationEmailProtected=Seal(translationEmail,s.translationEmailProtected);
                s.patreonProtected=patreon;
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
                    bool next=GUI.Toggle(rect,expanded,Tip(summary,First(address,"Expand to enter the address and edit this reference.")),EditorStyles.foldoutHeader);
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

        void PatreonControls(StoreLink source,StoreResult report)
        {
            bool shop=source.id=="";
            var post=report?.patreon;
            if (post==null)
                Text(shop?"Shop purchases open in Patreon. Add a direct post link for API metadata.":
                    "Refresh store info with an authorized token. For locked content, use your browser to download files.");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (Button(shop?"Open shop item":"Open post","View attachments and downloads in your signed-in browser.",124))
                    Application.OpenURL(source.url);
                if (editingPart.data.selection.Count==0 && Button("Add downloaded file…","Copy a ZIP or Unity package to this product folder now. The original stays in place.",150))
                    PatreonPackage(null,null);
                GUILayout.FlexibleSpace();
            }
            if (post==null) return;
            if (post.creator!="")
                if (GUILayout.Button(post.creator,EditorStyles.linkLabel)) Application.OpenURL(post.creator);
            if (post.campaign!="")
            {
                if (Button("Check membership","Request your Patreon memberships. Only this campaign’s status and tiers are displayed in this draft.",155))
                {
                    var config=Store.Copy(settings);
                    Begin("Checking Patreon membership",token=>{
                        using var client=new StoreClient(config);
                        string status=client.PatreonMembership(post,token).GetAwaiter().GetResult();
                        return ()=>post.membership=status;
                    });
                    GUIUtility.ExitGUI();
                }
                if (post.membership!="") Text(post.membership+"  ·  Check the post for file access and licensing.");
            }
            if (post.privateText!="" && Fold("patreon"+source.id,"Restricted text  ·  view in this draft only"))
                Text(post.privateText);
            int index=0;
            foreach (string url in post.downloads)
            {
                var uri=new Uri(url);
                if (!Patreon.Cdn(uri))
                {
                    if (Button("Open attachment "+(++index),"Download on Patreon using the signed-in browser.",168)) Application.OpenURL(url);
                    continue;
                }
                using var row=new EditorGUILayout.HorizontalScope();
                if (Button("Download…","Save this linked file outside Unity. No token is sent to the file host.",100))
                    PatreonPackage(post,url);
                Text(Path.GetFileName(uri.AbsolutePath));
            }
        }

        void PatreonPackage(Patreon post,string url)
        {
            string project=Directory.GetCurrentDirectory();
            string local=post==null?EditorUtility.OpenFilePanelWithFilters("Choose a downloaded Patreon file","",
                new[]{"Unity packages and ZIP files","unitypackage,zip"}):"";
            if (post==null && local=="") return;
            string name=Path.GetFileName(post==null?local:new Uri(url).AbsolutePath);
            string target=EditorUtility.SaveFilePanel("Save a new file outside Unity",editingPart.Folder,name,"");
            if (target=="") return;
            if (File.Exists(target) || Under(Path.GetFullPath(target),project) || !CI.Equals(Path.GetExtension(name),Path.GetExtension(target)))
            { Info("Choose a new filename outside Unity with the same extension."); return; }
            Begin(post==null?"Copying downloaded package":"Downloading from Patreon",token=>{
                try
                {
                    if (post==null) Patreon.CopyPackage(local,target,project,token);
                    else post.Download(url,target,project,token);
                }
                catch (Exception) when (!token.IsCancellationRequested)
                { return ()=>Info("File unavailable or invalid. Check the ZIP or Unity package and try downloading from the post."); }
                return ()=>Info("File saved independently of your draft. Rescan the library after editing to see it.");
            });
            GUIUtility.ExitGUI();
        }

        void RedSimOffers(Product draft,StoreResult report)
        {
            if (report==null || !report.values.TryGetValue("Purchase pages",out var pages)) return;
            Text("Compare the edition before adding a store. A listing may sell a separate preset pack.");
            foreach (var url in pages.Split('\n'))
            {
                var offer=StoreLink.Read(new Link{url=url});
                if (offer==null) continue;
                using var row=new EditorGUILayout.HorizontalScope();
                if (Button("View "+offer.platform,url,107)) Application.OpenURL(url);
                bool linked=draft.links.Any(l=>CI.Equals(StoreLink.Read(l)?.url,offer.url));
                using (new EditorGUI.DisabledScope(linked))
                    if (Button(linked?"Added":"+ Add link","Append this exact product page to References.",90))
                    { StoreLink.AddProducts(draft,url); Changed(); GUIUtility.ExitGUI(); }
                Text(url);
            }
        }

        void LinkFields(Product d,Link l)
        {
            using (new EditorGUI.DisabledScope(manualLink==l))
                Field("URL",ref l.url,l.type=="Product"?"Use the direct product page, such as jinxxy.com/Shop/Item. Keep private order and download URLs out of this field.":"Paste the web address for this link.",
                    l.type=="Product"?"jinxxy.com/Shop/Item":"https://example.com/…");
            var source=StoreLink.Read(l);
            if (source==null)
            {
                Field(l.type=="Product"?"Platform":"Label",ref l.platform,"Optional display name for this link.");
                if (l.type=="Product" && l.url!="") Text("Store refresh supports BOOTH, Jinxxy, Gumroad, Rycia, itch.io, Neffertity, AllVRC, Nexyy, Kayceecore, Patreon, RedSim and shader.gay. Paste a Discord channel, thread or message URL here as a private reference.");
                return;
            }
            fetchReports.TryGetValue(source.url,out var report);
            if (report!=null) Text(report.error==""?"Refreshed in this draft.":report.error);
            if (source.platform=="itch.io" && report?.access.Length>0) ItchDownloads(report);
            if (source.platform=="Patreon") PatreonControls(source,report);
            if (source.platform=="RedSim")
            {
                if (Button("Open RedSim","View this asset in the RED_SIM catalog.",122)) Application.OpenURL(source.url);
                RedSimOffers(d,report);
            }
            if (source.platform=="Kayceecore")
            {
                Text("Use Refresh store info for this listing. If Payhip blocks access, save the public product page as HTML in your browser and import it here.");
                using var actions=new EditorGUILayout.HorizontalScope();
                if (Button("Open Kayceecore")) Application.OpenURL(source.url);
                if (Button("Import saved HTML…","Read public metadata only. The page must identify this product. Preview images are requested separately."))
                {
                    string path=EditorUtility.OpenFilePanelWithFilters("Saved Kayceecore product page","",new[]{"HTML","html,htm"});
                    if (path!="") RefreshStores(false,source,path);
                }
            }
            if (source.ReferenceOnly && source.platform!="Patreon")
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
                    var labels=report.choices.Select(x=>ProductLayout.OptionLabel(First(x.name,Tr("Unknown"))+"  ·  "+x.id)).Prepend("Choose your product…").ToArray();
                    int chosen=EditorGUILayout.Popup("My products",report.choices.FindIndex(x=>x.id==l.jinxxyId)+1,labels);
                    Hover("Choose the exact Jinxxy listing to fill its product ID in this draft.");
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
                Hover("Choose the field this value belongs to on the selected store page.");
                if (Metadata.Editable[manualField]==Metadata.Description) EditDescription(ref manualValue,"source");
                else manualValue=ryToolbox.Hint(EditorGUILayout.TextArea(manualValue,EditorStyles.textArea,GUILayout.MinHeight(65)),0,
                    ProductLayout.StoreExample(Metadata.Editable[manualField]),"Enter the selected store’s value. Add to draft lets you review it before saving.");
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
                Text("Default order   Jinxxy  ›  Gumroad  ›  BOOTH  ›  Rycia  ›  itch.io  ›  Neffertity  ›  Kayceecore  ›  Patreon  ›  RedSim. Release dates use the most sources, then the earliest date. Use a version to keep it selected across refreshes. Auto restores store priority.");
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
        static string Attribution(StoreFact fact)=>First(string.Join(" + ",fact.origins.OrderBy(o=>o.Rank)
            .Select(o=>First(o.platform,Tr("Unknown"))+(o.manual?" (manual)":"")+(o.current?"":" (previous)")).Distinct()),Tr("Unknown"));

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
                GUILayout.Label(Tip("Description",Help("Description")),EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();
                if (Button(preview?"Edit text":"Preview","Switch between Markdown source and formatted preview.",75))
                {
                    if (preview) folds.Remove("previewText"+id); else folds.Add("previewText"+id);
                    GUI.FocusControl(null); GUIUtility.ExitGUI();
                }
                if (Button("Copy Markdown","Copy the complete description with its original formatting.",110)) EditorGUIUtility.systemCopyBuffer=value;
            }
            if (preview) Markdown(value);
            else
            {
                GUI.SetNextControlName("description."+id);
                value=ryToolbox.Hint(EditorGUILayout.TextArea(value??"",new GUIStyle(EditorStyles.textArea){wordWrap=true,richText=false},GUILayout.MinHeight(68)),0,
                    id=="local"?"Describe this product…":ProductLayout.StoreExample("Description"),"Plain text and Markdown are supported. Choose Preview to see the formatted description.");
                if (focusDescription && id=="local" && Event.current.type==EventType.Repaint)
                {
                    focusDescription=false;
                    EditorGUI.FocusTextInControl("description.local");
                    scroll.y=Mathf.Max(0,GUILayoutUtility.GetLastRect().y-75);
                    Repaint();
                }
            }
        }
        readonly Dictionary<string,Task<MyMemory.Result>> translations=new();
        readonly HashSet<string> originals=new();
        readonly HashSet<Task<MyMemory.Result>> waitingTranslations=new();
        System.Threading.CancellationTokenSource translationStop;
        void ResetTranslations()
        {
            translationStop?.Cancel();
            translationStop?.Dispose();
            translationStop=null;
            translations.Clear(); originals.Clear(); waitingTranslations.Clear();
        }
        string Translated(string value)
        {
            if (!settings.translateDescriptions || Editing) return value;
            if (value.Length>32000)
            {
                Text("Description exceeds the translation limit.");
                return value;
            }
            string language=ToolboxLanguage.Codes[uiLanguage+1];
            string key=Store.Hash(language+"\n"+value);
            if (translations.TryGetValue(key,out var task) && task.Status==TaskStatus.RanToCompletion &&
                task.Result.retry!=default && DateTime.UtcNow>=task.Result.retry) translations.Remove(key);
            if (!translations.TryGetValue(key,out task))
            {
                if (translations.Count>=48)
                {
                    var done=translations.FirstOrDefault(x=>x.Value.IsCompleted).Key;
                    if (done==null) return value;
                    translations.Remove(done); originals.Remove(done);
                }
                var token=(translationStop??=new System.Threading.CancellationTokenSource()).Token;
                string email=settings.translationEmailProtected;
                translations[key]=task=Task.Run(()=>MyMemory.Translate(MyMemory.Folder,email,value,language,token));
            }
            if (!task.IsCompleted || waitingTranslations.Contains(task))
            {
                waitingTranslations.Add(task);
                GUILayout.Label("Translating…",EditorStyles.miniLabel);
                return value;
            }
            bool original=originals.Contains(key);
            var result=task.Status==TaskStatus.RanToCompletion?task.Result:null;
            if (result?.text==value) return value;
            bool failed=string.IsNullOrWhiteSpace(result?.text);
            using var row=new EditorGUILayout.HorizontalScope();
            GUILayout.Label(failed?(result?.error??"Translation unavailable"):original?"Original":"MyMemory · "+language,EditorStyles.miniLabel);
            if (result!=null && result.retry!=default) return value;
            if (Button(failed?"Retry":original?"Show translation":"Show original","The original Markdown stays unchanged.",125))
            {
                if (failed) translations.Remove(key);
                else if (original) originals.Remove(key); else originals.Add(key);
                GUIUtility.ExitGUI();
            }
            return failed || original?value:result.text;
        }
        bool productDescription;
        float flowHeight,pendingFlowHeight;
        string flowKey;
        int flowBreak;
        int FlowBreak(string value,float width,float height)
        {
            string key=width+"|"+height+"|"+value;
            if (key==flowKey) return flowBreak;
            flowKey=key;
            var style=new GUIStyle(EditorStyles.wordWrappedLabel){richText=true};
            bool Fits(int length)=>style.CalcHeight(new GUIContent(StoreMarkdown.Preview(value.Substring(0,length))),width)<=height;
            if (height<18) return flowBreak=0;
            if (Fits(value.Length)) return flowBreak=value.Length;
            int low=0,high=value.Length;
            while (high-low>1)
            {
                int mid=(low+high)/2;
                if (Fits(mid)) low=mid; else high=mid;
            }
            int end=low;
            while (end>0 && !char.IsWhiteSpace(value[end-1]) && !"。！？".Contains(value[end-1])) end--;
            if (end==0 && low>0 && value[low-1]>255) end=low;
            if (end>0 && char.IsHighSurrogate(value[end-1])) end--;
            return flowBreak=end;
        }
        void DescriptionView(string value,string id)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var source=value;
            value=Translated(value);
            bool full=value.Length<=550 || folds.Contains("full"+id);
            if (!productDescription)
            {
                using var row=new EditorGUILayout.HorizontalScope();
                if (value.Length>550 && Button(full?"Show less…":"Full description…","Toggle the full description.",122))
                {
                    if (full) folds.Remove("full"+id); else folds.Add("full"+id);
                    GUIUtility.ExitGUI();
                }
                GUILayout.FlexibleSpace();
                if (Button("Copy Markdown","Copy the full source, including links and formatting.",110)) EditorGUIUtility.systemCopyBuffer=source;
            }
            if (flowWidth>0)
            {
                // Measure after layout, reuse the split for a complete IMGUI event cycle.
                var anchor=GUILayoutUtility.GetRect(0,0);
                if (Event.current.type==EventType.Repaint)
                {
                    float available=Mathf.Max(0,galleryBottom-anchor.yMax-8);
                    if (Math.Abs(available-flowHeight)>1) { pendingFlowHeight=available; Repaint(); }
                }
                if (Event.current.type==EventType.Layout) flowHeight=pendingFlowHeight;
                int split=FlowBreak(value,flowWidth,flowHeight);
                overflowText=value.Substring(split).TrimStart();
                Markdown(value.Substring(0,split));
            }
            else Markdown(productDescription || full?value:value.Substring(0,550)+"…");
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
                var labels=options.Select((f,i)=>ProductLayout.OptionLabel((i+1)+"   "+Label(f))).ToArray();
                bool changed=GUI.changed;
                int index=EditorGUILayout.Popup(editing || field==Metadata.Description?"Source":field,options.IndexOf(selected),labels);
                Hover("Compare values from different sources. Selecting a source here only changes the displayed value.");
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
            if (!productDescription && (editing || field!=Metadata.Description || selected.origins.Any(o=>!string.IsNullOrEmpty(o.markdown))))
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

        void RefreshStores(bool mediaOnly=false,StoreLink saved=null,string htmlPath=null)
        {
            if (Busy) return;
            var draft=edit;
            var sources=saved!=null?new[]{saved}:RyciaShop.Sources(draft).Where(s=>!s.ReferenceOnly).ToArray();
            if (sources.Length==0 && draft.links.Any(l=>StoreLink.Read(l)?.platform=="Patreon"))
            { Info("Patreon shop items open in your browser. For API metadata, add a direct /posts/ link."); return; }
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
                    if (saved==null) reports.Add((source,client.Fetch(source,token).GetAwaiter().GetResult()));
                    else
                    {
                        try { reports.Add((source,StoreFields.Kayceecore(source,Store.Read(htmlPath),true))); }
                        catch { reports.Add((source,new StoreResult{error="Could not verify the saved Kayceecore page. Choose the matching public product HTML (UTF-8, up to 8 MB) or paste the description manually."})); }
                    }
                }
                return ()=>{
                    if (draft!=edit) return;
                    reading.Clear();
                    int loaded=0,videoSources=0;
                    var media=new List<string>();
                    foreach (var (source,result) in reports)
                    {
                        fetchReports[source.url]=result;
                        if (result.error!="" || result.choices.Count>0 || source.platform is "RedSim" or "Patreon")
                            foreach (var link in draft.links.Where(l=>StoreLink.Read(l)?.url==source.url)) openLinks.Add(link);
                        if (result.values.Count==0) continue;
                        if (result.adult)
                        {
                            if (!SessionState.GetBool(AgeKey,false))
                            {
                                if (!EditorUtility.DisplayDialog(Title,source.platform+" flags this product as potentially sensitive. Are you 18 or older?","Yes, I’m 18 or older","No"))
                                { result.patreon=null; result.error="Adult content skipped."; continue; }
                                SessionState.SetBool(AgeKey,true);
                                filter.adultConfirmed=true;
                            }
                            if (!Words.Split(draft.tags).Contains(Filter.Adult,Words.CI))
                                draft.tags=string.Join(", ",Words.Split(draft.tags+","+Filter.Adult));
                        }
                        try
                        {
                            if (source.platform=="shader.gay") StoreFields.ApplyShaderLinks(draft,result,mediaOnly);
                            if (source.platform is "RedSim" or "Patreon")
                            {
                                StoreFields.ApplyStoreVideos(draft,result);
                                if (!mediaOnly && source.platform=="RedSim") RedSim.AddReferences(draft,result);
                            }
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
