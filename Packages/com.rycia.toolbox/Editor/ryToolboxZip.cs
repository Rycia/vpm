using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace Rycia.Toolbox
{
    internal sealed class ToolboxZip
    {
        public string path;
        public string[] names;
        static bool Candidate(ZipArchiveEntry e)=>e.FullName.EndsWith(".unitypackage",StringComparison.OrdinalIgnoreCase)
            || e.FullName.EndsWith(".zip",StringComparison.OrdinalIgnoreCase);
        public long stamp,size;
        public string Target=>Path.Combine(Path.GetDirectoryName(path),Path.GetFileNameWithoutExtension(path));

        public static ToolboxZip Inspect(FileInfo file)
        {
            try
            {
                using var input=file.OpenRead();
                using var zip=new ZipArchive(input,ZipArchiveMode.Read);
                var list=zip.Entries.Where(Candidate).Select(e=>e.FullName).ToArray();
                return list.Length==0?null:new ToolboxZip {path=file.FullName,stamp=file.LastWriteTimeUtc.Ticks,size=file.Length,names=list};
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is NotSupportedException) { return null; }
        }

        static readonly uint[] Table=Enumerable.Range(0,256).Select(i=>{
            uint v=(uint)i;
            for (int j=0;j<8;j++) v=(v>>1)^((v&1)==1?0xedb88320u:0u);
            return v;
        }).ToArray();
        // Unity's Mono exposes the central directory checksum as a private field.
        static readonly FieldInfo Crc=typeof(ZipArchiveEntry).GetFields(BindingFlags.Instance|BindingFlags.NonPublic)
            .FirstOrDefault(f=>f.FieldType==typeof(uint) && f.Name.ToLowerInvariant().Contains("crc32"));
        static void Verify(ZipArchiveEntry entry,string file,CancellationToken token)
        {
            if (Crc==null) throw new NotSupportedException("ZIP checksums unavailable. Extract manually.");
            uint crc=uint.MaxValue;
            var bytes=new byte[65536];
            using var hash=SHA256.Create();
            using (var input=entry.Open())
            using (var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                int n;
                while ((n=input.Read(bytes,0,bytes.Length))>0)
                {
                    token.ThrowIfCancellationRequested();
                    if (output.Length+n>entry.Length) throw new InvalidDataException();
                    for (int i=0;i<n;i++) crc=Table[(crc^bytes[i])&255]^(crc>>8);
                    hash.TransformBlock(bytes,0,n,bytes,0);
                    output.Write(bytes,0,n);
                }
                hash.TransformFinalBlock(bytes,0,0);
                if (output.Length!=entry.Length || ~crc!=(uint)Crc.GetValue(entry)) throw new InvalidDataException();
                output.Flush(true);
            }
            using var saved=File.OpenRead(file);
            using var check=SHA256.Create();
            if (!hash.Hash.SequenceEqual(check.ComputeHash(saved))) throw new IOException();
        }
        bool Current()
        {
            var f=new FileInfo(path);
            return f.Exists && f.Length==size && f.LastWriteTimeUtc.Ticks==stamp && (f.Attributes&FileAttributes.ReparsePoint)==0;
        }
        public void Extract(CancellationToken token)
        {
            if (!Current() || Directory.Exists(Target) || File.Exists(Target) || string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(path)))
                throw new IOException();
            string temp=path+"."+Guid.NewGuid().ToString("N")+".partial";
            Directory.CreateDirectory(temp);
            bool moved=false;
            try
            {
                using (var stream=File.OpenRead(path))
                using (var zip=new ZipArchive(stream,ZipArchiveMode.Read))
                {
                    long total=0;
                    if (zip.Entries.Count>50000 || !zip.Entries.Any(Candidate)) throw new InvalidDataException();
                    var seen=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in zip.Entries)
                    {
                        token.ThrowIfCancellationRequested();
                        string name=entry.FullName.Replace('\\','/');
                        bool folder=name.EndsWith("/");
                        if (folder) name=name.Substring(0,name.Length-1);
                        if (entry.Length<0 || entry.Length>(32L<<30)-total || (folder && entry.Length!=0) ||
                            ((entry.ExternalAttributes>>28)&15) is not (0 or 4 or 8) || (entry.ExternalAttributes&1024)!=0 ||
                            !seen.Add(name) || name.Split('/').Any(p=>p=="" || p.EndsWith(".") || p.EndsWith(" ") ||
                                p.Contains(":") || p.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                                Regex.IsMatch(p,@"(?i)^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)"))) throw new InvalidDataException();
                        total+=entry.Length;
                        string file=Path.GetFullPath(Path.Combine(temp,name));
                        if (!file.StartsWith(temp+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                        Directory.CreateDirectory(folder?file:Path.GetDirectoryName(file));
                        if (!folder) Verify(entry,file,token);
                    }
                    token.ThrowIfCancellationRequested();
                    if (!Current()) throw new IOException();
                    Directory.Move(temp,Target);
                    moved=true;
                }
                if (Current()) File.Delete(path);
            }
            finally { if (!moved && Directory.Exists(temp)) Directory.Delete(temp,true); }
        }
    }
}
