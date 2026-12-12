using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    // Project-only evidence. A changed GUID can still match an original or explicitly remapped tree.
    internal sealed class InstallReport
    {
        public const string Modified="Installed but modified";
        public int total,matched,changed,moved,byPath,unreadable,collision;
        public readonly List<string> details=new();
        public bool Risk=>changed+collision+unreadable>0;
        public bool Exact=>total>0 && total==matched && changed+unreadable==0;
        public string Status=>unreadable>0 ? "Installation unknown" :
            matched==total && changed>0 ? Modified : Listing.Presence(total,matched);
        public string Summary=>$"{matched}/{total} files found  ·  {changed} different  ·  {moved} moved"+
            (byPath==0?"":$"  ·  {byPath} matched by path")+(unreadable==0?"":$"  ·  {unreadable} unverified")+
            (collision==0?"":$"  ·  {collision} conflicting paths");
        void Note(string text) { if (details.Count<160) details.Add(text); }

        static string Root(IEnumerable<Member> members)
        {
            string[] prefix=null;
            int count=0;
            foreach (var member in members)
            {
                var parts=member.path.Split('/');
                if (prefix==null) { prefix=parts; count=parts.Length-1; continue; }
                count=Math.Min(count,parts.Length-1);
                for (int i=0;i<count;i++)
                    if (!CI.Equals(parts[i],prefix[i])) { count=i; break; }
            }
            return prefix==null || count==0 ? "" : string.Join("/",prefix.Take(count))+"/";
        }
        static string Physical(string root,string relative)
        {
            if (!Archive.Safe(relative)) return null;
            string full=Path.GetFullPath(Path.Combine(root,relative));
            if (!Under(full,root)) return null;
            return full;
        }
        static bool EqualFile(string file,string hash,CancellationToken token)
        {
            using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan);
            using var sha=SHA256.Create();
            byte[] buffer=new byte[65536];
            int n;
            while ((n=stream.Read(buffer,0,buffer.Length))!=0)
            {
                token.ThrowIfCancellationRequested();
                sha.TransformBlock(buffer,0,n,null,0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
            return Store.Hex(sha.Hash)==hash;
        }
        public static InstallReport Compare(string project,string folder,Inspection inspection,
            Dictionary<string,string> ids,CancellationToken token)
        {
            var report=new InstallReport();
            var members=inspection.files.Where(m=>m.hash!=null).ToList();
            report.total=members.Count;
            var common=Root(members);
            var used=new HashSet<string>(CI);
            var candidates=new Dictionary<string,List<string>>(CI);
            // A manually selected folder can wrap an extra directory or be one level deeper.
            if (!string.IsNullOrEmpty(folder) && folder!="Assets" && folder.StartsWith("Assets/",StringComparison.Ordinal))
            {
                var root=Physical(project,folder);
                if (root==null || !Directory.Exists(root)) { report.unreadable++; report.Note("Selected folder is missing. Reset the installation location."); }
                else
                {
                    var pending=new Stack<string>(); pending.Push(root);
                    int visited=0;
                    while (pending.Count>0)
                    {
                        token.ThrowIfCancellationRequested();
                        var dir=pending.Pop();
                        if ((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) continue;
                        foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                        {
                            if (++visited>150000) throw new InvalidDataException();
                            if ((entry.Attributes&FileAttributes.ReparsePoint)!=0) continue;
                            if (entry is DirectoryInfo) pending.Push(entry.FullName);
                            else if (!CI.Equals(entry.Extension,".meta"))
                            {
                                if (!candidates.TryGetValue(entry.Name,out var list)) candidates[entry.Name]=list=new List<string>();
                                list.Add(Relative(project,entry.FullName).Replace('\\','/'));
                            }
                        }
                    }
                }
            }
            foreach (var m in members)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    ids.TryGetValue(m.guid,out string byGuid);
                    string original=Physical(project,m.path);
                    string path=null;
                    if (!string.IsNullOrEmpty(byGuid) && File.Exists(Physical(project,byGuid))) path=byGuid;
                    string relocate=null;
                    if (candidates.TryGetValue(Path.GetFileName(m.path),out var options))
                    {
                        string tail=m.path.Substring(common.Length);
                        relocate=options.FirstOrDefault(s=>CI.Equals(s,folder+"/"+tail));
                        if (relocate==null && options.Count==1) relocate=options[0];
                        if (relocate==null)
                        {
                            var same=options.Where(s=>s.EndsWith("/"+tail,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
                            if (same.Length==1) relocate=same[0];
                            else { report.collision++; report.Note("Ambiguous name  ·  "+m.path); }
                        }
                    }
                    bool atOriginal=File.Exists(original);
                    if ((path!=null && relocate!=null && !CI.Equals(path,relocate)) ||
                        (atOriginal && (path??relocate)!=null && !CI.Equals(m.path,path??relocate)))
                    { report.collision++; report.Note("Multiple possible copies  ·  "+m.path); }
                    path??=relocate??(atOriginal?m.path:null);
                    if (path==null || !used.Add(path)) { report.Note("Missing  ·  "+m.path); continue; }
                    bool byName=!CI.Equals(byGuid,path);
                    if (byName) report.byPath++;
                    report.matched++;
                    bool moved=!CI.Equals(path,m.path);
                    if (moved) report.moved++;
                    string physical=Physical(project,path);
                    bool sameData=new FileInfo(physical).Length==m.bytes && EqualFile(physical,m.hash,token);
                    bool sameMeta=m.metaHash==null || File.Exists(physical+".meta") && EqualFile(physical+".meta",m.metaHash,token);
                    if (!sameData || !sameMeta)
                    {
                        report.changed++;
                        report.Note((sameData?"Metadata differs":"Content differs")+"  ·  "+path);
                    }
                    else if (moved || byName) report.Note((moved?"Moved":"Path match")+"  ·  "+path);
                }
                catch (OperationCanceledException) { throw; }
                catch { report.unreadable++; report.Note("Could not verify  ·  "+m.path); }
            }
            return report;
        }
    }
}
