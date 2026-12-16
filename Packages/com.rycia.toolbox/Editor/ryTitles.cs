using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Rycia.Toolbox
{
    internal static class Titles
    {
        static readonly Regex Prefix=new(@"^(?:\[(?:Free|For\s+VRChat)\]|\((?:Free|For\s+VRChat)\))\s*",RegexOptions.IgnoreCase);
        static readonly Regex Number=new(@"^\d+(?:[-./]\d+)*(?:\s*[-:–—]\s*|\s+)");
        static readonly Regex Article=new(@"^(The|A)\s+",RegexOptions.IgnoreCase);
        public static string Sort(string name)
        {
            string title=(name??"").Trim();
            var suffix=new List<string>();
            while (title.Length>0)
            {
                var m=Prefix.Match(title);
                if (!m.Success) m=Number.Match(title);
                if (!m.Success) m=Article.Match(title);
                if (!m.Success || m.Length==title.Length) break;
                if (char.IsLetterOrDigit(title[0])) suffix.Add(m.Value.Trim().TrimEnd('-','–','—',':').Trim());
                title=title.Substring(m.Length).TrimStart();
            }
            return title+string.Concat(suffix.Select(v=>", "+v));
        }
        public static string Display(string name,Settings settings)
        {
            if (settings?.ampersandTitles==true) name=Words.Label(name);
            if (settings?.capitalizeTitles==true)
            {
                name=Regex.Replace(name,@"(?<![\p{L}\p{N}'’])\p{Ll}",m=>m.Value.ToUpperInvariant());
                name=Regex.Replace(name,@"\b(Of|The)\b",m=>name.Take(m.Index).Any(char.IsLetterOrDigit)?m.Value.ToLowerInvariant():m.Value);
            }
            return name;
        }
        public static string Search(string text)=>Words.Label(text).Replace("'","").Replace("’","").Replace("‘","")
            .Replace("&"," & ");
        public static string[] Tokens(string query)=>Search(query).Split(new[]{' ','\t','\n'},StringSplitOptions.RemoveEmptyEntries);
        public static bool Matches(string normalized,string[] tokens)=>tokens.All(t=>normalized.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0);
        public static void Unique(List<Relation> relations)
        {
            foreach (var relation in relations)
                relation.kind=relation.kind.Trim().ToLowerInvariant() switch {
                    "add-on for" or "compatible with"=>"Compatible With",
                    "associated" or "related to"=>"Related To",
                    "remaster of"=>"Remaster Of",
                    "material or texture for"=>"Material or Texture For",
                    _=>relation.kind
                };
            var seen=new HashSet<string>(Words.CI);
            relations.RemoveAll(r=>!string.IsNullOrEmpty(r.id) && !seen.Add(r.kind.Trim()+"|"+r.id.Trim()));
        }
        public static string FolderKey(string folder)=>Store.Hash("pending-folder|"+folder.ToUpperInvariant()).Substring(0,32);
    }
}
