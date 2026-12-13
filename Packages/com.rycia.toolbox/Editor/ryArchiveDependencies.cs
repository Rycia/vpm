using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using static Rycia.Toolbox.KnownAssets;
using static Rycia.Toolbox.Words;

namespace Rycia.Toolbox
{
    // Collect only serialized component and material fields. An asset can precede its pathname
    // in the tar stream, so decide which evidence applies after all members have been read.
    internal sealed class ArchiveDependencies
    {
        static readonly Regex Reference=new(@"^\s*m_(Shader|Script):\s*\{[^}]*?\bguid:\s*([a-fA-F0-9]{32})\b");
        static readonly Regex ShaderName=new(@"^\s*(?:OriginalShader|m_ShaderName):\s*['""]?([^'""]+)",RegexOptions.IgnoreCase);
        static readonly Regex ScriptName=new(@"^\s*m_EditorClassIdentifier:\s*(?:[^:\s]*::)?([\w.]+)\s*$");
        sealed class Evidence
        {
            public readonly Dictionary<string,string> scripts=new(CI);
            public string shader="", shaderGuid="", original="";
        }
        readonly Dictionary<string,Evidence> members=new();
        readonly byte[] line=new byte[2048];
        int used;
        Evidence current;
        string asset;
        public void Start(Member member)
        {
            asset=member.guid; current=null; used=0;
        }

        public void Feed(byte[] chunk,int length,bool last)
        {
            for (int i=0;i<length;)
            {
                int end=Array.IndexOf(chunk,(byte)10,i,length-i);
                int count=(end<0?length:end)-i;
                if (used+count<=line.Length) Buffer.BlockCopy(chunk,i,line,used,count);
                used+=count;
                if (end<0 && !last) break;
                if (used<=line.Length && used>0) ReadLine(used);
                used=0;
                if (end<0) break;
                i=end+1;
            }
        }
        Evidence Hit()=>current??=members[asset]=new Evidence();
        void ReadLine(int length)
        {
            int i=0;
            while (i<length && (line[i]==32 || line[i]==9)) i++;
            if (i>=length || (line[i]!='m' && line[i]!='O')) return;
            if (line[i]=='m' && (i+2>=length || line[i+1]!='_' || (line[i+2]!='S' && line[i+2]!='E'))) return;
            var field=Encoding.UTF8.GetString(line,i,length-i).TrimEnd();
            if (field.StartsWith("OriginalShaderGUID:",StringComparison.Ordinal))
            {
                if (Ids.TryGetValue(field.Substring("OriginalShaderGUID:".Length).Trim(),out var original) && Shaders.Contains(original))
                    Hit().original=original;
                return;
            }
            var match=Reference.Match(field);
            if (match.Success)
            {
                string id=match.Groups[2].Value.ToLowerInvariant();
                Ids.TryGetValue(id,out var key);
                if (match.Groups[1].Value=="Shader")
                {
                    var hit=Hit();
                    hit.shaderGuid=id;
                    if (key!=null && Shaders.Contains(key)) hit.shader=key;
                }
                else if (key!=null && !Shaders.Contains(key)) Hit().scripts[key]=id;
                return;
            }
            match=ScriptName.Match(field);
            if (match.Success)
            {
                string name=match.Groups[1].Value;
                string key=name.StartsWith("RootMotion.FinalIK.",StringComparison.Ordinal)?Final:
                    name.StartsWith("nadena.dev.modular_avatar.core.",StringComparison.Ordinal)?MA:
                    name.StartsWith("VF.Model.VRCFury",StringComparison.Ordinal) || name.StartsWith("VF.Component.VRCFury",StringComparison.Ordinal)?Fury:
                    name=="d4rkAvatarOptimizer"?D4rk:"";
                if (key!="" && !Hit().scripts.ContainsKey(key)) Hit().scripts[key]="";
                return;
            }
            match=ShaderName.Match(field);
            if (!match.Success) return;
            var shader=match.Groups[1].Value;
            if (Regex.IsMatch(shader,@"(?i)\bpoiyomi[ _]+pro\b")) Hit().original=Pro;
            else if (Regex.IsMatch(shader,@"(?i)\bpoiyomi[ _]+toon\b")) Hit().original=Toon;
            else if (Regex.IsMatch(shader,@"(?i)(^|/)liltoon")) Hit().original=Lil;
            else if (Regex.IsMatch(shader,@"(?i)(^|/)mochie/")) Hit().original=Mochie;
        }

