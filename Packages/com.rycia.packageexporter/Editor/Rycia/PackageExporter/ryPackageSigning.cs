using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Rycia.PackageExporter
{
    internal static class PackageSigning
    {
        // One Cosign key per local Windows profile and optional VRChat identity.
        internal static JObject Sign(JObject recipe, string account)
        {
            if (!CosignTool.Available) throw new IOException("Install Sigstore Cosign in Installation before signing.");
            return SignLocal(recipe, KeyFolder(account), CosignTool.Exe);
        }

        private static string KeyFolder(string account)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(home)) throw new IOException("Local signing storage unavailable.");
            string scope;
            using (var sha = SHA256.Create())
                scope = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(account ?? ""))).Replace("-", "");
            return Path.Combine(home, "Rycia", "PackageExporter", "Keys", scope);
        }

        // Looking up a profile must never create a key or unlock the private key.
        internal static string Fingerprint(string account)
        {
            var folder = KeyFolder(account);
            var metadata = Path.Combine(folder, "identity.json");
            var key = File.Exists(Path.Combine(folder, "signer.key"));
            if (!key && !File.Exists(metadata)) return null;
            if (!key || !File.Exists(metadata)) throw new IOException("Incomplete signing key.");
            var modulus = Convert.FromBase64String((string)JObject.Parse(File.ReadAllText(metadata))["modulus"]);
            if (modulus.Length != 384) throw new InvalidDataException();
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(modulus)).Replace("-", "").ToLowerInvariant();
        }

        internal static JObject SignLocal(JObject recipe, string folder, string exe)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new IOException("Signing requires Windows.");
            using (File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CosignTool.Validate(exe);
                Directory.CreateDirectory(folder);
                var key = Path.Combine(folder, "signer.key");
                var metadata = Path.Combine(folder, "identity.json");
                if (!File.Exists(key) && !File.Exists(metadata)) Generate(folder, exe);
                if (!File.Exists(key) || !File.Exists(metadata))
                    throw new IOException("The local signing key is incomplete. Restore the original key before exporting.");
                var info = JObject.Parse(File.ReadAllText(metadata));
                var password = Protect(Convert.FromBase64String((string)info["secret"]), false);
                recipe["createdUtc"] = DateTime.UtcNow.ToString("O");
                var bytes = Encoding.UTF8.GetBytes(recipe.ToString(Newtonsoft.Json.Formatting.None));
                var file = Guid.NewGuid().ToString("N");
                var input = Path.Combine(folder, file);
                try
                {
                    File.WriteAllBytes(input, bytes);
                    // Pinned Cosign supports offline signing. Never publish private commissions to Rekor.
                    Run(exe, folder, password, "sign-blob --key signer.key --tlog-upload=false --use-signing-config=false " +
                        "--new-bundle-format=false --output-signature " + file + ".sig " + file);
                    var signature = Convert.FromBase64String(File.ReadAllText(input + ".sig"));
                    var modulus = Convert.FromBase64String((string)info["modulus"]);
                    using (var rsa = RSA.Create())
                    {
                        rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = new byte[] { 1, 0, 1 } });
                        if (!rsa.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                            throw new CryptographicException("Cosign signature verification failed.");
                    }
                    return new JObject { ["modulus"] = Convert.ToBase64String(modulus),
                        ["signature"] = Convert.ToBase64String(signature), ["manifest"] = Convert.ToBase64String(bytes) };
                }
                finally { File.Delete(input); File.Delete(input + ".sig"); Array.Clear(password, 0, password.Length); }
            }
        }

        // Cosign imports RSA PEM from a one-time pipe. No plaintext key file or password argument.
        private static void Generate(string folder, string exe)
        {
            var secret = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(secret);
            var protectedSecret = Protect(secret, true);
            var name = "rycia-" + Guid.NewGuid().ToString("N");
            using (var rsa = new RSACryptoServiceProvider(3072) { PersistKeyInCsp = false })
            using (var pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                var parameters = rsa.ExportParameters(true);
                var pem = Pem(parameters);
                try
                {
                    var wait = pipe.WaitForConnectionAsync();
                    Run(exe, folder, secret, @"import-key-pair --key \\.\pipe\" + name + " --output-key-prefix signer", process =>
                    {
                        if (!wait.Wait(15000) || !GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var pid) ||
                            pid != process.Id) throw new IOException("Could not verify the local Cosign process.");
                        pipe.Write(pem, 0, pem.Length);
                        pipe.Dispose();
                    });
                    File.WriteAllText(Path.Combine(folder, "identity.json"), new JObject {
                        ["modulus"] = Convert.ToBase64String(parameters.Modulus),
                        ["secret"] = Convert.ToBase64String(protectedSecret) }.ToString());
                }
                finally { Array.Clear(pem, 0, pem.Length); Array.Clear(secret, 0, secret.Length); }
            }
        }

        // Unity's Mono profile lacks ExportRSAPrivateKey. Encode the standard PKCS#1 integers.
        private static byte[] Pem(RSAParameters p)
        {
            byte[] Der(byte tag, byte[] value)
            {
                var n = value.Length;
                var prefix = n < 128 ? new byte[] { tag, (byte)n } : n < 256 ?
                    new byte[] { tag, 129, (byte)n } : new byte[] { tag, 130, (byte)(n >> 8), (byte)n };
                return prefix.Concat(value).ToArray();
            }
            var body = new byte[][] { new byte[] {0}, p.Modulus, p.Exponent, p.D, p.P, p.Q, p.DP, p.DQ, p.InverseQ }
                .SelectMany(b =>
                {
                    var v = b.SkipWhile(x => x == 0).DefaultIfEmpty((byte)0).ToArray();
                    return Der(2, v[0] >= 128 ? new byte[] {0}.Concat(v).ToArray() : v);
                }).ToArray();
            return Encoding.ASCII.GetBytes("-----BEGIN RSA PRIVATE KEY-----\n" +
                Convert.ToBase64String(Der(48, body), Base64FormattingOptions.InsertLineBreaks) + "\n-----END RSA PRIVATE KEY-----\n");
        }

        static void Run(string exe, string folder, byte[] secret, string args, Action<Process> connected = null)
        {
            var start = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true,
                WorkingDirectory = folder, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true };
            start.EnvironmentVariables["COSIGN_PASSWORD"] = Convert.ToBase64String(secret);
            using (var process = Process.Start(start))
            {
                try
                {
                    process.StandardInput.Close();
                    process.BeginErrorReadLine();
                    process.BeginOutputReadLine();
                    connected?.Invoke(process);
                    if (!process.WaitForExit(60000) || process.ExitCode != 0)
                        throw new IOException("Local Cosign signing failed. Check the signing tool's status and the local Windows profile.");
                }
                finally { if (!process.HasExited) process.Kill(); }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Blob { public int size; public IntPtr data; }
        [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint pid);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr data);
        [DllImport("crypt32.dll")] static extern bool CryptProtectData(ref Blob input, IntPtr description,
            IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("crypt32.dll")] static extern bool CryptUnprotectData(ref Blob input, IntPtr description,
            IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        static byte[] Protect(byte[] bytes, bool encrypt)
        {
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            var input = new Blob { size = bytes.Length, data = pinned.AddrOfPinnedObject() };
            var zero = IntPtr.Zero;
            var result = new Blob();
            try
            {
                bool ok = encrypt ? CryptProtectData(ref input, zero, zero, zero, zero, 1, out result) :
                    CryptUnprotectData(ref input, zero, zero, zero, zero, 1, out result);
                if (!ok) throw new CryptographicException("Windows could not access the local signing key.");
                var data = new byte[result.size];
                Marshal.Copy(result.data, data, 0, data.Length);
                return data;
            }
            finally { pinned.Free(); if (result.data != zero) LocalFree(result.data); }
        }
    }
}
