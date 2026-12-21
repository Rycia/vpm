using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using static Rycia.Toolbox.StoreFields;

namespace Rycia.Toolbox
{
    // Per-draft only. Never serialize signed URLs, membership data or restricted post bodies.
    internal sealed class Patreon
    {
        public string campaign="",membership="",creator="",privateText="";
        public readonly List<string> images=new(),downloads=new();
        public static StoreLink Link(Uri uri)
        {
            var route=Regex.Match(uri.AbsolutePath,@"\A/(?:[a-z]{2}(?:-[A-Za-z]{2})?/)?(?:(?:c/)?[A-Za-z0-9_.-]+/)?(posts|shop)/((?:[A-Za-z0-9_%.-]+-)?([1-9][0-9]{0,18}))/?\z");
            if (!route.Success || uri.AbsolutePath.Length>500 || Regex.IsMatch(uri.AbsolutePath,@"(?i)%(2f|5c|00)")) return null;
            bool post=route.Groups[1].Value=="posts";
            string id=route.Groups[3].Value;
            return new StoreLink {platform="Patreon",id=post?id:"",slug=route.Groups[2].Value,
                url="https://www.patreon.com"+(post?"/posts/"+id:uri.AbsolutePath.TrimEnd('/')),shop=""};
        }

        internal static bool Cdn(Uri uri)=>uri.Scheme=="https" && uri.UserInfo=="" && uri.IsDefaultPort &&
            uri.Fragment=="" && uri.IdnHost.EndsWith(".patreonusercontent.com",StringComparison.OrdinalIgnoreCase);

        static JObject Related(JObject doc,string relation,string type)
        {
            var target=doc["data"]?["relationships"]?[relation]?["data"];
            string id=Str(target?["id"]);
            if (id=="" || Str(target?["type"])!=type) return null;
            return Items(doc["included"]).OfType<JObject>().FirstOrDefault(x=>Str(x["type"])==type && Str(x["id"])==id)?["attributes"] as JObject;
        }

