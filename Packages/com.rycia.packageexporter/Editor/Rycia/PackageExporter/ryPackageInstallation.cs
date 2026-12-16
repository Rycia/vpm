using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Rycia.PackageExporter
{
    // Easy Login switches the SDK session. Read only the SDK's public active user.
    internal sealed class SigningAccount
    {
        static readonly Type User = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("VRC.Core.APIUser")).FirstOrDefault(t => t != null);
        public readonly string Id, Name;
        static object Read(object obj, string key) => obj?.GetType().GetProperty(key)?.GetValue(obj)
            ?? obj?.GetType().GetField(key)?.GetValue(obj);
        SigningAccount(object user)
        {
            Id = Read(user, "id") as string;
            Name = Read(user, "displayName") as string;
        }
        internal static SigningAccount Current()
        {
            if (!(User?.GetProperty("IsLoggedIn")?.GetValue(null) is bool logged) || !logged) return null;
            var current = new SigningAccount(User.GetProperty("CurrentUser")?.GetValue(null));
            return string.IsNullOrWhiteSpace(current.Name) || string.IsNullOrEmpty(current.Id) ? null : current;
        }
        internal void Check(string expected)
        {
            var active = Current();
            if (active == null || Id != expected || active.Id != Id || active.Name != Name)
                throw new IOException("The VRChat session changed. Verify your account in Installation before signing.");
        }
        internal static async Task<SigningAccount> Verify(string expected)
        {
            var active = Current() ?? throw new IOException("Sign in through the VRChat SDK first.");
            active.Check(expected);
            var method = User.GetMethods(BindingFlags.Static | BindingFlags.Public).FirstOrDefault(m =>
                m.Name == "InitialFetchCurrentUser" && m.GetParameters().Length == 2)
                ?? throw new IOException("This SDK cannot confirm the current session. Update the VRChat SDK.");
            var result = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action<object> ok = c => result.TrySetResult(c);
            Action<object> fail = c => result.TrySetResult(null);
            var type = method.GetParameters()[0].ParameterType;
            method.Invoke(null, new object[] { Delegate.CreateDelegate(type, ok.Target, ok.Method),
                Delegate.CreateDelegate(type, fail.Target, fail.Method) });
            if (await Task.WhenAny(result.Task, Task.Delay(20000)) != result.Task || result.Task.Result == null)
                throw new IOException("VRChat could not confirm this login. Check the SDK and retry.");
            var verified = new SigningAccount(Read(result.Task.Result, "Model"));
            verified.Check(expected);
            if (verified.Name != active.Name) throw new IOException("VRChat display name changed. Verify it again.");
            return verified;
        }
    }

    internal static class CosignTool
    {
        internal const string Version = "3.1.6";
        const string Id = "com.rycia.cosign.local";
        const string Digest = "0a5abb35f16b18266d6f3991cb69f8933c4449c1eafb475ae57bde554b273ddf";
        const string Folder = "RyciaTools~/" + Id;
        internal const string Release = "https://github.com/sigstore/cosign/releases/tag/v" + Version;
        internal static string Exe => Path.GetFullPath(Folder + "/Tools~/cosign.exe");
        internal static bool Busy;
        internal static string Error;
        internal static bool Available => File.Exists(Exe) &&
            UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + Id + "/package.json") != null;
        internal static void Validate(string path)
        {
            if (!File.Exists(path) || !string.Equals(DependencyReport.Hash(path), Digest, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Cosign is missing or its SHA-256 does not match the approved release. Reinstall in Installation.");
        }

        internal static async void Install()
        {
            if (Busy || !EditorUtility.DisplayDialog("Install Sigstore Cosign",
                "Download the official Windows x64 Cosign " + Version + " binary from GitHub, verify its SHA-256 and add a local tools package through Unity Package Manager?\n\nThis only affects the current project. Recipients need no extra software.",
                "Install", "Cancel")) return;
            Busy = true;
            Error = null;
            try
            {
                await Register();
                UnityEditor.PackageManager.UI.Window.Open(Id);
            }
            catch (Exception ex) { Error = ex.GetBaseException().Message; }
            finally { Busy = false; }
        }

        internal static async Task Register()
        {
            var temp = Path.GetFullPath("Temp/ry-cosign-" + Guid.NewGuid().ToString("N"));
            try
            {
                if (!File.Exists(Exe))
                {
                    using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
                    using (var source = await http.GetStreamAsync("https://github.com/sigstore/cosign/releases/download/v" + Version + "/cosign-windows-amd64.exe"))
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                        await source.CopyToAsync(file);
                    Validate(temp);
                    Directory.CreateDirectory(Path.GetDirectoryName(Exe));
                    File.Move(temp, Exe);
                }
                Validate(Exe);
                if (!File.Exists(Folder + "/.gitignore")) File.WriteAllText(Folder + "/.gitignore", "Tools~/\n");
                if (!File.Exists(Folder + "/package.json"))
                    File.WriteAllText(Folder + "/package.json", new Newtonsoft.Json.Linq.JObject {
                        ["name"] = Id, ["displayName"] = "Sigstore Cosign (Rycia local integration)",
                        ["version"] = Version, ["documentationUrl"] = Release,
                        ["description"] = "Optional local Windows signing tool for Rycia's Package Exporter. The binary is from sigstore/cosign."
                    }.ToString());
                var request = UnityEditor.PackageManager.Client.Add("file:../" + Folder);
                while (!request.IsCompleted) await Task.Delay(100);
                if (request.Error != null) throw new IOException(request.Error.message);
                if (request.Result.name != Id || request.Result.version != Version)
                    throw new IOException("Unity registered a different package. Check the local Cosign folder.");
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    public sealed partial class ryPackageExporter
    {
        private bool verifying;
        private string verificationError;
        private async void BindAccount(PackageConfiguration config, SigningAccount user)
        {
            verifying = true;
            verificationError = null;
            try
            {
                var verified = await SigningAccount.Verify(user.Id);
                if (this != null) Change(() => config.signingAccount = verified.Id, false);
            }
            catch (Exception ex) { verificationError = ex.GetBaseException().Message; }
            finally { verifying = false; if (this != null) Repaint(); }
        }

        private void DrawInstallation(PackageConfiguration config, Display display)
        {
            var embed = EditorGUILayout.ToggleLeft(new GUIContent("Embed Automatic Dependency Installation",
                "Include the importer and .packed content in one file. The recipient approves required downloads in Unity without VCC or ALCOM."),
                config.embedInstaller, EditorStyles.boldLabel);
            if (embed != config.embedInstaller) Change(() => { config.embedInstaller = embed; if (display != null) display.report = null; }, false);
            if (!embed) return;
            EditorGUILayout.LabelField("Use Dependency View to select packages and public listings. Requires a VRChat SDK project.", EditorStyles.wordWrappedLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Signing   •   Recommended", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("Signing creates an on-device key on first export. It helps recipients detect changes to the avatar, install plan and dependency downloads. Only import the original file from the creator.", MessageType.Info);
                if (!config.signInstaller)
                    EditorGUILayout.HelpBox("Recipients will see an unsigned package warning. The importer will use the usual latest-version resolver.", MessageType.Warning);
                if (Application.platform != RuntimePlatform.WindowsEditor || !CosignTool.Available || CosignTool.Busy)
                {
                    if (config.signInstaller && GUILayout.Button("Disable signing for this package"))
                        Change(() => config.signInstaller = false, false);
                    if (Application.platform != RuntimePlatform.WindowsEditor)
                        EditorGUILayout.HelpBox("Creating signatures currently requires the Windows x64 editor.", MessageType.Warning);
                    else using (new EditorGUI.DisabledScope(CosignTool.Busy))
                    {
                        if (GUILayout.Button(CosignTool.Busy ? "Installing Cosign…" : "Install Sigstore Cosign with Unity Package Manager"))
                            CosignTool.Install();
                        if (CosignTool.Busy) Repaint();
                    }
                    if (GUILayout.Button("View official Cosign release")) Application.OpenURL(CosignTool.Release);
                    if (CosignTool.Error != null) EditorGUILayout.HelpBox(CosignTool.Error, MessageType.Error);
                    return;
                }
                GUILayout.Label("Sigstore Cosign " + CosignTool.Version + "   •   Windows device key", EditorStyles.miniLabel);
                var sign = EditorGUILayout.ToggleLeft("Sign content and install plan", config.signInstaller, EditorStyles.boldLabel);
                if (sign != config.signInstaller) Change(() => config.signInstaller = sign, false);
                if (!sign) return;
                EditorGUILayout.LabelField("New downloads use exact versions and SHA-256 hashes approved at export. Compatible installed versions stay in place. Signing runs locally without a public log.", EditorStyles.wordWrappedLabel);
                var user = SigningAccount.Current();
                var bound = !string.IsNullOrEmpty(config.signingAccount);
                if (user != null)
                {
                    EditorGUILayout.LabelField("Active VRChat SDK account", user.Name);
                    if (user.Id == config.signingAccount)
                        EditorGUILayout.HelpBox("You will be signing this package with the VRChat account “" + user.Name + "”. The SDK login is checked again at export.", MessageType.Info);
                    else using (new EditorGUI.DisabledScope(verifying))
                        if (GUILayout.Button(verifying ? "Checking SDK session…" : "Verify and use " + user.Name + " as creator")) BindAccount(config, user);
                }
                else EditorGUILayout.LabelField("Sign in through the VRChat SDK to include your display name.", EditorStyles.wordWrappedLabel);
                if (bound && user?.Id != config.signingAccount)
                    EditorGUILayout.HelpBox("The selected account is no longer active. Export is blocked until you switch back, verify another account or choose device-only signing.", MessageType.Error);
                if (bound && GUILayout.Button("Use device key without a VRChat name")) Change(() => config.signingAccount = "", false);
                if (verificationError != null) EditorGUILayout.HelpBox(verificationError, MessageType.Error);
                EditorGUILayout.LabelField("Your display name is public in the signed file. VRChat does not certify the signing key.", EditorStyles.wordWrappedMiniLabel);
            }
        }
    }
}
