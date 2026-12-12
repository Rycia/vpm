using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Rycia.Toolbox
{
    // DPAPI current-user scope, with UI disabled. Never fall back to plaintext.
    internal static class StoreCredentials
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Blob { public int size; public IntPtr data; }
        [DllImport("crypt32.dll",SetLastError=true)]
        static extern bool CryptProtectData(ref Blob input,IntPtr description,IntPtr entropy,IntPtr reserved,IntPtr prompt,int flags,out Blob output);
        [DllImport("crypt32.dll",SetLastError=true)]
        static extern bool CryptUnprotectData(ref Blob input,IntPtr description,IntPtr entropy,IntPtr reserved,IntPtr prompt,int flags,out Blob output);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);

        public static string Seal(string value)=>Transform(value,true);
        public static string Open(string value)=>Transform(value,false);
        static string Transform(string value,bool protect)
        {
            if (value=="") return "";
            if (Environment.OSVersion.Platform!=PlatformID.Win32NT || value.Length>16384) throw new CryptographicException();
            var bytes=protect?Encoding.UTF8.GetBytes(value):Convert.FromBase64String(value);
            var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
            var input=new Blob { size=bytes.Length,data=pin.AddrOfPinnedObject() };
            var zero=IntPtr.Zero;
            Blob output=default;
            try
            {
                bool success=protect ? CryptProtectData(ref input,zero,zero,zero,zero,1,out output)
                                     : CryptUnprotectData(ref input,zero,zero,zero,zero,1,out output);
                if (!success) throw new CryptographicException();
                var result=new byte[output.size];
                Marshal.Copy(output.data,result,0,result.Length);
                try { return protect?Convert.ToBase64String(result):Encoding.UTF8.GetString(result); }
                finally { Array.Clear(result,0,result.Length); }
            }
            finally
            {
                Array.Clear(bytes,0,bytes.Length);
                pin.Free();
                if (output.data!=zero)
                {
                    if (!protect) Marshal.Copy(new byte[output.size],0,output.data,output.size);
                    LocalFree(output.data);
                }
            }
        }
    }
}
