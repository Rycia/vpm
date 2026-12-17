using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Rycia.Toolbox
{
    // Normalized crop origin is top-left, matching editor pointer coordinates.
    internal sealed class MediaView
    {
        public float Zoom { get; private set; }=1;
        public float Width { get; private set; }
        public float Height { get; private set; }
        public float U { get; private set; }=1;
        public float V { get; private set; }=1;
        public float X { get; private set; }=.5f;
        public float Y { get; private set; }=.5f;
        float fitWidth,fitHeight;

        public void Layout(float width,float height,float aspect)
        {
            fitWidth=Math.Min(width,height*aspect);
            fitHeight=fitWidth/aspect;
            Width=Math.Min(width,fitWidth*Zoom);
            Height=Math.Min(height,fitHeight*Zoom);
            U=Math.Min(1,width/(fitWidth*Zoom));
            V=Math.Min(1,height/(fitHeight*Zoom));
            ClampCenter();
        }
        void ClampCenter()
        {
            X=Math.Clamp(X,U*.5f,1-U*.5f);
            Y=Math.Clamp(Y,V*.5f,1-V*.5f);
        }
        public void Wheel(float delta,float offsetX,float offsetY)
        {
            float next=Math.Clamp(Zoom*(float)Math.Pow(1.08,-delta),1f,8f);
            float shift=1/Zoom-1/next;
            X+=Math.Clamp(offsetX,-Width*.5f,Width*.5f)*shift/fitWidth;
            Y+=Math.Clamp(offsetY,-Height*.5f,Height*.5f)*shift/fitHeight;
            Zoom=next;
        }
        public void Pan(float dx,float dy)
        {
            X-=dx/(fitWidth*Zoom);
            Y-=dy/(fitHeight*Zoom);
            ClampCenter();
        }
        public void Reset() { Zoom=1; X=Y=.5f; }
    }

    // Inventory for the Media editor. Do not require File.Exists here: new downloads
    // still live in memory, and users must be able to restore hidden files.
    internal sealed class GalleryDraft
    {
        public readonly List<string> images, videos, shown=new(), hidden=new();
        public int Count=>shown.Count+hidden.Count;
        public string Primary(Part owner,Product draft)
        {
            string selected=owner.Rel(draft.thumbnail);
            return images.FirstOrDefault(p=>Words.CI.Equals(p,selected) && shown.Contains(p,Words.CI))
                ?? images.FirstOrDefault(p=>shown.Contains(p,Words.CI));
        }
        public static List<string> Move(List<string> order,string from,string target,bool after)
        {
            var result=new List<string>(order);
            if (from==target || !result.Contains(from) || !result.Contains(target)) return result;
            result.Remove(from);
            result.Insert(result.IndexOf(target)+(after?1:0),from);
            return result;
        }
        public string Heading
        {
            get
            {
                var counts=new List<string>();
                if (images.Count>0) counts.Add(images.Count==1?"1 image":images.Count+" images");
                if (videos.Count>0) counts.Add(videos.Count==1?"1 video":videos.Count+" videos");
                return Count==0?"Gallery":"Gallery   ·   "+Count+" total   ("+string.Join(", ",counts)+")";
            }
        }

        public static void SetHidden(Part owner,Product draft,string path,bool hide)
        {
            string Key(string p)=>Words.Local(p)?owner.Rel(p):p;
            string key=Key(path);
            draft.hidden.RemoveAll(p=>Words.CI.Equals(Key(p),key));
            if (hide) draft.hidden.Add(key);
        }
        public GalleryDraft(Part owner,Product draft,Listing listing)
        {
            var ci=Words.CI;
            bool primary=listing!=null && ci.Equals(owner.data.id,listing.Data.id);
            IEnumerable<string> Pictures()
            {
                foreach (var file in draft.ImageReferences()) yield return file;
                foreach (var file in owner.images) yield return owner.Rel(file);
                if (primary)
                    foreach (var file in listing.gallery) yield return owner.Rel(file);
                foreach (var file in draft.hidden)
                    if (!Media.Video(file) && !Media.Linked(file)) yield return file;
            }
            IEnumerable<string> Videos()
            {
                foreach (var file in owner.videos) yield return owner.Rel(file);
                foreach (var video in draft.tutorials) yield return video.url;
                // Use live draft tutorials for this location. A removed tutorial must
                // not reappear from the saved snapshot while editing a merged listing.
                if (!primary) yield break;
                foreach (var part in listing.parts.Where(p=>!ci.Equals(p.data.id,owner.data.id)))
                {
                    foreach (var file in part.videos)
                        if (!part.data.hidden.Contains(part.Rel(file),ci)) yield return owner.Rel(file);
                    foreach (var video in part.data.tutorials)
                        if (!part.data.hidden.Contains(video.url,ci))
                            yield return Media.Video(video.url)?owner.Rel(part.Resolve(video.url)):video.url;
                }
            }
            string Relative(string path)=>Words.Local(path)?owner.Rel(path):path;
            images=Pictures().Where(p=>!string.IsNullOrWhiteSpace(p) && !Images.Icon(p))
                .Select(Relative).Except(draft.removedImages.Select(Relative),ci).ToList();
            videos=Videos().Where(p=>Media.Video(p) || Media.Linked(p)).Select(Relative).Distinct(ci).ToList();
            var suppressed=new HashSet<string>(draft.hidden.Select(Relative),ci);
            foreach (string path in images.Concat(videos))
                (suppressed.Contains(path)?hidden:shown).Add(path);
        }
    }

    internal static class Media
    {
        public static bool Video(string file)=>!string.IsNullOrEmpty(file) && !file.Contains("://") &&
            Regex.IsMatch(file,@"(?i)\.(mp4|m4v|mov|mkv|webm|avi|wmv|ogv|mpg|mpeg|av1|m2ts|ogm)$");
        public static bool Remote(string url)=>Uri.TryCreate(url,UriKind.Absolute,out var u) && u.Scheme=="https" &&
            u.UserInfo=="" && u.IsDefaultPort && !u.IsLoopback && Uri.CheckHostName(u.IdnHost)==UriHostNameType.Dns &&
            Video(u.AbsolutePath);
        public static bool Linked(string url)=>YouTube(url)!=null || Remote(url);
        public static string YouTube(string url)
        {
            if (!Uri.TryCreate(url,UriKind.Absolute,out var u) || (u.Scheme!="https" && u.Scheme!="http") || !u.IsDefaultPort || u.UserInfo!="") return null;
            string host=u.Host.ToLowerInvariant(), id=null;
            var paths=u.AbsolutePath.Trim('/').Split('/');
            if (host=="youtu.be" && paths.Length==1) id=paths[0];
            else if (host=="www.youtube.com" || host=="youtube.com" || host=="m.youtube.com" || host=="www.youtube-nocookie.com")
            {
                if (paths.Length==2 && (paths[0]=="embed" || paths[0]=="shorts" || paths[0]=="live")) id=paths[1];
                else if (u.AbsolutePath=="/watch") id=Regex.Match(u.Query,@"[?&]v=([^&]+)").Groups[1].Value;
            }
            return id!=null && Regex.IsMatch(id,@"\A[A-Za-z0-9_-]{11}\z") ? id : null;
        }
        public static string VideoIdentity(string url)
        {
            string id=YouTube(url);
            if (id!=null) return "youtube:"+id;
            if (Remote(url)) return "web:"+new Uri(url).AbsoluteUri;
            if (!Words.Local(url) || !Video(url)) return "";
            try { return "file:"+Words.Full(url).ToUpperInvariant(); }
            catch { return ""; }
        }
        public static string Time(double seconds)
        {
            var t=TimeSpan.FromSeconds(Math.Max(0,Math.Min(359999,seconds)));
            return t.TotalHours>=1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        }
        public static IEnumerable<string> Tracks(Tutorial video)
        {
            if (Words.Local(video.subtitle) && File.Exists(video.subtitle)) yield return video.subtitle;
            if (!Words.Local(video.url) || !File.Exists(video.url)) yield break;
            string prefix=Path.GetFileNameWithoutExtension(video.url)+".";
            foreach (var path in Directory.EnumerateFiles(Path.GetDirectoryName(video.url)).Where(f=>
                Path.GetFileName(f).StartsWith(prefix,StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(f,@"(?i)\.(srt|vtt)$")).OrderBy(f=>f.Length).Take(32)) yield return path;
        }
    }
    internal sealed class Cue
    {
        public double start,end;
        public string text;
        static readonly Regex Stamp=new(@"^(?:(\d{1,2}):)?(\d\d):(\d\d)[,.](\d{3})$");
        static double ParseTime(string value)
        {
            var m=Stamp.Match(value);
            if (!m.Success) return -1;
            int N(int i)=>m.Groups[i].Length==0?0:int.Parse(m.Groups[i].Value,CultureInfo.InvariantCulture);
            return N(2)>59 || N(3)>59 ? -1 : N(1)*3600+N(2)*60+N(3)+N(4)/1000.0;
        }
        public static List<Cue> Parse(string input)
        {
            var cues=new List<Cue>();
            using var reader=new StringReader(input);
            string line;
            while ((line=reader.ReadLine())!=null && cues.Count<50000)
            {
                int arrow=line.IndexOf("-->",StringComparison.Ordinal);
                if (arrow<0) continue;
                double start=ParseTime(line.Substring(0,arrow).Trim());
                double end=ParseTime(line.Substring(arrow+3).Trim().Split(' ','\t')[0]);
                if (start<0 || end<=start) continue;
                var lines=new List<string>();
                while (!string.IsNullOrWhiteSpace(line=reader.ReadLine()))
                    if (lines.Count<12 && line.Length<4096) lines.Add(line.Trim());
                var text=System.Net.WebUtility.HtmlDecode(Regex.Replace(string.Join("\n",lines),"<[^>]{1,180}>","")).Trim();
                if (text!="") cues.Add(new Cue {start=start,end=end,text=text});
            }
            return cues.OrderBy(c=>c.start).ToList();
        }
        public static int Index(List<Cue> cues,double time)
        {
            int low=0,high=cues.Count;
            while (low<high)
            {
                int mid=(low+high)/2;
                if (cues[mid].start<=time) low=mid+1; else high=mid;
            }
            return low>0 && time<cues[low-1].end ? low-1 : -1;
        }
    }
}
