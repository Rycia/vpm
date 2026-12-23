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
            "Title"=>"Display name. Automatic grouping compares this title and the main creator. Editing it leaves files in place.",
            "Description"=>"Shown on the product page and included in library search.",
            "Category"=>"Choose the entry marked (Default) to follow the folder category. Other entries override it.",
            "Default category"=>"Used for products without a manual category in this folder.",
            "Compatibility"=>"Which SDK can use the product. Universal appears in both project types. Unknown appears under All.",
            "Status"=>"Auto uses recorded keys or manual verification. Select Missing only when a required key is missing.",
            "License type"=>"Choose the license stated by the creator. Type a custom license below if needed.",
            "Commercial use"=>"Record the creator’s stated commercial terms. Choose Unknown if you have not verified them.",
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
            "Purchase license"=>"The license tier for this purchase. Choose Unknown if unspecified. This does not change the product’s usage permissions.",
            "Purchase note"=>"Optional private context for this purchase, such as who supplied it and for which commission.",
            "Kind"=>"Choose where this link should appear in the product information.",
            "URL" or "Source URL"=>"Web address to open on demand, such as https://example.com/product",
            "Released"=>"When this product first became available.",
            "Updated"=>"Date of the most recent product update.",
            "Added"=>"When this product was added to your library.",
            "Purchased"=>"When you bought or received this copy.",
            "Release date"=>"When this particular package version was released.",
            "Display name"=>"Name to show alongside this dependency and its installation state.",
            _ when field.EndsWith(" rank",StringComparison.Ordinal)=>"Actual measured rank for this platform. Use Unknown until verified.",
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
        readonly HashSet<AliasRule> openAliases=new();
        void AliasRules(Settings s,bool tags)
        {
            var rules=tags?s.tagAliases:s.creatorAliases;
            string kind=tags?"tag":"creator";
            if (!Fold(tags?"tagNames":"creatorNames",(tags?"Tag":"Creator")+" Aliases  ·  "+rules.Count)) return;
            Text(tags
                ? "The first matching rule wins. Group whole tags regardless of capitalization. Original spellings remain searchable. Save to update the library."
                : "The first matching rule wins. Preferred names group creator credits across the library. Original credits remain searchable.");
            void AddRule()
            {
                var rule=new AliasRule();
                if (tags) rules.Insert(0,rule); else rules.Add(rule);
                openAliases.Add(rule); Changed(); GUI.FocusControl(null); GUIUtility.ExitGUI();
            }
            if (tags)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (Button("+ Add tag rule","Insert a new rule at the highest priority.")) AddRule();
                    if (Button("Restore defaults…","Replace the draft tag rules with the original set.") &&
                        EditorUtility.DisplayDialog(Title,"Replace all tag rules, including custom rules, with the defaults? You can still cancel Settings.","Restore defaults","Keep rules"))
                    {
                        openAliases.ExceptWith(rules); s.tagAliases=TagMap.DefaultRules();
                        Changed(); GUI.FocusControl(null); GUIUtility.ExitGUI();
                    }
                }
                var preview=new TagMap(rules);
                if (preview.error!="") EditorGUILayout.HelpBox(preview.error,MessageType.Info);
                if (preview.conflicts.Count>0)
                    EditorGUILayout.HelpBox("Earlier rules already claim these spellings. Move the intended rule up. If its preferred tag is taken, the whole rule is skipped.\n"+
                        string.Join(", ",preview.conflicts.Distinct(CI)),MessageType.Warning);
            }
            for (int i=0;i<rules.Count;i++)
            {
                var rule=rules[i];
                using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool open=openAliases.Contains(rule);
                    bool was=GUI.changed;
                    int count=Split(rule.aliases).Count();
                    string summary=First(rule.preferred,"New "+kind)+"   ·   "+count+(count==1?" alias":" aliases");
                    bool next=GUILayout.Toggle(open,Tip(summary,First(rule.aliases,"Expand to add alternate spellings for this "+kind+".")),EditorStyles.foldoutHeader);
                    GUI.changed=was;
                    if (open!=next && !openAliases.Add(rule)) openAliases.Remove(rule);
                    void Move(int step)
                    {
                        rules.RemoveAt(i);
                        if (step!=0) rules.Insert(i+step,rule); else openAliases.Remove(rule);
                        Changed(); GUI.FocusControl(null); GUIUtility.ExitGUI();
                    }
                    using(new EditorGUI.DisabledScope(i==0)) if (Button("↑","Higher priority",27)) Move(-1);
                    using(new EditorGUI.DisabledScope(i==rules.Count-1)) if (Button("↓","Lower priority",27)) Move(1);
                    if (Button("−","Remove alias rule",27)) Move(0);
                }
                if (!openAliases.Contains(rule)) continue;
                if (tags)
                {
                    var preferred=ryToolbox.Hint(EditorGUILayout.DelayedTextField(Tip("Preferred tag","Press Enter to rename. The old name becomes an alias."),rule.preferred),EditorGUIUtility.labelWidth,"Tag name to display","Press Enter to rename this tag and keep the old name as an alias.");
                    if (preferred!=rule.preferred) rule.RenameTag(preferred);
                }
                else Field("Preferred name",ref rule.preferred,"Use this name for matching and displaying creator credits. Original spellings remain searchable.");
                Field("Aliases",ref rule.aliases,"Comma-separated spellings. Exact matches ignore capitalization.");
                if (Button("Choose from library…","Choose the preferred "+kind+" or toggle an alias."))
                {
                    var menu=new GenericMenu();
                    var values=tags ? LibraryTags(s) : scan.parts.SelectMany(p=>p.data.Credits());
                    foreach (string value in values.Distinct(CI).OrderBy(v=>v,CI))
                    {
                        string label=value.Replace("/","∕");
                        menu.AddItem(new GUIContent("Preferred/"+label),CI.Equals(value,rule.preferred),()=>{
                            if (tags) rule.RenameTag(value); else rule.preferred=value;
                            Changed();
                        });
                        menu.AddItem(new GUIContent("Alias/"+label),Split(rule.aliases).Contains(value,CI),()=>{
                            var names=Split(rule.aliases).ToList();
                            if (names.RemoveAll(x=>CI.Equals(x,value))==0) names.Add(value);
                            rule.aliases=string.Join(", ",names); Changed();
                        });
                    }
                    if (menu.GetItemCount()==0) menu.AddDisabledItem(new GUIContent("No "+kind+" names found"));
                    menu.ShowAsContext();
                }
            }
            if (!tags && Button("+ Add creator rule")) AddRule();
        }
        IEnumerable<string> LibraryTags(Settings s)
        {
            var source=catalog.items.Where(filter.Allowed).SelectMany(i=>i.parts)
                .SelectMany(p=>Split(p.data.tags).Concat(Split(p.defaults)));
            return source.Concat(Split(s.tags)).Concat(s.roots.SelectMany(r=>Split(r.tags)))
                .Concat(s.tagAliases.Select(r=>r.preferred).Where(t=>!string.IsNullOrWhiteSpace(t)))
                .Concat(sidebarGroups.Where(g=>g.Key is "Custom" or "Features" or "Platforms" or "Rendering").SelectMany(g=>g.Value))
                .Except(Filter.Warnings,CI);
        }

        string categoryEntry="",tagEntry="",focusDefinition="";
        static void AddDefinitions(ref string saved,ref string entry,bool tags)
        {
            saved=string.Join(", ",Definitions(saved+","+entry,tags));
            entry="";
        }

        void DefinitionField(string label,ref string saved,ref string entry,bool tags)
        {
            string control="Toolbox."+label;
            var e=Event.current;
            bool submit=e.type==EventType.KeyDown && GUI.GetNameOfFocusedControl()==control &&
                string.IsNullOrEmpty(Input.compositionString) && (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter);
            if (submit) e.Use();
            GUI.SetNextControlName(control);
            entry=ryToolbox.Hint(EditorGUILayout.TextField(Tip(label,tags?"Separate tags with commas. Punctuation and capital letters are normalized.":"Press Enter to add a category. Capitalization is preserved."),entry),EditorGUIUtility.labelWidth,tags?"Add tags with comma or Enter…":"Add categories with comma or Enter…",
                tags?"Add searchable tags to the library. Separate multiple tags with commas.":"Press Enter to add a category. Capitalization is preserved.");
            if (focusDefinition==control && e.type==EventType.Repaint)
            {
                EditorGUI.FocusTextInControl(control);
                focusDefinition="";
            }
            if (submit || entry.IndexOfAny(new[]{',','，','、','\n'})>=0)
            {
                GUI.FocusControl(null);
                AddDefinitions(ref saved,ref entry,tags);
                focusDefinition=control;
                SyncDirty(); Repaint(); GUIUtility.ExitGUI();
            }

            var values=Definitions(saved,tags);
            if (values.Length==0) return;
            var chip=new GUIStyle(EditorStyles.miniButton){fixedHeight=21,clipping=TextClipping.Clip};
            var labels=values.Select(v=>Tip(v+"   ×","Remove "+v+" from settings. Existing products keep their assignments.")).ToArray();
            var sizes=labels.Select(v=>Mathf.Ceil(chip.CalcSize(v).x)+10).ToArray();
            var cells=ProductLayout.Tags(sizes,Mathf.Max(80,position.width-40),true,out _,false);
            float height=(cells.Last().line+1)*25;
            var area=GUILayoutUtility.GetRect(0,10000,height,height,GUILayout.ExpandWidth(true));
            for (int i=0;i<cells.Count;i++)
            {
                var cell=cells[i];
                if (!GUI.Button(new Rect(area.x+cell.x,area.y+25*cell.line,cell.width,21),labels[i],chip)) continue;
                saved=string.Join(", ",values.Where(v=>v!=values[i]));
                SyncDirty(); GUIUtility.ExitGUI();
            }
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
            ActionGrid(actions,i=>dirty && i<3);
        }

        void ActionGrid((string label,string tip,Action run)[] actions,Func<int,bool> disabled)
        {
            const int gap=4;
            var style=new GUIStyle(GUI.skin.button){wordWrap=true,fixedHeight=0};
            int columns=position.width>=520?3:actions.Length%2==0?2:1;
            float available=(position.width-36+gap)/columns-gap;
            float height=Mathf.Max(26,actions.Max(a=>style.CalcHeight(new GUIContent(Tr(a.label)),available))+6);
            for (int row=0;row<actions.Length;row+=columns)
            {
                var bounds=GUILayoutUtility.GetRect(0,10000,height,height,GUILayout.ExpandWidth(true));
                float width=(bounds.width+gap)/columns;
                for (int col=0;col<columns;col++)
                {
                    int i=row+col;
                    using var scope=new EditorGUI.DisabledScope(disabled(i));
                    var a=actions[i];
                    var rect=new Rect(bounds.x+width*col,bounds.y,width-gap,bounds.height);
                    if (GUI.Button(rect,Tip(a.label,a.tip),style)) { a.run(); GUIUtility.ExitGUI(); }
                }
                GUILayout.Space(gap);
            }
        }
    }
}
