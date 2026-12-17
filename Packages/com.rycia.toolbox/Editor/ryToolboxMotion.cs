using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Rycia.Toolbox
{
    // Composite GIF/WebP subframes onto one bounded thumbnail canvas. Native codecs only see image data.
    internal sealed class Motion
    {
        public readonly List<byte[]> frames=new();
        public readonly List<int> ends=new();
        public int Duration=>ends.Count==0?0:ends[ends.Count-1];
        public static bool WebP(string path)
        {
            if (!path.EndsWith(".webp",StringComparison.OrdinalIgnoreCase)) return false;
            using var input=File.OpenRead(path);
            var header=new byte[21];
            return input.Read(header,0,21)==21 && Encoding.ASCII.GetString(header,12,4)=="VP8X" && (header[20]&2)!=0;
        }
        public static bool Candidate(string path) => path.EndsWith(".gif",StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".webp",StringComparison.OrdinalIgnoreCase);
        private static void Require(bool ok) { if (!ok) throw new InvalidDataException(); }
        public static Motion Read(string path,int edge,Limits limits,CancellationToken stop,bool still=false,Action<Motion> progress=null)
        {
            bool web=WebP(path);
            if (!web && !path.EndsWith(".gif",StringComparison.OrdinalIgnoreCase)) return null;
            using var stream=File.OpenRead(path);
            using var reader=new BinaryReader(stream);
            Require(stream.Length<=limits.fileMB*1048576L && edge>0 && edge<=1024);
            int U24()=>reader.ReadUInt16()+(reader.ReadByte()<<16);
            string Tag(int n)=>Encoding.ASCII.GetString(reader.ReadBytes(n));
            int width,height;
            if (web)
            {
                stream.Position=24; width=U24()+1; height=U24()+1;
            }
            else
            {
                Require(Tag(6).StartsWith("GIF8"));
                width=reader.ReadUInt16(); height=reader.ReadUInt16();
                int flags=reader.ReadByte(); stream.Position+=2;
                if ((flags&128)!=0) stream.Position+=6<<(flags&7);
            }
            Require(width>0 && height>0 && width<=limits.texture && height<=limits.texture && (long)width*height*8<=limits.memoryMB*1048576L);
            double scale=Math.Min(1,edge/(double)Math.Max(width,height));
            int w=Math.Max(1,(int)(width*scale)),h=Math.Max(1,(int)(height*scale));
            var canvas=new byte[8+w*h*4];
            Buffer.BlockCopy(BitConverter.GetBytes(w),0,canvas,0,4);
            Buffer.BlockCopy(BitConverter.GetBytes(h),0,canvas,4,4);
            var clip=new Motion();
            var timer=System.Diagnostics.Stopwatch.StartNew();
            int disposal=0,delay=100;
            void SkipBlocks()
            {
                int n;
                while ((n=reader.ReadByte())>0) { stop.ThrowIfCancellationRequested(); stream.Position+=n; }
            }
            while (stream.Position<stream.Length)
            {
                stop.ThrowIfCancellationRequested();
                if (clip.frames.Count>=300 || timer.Elapsed.TotalSeconds>Math.Min(8,limits.seconds) ||
                    ((long)clip.frames.Count+3)*canvas.Length>Math.Min(48,limits.memoryMB/3)*1048576L) break;
                int x,y,fw,fh;
                byte[] encoded=null;
                bool replace=false;
                if (web)
                {
                    string tag=Tag(4); int length=reader.ReadInt32();
                    Require(length>=0 && stream.Position+length<=stream.Length);
                    long next=stream.Position+length+(length&1);
                    if (tag!="ANMF") { stream.Position=next; continue; }
                    Require(length>=24 && length<=Math.Min(16,limits.memoryMB/4)*1048576L);
                    x=U24()*2; y=U24()*2; fw=U24()+1; fh=U24()+1; delay=U24();
                    int flags=reader.ReadByte(); disposal=(flags&1)!=0?2:0; replace=(flags&2)!=0;
                    Require(x+fw<=width && y+fh<=height);
                    byte[] chunks=reader.ReadBytes(length-16);
                    bool alpha=Encoding.ASCII.GetString(chunks,0,4)=="ALPH";
                    using var bytes=new MemoryStream();
                    using var writer=new BinaryWriter(bytes);
                    writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                    writer.Write(4+chunks.Length+(alpha?18:0));
                    writer.Write(Encoding.ASCII.GetBytes("WEBP"));
                    if (alpha)
                    {
                        writer.Write(Encoding.ASCII.GetBytes("VP8X")); writer.Write(10); writer.Write(16);
                        writer.Write(BitConverter.GetBytes(fw-1),0,3); writer.Write(BitConverter.GetBytes(fh-1),0,3);
                    }
                    writer.Write(chunks); encoded=bytes.ToArray();
                    stream.Position=next;
                }
                else
                {
                    int marker=reader.ReadByte();
                    if (marker==59) break;
                    if (marker==33)
                    {
                        if (reader.ReadByte()==249)
                        {
                            Require(reader.ReadByte()==4);
                            disposal=(reader.ReadByte()>>2)&7; delay=reader.ReadUInt16()*10;
                            stream.Position+=2;
                        }
                        else SkipBlocks();
                        continue;
                    }
                    Require(marker==44);
                    x=reader.ReadUInt16(); y=reader.ReadUInt16(); fw=reader.ReadUInt16(); fh=reader.ReadUInt16();
                    int flags=reader.ReadByte();
                    if ((flags&128)!=0) stream.Position+=6<<(flags&7);
                    stream.Position++; SkipBlocks();
                }
                Require(fw>0 && fh>0 && x+fw<=width && y+fh<=height);
                int left=x*w/width,top=y*h/height;
                int right=Math.Max(left+1,(x+fw)*w/width),bottom=Math.Max(top+1,(y+fh)*h/height);
                var frame=Images.DecodeFrame(path,Math.Max(right-left,bottom-top),limits,web?0u:(uint)clip.frames.Count,encoded);
                int sw=BitConverter.ToInt32(frame,0),sh=BitConverter.ToInt32(frame,4);
                byte[] before=disposal==3?(byte[])canvas.Clone():null;
                for (int j=top;j<bottom;j++)
                for (int i=left;i<right;i++)
                {
                    int dst=8+4*((h-j-1)*w+i);
                    int src=8+4*((sh-1-(j-top)*sh/(bottom-top))*sw+(i-left)*sw/(right-left));
                    int a=frame[src+3];
                    if (replace || a==255 || canvas[dst+3]==0) Buffer.BlockCopy(frame,src,canvas,dst,4);
                    else if (a>0)
                    {
                        int b=canvas[dst+3]*(255-a)/255;
                        for (int c=0;c<3;c++) canvas[dst+c]=(byte)((frame[src+c]*a+canvas[dst+c]*b)/(a+b));
                        canvas[dst+3]=(byte)(a+b);
                    }
                }
                clip.frames.Add((byte[])canvas.Clone());
                clip.ends.Add(clip.Duration+Math.Clamp(delay,20,60000));
                if (still) break;
                // Share completed frame arrays only. Never expose the growing lists to the renderer.
                if (progress!=null && (clip.frames.Count==2 || clip.frames.Count%12==0))
                {
                    var snapshot=new Motion();
                    snapshot.frames.AddRange(clip.frames);
                    snapshot.ends.AddRange(clip.ends);
                    progress(snapshot);
                }
                if (before!=null) canvas=before;
                if (disposal==2)
                    for (int j=top;j<bottom;j++) Array.Clear(canvas,8+4*((h-j-1)*w+left),(right-left)*4);
                disposal=0; delay=100;
            }
            Require(clip.frames.Count>0);
            return clip;
        }
    }
}