        static readonly Regex MediaTag=new(@"<(img|a)\s[^<>]{0,8192}?>",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(250));
        static readonly Regex Source=new(@"\s(src|href)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(250));

        public static StoreResult Parse(StoreLink link,JObject doc)
        {
            var post=doc["data"];
            if (Str(post?["type"])!="post" || Str(post?["id"])!=link.id || post["attributes"] is not JObject attr ||
                Str(attr["title"])=="") throw new InvalidDataException();
            var info=new Patreon();
            var result=new StoreResult{patreon=info};
            var campaign=Related(doc,"campaign","campaign");
            var author=Related(doc,"user","user");
            info.campaign=Str(post["relationships"]?["campaign"]?["data"]?["id"]);
            var vanity=Str(campaign?["vanity"]);
            if (Regex.IsMatch(vanity,@"\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,99}\z")) info.creator="https://www.patreon.com/c/"+vanity;
            result.adult=(bool?)campaign?["is_nsfw"]==true;
            result.Add("Product ID",link.id);
            result.Add("Name",Str(attr["title"]));
            result.Add("Creator",Words.First(Str(campaign?["name"]),vanity,Str(author?["full_name"])));
            result.Add("Post author",Str(author?["full_name"]));
            result.Add("Creator page",info.creator);
            string published=Str(attr["published_at"]);
            if (published.Length>=10 && DateTime.TryParseExact(published.Substring(0,10),"yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))
                result.Add("Post published",published.Substring(0,10));
            bool? visible=(bool?)attr["is_public"];
            result.Add("Post visibility",visible==true?"Public":visible==false?"Restricted":"");
            if ((bool?)attr["is_paid"]==true) result.Add("Billing","Pay-per-post");
            result.Add("Post tiers",string.Join(", ",Items(attr["tiers"]).Select(t=>t is JObject?Str(t["id"]):Str(t)).Where(t=>Regex.IsMatch(t,@"^[0-9]+$")).Distinct()));
            string body=Str(attr["content"]);
            if (body.Length>256*1024) throw new InvalidDataException();
            foreach (Match tag in MediaTag.Matches(body))
            {
                var m=Source.Match(tag.Value);
                if (!m.Success) continue;
                string url=WebUtility.HtmlDecode(m.Groups[2].Value+m.Groups[3].Value+m.Groups[4].Value);
                if (!Uri.TryCreate(url,UriKind.Absolute,out var u) || u.AbsoluteUri.Length>8192) continue;
                if (Cdn(u))
                {
                    if (visible==true && Words.CI.Equals(tag.Groups[1].Value,"img") && info.images.Count<24 && !info.images.Contains(u.AbsoluteUri))
                        info.images.Add(u.AbsoluteUri);
                    if (Regex.IsMatch(u.AbsolutePath,@"(?i)\.(unitypackage|zip)$") && info.downloads.Count<20 && !info.downloads.Contains(u.AbsoluteUri))
                        info.downloads.Add(u.AbsoluteUri);
                }
                else if (u.Scheme=="https" && u.IdnHost=="www.patreon.com" && u.IsDefaultPort && u.UserInfo=="" &&
                    u.AbsolutePath=="/file" && Regex.IsMatch(u.Query,@"^\?h="+link.id+@"&i=[0-9]+$") && info.downloads.Count<20)
                    info.downloads.Add(u.AbsoluteUri);
            }
            // Keep formatted text without converting temporary media or file links into permanent references.
            body=MediaTag.Replace(body,m=>Words.CI.Equals(m.Groups[1].Value,"img")?"":"<a>");
            string text=StoreMarkdown.FromStore(body);
            if (visible==true)
            {
                result.Add(Metadata.Description,text);
                var embed=Str(attr["embed_url"]);
                if (Uri.TryCreate(embed,UriKind.Absolute,out var video) && video.Scheme=="https" && video.UserInfo=="" &&
                    video.IsDefaultPort && video.Fragment=="" && (video.IdnHost=="www.youtube.com" || video.IdnHost=="youtube.com" || video.IdnHost=="youtu.be") &&
                    Media.YouTube(embed)!=null) result.Add("Videos","https://www.youtube.com/watch?v="+Media.YouTube(embed));
            }
            else info.privateText=text;
            return result;
        }

        public static string Extension(string name)
        {
            string ext=Path.GetExtension(name).ToLowerInvariant();
            if (ext!=".zip" && ext!=".unitypackage") throw new InvalidDataException();
            return ext;
        }

        // Publish a new file only after a complete transfer and a basic format check.
        public static void SavePackage(string target,string extension,string project,CancellationToken token,Action<FileStream> write)
        {
            target=Path.GetFullPath(target);
            if (!Words.Local(target) || Words.Under(target,Path.GetFullPath(project)) || Extension(target)!=extension || File.Exists(target))
                throw new IOException();
            string temp=target+"."+Guid.NewGuid().ToString("N")+".partial";
            try
            {
                using (var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
                {
                    write(output);
                    token.ThrowIfCancellationRequested();
                    output.Position=0;
                    if (output.Length<18 || (extension==".zip" ?
                        output.ReadByte()!=80 || output.ReadByte()!=75 || output.ReadByte()!=3 || output.ReadByte()!=4 :
                        output.ReadByte()!=31 || output.ReadByte()!=139 || output.ReadByte()!=8))
                        throw new InvalidDataException();
                    output.Flush(true);
                }
                token.ThrowIfCancellationRequested();
                File.Move(temp,target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static void CopyPackage(string path,string target,string project,CancellationToken token)
        {
            using var input=File.OpenRead(path);
            SavePackage(target,Extension(path),project,token,output=>{
                var buffer=new byte[65536];
                int n;
                while ((n=input.Read(buffer,0,buffer.Length))>0)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(buffer,0,n);
                }
            });
        }

        public void Download(string address,string target,string project,CancellationToken token,System.Net.Http.HttpMessageHandler fixture=null)
        {
            if (!downloads.Contains(address) || !Uri.TryCreate(address,UriKind.Absolute,out var uri) || !Cdn(uri))
                throw new InvalidDataException();
            SavePackage(target,Extension(uri.AbsolutePath),project,token,output=>{
                const long limit=32L<<30;
                bool windows=fixture==null && Environment.OSVersion.Platform==PlatformID.Win32NT;
                using var client=new System.Net.Http.HttpClient(fixture??(windows?(System.Net.Http.HttpMessageHandler)new StoreHttps(output,limit):
                    new System.Net.Http.HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})){Timeout=TimeSpan.FromMinutes(60)};
                using var response=client.GetAsync(uri,System.Net.Http.HttpCompletionOption.ResponseHeadersRead,token).GetAwaiter().GetResult();
                if (response.StatusCode!=HttpStatusCode.OK) throw new IOException();
                if (!windows)
                {
                    using var input=response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                    using var abort=token.Register(()=>input.Dispose());
                    var buffer=new byte[65536];
                    int n;
                    while ((n=input.Read(buffer,0,buffer.Length))>0)
                    {
                        token.ThrowIfCancellationRequested();
                        if (output.Length+n>limit) throw new IOException();
                        output.Write(buffer,0,n);
                    }
                    if (response.Content.Headers.ContentLength is long size && size!=output.Length) throw new IOException();
                }
            });
        }

        public string Membership(JObject doc)
        {
            var mine=doc["data"]?["relationships"];
            if (campaign=="" || !Regex.IsMatch(campaign,@"^[0-9]+$")) return "Campaign unavailable.";
            if (Str(mine?["campaign"]?["data"]?["id"])==campaign) return "Your creator campaign";
            var ids=Items(mine?["memberships"]?["data"]).Select(x=>Str(x["id"])).Where(id=>id!="").ToHashSet();
            var item=Items(doc["included"]).OfType<JObject>().FirstOrDefault(x=>Str(x["type"])=="member" && ids.Contains(Str(x["id"])) &&
                Str(x["relationships"]?["campaign"]?["data"]?["id"])==campaign);
            if (item==null) return "No matching membership returned. Check identity.memberships access.";
            string status=Str(item["attributes"]?["patron_status"]) switch {
                "active_patron"=>"Active membership","declined_patron"=>"Declined payment","former_patron"=>"Former member",_=>"Membership found" };
            var entitled=Items(item["relationships"]?["currently_entitled_tiers"]?["data"]).Select(t=>Str(t["id"])).ToHashSet();
            var titles=Items(doc["included"]).OfType<JObject>().Where(t=>Str(t["type"])=="tier" && entitled.Contains(Str(t["id"])))
                .Select(t=>Str(t["attributes"]?["title"])).Where(t=>t!="").Distinct();
            return string.Join("  ·  ",titles.Prepend(status));
        }
    }

    internal sealed partial class StoreClient
    {
        const string PatreonApi="https://www.patreon.com/api/oauth2/v2/";
        async Task<StoreResult> PatreonPost(StoreLink link,CancellationToken token)
        {
            var confirmed=StoreLink.Read(new Link{url=link.url});
            if (confirmed?.platform!="Patreon" || confirmed.id=="" || confirmed.id!=link.id) throw new InvalidDataException();
            string url=PatreonApi+"posts/"+confirmed.id+"?fields%5Bpost%5D=title,content,embed_url,is_paid,is_public,published_at";
            JObject doc;
            try
            {
                doc=await Get(url+",tiers,url&include=campaign,user&fields%5Bcampaign%5D=name,vanity,is_nsfw&fields%5Buser%5D=full_name",token).ConfigureAwait(false);
            }
            catch (Issue e) when (e.httpStatus==400)
            {
                doc=await Get(url,token).ConfigureAwait(false);
            }
            return Patreon.Parse(confirmed,doc);
        }

        public async Task<string> PatreonMembership(Patreon post,CancellationToken token)
        {
            try
            {
                var doc=await Get(PatreonApi+"identity?include=campaign,memberships.campaign,memberships.currently_entitled_tiers"+
                    "&fields%5Bmember%5D=patron_status&fields%5Btier%5D=title",token).ConfigureAwait(false);
                return post.Membership(doc);
            }
            catch (Issue e) { return e.Message; }
            catch (Exception) when (!token.IsCancellationRequested) { return "Membership unavailable. Check identity and identity.memberships permissions."; }
        }
    }
}
