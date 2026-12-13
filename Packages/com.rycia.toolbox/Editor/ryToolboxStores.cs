using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Rycia.Toolbox
{
    public sealed partial class ryToolbox
    {
        [NonSerialized] string jinxxyInput="",gumroadInput="";
        readonly Dictionary<string,StoreResult> fetchReports=new();
        readonly Dictionary<string,StoreFact> reading=new();
        Link manualLink;
        string manualValue="", storePaste="";
        bool ApplyStorePaste(Product d)
        {
            if (string.IsNullOrWhiteSpace(storePaste)) return true;
            if (!StoreLink.AddProducts(d,storePaste)) { Info("Check the product addresses. Separate links with spaces or new lines."); return false; }
            storePaste="";
            GUI.FocusControl(null);
            Changed();
            return true;
        }
        int manualField;

        void StoreSettings(Settings s)
        {
            if (!Fold("storeKeys","Store connections  ·  API credentials")) return;
            Text("Only Refresh store info contacts stores. Credentials are encrypted for this Windows account in the local config shown above. Leave a field blank to keep the saved key.");
            Heading("Jinxxy  ·  your own store");
            Text("Open your creator dashboard, create an API key with products_read only, and paste it below. Jinxxy currently omits descriptions. Add your own text under Stores.");
            if (Button("Jinxxy setup guide")) Application.OpenURL("https://support.jinxxy.com/hc/en-us/articles/28052364650637-How-can-I-access-the-Creator-API");
            Credential("Jinxxy API key",ref jinxxyInput,ref s.jinxxyProtected);
            Heading("Gumroad  ·  your own store");
            Text("In Settings > Advanced, create an application for your account. Use http://127.0.0.1 for the redirect URI, then Generate access token. Paste the token here. Keep the application secret private.");
            if (Button("Gumroad setup guide")) Application.OpenURL("https://gumroad.com/help/article/280-create-application-api");
            Credential("Gumroad token",ref gumroadInput,ref s.gumroadProtected);
            Heading("Rycia  ·  rycia-soulblight.net");
            Text("For credited Rycia products, Refresh store info checks the public shop by title. An explicit /shop/ product link overrides the match. No key required.");
            Heading("BOOTH  ·  public listings");
            Text("No key required. Uses a limited, unofficial public JSON lookup. Some products may be unavailable.");
            if (Button("BOOTH guidelines")) Application.OpenURL("https://booth.pm/guidelines");
        }
        void Credential(string title,ref string input,ref string stored)
        {
            using var row=new EditorGUILayout.HorizontalScope();
            input=EditorGUILayout.PasswordField(Tip(title,"Paste to replace. Save settings to apply."),input??"");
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
                s.jinxxyProtected=j; s.gumroadProtected=g;
                return true;
            }
            catch { Info("Could not protect the credential. Check the token and Windows account. Settings were not saved."); return false; }
        }

        void StorePanel(Product d)
        {
            Heading("Store information");
            if (manualLink!=null && !d.links.Contains(manualLink)) { manualLink=null; manualValue=""; }
            GUILayout.Label(Tip("Product links","Paste one or more store pages separated by spaces, commas or new lines. Example: jinxxy.com/Rycia/sombre rycia-soulblight.net/shop/sombre/"));
            storePaste=EditorGUILayout.TextArea(storePaste,GUILayout.MinHeight(36));
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(storePaste)))
                    if (Button("+ Add links","Create a separate editable entry for each product link.") && ApplyStorePaste(d))
                        GUIUtility.ExitGUI();
                if (Button("Refresh store info","Check linked stores and review the draft before saving. No license keys, purchases or files are sent.") && ApplyStorePaste(d))
                    RefreshStores();
            }
            if (RyciaShop.Eligible(d))
            {
                foreach (var report in fetchReports.Where(p=>p.Key.StartsWith(RyciaShop.Catalog,StringComparison.Ordinal) && p.Value.error!=""))
                    Text(report.Value.error);
            }
            Field("Other stores",ref d.sources,"Optional extra platform labels without a product link. Separate names with commas.");
            Rows(d.links,"Store & documentation links",l=>{
                using (new EditorGUI.DisabledScope(manualLink==l))
                    Pick("Kind",ref l.type,new[]{"Product","Creator","Documentation","License","Other"});
                using (new EditorGUI.DisabledScope(manualLink==l))
                    Field("URL",ref l.url,"Example: booth.pm/en/items/12345, jinxxy.com/Shop/Item or shop.gumroad.com/l/item");
                var source=StoreLink.Read(l);
                if (source==null)
                {
                    Field("Platform",ref l.platform);
                    if (l.type=="Product" && l.url!="") Text("Store refresh supports BOOTH, Jinxxy, Gumroad and Rycia product pages.");
                    return;
                }
                if (source.platform==RyciaShop.Platform && !RyciaShop.Eligible(d))
                { Text("Rycia shop refresh requires a Rycia creator or contributor credit."); return; }
                l.platform=source.platform=="BOOTH"?"Booth":source.platform;
                Text(source.platform);
                fetchReports.TryGetValue(source.url,out var report);
                if (report!=null) Text(report.error==""?"Refreshed in this draft.":report.error);
                if (source.platform=="Jinxxy")
                {
                    Text("The Jinxxy API omits descriptions. Use Enter source details for text you have permission to keep.");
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
                    if (manualLink==null && Button("+  Enter source details","Record information you are allowed to use, even without creator access."))
                    { manualLink=l; manualField=0; manualValue=""; }
                }
                else
                {
                    Text("Use only information you have permission to save. Dates use YYYY-MM-DD.");
                    manualField=EditorGUILayout.Popup("Source field",manualField,Metadata.Editable);
                    manualValue=EditorGUILayout.TextArea(manualValue,EditorStyles.textArea,GUILayout.MinHeight(65));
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
                    if (Button("Close")) { manualLink=null; manualValue=""; }
                }
            });
            if (d.storeFacts.Count>0)
            {
                Text("Default order   Jinxxy  ›  Gumroad  ›  BOOTH  ›  Rycia. Use a version to keep it selected across refreshes. Auto restores store priority.");
                foreach (string field in Fields(d))
                {
                    var count=d.storeFacts.Count(f=>f.field==field && f.origins.Count>0);
                    if (field!=Metadata.Description && !Fold("compare"+d.id+field,field+"   ·   "+(count==1?"1 value":count+" versions")+"   ·   "+Attribution(Metadata.Preferred(d,field)))) continue;
                    using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                    var selected=Compare(d,field,true);
                    var preferred=Metadata.Preferred(d,field);
                    string local=Metadata.LocalValue(d,field);
                    bool different=Metadata.Maps(field) && local!=selected.value;
                    if (different) Text("Current product value   ·   "+(local==""?"Blank":local));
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
                int index=EditorGUILayout.Popup(field,options.IndexOf(selected),labels);
                selected=reading[key]=options[index];
            }
            else GUILayout.Label(field+"   ·   "+Label(selected),EditorStyles.miniBoldLabel);
            if (!editing && field==Metadata.Description && selected.value.Length>650 &&
                !Fold("fullDescription"+d.id,"Full description"))
                Text(selected.value.Substring(0,650)+"…");
            else Text(selected.value);
            if (editing && Button("Copy value","Copy the selected store value as plain text.")) EditorGUIUtility.systemCopyBuffer=selected.value;
            if (editing || field!=Metadata.Description)
                foreach (var src in selected.origins) Text(src.url+"   "+src.seen.Split('T')[0]);
            return selected;
        }

        void RefreshStores()
        {
            if (Busy) return;
            var draft=edit;
            var sources=RyciaShop.Sources(draft);
            if (sources.Length==0 || sources.Length>12)
            { Info("Provide 1–12 supported product links for this location."); return; }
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
                    int loaded=0;
                    foreach (var (source,result) in reports)
                    {
                        fetchReports[source.url]=result;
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
                            Metadata.Record(draft,source.platform,source.url,result.values);
                            if (source.platform==RyciaShop.Platform && !draft.links.Any(l=>StoreLink.Read(l)?.url==source.url))
                                draft.links.Add(new Link { platform=RyciaShop.Platform,url=source.url });
                            foreach (var link in draft.links.Where(l=>StoreLink.Read(l)?.url==source.url))
                            {
                                link.platform=source.platform=="BOOTH"?"Booth":source.platform;
                                if (source.platform=="Jinxxy") link.jinxxyId=result.values["Product ID"];
                            }
                            loaded++; Changed();
                        }
                        catch { result.error="Could not compare this store’s text."; }
                    }
                    scroll=Vector2.zero;
                    Info($"Loaded {loaded} of {reports.Count} links. "+(reports.Any(x=>x.result.error!="")?"Check the messages by each link. ":"")+
                        (loaded>0?"Review the draft and save to keep changes.":""));
                };
            });
        }
    }
}
