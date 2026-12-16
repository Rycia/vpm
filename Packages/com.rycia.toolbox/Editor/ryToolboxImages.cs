using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Rycia.Toolbox
{
    // Windows Imaging Component. No Unity calls on decoding threads. Only hold the converted, scaled frame.
    internal static partial class Images
    {
        public static bool Icon(string path)=>!string.IsNullOrWhiteSpace(path) &&
            Regex.IsMatch(path.Trim(),@"(?i)(\.ico|^https?://(?:www\.)?jinxxy\.com/images/hexagon\.svg)(?:[?#].*)?$");
        public static byte[] Gray(byte[] pixels)
        {
            for (int i=8;i<pixels.Length;i+=4)
            {
                var luminance=(byte)((54*pixels[i]+183*pixels[i+1]+19*pixels[i+2]+128)>>8);
                pixels[i]=pixels[i+1]=pixels[i+2]=luminance;
            }
            return pixels;
        }
        // Three separable box passes approximate a Gaussian. Work in premultiplied
        // color on a small worker-thread frame so transparent edges stay neutral.
        public static byte[] Blur(byte[] pixels)
        {
            if (!Valid(pixels,96)) throw new InvalidDataException();
            int width=BitConverter.ToInt32(pixels,0), height=BitConverter.ToInt32(pixels,4);
            int radius=Math.Max(1,Math.Max(width,height)/9);
            var values=new float[pixels.Length-8];
            var scratch=new float[values.Length];
            for (int i=0;i<values.Length;i+=4)
            {
                float a=pixels[i+11];
                for (int c=0;c<3;c++) values[i+c]=pixels[i+c+8]*a;
                values[i+3]=a;
            }
            void Pass(float[] src,float[] dst,int lines,int length,int stride,int jump)
            {
                float weight=1f/(2*radius+1);
                for (int line=0;line<lines;line++)
                for (int c=0;c<4;c++)
                {
                    int start=line*jump+c;
                    double sum=0;
                    for (int k=-radius;k<=radius;k++) sum+=src[start+Math.Min(length-1,Math.Max(0,k))*stride];
                    for (int x=0;x<length;x++)
                    {
                        dst[start+x*stride]=(float)(sum*weight);
                        sum+=src[start+Math.Min(length-1,x+radius+1)*stride]-src[start+Math.Max(0,x-radius)*stride];
                    }
                }
            }
            for (int pass=0;pass<3;pass++)
            {
                Pass(values,scratch,height,width,4,width*4);
                Pass(scratch,values,width,height,width*4,4);
            }
            static byte Channel(float value)=>(byte)Math.Max(0,Math.Min(255,(int)(value+.5f)));
            for (int i=0;i<values.Length;i+=4)
            {
                float a=values[i+3];
                for (int c=0;c<3;c++) pixels[i+c+8]=a<.5f?(byte)0:Channel(values[i+c]/a);
                pixels[i+11]=Channel(a);
            }
            return pixels;
        }
        public static int Priority(string path)
        {
            if (Regex.IsMatch(Path.GetFileName(path),@"(?i)(thumb|icon|cover)")) return 0;
            try
            {
                using var reader=new BinaryReader(File.OpenRead(path));
                if (reader.ReadUInt32()==0x474E5089)
                {
                    reader.BaseStream.Position=16;
                    if (reader.ReadUInt32()==reader.ReadUInt32()) return 1;
                }
            }
            catch { }
            return Regex.IsMatch(Path.GetFileName(path),@"(?i)preview|product|promo|banner") ? 2 : 3;
        }
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved,int flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid id,IntPtr outer,int context,ref Guid iid,out IntPtr obj);
        [DllImport("WindowsCodecs.dll")] static extern int WICConvertBitmapSource(ref Guid format,IntPtr frame,out IntPtr converted);
        delegate int Decode(IntPtr self,[MarshalAs(UnmanagedType.LPWStr)]string file,IntPtr vendor,uint access,int options,out IntPtr result);
        delegate int FrameCount(IntPtr self,out uint count);
        delegate int MakeStream(IntPtr self,out IntPtr result);
        delegate int InitStream(IntPtr self,IntPtr data,uint length);
        delegate int FromStream(IntPtr self,IntPtr stream,IntPtr vendor,uint metadata,out IntPtr result);
        delegate int Frame(IntPtr self,uint index,out IntPtr frame);
        delegate int Size(IntPtr self,out uint width,out uint height);
        delegate int Scaler(IntPtr self,out IntPtr scaler);
        delegate int Scale(IntPtr self,IntPtr frame,uint width,uint height,int interpolation);
        delegate int Pixels(IntPtr self,IntPtr rect,int stride,int size,[Out]byte[] pixels);
        static T Method<T>(IntPtr instance,int slot) where T:Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance),slot*IntPtr.Size));
        static void Check(int hr,[System.Runtime.CompilerServices.CallerLineNumber]int line=0) { if (hr<0) throw new InvalidDataException($"Image decoder {hr:X8} at {line}"); }

        // Load the source independently of the low-resolution card cache. A staged
        // download can be opened before Save without writing another copy to disk.
        public static byte[] Expand(string file,int edge,Limits limits,GalleryDownload draft=null)
        {
            edge=Math.Min(edge,Math.Min(limits.texture,4096));
            if (draft!=null)
                return draft.moving && draft.name.EndsWith(".webp",StringComparison.OrdinalIgnoreCase)
                    ? draft.preview : DecodeFrame(null,edge,limits,0,draft.bytes);
            if (!Words.Local(file)) throw new InvalidDataException();
            return Load(file,Motion.WebP(file)?Math.Min(1024,edge):edge,limits,false);
        }

        public static byte[] Load(string file,int edge,Limits limits,bool cache=true)
        {
            var info=new FileInfo(file);
            if (!Words.Local(file) || !info.Exists || info.Length>limits.fileMB*1048576L ||
                !Regex.IsMatch(file,@"(?i)\.(png|jpe?g|webp|gif|bmp|tiff?)$")) throw new InvalidDataException();
            string path=Store.Cached("Thumbnails","alpha-frame-3|"+file+"|"+info.LastWriteTimeUtc.Ticks+"|"+info.Length+"|"+edge+"|"+limits.texture+"|"+limits.memoryMB);
            if (cache && File.Exists(path) && new FileInfo(path).Length<=8+4*1024*1024)
            {
                byte[] data=File.ReadAllBytes(path);
                if (Valid(data,1024)) return data;
            }
            byte[] result;
            if (Motion.WebP(file))
                result=Motion.Read(file,edge,limits,System.Threading.CancellationToken.None,true).frames[0];
            else result=DecodeFrame(file,edge,limits,0,null);
            if (cache) Store.CacheBytes(path,result);
            return result;
        }

        internal static byte[] DecodeFrame(string file,int edge,Limits limits,uint index,byte[] encoded)
        {
            IntPtr stream=default;
            GCHandle pinned=default;
            Guid factoryId=new("cacaf262-9370-4615-a13b-9f5539da4c0a"), iid=new("ec5ec8a9-c395-4314-9c77-54d7a935ff70"),
                pbgra=new("6fddc324-4e03-4bfe-b185-3d77768dc910"),
                rgba=new("f5c7ad2d-6a8d-43dd-a7a8-a29935261ae9");
            IntPtr factory=default, decoder=default, frame=default, converted=default, scaler=default, premultiplied=default;
            int hr=CoInitializeEx(IntPtr.Zero,0);
            try
            {
                Check(CoCreateInstance(ref factoryId,IntPtr.Zero,1,ref iid,out factory));
                if (encoded==null) Check(Method<Decode>(factory,3)(factory,file,IntPtr.Zero,0x80000000,0,out decoder));
                else
                {
                    pinned=GCHandle.Alloc(encoded,GCHandleType.Pinned);
                    Check(Method<MakeStream>(factory,14)(factory,out stream));
                    Check(Method<InitStream>(stream,16)(stream,pinned.AddrOfPinnedObject(),(uint)encoded.Length));
                    Check(Method<FromStream>(factory,4)(factory,stream,IntPtr.Zero,0,out decoder));
                }
                Check(Method<Frame>(decoder,13)(decoder,index,out frame));
                Check(Method<Size>(frame,3)(frame,out uint w,out uint h));
                if (w==0 || h==0 || w>limits.texture || h>limits.texture || (long)w*h*8>limits.memoryMB*1048576L) throw new InvalidDataException();
                float ratio=Math.Min(1f,edge/(float)Math.Max(w,h));
                int width=Math.Max(1,(int)(w*ratio)),height=Math.Max(1,(int)(h*ratio));
                // Average premultiplied color so invisible pixels cannot tint the edges.
                // Unity's GUI expects straight RGBA. Avoid a lossy round trip at native size.
                if (width!=w || height!=h)
                {
                    Check(WICConvertBitmapSource(ref pbgra,frame,out premultiplied));
                    Check(Method<Scaler>(factory,11)(factory,out scaler));
                    Check(Method<Scale>(scaler,8)(scaler,premultiplied,(uint)width,(uint)height,3));
                }
                Check(WICConvertBitmapSource(ref rgba,scaler==IntPtr.Zero?frame:scaler,out converted));
                int stride=width*4;
                var pixels=new byte[stride*height];
                Check(Method<Pixels>(converted,7)(converted,IntPtr.Zero,stride,pixels.Length,pixels));
                var result=new byte[8+pixels.Length];
                Buffer.BlockCopy(BitConverter.GetBytes(width),0,result,0,4);
                Buffer.BlockCopy(BitConverter.GetBytes(height),0,result,4,4);
                for (int y=0;y<height;y++) Buffer.BlockCopy(pixels,y*stride,result,8+(height-y-1)*stride,stride);
                return result;
            }
            finally
            {
                foreach (var ptr in new[]{converted,scaler,premultiplied,frame,decoder,stream,factory}) if (ptr!=IntPtr.Zero) Marshal.Release(ptr);
                if (pinned.IsAllocated) pinned.Free();
                if (hr>=0) CoUninitialize();
            }
        }
        public static bool Valid(byte[] data,int edge)
        {
            if (data==null || data.Length<8) return false;
            int w=BitConverter.ToInt32(data,0),h=BitConverter.ToInt32(data,4);
            return w>0 && h>0 && w<=edge && h<=edge && data.Length==8+w*h*4;
        }
    }
}
