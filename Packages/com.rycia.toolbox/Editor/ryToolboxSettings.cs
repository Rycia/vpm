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
        readonly HashSet<Root> expandedRoots=new();
        static string Help(string field)=>field switch
        {
            "Product"=>"Display name. Automatic grouping compares this title and the main creator. Editing it leaves files in place.",
            "Description"=>"Shown on the product page and included in library search.",
            "Category"=>"What this product is. Leave blank to follow folder defaults.",
            "Default category"=>"Used for products without a manual category in this folder.",
            "Compatibility"=>"Which SDK can use the product. Universal appears in both project types. Unknown appears under All.",
            "Status"=>"Auto uses recorded keys or manual verification. Select Missing only when a required key is missing.",
            "License type"=>"Choose the license stated by the creator. Type a custom license below if needed.",
            "Commercial use"=>"Record the creator’s stated commercial terms. Leave unspecified if you have not verified them.",
            "Public uploads"=>"Whether the creator permits publishing this asset on a public avatar or world. Check the original terms.",
            "Terms URL"=>"Link to the creator’s original terms. Example https://example.com/license",
            "Recorded terms"=>"Paste the creator’s original wording for reference. This does not modify the source document.",
            "Your licensing notes"=>"Your own interpretation or reminders, kept separate from the original terms.",
            "Private notes"=>"Local notes included in search. Store keys in Licensing instead.",
            "Performance metrics"=>"Measured costs such as triangle count and texture memory. Leave blank if unknown.",
            "Documentation"=>"Additional instructions shown with detected documents.",
            "Version"=>"Recorded release number. Example 1.12.0. Leave unknown releases blank.",
            "Variant"=>"Identifies this package option. Examples Android, PC, Sombre or Lite.",
            "Avatar"=>"Avatar base for this package. Add a relationship separately to list it on the base’s page.",
            "Platform"=>"Target platform or store for this record. Use the same spelling as the filter.",
            "Package notes"=>"Record setup steps, patches or requirements specific to this version.",
            "Relationship"=>"Choose how this product relates to another. Required products belong in Dependencies.",
            "Installation notes"=>"Steps to install or configure this requirement.",
            "Acquired from"=>"Where you obtained this copy. Example Booth. Available stores can be different.",
            "Currency"=>"Currency for this purchase, such as USD or JPY.",
            "Reference"=>"Optional receipt or order ID. Stored in the local sidecar.",
            "Variant or purchase"=>"Identify the package or order this key belongs to.",
            "Purchase license"=>"The license tier for this purchase. Leave blank if unspecified. This does not change the product’s usage permissions.",
            "Purchase note"=>"Optional private context for this purchase, such as who supplied it and for which commission.",
            "Kind"=>"Choose where this link should appear in the product information.",
            "URL" or "Source URL"=>"Web address to open on demand, such as https://example.com/product",
            "Title"=>"Label shown for the tutorial in the product gallery.",
            "Display name"=>"Name to show alongside this dependency and its installation state.",
            "PC rank" or "Android rank" or "iOS rank"=>"Actual measured rank for this platform. Use Unknown until verified.",
            _=>"Edit "+field.ToLowerInvariant()+" for this record."
        };

        void LibraryPaths(Settings s)
        {
            if (!Fold("paths","Library Paths  ("+s.roots.Count+")",true)) return;
            using var block=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            Text("The deepest enabled path sets the defaults. Reordering changes the list order. Save to scan enabled folders and create .assetinfo files.");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (Button("+ Add folder","Choose another library location. Changes take effect on Save.",110))
                {
                    var path=EditorUtility.OpenFolderPanel("Choose a library folder","","");
                    if (path!="")
                    {
                        var root=new Root {path=Full(path)};
                        s.roots.Add(root); expandedRoots.Add(root); Changed(); GUIUtility.ExitGUI();
                    }
                }
                GUILayout.FlexibleSpace();
                if (Button("Expand all","Show options for every path.",83)) expandedRoots.UnionWith(s.roots);
                if (Button("Collapse all","Show only the enabled state and path.",85)) expandedRoots.Clear();
            }
            for (int i=0;i<s.roots.Count;i++)
            {
                var root=s.roots[i];
                using var card=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    root.enabled=GUILayout.Toggle(root.enabled,Tip("","Include this path in discovery. A parent may still cover a disabled path."),W(17));
                    bool open=expandedRoots.Contains(root);
                    string title=First(root.path,"Choose a folder…");
                    var style=new GUIStyle(EditorStyles.label){clipping=TextClipping.Clip,alignment=TextAnchor.MiddleLeft};
                    if (GUILayout.Button(Tip((open?"▼  ":"▶  ")+title,title+"\nClick to show or hide folder options."),style,
                        GUILayout.MinWidth(30),GUILayout.ExpandWidth(true)))
                    {
                        if (open) expandedRoots.Remove(root); else expandedRoots.Add(root);
                        GUIUtility.ExitGUI();
                    }
                    using (new EditorGUI.DisabledScope(i==0))
                        if (Button("↑","Move this folder one row up.",25)) MovePath(s,i,i-1);
                    using (new EditorGUI.DisabledScope(i==s.roots.Count-1))
                        if (Button("↓","Move this folder one row down.",25)) MovePath(s,i,i+1);
                    if (Button("×","Remove this path from settings. Leave all product and metadata files in place.",25))
                    { expandedRoots.Remove(root); s.roots.RemoveAt(i); Changed(); GUIUtility.ExitGUI(); }
                }
                if (!expandedRoots.Contains(root)) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    Field("Folder",ref root.path,@"Absolute local folder, for example D:\Library\Avatars. Unity projects and links are skipped.");
                    if (Button("Browse…","Replace this location with another local folder.",74))
                    {
                        string path=EditorUtility.OpenFolderPanel("Asset library",root.path,"");
                        if (path!="") { root.path=Full(path); Changed(); }
                    }
                }
                Pick("Default category",ref root.category,s.Categories);
                Pick("Compatibility",ref root.compatibility,Filter.Compatibility);
                Field("Default tags",ref root.tags,"Automatically add comma-separated tags. Examples Booth, PC, Paid");
                Field("Exclude",ref root.exclude,"Comma-separated file or folder patterns. Examples *.tmp, Backup*, Sources/*.png");
                root.recursive=EditorGUILayout.Toggle(Tip("Recursive","Scan child folders. Separate enabled roots retain their own settings."),root.recursive);
                root.inherit=EditorGUILayout.Toggle(Tip("Inherit parent tags","Include tags assigned by matching parent library paths."),root.inherit);
                root.tildeProducts=EditorGUILayout.Toggle(Tip("Allow ~ products","Allow folders starting with ~ to be products. Normally these organize collections."),root.tildeProducts);
                if (!Directory.Exists(root.path)) Text("Folder unavailable.");
                using (new EditorGUI.DisabledScope(!root.enabled || dirty || !settings.roots.Any(r=>r.path==root.path)))
                    if (Button("Rescan this folder","Uses saved settings and skips separately configured nested roots.",149))
                    { EndEdit(); Refresh(root.path); GUIUtility.ExitGUI(); }
            }
        }
        void MovePath(Settings s,int from,int to)
        {
            var root=s.roots[from];
            s.roots.RemoveAt(from); s.roots.Insert(to,root); Changed(); GUIUtility.ExitGUI();
        }
        readonly HashSet<CreatorRule> openCreators=new();
        void CreatorRules(Settings s)
        {
            var rules=s.creatorAliases;
            if (!Fold("creatorNames","Creator Aliases  ·  "+rules.Count)) return;
            Text("The first matching rule wins. Preferred names group creator credits across the library. Original credits remain searchable.");
            foreach (var rule in rules.ToArray())
            {
                int i=rules.IndexOf(rule);
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool open=openCreators.Contains(rule);
                    bool was=GUI.changed;
                    bool next=GUILayout.Toggle(open,Words.First(rule.preferred,"New creator")+"   ·   "+Words.Split(rule.aliases).Count()+" aliases",EditorStyles.foldoutHeader);
                    GUI.changed=was;
                    if (open!=next && !openCreators.Add(rule)) openCreators.Remove(rule);
                    void Move(int step)
                    {
                        rules.RemoveAt(i);
                        if (step!=0) rules.Insert(i+step,rule); else openCreators.Remove(rule);
                        Changed(); GUI.FocusControl(null); GUIUtility.ExitGUI();
                    }
                    using(new EditorGUI.DisabledScope(i==0)) if (Button("↑","Higher priority",27)) Move(-1);
                    using(new EditorGUI.DisabledScope(i==rules.Count-1)) if (Button("↓","Lower priority",27)) Move(1);
                    if (Button("−","Remove alias rule",27)) Move(0);
                }
                if (!openCreators.Contains(rule)) continue;
                Field("Preferred name",ref rule.preferred,"One display name for these credits.");
                Field("Aliases",ref rule.aliases,"Comma-separated names. Exact matches ignore capitalization.");
                if (Button("Choose from library…","Choose the preferred name or add a spelling to this rule."))
                {
                    var menu=new GenericMenu();
                    foreach (string credit in scan.parts.SelectMany(p=>p.data.Credits()).Distinct(Words.CI).OrderBy(v=>v,Words.CI))
                    {
                        string label=credit.Replace("/","∕");
                        menu.AddItem(new GUIContent("Preferred/"+label),Words.CI.Equals(credit,rule.preferred),()=>{rule.preferred=credit;Changed();});
                        menu.AddItem(new GUIContent("Alias/"+label),Words.Split(rule.aliases).Contains(credit,Words.CI),()=>{
                            var names=Words.Split(rule.aliases).ToList();
                            if(names.RemoveAll(x=>Words.CI.Equals(x,credit))==0) names.Add(credit);
                            rule.aliases=string.Join(", ",names); Changed();
                        });
                    }
                    menu.ShowAsContext();
                }
            }
            if (Button("+ Add creator rule"))
            { var rule=new CreatorRule(); rules.Add(rule);openCreators.Add(rule);Changed();GUIUtility.ExitGUI(); }
        }

        void Maintenance()
        {
            Heading("Maintenance");
            if (dirty) Text("Save changes to enable library scans.");
            var actions=new (string label,string tip,Action run)[]{
                ("Refresh library","Scan enabled folders and preserve manual metadata.",()=>{EndEdit(); Refresh();}),
                ("Rebuild index","Rescan without reusing the last directory index. Keeps original files and sidecars.",()=>{EndEdit(); Refresh(null,true);}),
                ("Check all packages","Inspect all packages and compare with this project. This can take a long time.",()=>{EndEdit(); Queue(scan.parts.SelectMany(p=>p.packages),false);}),
                ("Clear thumbnails","Discard generated image thumbnails. Images reload when visible.",()=>Clear("Thumbnails")),
                ("Clear previews","Remove cached 3D preview data. Keep original models.",()=>Clear("Previews")),
                ("Clear all caches","Discard generated indexes, manifests, thumbnails and previews. Keep settings and product sidecars.",()=>Clear("Thumbnails","Previews","PackageManifests","LibraryIndex"))
            };
            int columns=Mathf.Clamp((int)((position.width-32)/160),1,3);
            for (int row=0;row<actions.Length;row+=columns)
            {
                using var line=new EditorGUILayout.HorizontalScope();
                for (int i=row;i<row+columns;i++)
                {
                    using var disabled=new EditorGUI.DisabledScope(dirty && i<3);
                    var a=actions[i];
                    if (GUILayout.Button(Tip(a.label,a.tip),W(Math.Min(280,(position.width-40)/columns-4)),H(26)))
                    { a.run(); GUIUtility.ExitGUI(); }
                }
            }
        }
    }
}
