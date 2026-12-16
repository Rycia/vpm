using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Rycia.Toolbox
{
    // Match against a public catalog locally. No search strings, local paths or credentials go to the site.
    internal static class RyciaShop
    {
        public const string Host="rycia-soulblight.net", Platform="Rycia", Catalog="https://"+Host+"/shop";
        public const string License="Rycia's License", Terms="https://"+Host+"/license/latest/terms-of-use-personal/";
        public static bool Listed(Product d)=>d.links.Any(l=>StoreLink.Read(l)?.platform==Platform);
        public const string FuralityPortal="https://furality.online/accounts", FuralityTerms="https://furality.org/asset-license", FuralityLicense="Furality Asset License";
        public static bool Furality(Product d)=>Words.CI.Equals(d.MainCreator,"Furality") || !string.IsNullOrWhiteSpace(d.famId) ||
            d.links.Any(l=>l.type=="Product" && StoreLink.Read(l)?.platform=="Furality") || Words.Split(d.sources).Contains("Furality",Words.CI);
        public static string LicenseName(Product d)=>Words.First(d.licenseType,Furality(d)?FuralityLicense:Listed(d)?License:"");
        public static string LicenseTerms(Product d)=>Words.First(d.licenseUrl,Furality(d)?FuralityTerms:LicenseName(d)==License?Terms:"");
        static readonly TimeSpan Limit=TimeSpan.FromMilliseconds(800);
        const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.Singleline|RegexOptions.CultureInvariant;
        static string Part(string html,string pattern)=>Regex.Match(html,pattern,Options,Limit).Groups[1].Value;
        internal static string Attribute(string html,string name)=>WebUtility.HtmlDecode(Part(html,@"(?:^|\s)"+name+@"\s*=\s*[""']([^""']*)[""']"));
        static string Text(string html)=>Metadata.Plain(Regex.Replace(html,@"<(?:script|style)\b[^>]*>.*?</(?:script|style)>","",Options,Limit));
        static string Key(string name)=>Regex.Replace(name.Normalize(NormalizationForm.FormD),@"\p{Mn}","").Trim().ToUpperInvariant();

        public static bool Eligible(Product d)=>d.Credits().Any(name=>Regex.IsMatch(name,@"\bRycia\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant));
        public static StoreLink[] Sources(Product d)
        {
            bool allowed=Eligible(d);
            var sources=d.links.Select(StoreLink.Read).Where(l=>l!=null)
                .GroupBy(l=>l.url).Select(g=>g.First()).ToList();
            if (allowed && sources.All(s=>s.platform!=Platform))
                sources.Add(new StoreLink { platform=Platform,url=Catalog,slug="",titles=new[]{d.name,d.matchName} });
            return sources.ToArray();
        }

        public sealed class Card
        {
            public string slug,title,rating,category;
        }
        public static Card Match(StoreLink link,string catalog)
        {
            var cards=new Dictionary<string,Card>(StringComparer.OrdinalIgnoreCase);
            foreach (Match anchor in Regex.Matches(catalog,@"<a\b([^>]*)>(.*?)</a>",Options,Limit))
            {
                string attrs=anchor.Groups[1].Value;
                string path=Attribute(attrs,"href").TrimEnd('/');
                if (!Regex.IsMatch(path,@"^/shop/[A-Za-z0-9_-]{1,160}$")) continue;
                string slug=path.Substring(6);
                string img=Part(anchor.Groups[2].Value,@"(<img\b[^>]*>)");
                string title=Attribute(img,"alt");
                if (title=="" || cards.ContainsKey(slug)) continue;
                cards.Add(slug,new Card { slug=slug,title=title,rating=Attribute(attrs,"data-rating"),
                    category=Attribute(attrs,"data-primary-category") });
            }
            if (link.slug!="") return cards.TryGetValue(link.slug,out var explicitCard)?explicitCard:null;
            var names=new HashSet<string>(link.titles.Where(t=>!string.IsNullOrWhiteSpace(t)).Select(Key));
            var matches=cards.Values.Where(c=>names.Contains(Key(c.title))).ToList();
            return matches.Count==1?matches[0]:null;
        }

        public static StoreResult Parse(Card card,string html)
        {
            var result=new StoreResult();
            string detail=Part(html,@"(<h1\b.*?</main>)");
            string name=Text(Part(detail,@"<h1\b[^>]*>(.*?)</h1>"));
            if (name=="" || Key(name)!=Key(card.title)) throw new InvalidDataException();
            string content=Part(detail,@"<div\b[^>]*\bmarkdown-content\b[^>]*>(.*?)</main>");
            result.Add("Name",name);
            result.Add("Category",card.category);
            result.Add("Type",Text(Part(detail,@"<h2\b[^>]*>(.*?)</h2>")));
            result.Add("Description",Text(content));
            result.Add("Rating",card.rating);
            result.adult=card.rating!="" && !Words.CI.Equals(card.rating,"safe");
            result.Add("Terms",Text(Part(detail,@"<section\b[^>]*aria-label=""Product license""[^>]*>(.*?)</section>")));
            result.Add("Requirements",Text(Part(content,@"<h2\b[^>]*id=""(?:dependencies|requirements)""[^>]*>.*?</h2>(.*?)(?=<h2\b|$)")));
            var media=Part(html,@"(<img\b[^>]*id=""main-product-image""[^>]*>)");
            var urls=new List<string>();
            void Gallery(string tag)
            {
                foreach (var attr in new[]{"data-static-image","src","data-default-image"})
                {
                    string file=Attribute(tag,attr);
                    if (file!="" && Uri.TryCreate(new Uri(Catalog+"/"+card.slug+"/"),file,out var uri) &&
                        uri.Scheme=="https" && uri.IsDefaultPort && uri.Host==Host && uri.UserInfo=="" && uri.Query=="" && uri.Fragment=="")
                        urls.AddIfMissing(uri.AbsoluteUri);
                }
            }
            Gallery(media);
            foreach (Match button in Regex.Matches(html,@"<button\b[^>]*\bgallery-thumbnail\b[^>]*>(.*?)</button>",Options,Limit))
                Gallery(Part(button.Groups[1].Value,@"(<img\b[^>]*>)"));
            if (urls.Count>0)
            {
                result.Add("Thumbnail",urls[0]);
                result.Add("Images",string.Join("\n",urls.Take(24)));
            }
            var links=new List<string>();
            var prices=new List<string>();
            var terms=new List<string>();
            foreach (Match anchor in Regex.Matches(detail,@"<a\b([^>]*)>(.*?)</a>",Options,Limit))
            {
                string href=Attribute(anchor.Groups[1].Value,"href");
                if (href.StartsWith("/license/",StringComparison.Ordinal)) terms.Add("https://"+Host+href);
                var store=StoreLink.Read(new Link {url=href});
                if (store==null || store.platform==Platform) continue;
                links.Add(store.url);
                var price=Part(anchor.Groups[2].Value,@"<div\b[^>]*price-wrapper[^>]*>(.*)");
                if (price!="") prices.Add(store.platform+"  "+Regex.Replace(Text(price),@"\s+\.","."));
            }
            result.Add("Price",string.Join("\n",prices.Distinct()));
            result.Add("Store links",string.Join("\n",links.Distinct()));
            result.Add("License links",string.Join("\n",terms.Distinct()));
            return result;
        }
    }
}