        static bool IsShader(string path)=>path.EndsWith(".shader",StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".shadergraph",StringComparison.OrdinalIgnoreCase);
        public void Complete(Inspection result)
        {
            var supplied=new HashSet<string>(CI);
            var optimized=new HashSet<string>(CI);
            bool shaderLibrary=false, hasShader=false, hasPrefab=false;
            foreach (var file in result.files)
            {
                if (file.hash==null) continue;
                hasPrefab|=file.path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase);
                bool shader=IsShader(file.path);
                if (shader && Regex.IsMatch(file.path,@"(?i)/(?:OptimizedShaders|_LockedShaderCache)/"))
                {
                    optimized.Add(file.guid);
                    continue;
                }
                hasShader|=shader;
                if (!shader && !file.path.EndsWith(".cs",StringComparison.OrdinalIgnoreCase)) continue;
                supplied.Add(file.guid);
                if (shader && Ids.TryGetValue(file.guid,out var key) && Shaders.Contains(key)) shaderLibrary=true;
            }
            shaderLibrary|=hasShader && !hasPrefab;
            result.hasShaderSources=hasShader;
            foreach (var file in result.files)
            {
                if (!members.TryGetValue(file.guid,out var hit)) continue;
                if (file.path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var script in hit.scripts)
                        if (!supplied.Contains(script.Value)) Add(script.Key,file.path);
                }
                if (!shaderLibrary && file.path.EndsWith(".mat",StringComparison.OrdinalIgnoreCase) &&
                    !supplied.Contains(hit.shaderGuid) && !hit.shaderGuid.StartsWith("0000000000000000",StringComparison.Ordinal))
                {
                    string key=First(hit.shader,hit.original);
                    Add(key,file.path);
                    if (key!="" && optimized.Contains(hit.shaderGuid)) result.optimized.AddIfMissing(key);
                }
            }
            void Add(string key,string path)
            {
                if (key!="" && !result.detected.ContainsKey(key)) result.detected.Add(key,path);
            }
        }

        public static IEnumerable<Dependency> Detected(Package package,string category)
        {
            if (package?.inspection==null) yield break;
            var detected=package.inspection.detected;
            bool shaderProduct=CI.Equals(category,"Shaders") || CI.Equals(category,"Shader") ||
                (package.inspection.hasShaderSources && Regex.IsMatch(Path.GetFileNameWithoutExtension(package.path),@"(?i)(?:^|[^a-z])shaders?(?:[^a-z]|$)"));
            foreach (var pair in detected)
            {
                var key=pair.Key;
                if (!Names.ContainsKey(key) || (Shaders.Contains(key) && shaderProduct)) continue;
                if (key==Toon && detected.ContainsKey(Pro)) continue;
                bool both=key==Pro && detected.ContainsKey(Toon);
                yield return new Dependency {
                    name=both?"Poiyomi Pro + Toon":Names[key],package=key,alternatives=Alternative(key),
                    unversionedAlternative=true,
                    notes="Detected in "+pair.Value+(both?"\nToon material · "+detected[Toon]:"")+
                        (package.inspection.optimized.Contains(key)?"\nAn optimized copy is bundled. The original shader may be needed to edit the material.":"")+
                        (key==Pro?"\nEither edition satisfies this check. Pro-only effects may still require Pro.":"")
                };
            }
        }
    }
}
