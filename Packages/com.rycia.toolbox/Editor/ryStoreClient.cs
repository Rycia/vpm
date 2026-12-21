using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Rycia.Toolbox
{
    internal sealed class StoreLink
    {
        public string platform,url,slug,shop,id;
        public bool ReferenceOnly=>platform=="Patreon" && id=="" || platform is "Furality" or "Discord" or "VRCArena" or "GitHub";
        public bool Directory=>platform is "Patreon" or "RedSim" or "Kayceecore" or "Nexyy" or "AllVRC" or "shader.gay";
        public string[] titles=Array.Empty<string>();
        static bool Segment(string s)=>Regex.IsMatch(s,@"^[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,159}$");
        public static string Web(string input)
        {
            var value=(input??"").Trim();
            if (value.StartsWith("//")) value="https:"+value;
            if (!value.Contains("://")) value="https://"+value;
            if (value.Contains("\\") || value.Any(char.IsWhiteSpace) ||
                !Uri.TryCreate(value,UriKind.Absolute,out var uri) || (uri.Scheme!="https" && uri.Scheme!="http") ||
                uri.UserInfo!="" || !uri.IsDefaultPort || uri.HostNameType!=UriHostNameType.Dns || !uri.Host.Contains(".")) return "";
            return new UriBuilder(uri){Scheme="https",Port=-1}.Uri.AbsoluteUri;
        }

        // Accept one URL per line, a space-separated paste or a JSON array of URL strings.
        public static string[] Pasted(string text)
        {
            text=(text??"").Trim();
            if (text.StartsWith("[") && text.EndsWith("]"))
            {
                try { return Store.Parse<string[]>(text).Where(s=>!string.IsNullOrWhiteSpace(s)).ToArray(); }
                catch { return Array.Empty<string>(); }
            }
            return Regex.Split(text,@"[\s,;]+").Where(s=>s.Length>0).ToArray();
        }
        public static void Normalize(Link link)
        {
            string address=Web(link.url);
            if (address=="") return;
            link.url=address;
            var store=Read(link);
            if (store==null) return;
            link.url=store.url;
            link.platform=store.platform=="BOOTH"?"Booth":store.platform;
        }
        public static bool AddProducts(Product product,string text)
        {
            var values=Pasted(text);
            if (values.Length==0 || values.Any(v=>Web(v)=="")) return false;
            foreach (var value in values)
            {
                var link=new Link {url=value};
                Normalize(link);
                if (!product.links.Any(l=>l.type=="Product" && Words.CI.Equals((Read(l)?.url??Web(l.url)).TrimEnd('/'),link.url.TrimEnd('/'))))
                    product.links.Add(link);
            }
            return true;
        }
        public static string CreatorPage(Link link)
        {
            var source=Read(link);
            if (source==null) return "";
            switch (source.platform)
            {
                case "Jinxxy": return "https://jinxxy.com/"+source.shop.ToLowerInvariant();
                case "Gumroad" when source.shop!="": return "https://"+source.shop+".gumroad.com";
                case "itch.io": return "https://"+source.shop+".itch.io";
                case RyciaShop.Platform: return RyciaShop.Catalog;
                case "RedSim": return RedSim.Catalog;
                case "Kayceecore": return "https://kayceecore.com/";
                case "shader.gay": return "https://shader.gay/";
                case "Neffertity": return "https://www.artbyneffertity.com/store";
                default: return "";
            }
        }
        public static string[] InferredStores(Product d)
        {
            var saved=d.links.Where(l=>l.type=="Creator").Select(l=>Web(l.url).TrimEnd('/'));
            return d.links.Select(CreatorPage).Where(url=>url!="").Except(saved,Words.CI).ToArray();
        }
        public static StoreLink Read(Link link)
        {
            if (link.type!="Product" || !Uri.TryCreate(Web(link.url),UriKind.Absolute,out var uri) ||
                uri.Scheme!="https" || uri.UserInfo!="" || !uri.IsDefaultPort || link.url.Contains("\\")) return null;
            string host=uri.IdnHost.ToLowerInvariant();
            if (host.StartsWith("www.",StringComparison.Ordinal)) host=host.Substring(4);
            if (host=="patreon.com") return Patreon.Link(uri);
            var parts=uri.AbsolutePath.Trim('/').Split('/');
            if (!parts.All(Segment)) return null;
            string slug=parts.Last();
            var source=new StoreLink { slug=slug,url="https://"+host+"/"+string.Join("/",parts),shop="",id="" };
            if (host=="furality.online" && parts.Length==1 && slug=="accounts")
            { source.platform="Furality"; source.url=RyciaShop.FuralityPortal; }
            else if (host=="discord.com" && Regex.IsMatch(uri.AbsolutePath.TrimEnd('/'),@"^/channels/\d{15,22}/\d{15,22}(/\d{15,22})?$"))
            { source.platform="Discord"; source.url="https://discord.com/"+string.Join("/",parts); }
            else if (host=="sim.red" && parts.Length==3 && (parts[0]=="en" || parts[0]=="jp") && parts[1]=="assets" &&
                Regex.IsMatch(slug,@"\A[a-z0-9][a-z0-9-]{0,100}\z"))
            { source.platform="RedSim"; source.url+="/"; }
            else if (host=="kayceecore.com" && parts.Length==2 && parts[0]=="b" && Regex.IsMatch(slug,@"\A[A-Za-z0-9_-]{1,80}\z"))
                source.platform="Kayceecore";
            else if (host=="shader.gay" && parts.Length==2 && parts[0]=="products") source.platform="shader.gay";
            else if (host=="allvrc.com" && parts.Length==2 && parts[0]=="products") source.platform="AllVRC";
            else if (host=="nexyy.com" && parts.Length==2 && !Regex.IsMatch(parts[0],@"(?i)^(api|auth|cdn-cgi|image-proxy|browse|login|sitemaps)$"))
            { source.platform="Nexyy"; source.shop=parts[0]; }
            else if ((host=="booth.pm" || host.EndsWith(".booth.pm",StringComparison.Ordinal)) &&
                (parts.Length==2 || (parts.Length==3 && Regex.IsMatch(parts[0],@"^[a-z]{2}(-[a-z]{2})?$",RegexOptions.IgnoreCase))) &&
                parts[parts.Length-2]=="items" && Regex.IsMatch(slug,@"^[0-9]{1,18}$"))
            {
                source.platform="BOOTH"; source.url="https://booth.pm/items/"+slug;
            }
            else if (host=="github.com" && parts.Length==2 && parts.All(p=>p!="." && p!=".."))
            { source.platform="GitHub"; source.shop=parts[0]; }
            else if (host=="vrcarena.com" && parts.Length==2 && parts[0]=="assets")
            { source.platform="VRCArena"; source.url="https://www.vrcarena.com/assets/"+slug; }
            else if (host=="artbyneffertity.com" && (parts.Length==2 || (parts.Length==3 && parts[1]=="vr")) && parts[0]=="store")
            {
                source.platform="Neffertity"; source.url="https://www.artbyneffertity.com/"+string.Join("/",parts);
            }
            else if (host.EndsWith(".itch.io",StringComparison.Ordinal) && parts.Length==1 && Segment(host.Split('.')[0]) && host.Split('.').Length==3 &&
                !new[]{"api","itch","admin","support","docs"}.Contains(host.Split('.')[0]))
            { source.platform="itch.io"; source.shop=host.Split('.')[0]; }
            else if (host==RyciaShop.Host && parts.Length==2 && parts[0]=="shop" && Regex.IsMatch(slug,@"^[a-zA-Z0-9_-]+$"))
                source.platform=RyciaShop.Platform;
            else if (host=="jinxxy.com" && parts.Length==2 && parts[0]!="market" && slug!="products")
            {
                source.platform="Jinxxy"; source.shop=parts[0]; source.id=link.jinxxyId.Trim();
            }
            else if ((parts.Length==2 && parts[0]=="l" && (host=="gumroad.com" || host.EndsWith(".gumroad.com",StringComparison.Ordinal))) ||
                     (host=="gum.co" && parts.Length==1))
            {
                source.platform="Gumroad";
                if (host.EndsWith(".gumroad.com",StringComparison.Ordinal)) source.shop=host.Split('.')[0];
            }
            else return null;
            return source;
        }
    }

    internal sealed class StoreResult
    {
        public readonly Dictionary<string,string> values=new();
        public string error="";
        public readonly List<ItchFile> downloads=new();
        public string access="";
        public Patreon patreon;
        public readonly List<(string id,string name)> choices=new();
        public bool adult;
        public void Add(string field,string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) values[field]=field==Metadata.Description?value:value.Trim();
        }
    }

    internal static class StoreFields
    {
        public static string Str(JToken token)=>token is JValue v && v.Value!=null ?
            Convert.ToString(v.Value,CultureInfo.InvariantCulture).Trim():"";
        public static IEnumerable<JToken> Items(JToken token)=>token is JArray a?a.Children():Enumerable.Empty<JToken>();
        static string List(JToken token)=>string.Join(", ",Items(token).Select(x=>x is JObject?Str(x["name"]):Str(x)).Where(s=>s!=""));
        static string Date(JToken token)
        {
            string value=Str(token);
            return value.Length>=10 && DateTime.TryParseExact(value.Substring(0,10),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _) ? value.Substring(0,10):"";
        }
        static string Image(JToken token)=>Uri.TryCreate(Str(token),UriKind.Absolute,out var u) && u.Scheme=="https" && u.UserInfo=="" && u.Query=="" && !Images.Icon(u.AbsoluteUri) ? u.AbsoluteUri:"";
        static string Variant(JToken v,string price,string unit)
        {
            string amount=Str(v[price]);
            return string.Join(" · ",new[]{Str(v["name"]),amount==""?"":amount+" "+unit,Str(v["status"])}.Where(s=>s!=""));
        }
        public static StoreResult Parse(StoreLink link,JObject item,string creator="")
        {
            var r=new StoreResult();
            if (Str(item["name"])=="" || Str(item["id"])=="") throw new InvalidDataException();
            r.Add("Name",Str(item["name"]));
            r.Add("Product ID",Str(item["id"]));
            r.Add("Creator",creator);
            if (link.platform=="Gumroad" || link.platform=="Jinxxy")
            {
                string raw=Words.First(item["description_markdown"]?.Value<string>(),item["markdown_description"]?.Value<string>());
                r.Add(Metadata.Description,raw!=""?raw:StoreMarkdown.FromStore(item["description"]?.Value<string>()));
            }
            else r.Add(Metadata.Description,Metadata.Plain(Str(item["description"])));
            r.Add("Tags",List(item["tags"]));
            r.Add("Category",Str(item["category"]));
            r.Add("Updated",Date(item["updated_at"]));
            r.Add("Released",Words.First(Date(item["published_at"]),Date(item["released_at"]),Date(item["release_date"])));
            r.Add("Listed",Date(item["created_at"]));
            if (link.platform=="BOOTH")
            {
                if (Str(item["id"])!=link.slug || (bool?)item["is_placeholder"]==true) throw new InvalidDataException();
                r.Add("Creator",Str(item["shop"]?["name"]));
                r.Add("Category",Str(item["category"]?["name"]));
                r.Add("Price",Str(item["price"]));
                r.Add("Variants",string.Join("\n",Items(item["variations"]).OfType<JObject>().Select(x=>Variant(x,"price","JPY"))));
                r.Add("Images",string.Join("\n",Items(item["images"]).OfType<JObject>().Select(x=>Image(x["original"])).Where(v=>v!="")));
                r.Add("Sold out",Str(item["is_sold_out"]));
                r.Add("Sale ended",Str(item["is_end_of_sale"]));
                r.Add("Adult content",Str(item["is_adult"]));
                r.adult=(bool?)item["is_adult"]==true;
            }
            else if (link.platform=="Jinxxy")
            {
                string currency=Str(item["currency_code"]);
                r.Add("Price",(Str(item["base_price"])+" "+currency).Trim());
                r.Add("Pay what you want",Str(item["pwyw_pricing"]));
                r.Add("Variants",string.Join("\n",Items(item["versions"]).OfType<JObject>().Select(x=>Variant(x,"price",currency))));
                r.Add("Restrictions",List(item["restrictions"]));
                r.Add("Platforms",List(item["platforms"]));
                r.Add("Type",List(item["type"]));
                r.Add("Gender",Str(item["gender"]));
                r.Add("Visibility",Str(item["visibility"]));
            }
            else
            {
                string currency=Str(item["currency"]).ToUpperInvariant();
                string price=Str(item["formatted_price"]);
                if (price=="" && decimal.TryParse(Str(item["price"]),NumberStyles.Number,CultureInfo.InvariantCulture,out var cents))
                    price=(cents/100m).ToString("0.00",CultureInfo.InvariantCulture);
                if (price!="") r.Add("Price",(price+" "+currency).Trim());
                r.Add("Summary",Metadata.Plain(Str(item["custom_summary"])));
                r.Add("Published",Str(item["published"]));
                r.Add("Pay what you want",Str(item["customizable_price"]));
                r.Add("Billing interval",Str(item["subscription_duration"]));
                r.Add("Thumbnail",Image(item["thumbnail_url"]));
                r.Add("Variants",string.Join("\n",Items(item["variants"]).OfType<JObject>().Select(x=>Str(x["title"])+"  "+List(x["options"]))));
                r.Add("Refund period",Str(item["refund_policy"]?["refund_period"]));
            }
            if (link.platform=="Jinxxy" || link.platform=="Gumroad")
            {
                // Only public previews returned by the creator API. Never traverse product files.
                var previews=new[]{Image(item["thumbnail_url"]),Image(item["cover_url"]),Image(item["preview_url"])}
                    .Concat(Items(item["images"]).Select(t=>t is JObject?Image(t["url"]):Image(t)))
                    .Where(u=>u!="").Distinct().Take(24).ToArray();
                r.Add("Images",string.Join("\n",previews.Where(u=>!Media.Video(new Uri(u).AbsolutePath))));
                r.Add("Videos",string.Join("\n",previews.Append(Image(item["video_url"])).Where(u=>u!="" &&
                    (Media.Video(new Uri(u).AbsolutePath) || Media.YouTube(u)!=null)).Distinct()));
            }
            return r;
        }

        public static StoreResult Itch(StoreLink link,JObject profile)
        {
            var game=Items(profile["games"]).OfType<JObject>().FirstOrDefault(g=>StoreLink.Web(Str(g["url"])).TrimEnd('/')==link.url);
            if (game==null || Str(game["title"])=="") return new StoreResult {error="No matching project in your itch.io creator account. Enter source details manually."};
            var r=new StoreResult {adult=(bool?)game["adult"]==true};
            r.Add("Name",Str(game["title"])); r.Add("Creator",Words.First(Str(game["user"]?["display_name"]),Str(game["user"]?["username"]),link.shop));
            if (long.TryParse(Str(game["min_price"]),out var cents) && cents>=0)
                r.Add("Price",(cents/100m).ToString("0.00",CultureInfo.InvariantCulture)+" "+Words.First(Str(game["currency"]),"USD"));
            r.Add("Terms",Words.First(Str(game["license"]),Str(game["license"] is JObject terms ? terms["name"] : null)));
            r.Add("Tags",List(game["tags"]));
            r.Add("Classification",Str(game["type"]));
            r.Add("Status",Str(game["status"]));
            r.Add("Version",Str(game["version"]));
            r.Add("Images",string.Join("\n",Items(game["screenshots"]).Select(t=>Image(t is JObject?t["url"]:t)).Where(u=>u!="")));
            r.Add("Product ID",Str(game["id"])); r.Add("Summary",Str(game["short_text"]));
            r.Add("Thumbnail",Image(game["cover_url"]));
            r.Add("Released",Date(game["published_at"])); r.Add("Updated",Date(game["updated_at"]));
            r.Add("Type",Str(game["classification"]));
            r.Add("Platforms",string.Join(", ",new[]{"windows","osx","linux","android"}.Where(p=>Str(game["p_"+p])=="True")));
            return r;
        }
        // Public product metadata only. Never scan checkout forms, scripts or related-product cards for images.
        internal static StoreResult Kayceecore(StoreLink link,string html,bool saved=false)
        {
            if (html.Length>8<<20 || link.platform!="Kayceecore" || html.Contains("cf-chl-") ||
                html.Contains("challenge-platform/") || html.Contains("Attention Required! | Cloudflare")) throw new InvalidDataException();
            var timeout=TimeSpan.FromMilliseconds(300);
            const RegexOptions flags=RegexOptions.IgnoreCase|RegexOptions.Singleline;
            var meta=new Dictionary<string,string>(Words.CI);
            var images=new List<string>();
            bool matched=false;
            void Identity(string url)
            {
                if (string.IsNullOrWhiteSpace(url)) return;
                if (url.StartsWith("/b/",StringComparison.Ordinal)) url="https://kayceecore.com"+url;
                var other=StoreLink.Read(new Link{url=url});
                if (other?.url!=link.url) throw new InvalidDataException();
                matched=true;
            }
            void Image(string value)
            {
                if (value.StartsWith("//")) value="https:"+value;
                if (!Uri.TryCreate(value,UriKind.Absolute,out var uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
                    uri.UserInfo!="" || uri.Query!="" || uri.Fragment!="" || !GalleryIndex.KayceeHost(uri.Host) ||
                    !Regex.IsMatch(uri.AbsolutePath,@"(?i)\.(jpe?g|png|gif|webp)$")) return;
                images.Add(uri.AbsoluteUri);
            }
            foreach (Match tag in Regex.Matches(html,@"<(?:meta|link)\b[^>]{1,8192}>",flags,timeout))
            {
                string Attr(string key)=>RyciaShop.Attribute(tag.Value,key).Trim();
                if (Words.CI.Equals(Attr("rel"),"canonical")) Identity(Attr("href"));
                var key=Words.First(Attr("property"),Attr("name")).ToLowerInvariant();
                var value=Attr("content");
                if (key=="og:url") Identity(value);
                if (key=="og:image" || key=="og:image:secure_url") Image(value);
                if (key!="" && value!="" && !meta.ContainsKey(key)) meta[key]=value;
            }
            string Get(string key)=>meta.TryGetValue(key,out var value)?value:"";
            JObject product=null;
            foreach (Match script in Regex.Matches(html,@"<script\b([^>]{0,1024})>(.*?)</script\s*>",flags,timeout))
            {
                if (!Words.CI.Equals(RyciaShop.Attribute(script.Groups[1].Value,"type"),"application/ld+json")) continue;
                JToken data;
                try { data=Store.Parse<JToken>(script.Groups[2].Value); }
                catch (Newtonsoft.Json.JsonException) { continue; }
                IEnumerable<JToken> nodes=data is JObject root && root["@graph"] is JArray graph?graph.Children():
                    data is JArray array?array.Children():new[]{data};
                foreach (var node in nodes.OfType<JObject>().Where(n=>Words.CI.Equals(Str(n["@type"]),"Product")))
                {
                    var url=Str(node["url"]);
                    if (url!="" && StoreLink.Read(new Link{url=url})?.url!=link.url) continue;
                    Identity(url);
                    product=node; break;
                }
                if (product!=null) break;
            }
            string name=Words.First(Str(product?["name"]),Get("og:title"),Get("twitter:title"));
            if ((saved && !matched) || name=="" || (!matched && product==null && !Get("og:type").StartsWith("product",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException();
            if (product?["image"] is JArray gallery)
                foreach (var entry in gallery) Image(Str(entry is JObject obj?obj["url"]:entry));
            else Image(Str(product?["image"] is JObject picture?picture["url"]:product?["image"]));
            Image(Get("twitter:image"));
            var offer=product?["offers"] as JObject ?? (product?["offers"] as JArray)?.OfType<JObject>().FirstOrDefault();
            string price=Words.First(Str(offer?["price"]),Get("product:price:amount"),Get("og:price:amount"));
            string currency=Words.First(Str(offer?["priceCurrency"]),Get("product:price:currency"),Get("og:price:currency"));
            var result=new StoreResult();
            result.Add("Name",name);
            result.Add("Creator","Kayceecore");
            result.Add(Metadata.Description,StoreMarkdown.FromStore(Words.First(Str(product?["description"]),Get("og:description"),Get("description"),Get("twitter:description"))));
            if (price!="") result.Add("Price",(price+" "+currency).Trim());
            result.Add("Thumbnail",images.FirstOrDefault());
            result.Add("Images",string.Join("\n",images.Distinct().Skip(1)));
            result.adult=Words.CI.Equals(Get("rating"),"adult") || Regex.IsMatch(name,@"(?i)\bNSFW\b|18\+");
            return result;
        }

        public static StoreResult DirectoryPage(StoreLink link,string html)
        {
            var fields=new Dictionary<string,string>(Words.CI);
            foreach (Match tag in Regex.Matches(html,@"<meta\b[^>]*>",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(500)))
            {
                var key=Words.First(RyciaShop.Attribute(tag.Value,"property"),RyciaShop.Attribute(tag.Value,"name"));
                fields[key]=RyciaShop.Attribute(tag.Value,"content");
            }
            string Get(string name)=>fields.TryGetValue(name,out var value)?value.Trim():"";
            if (Get("og:title")=="" || (Get("og:url")!="" && Get("og:url").TrimEnd('/')!=link.url && !(link.platform=="shader.gay" && Get("og:url").TrimEnd('/')=="https://shader.gay")))
                throw new InvalidDataException();
            var result=new StoreResult();
            result.Add("Name",Regex.Replace(Get("og:title"),@"\s*(\| AllVRC|- Nexyy)$",""));
            result.Add("Creator",Get("author"));
            result.Add(Metadata.Description,Words.First(Get("og:description"),Get("description")));
            result.Add("Price",(Get("product:price:amount")+" "+Get("product:price:currency")).Trim());
            string image=Get("og:image");
            if (Uri.TryCreate(image,UriKind.Absolute,out var u) && u.Scheme=="https" && u.UserInfo=="" &&
                u.Query=="" && u.Fragment=="" && u.IsDefaultPort && !Images.Icon(image) &&
                !u.AbsolutePath.StartsWith("/image-proxy/") && !u.AbsolutePath.StartsWith("/api/")) result.Add("Thumbnail",image);
            if (link.platform=="shader.gay")
            {
                var timeout=TimeSpan.FromMilliseconds(400);
                var options=RegexOptions.IgnoreCase|RegexOptions.Singleline;
                var prices=new List<string>();
                var pictures=new List<string>();
                var docs=new List<string>();
                var shops=new List<string>();
                foreach (Match img in Regex.Matches(html,@"<img\b[^>]*>",options,timeout))
                {
                    var path=RyciaShop.Attribute(img.Value,"src");
                    if (Regex.IsMatch(path,@"^/assets/products/[\w./-]+\.(webp|gif|png|jpg|jpeg)$",RegexOptions.IgnoreCase) && !path.Contains(".."))
                        pictures.Add("https://shader.gay"+path);
                }
                foreach (Match a in Regex.Matches(html,@"<a\b([^>]*)>(.*?)</a>",options,timeout))
                {
                    var url=RyciaShop.Attribute(a.Groups[1].Value,"href");
                    var label=Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(a.Groups[2].Value,"<[^>]*>"," ")) ,@"\s+"," ").Trim();
                    if (url=="/" && label.EndsWith(" (shader.gay)")) result.Add("Creator",label.Split('(')[0].Trim());
                    if (url.StartsWith("https://docs.shader.gay/",StringComparison.Ordinal)) docs.Add(url);
                    if (Media.YouTube(url)!=null) { result.Add("Videos",url); result.Add("Showcase",label); }
                    if (!Regex.IsMatch(url,@"^https://[a-z0-9-]+\.shader\.gay/(gumroad|lemonsqueezy)/?$")) continue;
                    string shop=url.Contains("/gumroad")?"Gumroad":"Lemon Squeezy";
                    shops.Add(url);
                    var price=Regex.Match(label,@"[€$£¥]\s*\d+(?:[.,]\d+)?");
                    if (price.Success) prices.Add(shop+" "+price.Value);
                }
                result.Add("Price",string.Join("\n",prices.Distinct()));
                result.Add("Purchase pages",string.Join("\n",shops.Distinct()));
                result.Add("Documentation",string.Join("\n",docs.Distinct()));
                result.Add("Images",string.Join("\n",pictures.Distinct()));
            }
            return result;
        }

        public static void ApplyStoreVideos(Product draft,StoreResult result)
        {
            if (!result.values.TryGetValue("Videos",out var videos)) return;
            foreach (string url in videos.Split('\n'))
                if (Media.YouTube(url)!=null && !draft.tutorials.Any(t=>Media.YouTube(t.url)==Media.YouTube(url)))
                    draft.tutorials.Add(new Tutorial{url=url,title=result.values.TryGetValue("Showcase",out var title)?title:"Showcase"});
        }

        public static void ApplyShaderLinks(Product draft,StoreResult result,bool mediaOnly)
        {
            ApplyStoreVideos(draft,result);
            if (mediaOnly) return;
            string[] Lines(string field)=>result.values.TryGetValue(field,out var value)?value.Split('\n'):Array.Empty<string>();
            foreach (string field in new[]{"Documentation","Purchase pages"})
                foreach (string url in Lines(field))
                {
                    if (draft.links.Any(l=>Words.CI.Equals(l.url,url))) continue;
                    bool doc=field=="Documentation";
                    draft.links.Add(new Link{url=url,type=doc?"Documentation":"Product",
                        platform=doc?"shader.gay":url.Contains("/gumroad")?"Gumroad":"Lemon Squeezy"});
                }
        }

        public static StoreResult Neffertity(StoreLink link,string html)
        {
            var tags=new Dictionary<string,string>(Words.CI);
            foreach (Match tag in Regex.Matches(html,@"<meta\b[^>]*>",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(500)))
                tags[RyciaShop.Attribute(tag.Value,"property")]=RyciaShop.Attribute(tag.Value,"content");
            string Value(string name)=>tags.TryGetValue(name,out string value)?value.Trim():"";
            if (Value("og:type")!="product" || Value("og:url").TrimEnd('/')!=link.url || Value("og:title")=="")
                throw new InvalidDataException();
            var result=new StoreResult();
            result.Add("Name",Regex.Replace(Value("og:title"),@"\s*[—–-]\s*Art by Neffertity$",""));
            result.Add("Creator","Neffertity");
            var images=new List<string>();
            void AddImage(string url)
            {
                if (url.StartsWith("//")) url="https:"+url;
                if (url.StartsWith("http://")) url="https://"+url.Substring(7);
                if (Uri.TryCreate(url,UriKind.Absolute,out var u) && u.Scheme=="https" && u.UserInfo=="" && u.IsDefaultPort &&
                    GalleryIndex.NefferHost(u.Host) && Regex.IsMatch(u.AbsolutePath,@"\.(png|jpe?g|gif|webp)$",RegexOptions.IgnoreCase))
                    images.Add(u.GetLeftPart(UriPartial.Path));
            }
            foreach (Match tag in Regex.Matches(html,@"<img\b[^>]*>",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(500)))
                if (RyciaShop.Attribute(tag.Value,"class").Split(' ').Contains("ProductItem-gallery-slides-item-image"))
                    AddImage(RyciaShop.Attribute(tag.Value,"data-src"));
            if (images.Count==0) AddImage(Value("og:image:secure_url"));
            if (images.Count==0) AddImage(Value("og:image"));
            if (images.Count==0) foreach (Match block in Regex.Matches(html,@"<script\b[^>]*application/ld\+json[^>]*>(.*?)</script>",RegexOptions.IgnoreCase|RegexOptions.Singleline,TimeSpan.FromMilliseconds(500)))
            {
                try
                {
                    var product=Store.Parse<JObject>(block.Groups[1].Value);
                    if (Str(product?["@type"])!="Product" || (Str(product["url"])!="" && Str(product["url"]).TrimEnd('/')!=link.url)) continue;
                    var image=product["image"];
                    foreach (var item in image as JArray ?? new JArray(image??""))
                        AddImage(Str(item is JObject?item["url"]:item));
                }
                catch (Newtonsoft.Json.JsonException) { }
            }
            result.Add("Thumbnail",images.FirstOrDefault());
            result.Add("Images",string.Join("\n",images.Distinct().Skip(1)));
            result.Add("Summary",Value("og:description"));
            result.Add("Price",Value("product:price:amount")+" "+Value("product:price:currency"));
            result.Add("Released",Date(Value("product:release_date")));
            return result;
        }
    }

    internal static class MyMemory
    {
        internal sealed class Result
        {
            public string text, error;
            public DateTime retry;
        }
        public static string Folder=>Path.Combine(Store.ProfileDirectory,"Translations");
        public static int Limit(bool email)=>email?50000:5000;
        public static bool ValidEmail(string email)
        {
            if (string.IsNullOrEmpty(email) || email.Length>254 || email.Any(c=>c<=32 || c>=127)) return false;
            try
            {
                var address=new System.Net.Mail.MailAddress(email);
                return address.Address==email && address.Host.Contains(".");
            }
            catch (FormatException) { return false; }
        }
        // The API limits q to 500 UTF-8 bytes. Preserve whitespace around each request.
        internal static IEnumerable<string> Segments(string text)
        {
            int start=0;
            while (start<text.Length)
            {
                int end=start,stop=start,bytes=0;
                while (end<text.Length)
                {
                    int size=char.IsSurrogatePair(text,end)?2:1;
                    bytes+=Encoding.UTF8.GetByteCount(text,end,size);
                    if (bytes>500) break;
                    end+=size;
                    if ("。！？.!?\n".Contains(text[end-1])) stop=end;
                    else if (char.IsWhiteSpace(text[end-1]) && stop==start && bytes>=420) stop=end;
                }
                if (end<text.Length && stop>start) end=stop;
                yield return text.Substring(start,end-start);
                start=end;
            }
        }

        static string UsagePath(string folder,bool email)=>Path.Combine(folder,email?"email.json":"anonymous.json");
        static JObject Usage(string path)
        {
            string today=DateTime.UtcNow.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            if (File.Exists(path))
            {
                var old=Store.Parse<JObject>(Store.Read(path,4096));
                if ((string)old["date"]==today) return old;
            }
            return new JObject {["date"]=today,["used"]=0,["paused"]=false};
        }
        public static string UsageLabel(bool email)
        {
            try
            {
                var usage=Usage(UsagePath(Folder,email));
                return $"Requested today (UTC)   {(int)usage["used"]:N0} / {Limit(email):N0} characters"+((bool)usage["paused"]?"   ·   Paused":"");
            }
            catch { return "Usage unavailable"; }
        }
        static bool Reserve(string folder,bool email,int chars,bool pause=false)
        {
            var file=UsagePath(folder,email);
            using var gate=new Mutex(false,@"Local\RyciaToolboxUsage"+Store.Hash(file));
            try { if (!gate.WaitOne(2000)) throw new IOException(); }
            catch (AbandonedMutexException) {}
            try
            {
                var usage=Usage(file);
                if (pause) usage["paused"]=true;
                else
                {
                    int count=(int)usage["used"]+chars;
                    if ((bool)usage["paused"] || count>Limit(email)) return false;
                    usage["used"]=count;
                }
                Store.Atomic(file,Encoding.UTF8.GetBytes(Store.Json(usage)),File.Exists(file));
                return true;
            }
            finally { gate.ReleaseMutex(); }
        }
        // Abstain for ambiguous descriptions and let the provider detect those.
        static readonly (string code,string[] words)[] vocabulary={
            ("en","the this is are in for with and or of a an to your you can use it includes included requires only not do on my from has these please avatar avatars outfit texture textures files package model compatible product download made free version support hello world custom clothing accessories rigged wings hair shoes animation animations shader shaders materials purchase required unitypackage works available more information here add one terms sale file before install how setup read performance optimized features contains designed comes color colors licence license".Split(' ')),
            ("de","der die das ein eine einer einem einen ist sind diese dieser dieses für mit und oder von zu du dein den dem auf aus im wird nicht nur bitte kann enthält dateien benötigt unterstützt".Split(' ')),
            ("fr","le la les un une des du de est sont cette ce ces pour avec et ou vous votre vos dans sur pas peut contient comprend inclus fichiers merci ne nécessite modèle".Split(' ')),
            ("es","el la las los una un de del es son este esta estos para con y o en que se tu tus puedes usar incluye archivos solo por no necesitas modelo gracias".Split(' ')),
            ("pt","o os as um uma de da do das dos é são este esta estes para com e ou em que se você seu sua pode inclui arquivos apenas por não precisa modelo obrigado".Split(' '))
        };
        internal static string Detect(string input)
        {
            string text=Regex.Replace(input,@"https?://\S+|\x60[^\x60]*\x60"," ",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(200));
            int kana=0,han=0,korean=0,latin=0;
            foreach (char c in text)
            {
                if (!char.IsLetter(c)) continue;
                if (c>='\u3041' && c<='\u30ff') kana++;
                else if (c>='\u3400' && c<='\u9fff') han++;
                else if (c>='\uac00' && c<='\ud7af') korean++;
                else if (c<='\u024f') latin++;
                else return "";
            }
            if (kana+korean+han>0)
            {
                if (latin>Math.Max(10,(kana+korean+han)*2) || (kana>0 && korean>0)) return "";
                if (kana>0) return "ja";
                if (korean>0) return "ko";
                return han>=4?"zh":"";
            }
            var words=new HashSet<string>(Regex.Split(text.ToLowerInvariant(),@"[^\p{L}]+"),StringComparer.Ordinal);
            words.Remove("");
            var scores=vocabulary.Select(v=>(v.code,n:v.words.Count(words.Contains))).OrderByDescending(v=>v.n).ToArray();
            return scores[0].n>=2 && scores[0].n>=scores[1].n+2 && scores[0].n*8>=words.Count?scores[0].code:"";
        }
        static readonly object queue=new();
        static Result Paused()=>new Result{error="MyMemory daily limit · original shown",retry=DateTime.UtcNow.Date.AddDays(1)};
        // Run on a worker. Serialize requests so another window can reuse completed segments.
        internal static Result Translate(string folder,string protectedEmail,string text,string language,
            CancellationToken token,HttpMessageHandler fixture=null)
        {
            try
            {
                lock (queue)
                {
                    token.ThrowIfCancellationRequested();
                    if (Detect(text)==language) return new Result{text=text};
                    Directory.CreateDirectory(folder);
                    bool identified=!string.IsNullOrEmpty(protectedEmail);
                    string email=identified?StoreCredentials.Open(protectedEmail):"";
                    if (identified && !ValidEmail(email)) return new Result{error="Check the MyMemory email in Settings"};
                    string suffix=identified?"&de="+Uri.EscapeDataString(email):"";
                    using var client=new HttpClient(fixture??new StoreHttps(512*1024)){Timeout=TimeSpan.FromSeconds(25)};
                    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                    var output=new StringBuilder();
                    foreach (var segment in Segments(text))
                    {
                        token.ThrowIfCancellationRequested();
                        string q=segment.Trim();
                        if (!q.Any(char.IsLetter) || Detect(q)==language) { output.Append(segment); continue; }
                        string path=Path.Combine(folder,Store.Hash("v1\n"+language+"\n"+q)+".rycache");
                        string translated=File.Exists(path)?Store.Read(path,128*1024):null;
                        if (string.IsNullOrWhiteSpace(translated))
                        {
                            if (!Reserve(folder,identified,q.Length)) return Paused();
                            string url="https://api.mymemory.translated.net/get?langpair=autodetect%7C"+Uri.EscapeDataString(language)+
                                "&q="+Uri.EscapeDataString(q)+suffix;
                            using var response=client.GetAsync(url,token).GetAwaiter().GetResult();
                            JObject json=response.IsSuccessStatusCode?Store.Parse<JObject>(response.Content.ReadAsStringAsync().GetAwaiter().GetResult()):null;
                            string status=(string)json?["responseStatus"];
                            if ((int)response.StatusCode==429 || status=="429" || (bool?)json?["quotaFinished"]==true)
                            {
                                Reserve(folder,identified,0,true);
                                return Paused();
                            }
                            if (status=="403" && (string)json["responseDetails"]=="PLEASE SELECT TWO DISTINCT LANGUAGES") translated=q;
                            else if (status=="200") translated=(string)json["responseData"]?["translatedText"];
                            if (string.IsNullOrWhiteSpace(translated)) throw new InvalidDataException();
                            Store.Atomic(path,Encoding.UTF8.GetBytes(translated),File.Exists(path));
                        }
                        int offset=segment.Length-segment.TrimStart().Length;
                        output.Append(segment,0,offset).Append(translated).Append(segment.Substring(offset+q.Length));
                    }
                    return new Result{text=output.ToString()};
                }
            }
            catch { return new Result{error="MyMemory unavailable · original shown"}; }
        }
    }

    internal sealed partial class StoreClient : IDisposable
    {
        const string Jinxxy="https://api.creators.jinxxy.com/v1/", Gumroad="https://api.gumroad.com/v2/";
        readonly HttpClient http;
        readonly Settings settings;
        static readonly Dictionary<string,DateTime> next=new();
        readonly bool throttle;
        public StoreClient(Settings config,HttpMessageHandler fixture=null)
        {
            settings=config;
            throttle=fixture==null;
            http=new HttpClient(fixture ?? (Environment.OSVersion.Platform==PlatformID.Win32NT ? (HttpMessageHandler)new StoreHttps() : new HttpClientHandler {
                AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
            }));
        }
        public void Dispose()=>http.Dispose();

        sealed class Issue : Exception
        {
            public readonly int httpStatus;
            public Issue(string safe,int status=0):base(safe) { httpStatus=status; }
        }
        static async Task Pace(string host,CancellationToken token)
        {
            while (true)
            {
                TimeSpan wait;
                lock (next)
                {
                    next.TryGetValue(host,out var after);
                    wait=after-DateTime.UtcNow;
                    if (wait<=TimeSpan.Zero)
                    {
                        next[host]=DateTime.UtcNow.AddMilliseconds(host=="booth.pm"?3000:650);
                        return;
                    }
                }
                if (wait.TotalSeconds>4) throw new Issue("Rate limited. Try again later.");
                await Task.Delay(wait,token).ConfigureAwait(false);
            }
        }

        async Task<JObject> Get(string endpoint,CancellationToken cancel)=>
            Store.Parse<JObject>(await ReadText(endpoint,cancel).ConfigureAwait(false)) ?? throw new InvalidDataException();

        async Task<string> ReadText(string endpoint,CancellationToken cancel)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,endpoint);
            string host=request.RequestUri.Host;
            if (throttle) await Pace(host,cancel).ConfigureAwait(false);
            request.Headers.UserAgent.ParseAdd("RyciaToolbox/1.0");
            request.Headers.Accept.ParseAdd((host==RyciaShop.Host || host=="www.artbyneffertity.com" || host=="allvrc.com" || host=="nexyy.com" || host=="shader.gay" || host=="sim.red" || host=="kayceecore.com")?"text/html":"application/json");
            string key="";
            bool patreon=host=="www.patreon.com" && request.RequestUri.Scheme=="https" &&
                request.RequestUri.IsDefaultPort && request.RequestUri.UserInfo=="" &&
                request.RequestUri.AbsolutePath.StartsWith("/api/oauth2/v2/",StringComparison.Ordinal);
            if (patreon || host=="api.creators.jinxxy.com" || host=="api.gumroad.com" || host=="api.itch.io")
            {
                bool j=host=="api.creators.jinxxy.com";
                try { key=StoreCredentials.Open(patreon?settings.patreonProtected:j?settings.jinxxyProtected:host=="api.itch.io"?settings.itchProtected:settings.gumroadProtected); }
                catch { throw new Issue("Cannot unlock this credential. Re-enter it in Settings."); }
                if (key=="" && patreon) throw new Issue("Add a Patreon access token in Store Connections or enter the details manually.");
                if (key=="") throw new Issue("Creator access required. Add a credential in Settings or enter details manually.");
                if (j) request.Headers.Add("x-api-key",key);
                else request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",key);
            }
            else if (host!="booth.pm" && host!=RyciaShop.Host && host!="www.artbyneffertity.com" && host!="allvrc.com" && host!="nexyy.com" && host!="shader.gay" && host!="sim.red" && host!="kayceecore.com") throw new InvalidDataException();

            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(18));
            var token=timeout.Token;
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            int code=(int)response.StatusCode;
            if (code==429 && throttle)
            {
                var retry=response.Headers.RetryAfter;
                var after=retry?.Date?.UtcDateTime ?? DateTime.UtcNow.Add(retry?.Delta??TimeSpan.FromMinutes(1));
                lock (next) next[host]=after;
            }
            if (patreon && (code==401 || code==403))
                throw new Issue("Patreon denied access. Check token expiry and permissions. You can still open the post in your browser.");
            if (host=="kayceecore.com" && (code==401 || code==403 || (code>=300 && code<400)))
                throw new Issue("Payhip did not provide the public page. Open Kayceecore in your browser and import the saved product HTML.");
            if (code!=200) throw new Issue(code switch {
                401 or 403=>"Access denied. Check account and product permissions.",
                404=>"Product not found or unavailable to this account.",
                429=>"Rate limited. Wait before retrying.",
                _=>"Store returned HTTP "+code+". No redirects followed."
            },code);
            const int limit=4<<20;
            if (response.Content.Headers.ContentLength>limit) throw new InvalidDataException();
            using var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var abort=token.Register(()=>stream.Dispose());
            using var buffer=new MemoryStream();
            var chunk=new byte[16384];
            int n;
            while ((n=await stream.ReadAsync(chunk,0,chunk.Length,token).ConfigureAwait(false))>0)
            {
                if (buffer.Length+n>limit) throw new InvalidDataException();
                buffer.Write(chunk,0,n);
            }
            string text=Encoding.UTF8.GetString(buffer.ToArray());
            if (key!="" && text.Contains(key)) throw new InvalidDataException();
            return text;
        }

        public async Task<StoreResult> Fetch(StoreLink link,CancellationToken cancel)
        {
            try
            {
                if (link.platform=="RedSim")
                {
                    var asset=StoreLink.Read(new Link{url=link.url});
                    if (asset?.platform!="RedSim" || asset.url!=link.url) throw new InvalidDataException();
                    return RedSim.Parse(asset,await ReadText(asset.url,cancel).ConfigureAwait(false));
                }
                if (link.platform=="Patreon") return await PatreonPost(link,cancel).ConfigureAwait(false);
                if (link.platform=="Kayceecore" && StoreLink.Read(new Link{url=link.url})?.url==link.url &&
                    link.url.StartsWith("https://kayceecore.com/b/",StringComparison.Ordinal))
                    return StoreFields.Kayceecore(link,await ReadText(link.url,cancel).ConfigureAwait(false));
                if (link.Directory && StoreLink.Read(new Link {url=link.url})?.platform==link.platform)
                    return StoreFields.DirectoryPage(link,await ReadText(link.url,cancel).ConfigureAwait(false));
                if (link.platform=="itch.io")
                    return await ItchAccount(link,cancel).ConfigureAwait(false);
                if (link.platform=="Neffertity" && Regex.IsMatch(link.url,@"^https://www\.artbyneffertity\.com/store/(?:vr/)?[\w.-]+$"))
                    return StoreFields.Neffertity(link,await ReadText(link.url,cancel).ConfigureAwait(false));
                if (link.platform==RyciaShop.Platform)
                {
                    var card=RyciaShop.Match(link,await ReadText(RyciaShop.Catalog+"/",cancel).ConfigureAwait(false));
                    if (card==null) throw new Issue("No unique match in Rycia’s shop. Add the exact /shop/ product URL.");
                    link.slug=card.slug;
                    link.url=RyciaShop.Catalog+"/"+card.slug;
                    return RyciaShop.Parse(card,await ReadText(link.url+"/",cancel).ConfigureAwait(false));
                }
                if (link.platform=="BOOTH")
                    return StoreFields.Parse(link,await Get("https://booth.pm/ja/items/"+link.slug+".json",cancel).ConfigureAwait(false));
                if (link.platform=="Gumroad") return await Gum(link,cancel).ConfigureAwait(false);
                if (link.platform=="Jinxxy") return await Jinx(link,cancel).ConfigureAwait(false);
                throw new InvalidDataException();
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return new StoreResult { error="Store request timed out." }; }
            catch (Issue issue) { return new StoreResult { error=issue.Message }; }
            catch (Exception) when (!cancel.IsCancellationRequested)
            { return new StoreResult { error="Network problem, oversized response or unexpected product format." }; }
        }

        async Task<StoreResult> Jinx(StoreLink link,CancellationToken token)
        {
            var me=await Get(Jinxxy+"me",token).ConfigureAwait(false);
            if (!Words.CI.Equals(link.shop,StoreFields.Str(me["username"])))
                throw new Issue("The link belongs to a different Jinxxy creator. Use manual details.");
            string id=link.id;
            if (id=="" && Regex.IsMatch(link.slug,@"^\d+$")) id=link.slug;
            if (id=="")
            {
                // The list endpoint omits slugs. Present authorized products rather than guessing from names.
                var result=new StoreResult();
                for (int page=1;page<=10;page++)
                {
                    var list=await Get(Jinxxy+"products?limit=50&page="+page,token).ConfigureAwait(false);
                    foreach (var item in StoreFields.Items(list["results"]).OfType<JObject>())
                        result.choices.Add((StoreFields.Str(item["id"]),StoreFields.Str(item["name"])));
                    if (page>=((int?)list["page_count"]??1)) break;
                }
                result.error="Choose your Jinxxy product below or enter its ID, then refresh again.";
                return result;
            }
            if (!Regex.IsMatch(id,@"^[A-Za-z0-9_-]{1,128}$")) throw new Issue("Check the Jinxxy ID.");
            var product=await Get(Jinxxy+"products/"+id,token).ConfigureAwait(false);
            string url=StoreFields.Str(product["url"]).Trim('/');
            var matched=StoreLink.Read(new Link { url=url });
            if (StoreFields.Str(product["id"])!=id || !(url==link.slug || url==link.shop+"/"+link.slug ||
                (matched?.platform=="Jinxxy" && Words.CI.Equals(link.shop,matched.shop) && matched.slug==link.slug)))
                throw new Issue("Jinxxy returned a different product URL. Check the selected ID and link.");
            return StoreFields.Parse(link,product,Words.First(StoreFields.Str(me["name"]),link.shop));
        }

        async Task<StoreResult> Gum(StoreLink link,CancellationToken token)
        {
            // Some shops use custom slugs. Match within the authorized catalog and never follow server URLs.
            string path="products";
            for (int page=1;page<=12;page++)
            {
                var data=await Get(Gumroad+path,token).ConfigureAwait(false);
                if ((bool?)data["success"]!=true) throw new Issue("Gumroad could not list this account’s products.");
                foreach (var item in StoreFields.Items(data["products"]).OfType<JObject>())
                {
                    var other=StoreLink.Read(new Link {url=StoreFields.Str(item["short_url"])});
                    if (other?.platform!="Gumroad" || (link.slug!=other.slug && link.slug!=StoreFields.Str(item["custom_permalink"]))) continue;
                    string creator=other.shop;
                    if (creator=="" && link.shop!="")
                    {
                        var account=await Get(Gumroad+"user",token).ConfigureAwait(false);
                        creator=StoreFields.Str(account["user"]?["username"]);
                    }
                    if (link.shop!="" && !Words.CI.Equals(creator,link.shop)) continue;
                    var result=StoreFields.Parse(link,item,creator);
                    string id=StoreFields.Str(item["id"]);
                    if (Regex.IsMatch(id,@"^[A-Za-z0-9_=-]{1,160}$"))
                    {
                        try
                        {
                            var detail=await Get(Gumroad+"products/"+Uri.EscapeDataString(id),token).ConfigureAwait(false);
                            if (detail["product"] is JObject full && StoreFields.Str(full["id"])==id)
                                foreach (var field in StoreFields.Parse(link,full,creator).values) result.values[field.Key]=field.Value;
                        }
                        catch (Exception) when (!token.IsCancellationRequested) { result.error="Catalog loaded. Additional product details unavailable."; }
                    }
                    return result;
                }
                string cursor=StoreFields.Str(data["next_page_key"]);
                if (cursor=="" || cursor.Length>1024) break;
                path="products?page_key="+Uri.EscapeDataString(cursor);
            }
            throw new Issue("No matching link in the first 12 pages of your Gumroad catalog. Use manual details.");
        }
    }
}
