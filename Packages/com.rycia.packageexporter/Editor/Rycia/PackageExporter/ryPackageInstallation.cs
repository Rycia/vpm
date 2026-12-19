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
                throw new IOException("Your VRChat session has changed. Verify your account in the \"VRChat SDK\" before signing a package.");
        }
        internal static async Task<SigningAccount> Verify(string expected)
        {
            var active = Current() ?? throw new IOException("Sign in through the \"VRChat SDK\" first.");
            active.Check(expected);
            var method = User.GetMethods(BindingFlags.Static | BindingFlags.Public).FirstOrDefault(m =>
                m.Name == "InitialFetchCurrentUser" && m.GetParameters().Length == 2)
                ?? throw new IOException("Cannot confirm the current session's SDK version! Update the VRChat SDK and try again.");
            var result = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action<object> ok = c => result.TrySetResult(c);
            Action<object> fail = c => result.TrySetResult(null);
            var type = method.GetParameters()[0].ParameterType;
            method.Invoke(null, new object[] { Delegate.CreateDelegate(type, ok.Target, ok.Method),
                Delegate.CreateDelegate(type, fail.Target, fail.Method) });
            if (await Task.WhenAny(result.Task, Task.Delay(20000)) != result.Task || result.Task.Result == null)
                throw new IOException("Could not verify your VRChat account session. Check the SDK and VRChat's status, and try again.");
            var verified = new SigningAccount(Read(result.Task.Result, "Model"));
            verified.Check(expected);
            if (verified.Name != active.Name) throw new IOException("Your VRChat display name was changed. You'll need to verify it again.");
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
                throw new IOException("\"Sigstore Cosign\" is missing or its SHA-256 does not match the approved release. Reinstall in \"Installation.\"");
        }

        internal static async void Install()
        {
            if (Busy || !EditorUtility.DisplayDialog("Install Sigstore Cosign",
                "Would you like to download the official Sigstore Cosign " + Version + " binary from GitHub, verify its SHA-256 and add a local tools package through Unity Package Manager?\n\nThis only affects the current project and the exporter. The end-user does not need any additional steps or installation. Enabling signing provides extra security to the end-user importing your exported package.",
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
                        ["name"] = Id, ["displayName"] = "Sigstore Cosign",
                        ["version"] = Version, ["documentationUrl"] = Release,
                        ["description"] = "Optional local signing tool for Rycia's Package Exporter. The binary is from Sigstore's Cosign."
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
        [NonSerialized] private string discordChallenge, discordResult;
        [NonSerialized] private string discordPackage;
        [NonSerialized] private bool discordError;
        [NonSerialized] private GUIStyle discordButton;

        private void DrawDiscordRegistration(PackageConfiguration config, bool wrongAccount)
        {
            GUILayout.Space(5);
            var open = discordPackage == config.id;
            if (discordButton == null) discordButton = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 14 };
            var tint = GUI.backgroundColor;
            try
            {
                GUI.backgroundColor = EditorGUIUtility.isProSkin ? new Color(.49f, .72f, 1f) : new Color(.72f, .85f, 1f);
                if (GUILayout.Button(new GUIContent(open ? "Hide Discord registration" : "Link Discord",
                    "Register your signing key with Discord. Already have a one-time code? Click here to paste it."),
                    discordButton, GUILayout.Height(30)))
                {
                    discordPackage = open ? null : config.id;
                    discordChallenge = discordResult = null;
                }
            }
            finally { GUI.backgroundColor = tint; }
            if (discordPackage != config.id)
            {
                EditorGUILayout.LabelField("Have a one-time code? Click Link Discord to enter it here.", EditorStyles.wordWrappedMiniLabel);
                GUILayout.Space(5);
                return;
            }
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Link Discord", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(wrongAccount ? "Sign in to the selected VRChat account or choose device-only signing below." :
                    string.IsNullOrEmpty(config.signingAccount) ? "Registering your Windows device key. To use a VRChat signing profile, verify that account below first." :
                    "Registering the key for your selected VRChat signing profile.", EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("Get my signing key")) Application.OpenURL("https://vpm.rycia-soulblight.net/creators/");
                var code = EditorGUILayout.TextField(new GUIContent("One-time code", "Paste the rycia1 code from your own My keys page. It expires after 15 minutes."), discordChallenge ?? "");
                if (code != discordChallenge) { discordChallenge = code; discordResult = null; }
                var match = System.Text.RegularExpressions.Regex.Match(code.Trim(), @"\Arycia1:([0-9]{17,20}):([a-f0-9]{64})\z");
                if (match.Success)
                    EditorGUILayout.HelpBox("Confirm this is your Discord ID: " + match.Groups[1].Value + ". Only paste the signed proof into your own My keys page.", MessageType.Warning);
                else if (!string.IsNullOrWhiteSpace(code))
                    EditorGUILayout.HelpBox("Paste the complete rycia1 code from My keys.", MessageType.Info);
                using (new EditorGUI.DisabledScope(!match.Success || wrongAccount))
                    if (GUILayout.Button("Copy signed proof"))
                    {
                        try
                        {
                            var proof = PackageSigning.Sign(new Newtonsoft.Json.Linq.JObject
                            {
                                ["purpose"] = "rycia-vpm-register-v1", ["discordId"] = match.Groups[1].Value,
                                ["challenge"] = match.Groups[2].Value
                            }, config.signingAccount);
                            EditorGUIUtility.systemCopyBuffer = proof.ToString(Newtonsoft.Json.Formatting.None);
                            discordError = false;
                            discordChallenge = "";
                            discordResult = "Proof copied. Paste it into My keys and confirm registration. Your private key stays on this device.";
                        }
                        catch (Exception ex) { discordError = true; discordResult = ex.GetBaseException().Message; }
                    }
                if (!string.IsNullOrWhiteSpace(discordResult)) EditorGUILayout.HelpBox(discordResult, discordError ? MessageType.Error : MessageType.Info);
            }
        }

        [NonSerialized] private bool verifying;
        [NonSerialized] private string verificationError;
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
            var embed = EditorGUILayout.ToggleLeft(new GUIContent("Embed Hands-Off Installation",
                "Puts the unity package content inside a \"*.packed\" file, inside another package. When imported, the user will be guided through dependency installation. This removes room for error on the end-user's side, but obfuscates the package's contents in the \".packed\" content file. Has potential security benefits when signing is enabled."),
                config.embedInstaller, EditorStyles.boldLabel);
            if (embed != config.embedInstaller) Change(() => { config.embedInstaller = embed; if (display != null) display.report = null; }, false);
            if (!embed) return;
            EditorGUILayout.LabelField("Use the \"Dependencies\" tab to select dependent packages and VCC repositories. Requires the VRChat SDK.", EditorStyles.wordWrappedLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Signing   •   Recommended", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("Signing creates a key on this device. Recipients can check the content and installation plan against its signature. Link Discord to let them look up who registered the key.", MessageType.Info);
                if (!config.signInstaller)
                    EditorGUILayout.HelpBox("Recipients will see an \"Unsigned Package\" warning if the package isn't signed, and will be given the option to import anyway.", MessageType.Warning);
                if (Application.platform != RuntimePlatform.WindowsEditor || !CosignTool.Available || CosignTool.Busy)
                {
                    if (config.signInstaller && GUILayout.Button("Disable Signing for this Package"))
                        Change(() => config.signInstaller = false, false);
                    if (Application.platform != RuntimePlatform.WindowsEditor)
                        EditorGUILayout.HelpBox("Creating signatures currently requires the Windows x64 editor.", MessageType.Warning);
                    else using (new EditorGUI.DisabledScope(CosignTool.Busy))
                    {
                        if (GUILayout.Button(CosignTool.Busy ? "Installing SigstoreCosign…" : "Install Sigstore Cosign with Unity Package Manager"))
                            CosignTool.Install();
                        if (CosignTool.Busy) Repaint();
                    }
                    if (GUILayout.Button("View the official \"Cosign\" release")) Application.OpenURL(CosignTool.Release);
                    if (CosignTool.Error != null) EditorGUILayout.HelpBox(CosignTool.Error, MessageType.Error);
                    return;
                }
                GUILayout.Label("Sigstore Cosign " + CosignTool.Version + "   •   Windows device key", EditorStyles.miniLabel);
                var sign = EditorGUILayout.ToggleLeft("Sign Content & Installation Plan", config.signInstaller, EditorStyles.boldLabel);
                if (sign != config.signInstaller) Change(() => config.signInstaller = sign, false);
                if (!sign) return;
                EditorGUILayout.LabelField("New downloads use exact versions and SHA-256 hashes approved at export. Compatible installed versions stay in place. Signing runs locally and never reaches the internet.", EditorStyles.wordWrappedLabel);
                var user = SigningAccount.Current();
                var bound = !string.IsNullOrEmpty(config.signingAccount);
                DrawDiscordRegistration(config, bound && user?.Id != config.signingAccount);
                if (user != null)
                {
                    EditorGUILayout.LabelField("Active VRChat Account", user.Name);
                    if (user.Id == config.signingAccount)
                        EditorGUILayout.HelpBox("You will be signing this package with the VRChat account “" + user.Name + "”. The login session will be verified at export.", MessageType.Info);
                    else using (new EditorGUI.DisabledScope(verifying))
                        if (GUILayout.Button(verifying ? "Checking SDK session…" : "Verify and use " + user.Name + " as creator")) BindAccount(config, user);
                }
                else EditorGUILayout.LabelField("Sign in through the VRChat SDK to include your account's username to provide alongside the signing key.", EditorStyles.wordWrappedLabel);
                if (bound && user?.Id != config.signingAccount)
                    EditorGUILayout.HelpBox("Your VRChat account session is no longer valid! Package exporting is blocked until you are logged into a valid session through the VRChat SDK, or choose device-only signing to sign a package without your VRChat account name.", MessageType.Error);
                if (bound && GUILayout.Button("Sign Without a VRChat Account"))
                    Change(() => { config.signingAccount = ""; verificationError = null; }, false);
                if (!string.IsNullOrWhiteSpace(verificationError)) EditorGUILayout.HelpBox(verificationError, MessageType.Error);
                EditorGUILayout.HelpBox("If enabled, your VRChat display name appears in the package. VRChat does not certify the signing key.", MessageType.Info);
            }
        }
    }
}
