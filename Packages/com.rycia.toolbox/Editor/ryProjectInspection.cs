using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace Rycia.Toolbox
{
    public sealed partial class ryToolbox
    {
        Package checking;
        int cursor;
        Package pendingImport;
        Dictionary<string,string> projectIds;
        string LocationKey(Part part)=>prefsKey+".install."+part.data.id;
        string Location(Part part)=>EditorPrefs.GetString(LocationKey(part),"");
        void LocationControls(Part part)
        {
            var path=Location(part);
            using var row=new EditorGUILayout.HorizontalScope();
            if (Button(path==""?"Choose install folder…":path,"Point at the matching product folder under Assets. Used only to check this location in this project."))
            {
                var dir=EditorUtility.OpenFolderPanel("Locate installed product",Application.dataPath,"");
                if (dir!="")
                {
                    dir=Words.Full(dir);
                    string assets=Words.Full(Application.dataPath);
                    if (!Words.Under(dir,assets) || Words.CI.Equals(dir,assets)) Info("Choose a product subfolder inside this project's Assets folder.");
                    else
                    {
                        EditorPrefs.SetString(LocationKey(part),"Assets/"+Words.Relative(assets,dir).Replace('\\','/'));
                        Queue(part.packages,false);
                    }
                }
            }
            if (path!="" && Button("Reset","Return to GUID and original path checks",52))
            { EditorPrefs.DeleteKey(LocationKey(part)); Queue(part.packages,false); }
        }
        void InstallationControls()
        {
            if (page.packages.Count==0) return;
            using var disabled=new EditorGUI.DisabledScope(Busy);
            if (Fold("where"+page.Data.id,"Installation folders"))
            {
                Text("Optional per-project search folders for moved or reimported copies. Unity controls the actual import destination.");
                foreach (var part in page.parts.Where(p=>p.packages.Count>0))
                {
                    if (page.parts.Count>1) Text(part.data.name);
                    LocationControls(part);
                }
            }
        }

        void QueueCached()
        {
            var packages=scan.parts.SelectMany(p=>p.packages).Where(p=>p.inspection==null && (!p.info.nsfw || filter.ShowAdult)).ToArray();
            var limits=settings.limits;
            Begin("Finding cached package manifests",token=>
            {
                var found=new List<Package>();
                foreach (var pkg in packages)
                {
                    token.ThrowIfCancellationRequested();
                    if (File.Exists(Archive.CachePath(pkg,limits))) found.Add(pkg);
                }
                return ()=>Queue(found,false);
            });
        }
        void Queue(IEnumerable<Package> packages,bool refresh)
        {
            forceInspect=refresh;
            foreach (var p in packages.Where(p=>!p.info.nsfw || filter.ShowAdult)) inspectionQueue.Enqueue(p);
            if (inspectionQueue.Count>0) activity="Inspecting packages  ·  "+inspectionQueue.Count+" remaining";
        }
        void InspectNext()
        {
            var p=inspectionQueue.Dequeue();
            if (p.info.nsfw && !filter.ShowAdult) return;
            activity="Inspecting packages  ·  "+(inspectionQueue.Count+1)+" remaining";
            if (!forceInspect && p.inspection!=null) { StartCheck(p); return; }
            var limits=settings.limits;
            bool force=forceInspect;
            Begin(activity,token=>
            {
                try
                {
                    var result=Archive.Inspect(p,limits,token,force);
                    return ()=>
                    {
                        p.problem=null; p.inspection=result;
                        p.requirements=PackageRequirements.Resolve(p.owner,p.info,p.owner.data,p,filter.ShowAdult);
                        catalog.Map(p,catalog.Find(p.owner.data.id));
                        StartCheck(p);
                    };
                }
                catch (OperationCanceledException) { throw; }
                catch
                {
                    return ()=>
                    {
                        p.problem="Package unavailable, malformed, changed or over the configured limits.";
                        p.inspection=null; p.status="Installation unknown"; p.exact=false; p.report=null;
                        p.requirements=PackageRequirements.Resolve(p.owner,p.info,p.owner.data,p,filter.ShowAdult);
                        if (pendingImport==p) pendingImport=null;
                        Warn(p.problem); UpdateStatus(p);
                    };
                }
            });
        }
        void StartCheck(Package p)
        {
            checking=p; cursor=0;
            projectIds=new Dictionary<string,string>(Words.CI);
            activity="Locating package GUIDs in this project";
        }
        void CheckBatch()
        {
            var p=checking;
            var members=p.inspection.files;
            int end=Math.Min(cursor+256,members.Count);
            for (;cursor<end;cursor++)
            {
                var f=members[cursor];
                if (f.hash==null) continue;
                string path=AssetDatabase.GUIDToAssetPath(f.guid);
                if (!string.IsNullOrEmpty(path)) projectIds[f.guid]=path;
            }
            if (cursor<members.Count) return;
            checking=null;
            var ids=projectIds;
            string project=Path.GetDirectoryName(Application.dataPath),folder=Location(p.owner);
            Begin("Verifying content & metadata  ·  "+(inspectionQueue.Count==0
                ? Path.GetFileName(p.path) : (inspectionQueue.Count+1)+" remaining"),token=>
            {
                InstallReport result=null;
                try
                {
                    if (p.Current()) result=InstallReport.Compare(project,folder,p.inspection,ids,token);
                }
                catch (OperationCanceledException) { throw; }
                catch { }
                return ()=>
                {
                    p.report=result;
                    p.exact=result?.Exact??false;
                    p.status=result?.Status??"Installation unknown";
                    UpdateStatus(p);
                    if (pendingImport==p)
                    {
                        pendingImport=null;
                        if (result==null || result.total==0) Warn("Cannot verify package contents. Import cancelled.");
                        else ConfirmImport(p);
                    }
                    else if (result==null) Warn("Cannot check this package. Review the folder or rescan.");
                };
            });
        }
        void RequestImport(Package p)
        {
            // Always re-read the source and compare the project immediately before confirmation.
            if (Busy || !p.Current()) { Info("Package unavailable or changed. Rescan first."); return; }
            pendingImport=p;
            Queue(new[]{p},true);
        }
        void ConfirmImport(Package p)
        {
            var report=p.report;
            var item=catalog.Find(p.owner.data.id);
            bool risk=report.Risk || item.packages.Any(other=>other.report?.changed>0 &&
                !other.exact);
            string title=risk?"Possible local modifications":report.matched>0?"Reinstall package?":"Import package?";
            string message=Path.GetFileName(p.path)+"\n\n"+report.Summary+"\n\n";
            if (risk) message+="Your installed copy appears modified, differs from this release or could not be fully verified. Updating or reinstalling can overwrite your work. Back up local changes first.\n\n";
            if (report.moved+report.byPath>0 || Location(p.owner)!="")
                message+="The selected folder is for comparison only. Check Unity's import paths for duplicates or overwrites.\n\n";
            message+="Continue to Unity’s import dialog? Only import trusted packages. Scripts may run after import.";
            if (!EditorUtility.DisplayDialog(title,message,risk?"Continue despite risk":"Open importer","Cancel")) return;
            if (!p.Current() || refreshProject) { Info("The package or project changed. Check again before importing."); return; }
            ImportLookup.Import(p);
        }
        void UpdateStatus(Package p)
        {
            var listing=catalog.Find(p.owner.data.id);
            listing.Installation();
            listing.Index(catalog);
            if (inspectionQueue.Count==0)
            {
                foreach (var item in catalog.items.Where(i=>i.Requirements.Any() || i.packages.Any(pkg=>pkg.requirements.dependencies.Count>0))) item.Index(catalog);
                Results(false);
            }
            Repaint();
        }
    }
}
