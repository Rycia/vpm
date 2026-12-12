using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Rycia.Toolbox
{
    // One short-lived loopback page per explicitly opened tutorial. No library paths, caption text,
    // metadata or file endpoints. The browser and companion exchange playback numbers only.
    internal sealed class YouTubeSession : IDisposable
    {
        readonly TcpListener server;
        readonly string route="/"+Guid.NewGuid().ToString("N")+"/";
        readonly string host,html;
        readonly object sync=new();
        volatile bool closed;
        double current,length;
        bool playing;
        string pending="";
        DateTime updated;
        public string Address=>"http://"+host+route;
        public double Time { get { lock(sync) return current; } }
        public double Duration { get { lock(sync) return length; } }
        public bool Connected { get { lock(sync) return DateTime.UtcNow-updated<TimeSpan.FromSeconds(5); } }
        public bool Playing { get { lock(sync) return playing; } }
        public void Pause(bool pause) { lock(sync) { pending=pause?"pause":"play"; playing=!pause; } }
        public void Seek(double seconds) { lock(sync) pending=Math.Max(0,seconds).ToString("F3",CultureInfo.InvariantCulture); }

        public YouTubeSession(string id)
        {
            if (Media.YouTube("https://youtu.be/"+id)!=id || string.IsNullOrEmpty(id)) throw new InvalidDataException();
            server=new TcpListener(IPAddress.Loopback,0);
            server.Start(4);
            host="127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port;
            html=@"<!doctype html><html lang='en'><meta charset='utf-8'><meta name='referrer' content='origin'>
<title>Rycia's Toolbox · Tutorial</title>
<style>body{margin:0;background:#141516;color:#eee;font:15px system-ui}iframe{display:block;width:100vw;height:calc(100vh - 54px);border:0}footer{padding:14px}a{color:#a4d8ff}</style>
<div id='player'></div><footer>Use CC for captions. &nbsp;
<a target='_blank' rel='noopener' href='https://www.youtube.com/watch?v=VIDEO'>Open on YouTube for Show transcript</a>
<span id='state'></span></footer>
<script>
let player;
function onYouTubeIframeAPIReady(){
 player=new YT.Player('player',{width:'100%',height:'100%',videoId:'VIDEO',
 host:'https://www.youtube-nocookie.com',playerVars:{origin:location.origin,cc_load_policy:1,playsinline:1},
 events:{onReady:poll,onError:function(){document.getElementById('state').textContent=' · Video unavailable here. Try YouTube.';}}});
}
async function poll(){
 try {
  const state=player.getPlayerState();
  const r=await fetch('sync/'+Math.round(player.getCurrentTime()*1000)+'/'+Math.round(player.getDuration()*1000)+'/'+(state===1||state===3?'1':'0'),{cache:'no-store'});
  if(!r.ok) throw Error();
  const cmd=await r.text();
  if(cmd==='play')player.playVideo();else if(cmd==='pause')player.pauseVideo();
  else if(cmd!=='' && Number.isFinite(Number(cmd)))player.seekTo(Number(cmd),true);
  setTimeout(poll,350);
 } catch(e){document.getElementById('state').textContent=' · Unity companion disconnected.';}
}
</script><script src='https://www.youtube.com/iframe_api'></script></html>".Replace("VIDEO",id);
            _=Task.Run(Serve);
        }
        async Task Serve()
        {
            while (!closed)
            {
                try
                {
                    using var client=await server.AcceptTcpClientAsync().ConfigureAwait(false);
                    client.ReceiveTimeout=1800; client.SendTimeout=1800;
                    using var stream=client.GetStream();
                    var data=new byte[8192];
                    int n=0;
                    string header="";
                    while (n<data.Length && !header.Contains("\r\n\r\n"))
                    {
                        int read=stream.Read(data,n,data.Length-n);
                        if (read==0) break;
                        n+=read;
                        header=Encoding.ASCII.GetString(data,0,n);
                    }
                    string[] request=header.Split('\r')[0].Split(' ');
                    if (request.Length!=3 || request[0]!="GET" || !request[1].StartsWith(route,StringComparison.Ordinal) ||
                        header.IndexOf("\r\nHost: "+host+"\r\n",StringComparison.OrdinalIgnoreCase)<0) continue;
                    string path=request[1].Substring(route.Length);
                    bool page=path=="";
                    string body=html;
                    if (!page)
                    {
                        var parts=path.Split('/');
                        if (parts.Length!=4 || (parts[3]!="1" && parts[3]!="0") || parts[0]!="sync" || !int.TryParse(parts[1],out var ms) || !int.TryParse(parts[2],out var total) || ms<0 || total<0) continue;
                        lock(sync)
                        {
                            current=ms/1000d; length=total/1000d; updated=DateTime.UtcNow;
                            if (pending!="play" && pending!="pause") playing=parts[3]=="1";
                            body=pending; pending="";
                        }
                    }
                    var bytes=Encoding.UTF8.GetBytes(body);
                    var response=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\nCache-Control: no-store\r\nReferrer-Policy: origin\r\nX-Frame-Options: DENY\r\nX-Content-Type-Options: nosniff\r\nContent-Type: "+
                        (page?"text/html":"text/plain")+"; charset=utf-8\r\nContent-Length: "+bytes.Length+"\r\n\r\n");
                    stream.Write(response,0,response.Length); stream.Write(bytes,0,bytes.Length);
                }
                catch (IOException) { }
                catch (SocketException) { if (closed) return; }
                catch { return; }
            }
        }
        public void Dispose() { closed=true; server.Stop(); }
    }
}
