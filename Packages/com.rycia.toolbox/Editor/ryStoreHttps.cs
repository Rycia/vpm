using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Rycia.Toolbox
{
    // Unity's standalone Mono can ship without a TLS provider. Use Windows TLS and trust roots.
    internal sealed class StoreHttps : HttpMessageHandler
    {
        readonly long maximum;
        readonly Stream destination;
        public StoreHttps(Stream output,long limit) { destination=output; maximum=limit; }
        public StoreHttps(int maximum=4<<20) { this.maximum=maximum; }
        const string Lib="winhttp.dll";
        const int Secure=0x00800000, DisableFeatures=63, NoCookies=1, NoRedirects=2, NoAutoAuth=4;
        const int StatusCode=19, RetryAfter=36, AsNumber=0x20000000;
        sealed class Handle : SafeHandleZeroOrMinusOneIsInvalid
        {
            public Handle():base(true) {}
            protected override bool ReleaseHandle()=>WinHttpCloseHandle(handle);
        }
        [DllImport(Lib)] static extern bool WinHttpCloseHandle(IntPtr handle);
        [DllImport(Lib,CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern Handle WinHttpOpen(string agent,int access,IntPtr proxy,IntPtr bypass,int flags);
        [DllImport(Lib)] static extern bool WinHttpSetTimeouts(Handle session,int resolve,int connect,int send,int receive);
        [DllImport(Lib,CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern Handle WinHttpConnect(Handle session,string host,ushort port,int reserved);
        [DllImport(Lib,CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern Handle WinHttpOpenRequest(Handle connection,string method,string path,IntPtr version,IntPtr referer,IntPtr types,int flags);
        [DllImport(Lib)] static extern bool WinHttpSetOption(Handle request,int option,ref int value,int length);
        [DllImport(Lib,CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool WinHttpSendRequest(Handle request,string headers,int length,IntPtr body,int count,int total,IntPtr context);
        [DllImport(Lib)] static extern bool WinHttpReceiveResponse(Handle request,IntPtr reserved);
        [DllImport(Lib)] static extern bool WinHttpQueryHeaders(Handle request,int info,IntPtr name,out int value,ref int size,IntPtr index);
        [DllImport(Lib)] static extern bool WinHttpReadData(Handle request,[Out] byte[] bytes,int size,out int read);

        // Called by the Toolbox worker. Native calls have finite timeouts. Check cancellation between reads.
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken token)
        {
            var u=message.RequestUri;
            if (u.Scheme!="https" || !u.IsDefaultPort || message.Method!=HttpMethod.Get) throw new InvalidDataException();
            var zero=IntPtr.Zero;
            using var session=WinHttpOpen("RyciaToolbox/1.0",4,zero,zero,0);
            if (session.IsInvalid || !WinHttpSetTimeouts(session,5000,6000,6000,10000)) throw new IOException();
            using var connection=WinHttpConnect(session,u.Host,443,0);
            if (connection.IsInvalid) throw new IOException();
            using var request=WinHttpOpenRequest(connection,"GET",u.PathAndQuery,zero,zero,zero,Secure);
            int disabled=NoCookies|NoRedirects|NoAutoAuth;
            if (request.IsInvalid || !WinHttpSetOption(request,DisableFeatures,ref disabled,4)) throw new IOException();
            var headers=new StringBuilder("Accept: ").Append(message.Headers.Accept).Append("\r\n");
            if (message.Headers.Authorization!=null) headers.Append("Authorization: ").Append(message.Headers.Authorization).Append("\r\n");
            if (message.Headers.TryGetValues("x-api-key",out var keys)) headers.Append("x-api-key: ").Append(keys.Single()).Append("\r\n");
            token.ThrowIfCancellationRequested();
            int size=4;
            if (!WinHttpSendRequest(request,headers.ToString(),headers.Length,zero,0,0,zero) ||
                !WinHttpReceiveResponse(request,zero) || !WinHttpQueryHeaders(request,StatusCode|AsNumber,zero,out int code,ref size,zero))
                throw new IOException();
            using var data=new MemoryStream();
            if (code==200)
            {
                var bytes=new byte[16384];
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    if (!WinHttpReadData(request,bytes,bytes.Length,out int count)) throw new IOException();
                    if (count==0) break;
                    if ((destination??data).Length+count>maximum) throw new InvalidDataException();
                    (destination??data).Write(bytes,0,count);
                }
            }
            var response=new HttpResponseMessage((HttpStatusCode)code) { Content=new ByteArrayContent(data.ToArray()) };
            if (code==429 && WinHttpQueryHeaders(request,RetryAfter|AsNumber,zero,out int seconds,ref size,zero) && seconds>0)
                response.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
            return Task.FromResult(response);
        }
    }
}
