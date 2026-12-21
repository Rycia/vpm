using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Security.Cryptography;

namespace Rycia.Toolbox
{
    // Keep originals intact. The catalog groups identical files, and the downloader compares
    // decoded previews too, so a resized storefront cover can reuse an existing local image.
    internal sealed class GalleryIndex
    {
        readonly Dictionary<string,string> hashes=new(Words.CI);
        readonly List<(string path,byte[] pixels)> stills=new();
        public static string Hash(string path)
        {
            using var sha=SHA256.Create();
            using var input=File.OpenRead(path);
            return Store.Hex(sha.ComputeHash(input));
        }
        public void Add(string relative,string path,Limits limits)
        {
            try
            {
                var file=new FileInfo(path);
                if (!file.Exists || file.Length>limits.fileMB*1048576L || (file.Attributes&FileAttributes.ReparsePoint)!=0) return;
                string hash=Hash(path);
                if (hashes.ContainsKey(hash)) return;
                hashes[hash]=relative;
                if (!path.EndsWith(".gif",StringComparison.OrdinalIgnoreCase) && !Motion.WebP(path))
                    stills.Add((relative,Images.Load(path,96,limits)));
            }
            catch { } // An unavailable file must not prevent the remaining gallery from loading.
        }
        internal static bool Similar(byte[] a,byte[] b)
        {
            if (a.Length!=b.Length || !a.Take(8).SequenceEqual(b.Take(8))) return false;
            long difference=0;
            for (int i=8;i<a.Length;i++)
            {
                int d=Math.Abs(a[i]-b[i]);
                if (d>35 || (i%4==3 && d>6)) return false;
                difference+=d;
            }
            return difference<=(a.Length-8)*2;
        }
        public string Match(GalleryDownload image)
        {
            if (hashes.TryGetValue(image.hash,out var match)) return match;
            if (!image.moving)
            {
                foreach (var still in stills)
                    if (Similar(still.pixels,image.preview)) return still.path;
                stills.Add((image.name,image.preview));
            }
            hashes[image.hash]=image.name;
            return null;
        }

        internal static bool KayceeHost(string host)=>host is "kayceecore.com" or "payhip.com" ||
            host.EndsWith(".payhip.com",StringComparison.OrdinalIgnoreCase) || host.EndsWith(".payhipusercontent.com",StringComparison.OrdinalIgnoreCase);
        internal static bool NefferHost(string host)=>host=="images.squarespace-cdn.com" ||
            host=="static1.squarespace.com" || host=="images.squarespace.com" || host=="www.artbyneffertity.com";
        public static IEnumerable<string> MediaUrls(string platform,StoreResult result)
        {
            bool Trusted(string host)=>platform switch {
                RyciaShop.Platform=>host==RyciaShop.Host,
                "RedSim"=>host=="sim.red",
                "Kayceecore"=>KayceeHost(host),
                "shader.gay"=>host=="shader.gay",
                "AllVRC"=>host=="allvrc.com" || host.EndsWith(".allvrc.com"),
                "Nexyy"=>host=="nexyy.com" || host.EndsWith(".nexyy.com"),
                "Neffertity"=>NefferHost(host),
                "itch.io"=>host=="img.itch.zone" || host=="img.itch.io",
                "Gumroad"=>host=="gumroad.com" || host.EndsWith(".gumroad.com") || host.EndsWith(".gumroadcdn.com") || host.EndsWith(".gumlet.io"),
                "Jinxxy"=>host.EndsWith(".jinxxy-cdn.com"),
                _=>false
            };
            if (platform=="Patreon" && result.patreon!=null)
                foreach (var image in result.patreon.images) yield return image;
            foreach (string key in new[]{"Thumbnail","Images"})
                if (result.values.TryGetValue(key,out string lines))
                    foreach (string line in lines.Split('\n'))
                        if (Uri.TryCreate(line,UriKind.Absolute,out var uri) && uri.Scheme=="https" && uri.UserInfo=="" &&
                            uri.Query=="" && uri.Fragment=="" && uri.IsDefaultPort && Trusted(uri.Host) && !Images.Icon(uri.AbsolutePath) && !Media.Video(uri.AbsolutePath))
                            yield return uri.AbsoluteUri;
        }
    }

    internal sealed class GalleryDownload
    {
        public byte[] bytes, preview;
        public string name, hash;
        public bool moving;

        static string Format(byte[] b)
        {
            if (b.Length<12) throw new InvalidDataException();
            bool Starts(params byte[] signature)=>b.Take(signature.Length).SequenceEqual(signature);
            if (Starts(137,80,78,71,13,10,26,10)) return ".png";
            if (Starts(255,216,255)) return ".jpg";
            if (Starts(71,73,70,56)) return ".gif";
            if (Starts(82,73,70,70) && BitConverter.ToUInt32(b,8)==0x50424557) return ".webp";
            if (Starts(66,77)) return ".bmp";
            if (Starts(73,73,42,0) || Starts(77,77,0,42)) return ".tiff";
            throw new InvalidDataException();
        }

        // Only explicitly requested images are fetched. Never forward store headers or save the URL.
        public static GalleryDownload Fetch(string address,Limits limits,CancellationToken token,HttpMessageHandler transport=null)
        {
            var url=new Uri(StoreLink.Web(address),UriKind.Absolute);
            if (Images.Icon(url.AbsoluteUri) || url.IsLoopback || url.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            using var http=new HttpClient(transport??new StoreHttps(16<<20)){Timeout=TimeSpan.FromSeconds(30)};
            http.DefaultRequestHeaders.Accept.ParseAdd("image/*");
            using var response=http.GetAsync(url,token).GetAwaiter().GetResult();
            if (response.StatusCode!=HttpStatusCode.OK) throw new IOException();
            byte[] data=response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            if (data.Length>Math.Min(limits.fileMB,16)*1048576L) throw new InvalidDataException();
            string file="Gallery-"+Guid.NewGuid().ToString("N")+Format(data);
            string temp=Path.Combine(Path.GetTempPath(),file);
            token.ThrowIfCancellationRequested();
            Store.Atomic(temp,data,false);
            try
            {
                var thumb=Images.Load(temp,96,limits,false);
                if (!Images.Valid(thumb,96)) throw new InvalidDataException();
                using var sha=SHA256.Create();
                return new GalleryDownload {name=file,bytes=data,preview=thumb,hash=Store.Hex(sha.ComputeHash(data)),
                    moving=file.EndsWith(".gif") || Motion.WebP(temp)};
            }
            finally { File.Delete(temp); }
        }

        public static bool Save(string folder,IEnumerable<GalleryDownload> downloads,Func<bool> commit)
        {
            var written=new List<string>();
            bool saved=false;
            try
            {
                foreach(var item in downloads)
                {
                    if (!Scanner.Allowed(folder) || Path.GetFileName(item.name)!=item.name) throw new IOException();
                    var path=Path.Combine(folder,item.name);
                    Store.Atomic(path,item.bytes,false);
                    written.Add(path);
                }
                return saved=commit();
            }
            finally
            {
                if (!saved) foreach (var path in written) File.Delete(path);
            }
        }
    }
}
