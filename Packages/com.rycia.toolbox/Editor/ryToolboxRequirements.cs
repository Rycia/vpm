using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    public sealed partial class ryToolbox
    {
        void EditVersionRules(Product d)
        {
            Text("A guide supplies defaults. Customize a release to add or remove requirements without changing the exported files. Use Files for a single package variant.");
            var files=d.packages.Where(p=>!editingPart.Hidden(p.path,filter.ShowAdult)).ToList();
            var versions=files.Select(p=>p.version).Concat(d.versionRules.Where(r=>filter.ShowAdult ||
                !d.packages.Any(v=>v.nsfw && PackageRequirements.Same(v.version,r.version))).Select(r=>r.version))
                .Where(v=>!string.IsNullOrWhiteSpace(v)).GroupBy(v=>Versions.Parse(v)?.ToString()??v,CI)
                .Select(g=>g.First()).OrderByDescending(Versions.Parse).ToArray();
            if (versions.Length==0) Text("Set the package version in Files to edit release requirements.");
            foreach (string version in versions)
            {
                if (!Fold("rules:"+d.id+version,"Version "+version,versions.Length==1)) continue;
                var variants=files.Where(v=>PackageRequirements.Same(v.version,version)).ToList();
                var sets=variants.Select(v=>PackageRequirements.Resolve(editingPart,v,d,null,filter.ShowAdult)).ToList();
                var guides=sets.Select(s=>s.guide).Where(g=>g!=null).Distinct().ToList();
                var local=d.versionRules.FirstOrDefault(r=>PackageRequirements.Same(r.version,version));
                var inherited=sets.Select(s=>s.rules).FirstOrDefault(r=>r!=null);
                foreach (var guide in guides) Text("From "+Path.GetFileName(guide.guide));
                var previous=sets.Where(s=>s.prior!=null).Select(s=>s.prior).Distinct().ToList();
                foreach (var file in previous) Text("From "+Path.GetFileName(file.path));
                if (local==null && inherited!=null) Text("Using changes from version "+inherited.version);
                var changes=local??inherited;
                foreach (var dep in guides.SelectMany(g=>g.entries).Concat(previous.SelectMany(p=>p.dependencies))
                    .GroupBy(VersionRules.Key,CI).Select(g=>g.First()))
                {
                    var key=VersionRules.Key(dep);
                    bool removed=changes!=null && changes.removed.Contains(key,CI);
                    using var row=new EditorGUILayout.HorizontalScope();
                    Text(dep.name+" "+dep.range+(dep.optional?" · Optional":"")+(removed?" · Removed":""));
                    GUILayout.FlexibleSpace();
                    if (Button(removed?"Restore":"Remove","Change this requirement only for this version.",72))
                    {
                        var rule=Ensure();
                        if (removed) rule.removed.RemoveAll(s=>CI.Equals(s,key)); else rule.removed.Add(key);
                        Changed(); GUIUtility.ExitGUI();
                    }
                }
                if (local==null)
                {
                    if (inherited!=null) foreach (var dep in inherited.added) Text(First(dep.name,dep.package,dep.id)+" "+dep.range);
                    if (Button("+ Add a dependency for "+version))
                    { var dep=new Dependency(); Ensure().added.Add(dep); expandedEntries.Add(dep); Changed(); GUIUtility.ExitGUI(); }
                }
                else
                {
                    Rows(local.added,"Additional dependencies for "+version,DependencyFields);
                    if (Button("Reset version to automatic") && EditorUtility.DisplayDialog(Title,
                        "Discard the added and removed dependencies for version "+version+"?","Reset","Cancel"))
                    { d.versionRules.Remove(local); Changed(); GUIUtility.ExitGUI(); }
                }
                VersionRules Ensure()
                {
                    if (local!=null) return local;
                    local=inherited==null?new VersionRules():Store.Parse<VersionRules>(Store.Json(inherited));
                    local.version=version;
                    d.versionRules.Add(local);
                    return local;
                }
            }
        }

        void GuideDetails(ExportGuide guide,ExportGuide list,string target)
        {
            if (guide==null && list==null) return;
            using var panel=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            if (guide!=null)
            {
                Text("Guide · "+Path.GetFileName(guide.guide)+Inherited(guide));
                Text(string.Join("  ·  ",new[]{guide.unity==""?"":"Unity "+guide.unity,
                    guide.exported==""?"":"Exported "+guide.exported}.Where(t=>t!="")));
                if (guide.prerelease) Text("Prereleases listed. Enable prerelease packages in your package manager.");
                if (Button("Reveal dependency guide",guide.guide,180)) Reveal(guide.guide);
            }
            if (list!=null)
            {
                Text("ALCOM · "+Path.GetFileName(list.list)+Inherited(list));
                if (Button("Reveal repository file","Use Import Repository List in ALCOM and review the sources before adding them.",180)) Reveal(list.list);
            }
            var urls=(guide?.repos??new List<string>()).Concat(list?.listedRepos??new List<string>()).Distinct().ToList();
            if (urls.Count>0)
            {
                int configured=urls.Count(url=>scan.repositories.Describe(url)=="Configured");
                if (!Fold("repos"+guide?.guide+list?.list+target,$"VCC / ALCOM repositories   ·   {configured} of {urls.Count} configured")) return;
                Text("Source configuration is separate from package installation. Refresh the library after changing repositories.");
                foreach (string url in urls)
                {
                    using var row=new EditorGUILayout.HorizontalScope();
                    Text(scan.repositories.Describe(url)+"  ·  "+url);
                    GUILayout.FlexibleSpace();
                    if (Button("Copy URL",url,74)) EditorGUIUtility.systemCopyBuffer=url;
                }
            }
            string Inherited(ExportGuide g)=>Versions.Newer(target,g.version)?"  ·  Using earlier release "+g.version:"";
        }
    }
}
