using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;

namespace Rycia.Toolbox
{
    internal sealed class GalleryDownload
    {
        public byte[] bytes, preview;
        public string name;

        static string Format(byte[] b)
        {
            if (b.Length<12) throw new InvalidDataException();
            bool Starts(params byte[] signature)=>b.Take(signature.Length).SequenceEqual(signature);
            if (Starts(137,80,78,71,13,10,26,10)) return ".png";
            if (Starts(255,216,255)) return ".jpg";
            if (Starts(71,73,70,56)) return ".gif";
            if (Starts(82,73,70,70) && BitConverter.ToUInt32(b,8)==0x50424557) return ".webp";
            if (Starts(66,77)) return ".bmp";
            if (Starts(0,0,1,0)) return ".ico";
            if (Starts(73,73,42,0) || Starts(77,77,0,42)) return ".tiff";
            throw new InvalidDataException();
        }

        // Only explicitly requested images are fetched. Never forward store headers or save the URL.
        public static GalleryDownload Fetch(string address,Limits limits,CancellationToken token,HttpMessageHandler transport=null)
        {
            var url=new Uri(StoreLink.Web(address),UriKind.Absolute);
            if (url.IsLoopback || url.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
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
                return new GalleryDownload {name=file,bytes=data,preview=thumb};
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
