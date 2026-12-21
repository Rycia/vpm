using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace Rycia.Toolbox
{
    internal static class RedSim
    {
        public const string Catalog="https://sim.red/en/";
        public static StoreResult Parse(StoreLink source,string html)
        {
            var page=new Uri(source.url);
            string slug=source.slug;
            Match Find(string pattern)=>Regex.Match(html,pattern,RegexOptions.IgnoreCase|RegexOptions.Singleline,TimeSpan.FromMilliseconds(300));
            string Text(string pattern)=>WebUtility.HtmlDecode(Find(pattern).Groups[1].Value.Trim());
            string Panel(string id)=>Find(@"<section\b[^>]*\bid=""panel-"+id+@"""[^>]*>(.*?)</section>").Groups[1].Value;
            string name=Text(@"<h1[^>]*>([^<]+)</h1>");
            if (name=="" || !html.Contains("asset-stage") || !html.Contains("/assets/"+slug+"/")) throw new InvalidDataException();
            string summary=Text(@"<p class=""asset-stage__summary"">([^<]+)</p>");
            var r=new StoreResult();
            r.Add("Name",name);
            r.Add("Creator","RED_SIM");
            r.Add("Summary",summary);
            r.Add("Tagline",Text(@"<p class=""asset-stage__tagline"">([^<]+)</p>"));
            r.Add("Price",Text(@"<div class=""purchase-strip__price[^""]*"">(?:(?!</div>).)*?<strong>([^<]+)</strong>"));
            r.Add("List price",Text(@"<div class=""purchase-strip__price[^""]*"">(?:(?!</div>).)*?<del>([^<]+)</del>"));
            r.Add(Metadata.Description,Words.First(StoreMarkdown.FromStore(Panel("description")),summary));
            string docs=Panel("documentation"),terms=Panel("license");
            r.Add("Setup guide",StoreMarkdown.FromStore(docs));
            r.Add("Terms",StoreMarkdown.FromStore(terms));
            foreach (Match row in Regex.Matches(docs,@"<span>([^<]+)</span>\s*<strong>([^<]+)</strong>",RegexOptions.IgnoreCase))
            {
                string label=row.Groups[1].Value.Trim();
                if (label is "Format" or "Best use" or "Sales tiers" or "Platforms" or "Requirements")
                    r.Add(label=="Format"?"Category":label,WebUtility.HtmlDecode(row.Groups[2].Value));
            }

            var images=new List<string>();
            var stores=new List<string>();
            var videos=new List<string>();
            var references=new List<string>();
            foreach (Match tag in Regex.Matches(html,@"<(img|a)\s[^>]{1,8192}>",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(400)))
            {
                bool image=Words.CI.Equals(tag.Groups[1].Value,"img");
                string raw=RyciaShop.Attribute(tag.Value,image?"src":"href");
                if (raw=="" || !Uri.TryCreate(page,raw,out var uri) || uri.Scheme!="https" || uri.UserInfo!="" || !uri.IsDefaultPort) continue;
                var url=uri.AbsoluteUri;
                if (image)
                {
                    if (uri.IdnHost=="sim.red" && uri.Query=="" && uri.Fragment=="" &&
                        uri.AbsolutePath.StartsWith("/media/assets/"+slug+"/",StringComparison.Ordinal) &&
                        Regex.IsMatch(uri.AbsolutePath,@"(?i)\.(webp|gif|png|jpe?g)$") && !images.Contains(url)) images.Add(url);
                    continue;
                }
                string css=RyciaShop.Attribute(tag.Value,"class");
                if (css.Split(' ').Contains("icon-link--store"))
                {
                    var store=StoreLink.Read(new Link{url=url});
                    if (store!=null && (store.platform is "BOOTH" or "Jinxxy" or "Patreon" or "Gumroad")) stores.Add(store.url);
                }
                else if (css=="support-link")
                {
                    if (terms.Contains(tag.Value) && uri.IdnHost is "booth.pm" or "github.com" or "sim.red")
                        r.Add("License URL",url);
                    else if (Media.YouTube(url)!=null) videos.Add(url);
                    else if (uri.IdnHost is "github.com" or "redsim.github.io" or "vrchat.com" or "sim.red")
                        references.Add(url);
                }
            }
            var cover=images.FirstOrDefault(u=>Path.GetFileNameWithoutExtension(u)=="cover")??images.FirstOrDefault();
            r.Add("Thumbnail",cover);
            r.Add("Images",string.Join("\n",images.Where(u=>u!=cover && !Path.GetFileName(u).StartsWith("cover-sale-",StringComparison.Ordinal)).Take(23)));
            r.Add("Videos",string.Join("\n",videos.Distinct()));
            r.Add("Purchase pages",string.Join("\n",stores.Distinct()));
            r.Add("Documentation",string.Join("\n",references.Distinct()));
            return r;
        }

        public static void AddReferences(Product draft,StoreResult result)
        {
            foreach (var field in new[]{"Documentation","License URL"})
                if (result.values.TryGetValue(field,out string urls))
                    foreach (var url in urls.Split('\n'))
                    {
                        if (draft.links.Any(l=>Words.CI.Equals(l.url,url))) continue;
                        var host=new Uri(url).IdnHost;
                        string label=field=="License URL"?"RED_SIM license":host switch {
                            "vrchat.com"=>"Demo world","redsim.github.io"=>"VPM listing","github.com"=>"GitHub",_=>"RED_SIM" };
                        draft.links.Add(new Link{type=field=="License URL"?"License":"Documentation",url=url,platform=label});
                    }
        }
    }
}
