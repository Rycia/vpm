using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Rycia.Toolbox
{
    internal sealed class StoreOrigin
    {
        public string platform="", url="", seen="";
        // Store only variants that differ from the shared wording's preferred Markdown.
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string markdown;
        public bool manual, current=true;
        [Newtonsoft.Json.JsonIgnore] public int Rank => platform switch { "Jinxxy"=>0, "Gumroad"=>1, "BOOTH"=>2, RyciaShop.Platform=>3, "itch.io"=>4, "Neffertity"=>5, "Kayceecore"=>6, "Patreon"=>7, "RedSim"=>8, _=>9 };
    }

    internal sealed class StoreFact
    {
        public string field="", value="";
        public List<StoreOrigin> origins=new();
        public bool pinned;
        [Newtonsoft.Json.JsonIgnore] public StoreOrigin Best => origins.OrderByDescending(x=>x.current)
            .ThenBy(x=>x.Rank).ThenByDescending(x=>x.manual).ThenByDescending(x=>x.seen,StringComparer.Ordinal).First();
    }

    internal static class Metadata
    {
        public const string Description="Description";
        public static readonly string[] Editable={Description,"Name","Creator","Released","Updated","Version","Tags","Category","Price","Variants","Platforms","Summary","Requirements","Terms","Contributors","Purchase pages"};
        static readonly Regex Blocks=new(@"</?(?:br|p|li|ul|ol|div|h[1-6]|tr|blockquote|hr)\b[^>]*>",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(500));
        static readonly Regex Tags=new(@"</?[a-zA-Z][^<>]*>",RegexOptions.None,TimeSpan.FromMilliseconds(500));
        static readonly Regex Links=new(@"\[([^\]]{1,1024})\]\([^\)]{1,4096}\)",RegexOptions.None,TimeSpan.FromMilliseconds(500));
        static readonly Regex Tokens=new(@"[\p{L}\p{N}\p{M}]+");
        public static string Plain(string value)
        {
            string text=WebUtility.HtmlDecode(Tags.Replace(Blocks.Replace(value,"\n"),"")).Replace("\r","").Trim();
            return Regex.Replace(text,@"\n{3,}","\n\n");
        }
        // Only prose is word-compared. Punctuation can change the meaning of a price, URL or version.
        public static string Signature(string field,string value)
        {
            if (field!=Description && field!="Summary" && field!="Terms") return value.Trim();
            var prose=Links.Replace(Plain(value),"$1").Normalize(NormalizationForm.FormKC);
            prose=Regex.Replace(prose,@"(?m)^[ \t]*\d+[.)][ \t]+","");
            string signature=string.Join(" ",Tokens.Matches(prose).Cast<Match>().Select(m=>m.Value.ToUpperInvariant()));
            return signature=="" && field==Description?value:signature;
        }
        public static IEnumerable<StoreFact> Choices(Product d,string field) =>
            d.storeFacts.Where(f=>f.field==field && f.origins.Count!=0)
                .OrderByDescending(f=>f.Best.current).ThenBy(f=>f.Best.Rank)
                .ThenByDescending(f=>f.Best.manual).ThenByDescending(f=>f.Best.seen,StringComparer.Ordinal);
        public static StoreFact Preferred(Product d,string field)
        {
            var choices=Choices(d,field);
            var pin=choices.FirstOrDefault(f=>f.pinned);
            if (pin!=null) return pin;
            if (field=="Released")
            {
                // One current vote per storefront, even with multiple links or a manual override.
                var votes=choices.Where(f=>DateTime.TryParseExact(f.value,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None,out _))
                    .SelectMany(f=>f.origins.Where(o=>o.current).Select(o=>(fact:f,origin:o)))
                    .GroupBy(x=>x.origin.platform,Words.CI)
                    .Select(g=>g.OrderByDescending(x=>x.origin.manual).ThenByDescending(x=>x.origin.seen,StringComparer.Ordinal).First().fact);
                var winner=votes.GroupBy(f=>f.value).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal).FirstOrDefault();
                if (winner!=null) return winner.First();
            }
            return choices.FirstOrDefault();
        }

        public static void Record(Product d,string platform,string url,Dictionary<string,string> values,bool manual=false,bool fillOnly=false)
        {
            string now=DateTime.UtcNow.ToString("o");
            if (values.Any(v=>v.Value.Length>256*1024)) throw new ArgumentException();
            bool omitted=!fillOnly && platform=="Jinxxy" && !manual && values.ContainsKey("Product ID") &&
                (!values.TryGetValue(Description,out var text) || string.IsNullOrWhiteSpace(text));
            if (omitted)
            {
                foreach (var origin in Choices(d,Description).SelectMany(f=>f.origins).Where(o=>!o.manual && o.platform==platform && o.url==url))
                    origin.current=false;
                UpdateMarkdown(d);
                Apply(d,Description,false);
            }
            foreach (var pair in values)
            {
                if (string.IsNullOrWhiteSpace(pair.Value)) continue;
                string field=pair.Key, value=field==Description?pair.Value:pair.Value.Trim(), key=Signature(field,value);
                if (key.Length==0) { if (manual) throw new ArgumentException(); continue; }
                StoreFact match=null;
                foreach (var fact in d.storeFacts.Where(f=>f.field==field))
                {
                    foreach (var origin in fact.origins.Where(o=>o.url==url && o.platform==platform && o.manual==manual)) origin.current=false;
                    if (Signature(field,fact.value)==key) match=fact;
                }
                if (match==null)
                {
                    match=new StoreFact { field=field,value=value };
                    d.storeFacts.Add(match);
                }
                match.origins.RemoveAll(o=>o.url==url && o.platform==platform && o.manual==manual);
                match.origins.Add(new StoreOrigin { platform=platform,url=url,manual=manual,seen=now,markdown=field==Description && value!=match.value?value:null });
                if (field==Description) UpdateMarkdown(d);
            }
            foreach (var field in values.Keys.Where(Maps))
                if (!fillOnly || string.IsNullOrWhiteSpace(LocalValue(d,field))) Apply(d,field,false);
        }

        static void UpdateMarkdown(Product d)
        {
            foreach (var fact in Choices(d,Description).Where(f=>!f.pinned))
            {
                var preferred=fact.Best.markdown;
                if (string.IsNullOrEmpty(preferred)) continue;
                foreach (var source in fact.origins)
                {
                    var original=source.markdown??fact.value;
                    source.markdown=original==preferred?null:original;
                }
                fact.value=preferred;
            }
        }

        public static bool Maps(string field)=>field is Description or "Name" or "Creator" or "Released" or "Updated" or "Version";
        public static string LocalValue(Product d,string field)=>field switch {
            Description=>d.description,"Name"=>d.name,"Creator"=>d.creators,"Released"=>d.release,
            "Updated"=>d.updated,"Version"=>d.version,_=>""
        };
        public static void Select(Product d,string field,StoreFact choice)
        {
            foreach (var fact in Choices(d,field)) fact.pinned=fact==choice;
            if (field==Description) UpdateMarkdown(d);
            if (Maps(field)) Apply(d,field,true);
        }
        static void Apply(Product d,string field,bool explicitChoice)
        {
            string old=LocalValue(d,field);
            bool tracked=d.storeBindings.TryGetValue(field,out string hash) && Store.Hash(old)==hash;
            if (!explicitChoice && !tracked && !string.IsNullOrWhiteSpace(old)) return;
            var preferred=Preferred(d,field);
            if (preferred==null) return;
            if (explicitChoice && !tracked && !string.IsNullOrWhiteSpace(old) &&
                !Choices(d,field).Any(f=>Signature(field,f.value)==Signature(field,old)))
            {
                // Keep a copy of a hand-written value when the user explicitly switches away.
                d.storeFacts.Add(new StoreFact { field=field,value=old,origins=new List<StoreOrigin>{
                    new StoreOrigin { platform="Local",manual=true,current=false,seen=DateTime.UtcNow.ToString("o") }
                }});
            }
            string value=preferred.value;
            switch(field)
            {
                case Description: d.description=value; break;
                case "Name": d.name=value; break;
                case "Creator": d.creators=value; break;
                case "Released": d.release=value; break;
                case "Updated": d.updated=value; break;
                case "Version": d.version=value; break;
            }
            d.storeBindings[field]=Store.Hash(value);
        }
    }
}
