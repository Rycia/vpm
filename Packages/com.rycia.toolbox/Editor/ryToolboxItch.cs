using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using static Rycia.Toolbox.StoreFields;

namespace Rycia.Toolbox
{
    // Account access stays in memory for one refresh. Never write credentials to a product.
    internal sealed class ItchFile
    {
        public long id,access,size;
        public string name,updated,version;
        public string Query=>access>0?"?download_key_id="+access:"";
        public string Local(IEnumerable<string> paths)
        {
            bool found=false;
            foreach (var path in paths.Where(p=>Words.CI.Equals(Path.GetFileName(p),name)))
            {
                try
                {
                    var f=new FileInfo(path);
                    if (!f.Exists) continue;
                    found=true;
                    if (f.Length==size) return "Name & size match";
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return found?"Size differs · check update":"Missing by name";
        }
    }

    internal sealed partial class StoreClient
    {
        const string ItchApi="https://api.itch.io/";
        JObject projects;
        readonly Dictionary<string,(StoreResult info,long access)> owned=new();
        int ownedPage=1;
        async Task<StoreResult> ItchAccount(StoreLink link,CancellationToken token)
        {
            try { projects??=await Get(ItchApi+"profile/games",token).ConfigureAwait(false); }
            catch (Issue) { projects=new JObject(); }
            var result=Itch(link,projects);
            long access=0;
            if (result.error!="")
            {
                while (!owned.ContainsKey(link.url) && ownedPage<=100)
                {
                    var page=await Get(ItchApi+"profile/owned-keys?per_page=100&page="+ownedPage,token).ConfigureAwait(false);
                    var keys=(page["owned_keys"]??page["ownedKeys"]) as JArray ?? throw new InvalidDataException();
                    ownedPage++;
                    if (keys.Count==0) { ownedPage=101; break; }
                    foreach (var entry in keys.OfType<JObject>())
                    {
                        if (!(entry["game"] is JObject g) || !long.TryParse(Str(entry["id"]),out long id) || id<=0 ||
                            (entry["game_id"]!=null && Str(entry["game_id"])!=Str(g["id"]))) continue;
                        var source=StoreLink.Read(new Link {url=Str(g["url"])});
                        if (source?.platform!="itch.io" || owned.ContainsKey(source.url)) continue;
                        var info=Itch(source,new JObject {["games"]=new JArray(g)});
                        if (info.error!="") continue;
                        info.access=long.TryParse(Str(entry["purchase_id"]),out long order) && order>0 ?
                            "Owned on itch.io · Purchase recorded":"Owned on itch.io";
                        if (DateTimeOffset.TryParse(Str(entry["created_at"]),out var issued))
                            info.access+=" · Key issued "+issued.ToString("yyyy-MM-dd");
                        if (int.TryParse(Str(entry["downloads"]),out int downloads)) info.access+=" · Downloads "+downloads;
                        owned.Add(source.url,(info,id));
                    }
                    if ((int?)page["total_pages"]<=ownedPage-1) ownedPage=101;
                }
                if (!owned.TryGetValue(link.url,out var match))
                    return new StoreResult {error="No exact creator or owned project found in the accessible itch.io library."};
                result=match.info; access=match.access;
            }
            if (access==0) result.access="Creator access";
            result.downloads.Clear();
            if (!result.values.TryGetValue("Product ID",out var game) || !long.TryParse(game,out long gameId) || gameId<=0) return result;
            try
            {
                var list=await Get(ItchApi+"games/"+gameId+"/uploads"+(access>0?"?download_key_id="+access:""),token).ConfigureAwait(false);
                foreach (var file in (list["uploads"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    string name=Str(file["filename"]);
                    if (name=="" || name=="." || name==".." || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                        !long.TryParse(Str(file["id"]),out long id) || id<=0 || !long.TryParse(Str(file["size"]),out long size) ||
                        size<=0 || Str(file["storage"])=="external" || (bool?)file["preorder"]==true) continue;
                    result.downloads.Add(new ItchFile {id=id,access=access,name=name,size=size,
                        updated=Str(file["updated_at"]).Split('T')[0],version=Str(file["build"]?["user_version"])});
                }
            }
            catch (Exception) when (!token.IsCancellationRequested) { result.access+=" · Upload list unavailable"; }
            return result;
        }

        internal static bool ItchCdn(Uri url)=>url.Scheme=="https" && url.UserInfo=="" && url.IsDefaultPort &&
            (url.Host.EndsWith(".itch.zone",StringComparison.Ordinal) || url.Host.EndsWith(".itch.ovh",StringComparison.Ordinal) ||
             url.Host=="itch.io" || url.Host.EndsWith(".itch.io",StringComparison.Ordinal));
        public async Task Download(ItchFile file,string target,CancellationToken token)
        {
            if (File.Exists(target) || file.size<=0 || file.size>32L<<30 || file.id<=0 ||
                !Words.CI.Equals(Path.GetExtension(target),Path.GetExtension(file.name))) throw new IOException();
            var grant=await Get(ItchApi+"uploads/"+file.id+"/download"+file.Query,token).ConfigureAwait(false);
            if (!Uri.TryCreate(Str(grant["url"]),UriKind.Absolute,out var uri) || !ItchCdn(uri)) throw new InvalidDataException();
            string temp=target+"."+Guid.NewGuid().ToString("N")+".partial";
            try
            {
                using (var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    bool windows=throttle && Environment.OSVersion.Platform==PlatformID.Win32NT;
                    using var client=!throttle?null:new HttpClient(windows?(HttpMessageHandler)new StoreHttps(output,file.size):
                        new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false}) {Timeout=TimeSpan.FromMinutes(60)};
                    using var response=await (client??http).GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
                    if ((int)response.StatusCode!=200) throw new IOException();
                    if (!windows)
                    {
                        using var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                        var buffer=new byte[65536]; int count;
                        while ((count=await stream.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))!=0)
                        {
                            if (output.Length+count>file.size) throw new IOException();
                            output.Write(buffer,0,count);
                        }
                    }
                    if (output.Length!=file.size) throw new IOException();
                    output.Flush(true);
                }
                token.ThrowIfCancellationRequested();
                File.Move(temp,target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
