using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Rycia.Toolbox
{
    internal static class FolderIcon
    {
        const string Name=".rycia-toolbox.ico";
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool WritePrivateProfileString(string section,string key,string value,string path);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern void SHChangeNotify(int change,int flags,string item,IntPtr unused);

        // WIC returns bottom-up RGBA, the same row order as the icon bitmap.
        internal static byte[] Encode(byte[] frame)
        {
            int w=BitConverter.ToInt32(frame,0),h=BitConverter.ToInt32(frame,4),edge=Math.Min(w,h);
            if (edge<1 || !Images.Valid(frame,1024)) throw new InvalidDataException();
            using var stream=new MemoryStream();
            using var output=new BinaryWriter(stream);
            int[] sizes={16,32,48,64,128,256};
            int offset=6+16*sizes.Length;
            output.Write((ushort)0); output.Write((ushort)1); output.Write((ushort)sizes.Length);
            foreach (int size in sizes)
            {
                int length=40+size*size*4+((size+31)/32)*4*size;
                output.Write((byte)(size%256)); output.Write((byte)(size%256)); output.Write((ushort)0);
                output.Write((ushort)1); output.Write((ushort)32); output.Write(length); output.Write(offset);
                offset+=length;
            }
            foreach (int size in sizes)
            {
                int stride=((size+31)/32)*4;
                byte[] mask=new byte[size*stride];
                output.Write(40); output.Write(size); output.Write(2*size);
                output.Write((ushort)1); output.Write((ushort)32);
                output.Write(0); output.Write(size*size*4); output.Write(new byte[16]);
                for (int y=0;y<size;y++) for (int x=0;x<size;x++)
                {
                    int left=(w-edge)/2, bottom=(h-edge)/2;
                    int x0=left+x*edge/size,y0=bottom+y*edge/size;
                    int x1=Math.Max(x0+1,left+(x+1)*edge/size),y1=Math.Max(y0+1,bottom+(y+1)*edge/size);
                    int a=0,r=0,g=0,b=0;
                    for (int v=y0;v<y1;v++) for (int u=x0;u<x1;u++)
                    {
                        int i=8+4*(v*w+u),alpha=frame[i+3];
                        a+=alpha; r+=frame[i]*alpha; g+=frame[i+1]*alpha; b+=frame[i+2]*alpha;
                    }
                    int opacity=a/((y1-y0)*(x1-x0)),weight=Math.Max(1,a);
                    output.Write((byte)(b/weight)); output.Write((byte)(g/weight));
                    output.Write((byte)(r/weight)); output.Write((byte)opacity);
                    if (opacity==0) mask[y*stride+x/8]|=(byte)(128>>(x%8));
                }
                output.Write(mask);
            }
            return stream.ToArray();
        }
        public static void Set(string folder,string source,Limits limits)
        {
            if (Environment.OSVersion.Platform!=PlatformID.Win32NT || !Scanner.Allowed(folder)) throw new IOException();
            var icon=Path.Combine(folder,Name);
            var ini=Path.Combine(folder,"desktop.ini");
            foreach (string path in new[]{source,ini,icon})
                if (File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new IOException();
            byte[] data=Encode(Images.Load(source,1024,limits,false));
            Store.Atomic(icon,data,File.Exists(icon));
            File.SetAttributes(icon,File.GetAttributes(icon)|FileAttributes.Hidden);
            if (!File.Exists(ini)) Store.Atomic(ini,Encoding.Unicode.GetPreamble(),false);
            var attr=File.GetAttributes(ini);
            if ((attr&FileAttributes.ReadOnly)!=0) throw new IOException();
            void SetValue(string key,string value)
            {
                if (!WritePrivateProfileString(".ShellClassInfo",key,value,ini)) throw new IOException();
            }
            SetValue("IconFile",Name);
            SetValue("IconIndex","0");
            SetValue("IconResource",Name+",0");
            File.SetAttributes(ini,attr|FileAttributes.Hidden|FileAttributes.System);
            File.SetAttributes(folder,File.GetAttributes(folder)|FileAttributes.ReadOnly);
            SHChangeNotify(0x2000,0x0005,folder,IntPtr.Zero);
            SHChangeNotify(0x1000,0x0005,Path.GetDirectoryName(folder),IntPtr.Zero);
        }
    }
}
