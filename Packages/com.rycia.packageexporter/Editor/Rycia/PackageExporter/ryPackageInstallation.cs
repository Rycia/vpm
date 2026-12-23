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

        internal sealed class DiscordIdentity
        {
            internal string username, message;
            internal bool busy, revoked, suspended;
            internal double refreshAt, creatorUntil;
            internal bool HasBadge(double now) => username != null && now < creatorUntil;

            internal void ReadRecord(string json, string fingerprint, double started)
            {
                var record = Newtonsoft.Json.Linq.JObject.Parse(json);
                if ((string)record["fingerprint"] != fingerprint) throw new InvalidDataException();
                switch ((string)record["status"])
                {
                    case "unregistered": message = "Discord not linked"; return;
                    case "revoked":
                        revoked = true;
                        suspended = (bool?)record["suspended"] == true;
                        message = suspended ? "Signing key suspended" : "Signing key revoked";
                        return;
                    case "linked":
                        var name = (string)record["username"];
                        var seconds = (int)record["creatorSeconds"];
                        if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || name.Any(char.IsControl) ||
                            seconds < 0 || seconds > 86400) throw new InvalidDataException();
                        username = name;
                        creatorUntil = started + seconds;
                        return;
                    default: throw new InvalidDataException();
                }
            }
        }

        [NonSerialized] private readonly System.Collections.Generic.Dictionary<string, DiscordIdentity> discordProfiles =
            new System.Collections.Generic.Dictionary<string, DiscordIdentity>();
        private const string DiscordRegistry = "https://rycia-creators.ryciasoulblight.workers.dev";
        [NonSerialized] private double discordRepaintAt = double.PositiveInfinity;

        private void OnInspectorUpdate()
        {
            if (!visible || EditorApplication.timeSinceStartup < discordRepaintAt) return;
            discordRepaintAt = double.PositiveInfinity;
            Repaint();
        }

        private async void CheckDiscord(string account, DiscordIdentity status)
        {
            if (status.busy) return;
            var started = EditorApplication.timeSinceStartup;
            status.busy = true;
            status.refreshAt = started + 300;
            status.username = status.message = null;
            status.suspended = status.revoked = false;
            try
            {
                string fingerprint;
                try { fingerprint = PackageSigning.Fingerprint(account); }
                catch (Exception) { status.message = "Cannot read signing key"; return; }
                if (fingerprint == null) { status.message = "No signing key yet"; return; }
                using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
                    { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 8192 })
                {
                    var json = await client.GetStringAsync(DiscordRegistry + "/api/keys/" + fingerprint);
                    status.ReadRecord(json, fingerprint, started);
                }
            }
            catch (Exception)
            {
                status.message = "Discord lookup unavailable";
                status.refreshAt = started + 60;
            }
            finally
            {
                status.busy = false;
                if (this != null) Repaint();
            }
        }

        private DiscordIdentity DrawDiscordIdentity(string account)
        {
            account = account ?? "";
            if (!discordProfiles.TryGetValue(account, out var status))
                discordProfiles.Add(account, status = new DiscordIdentity());
            var now = EditorApplication.timeSinceStartup;
            if (Event.current.type == EventType.Layout && now >= status.refreshAt)
                CheckDiscord(account, status);
            if (!status.busy && status.refreshAt > now)
                discordRepaintAt = Math.Min(discordRepaintAt, status.refreshAt);
            if (status.HasBadge(now)) discordRepaintAt = Math.Min(discordRepaintAt, status.creatorUntil);
            using (new GUILayoutGroupScope(!Compact))
            {
                var text = status.busy ? "Checking Discord…" : status.username != null ? "Discord  @" + status.username : status.message;
                GUILayout.Label(new GUIContent(text, text + "\nOnly the selected key's public fingerprint is sent to the registry."),
                    EditorStyles.boldLabel, GUILayout.MinWidth(50), GUILayout.ExpandWidth(true));
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (status.HasBadge(now))
                    {
                        var badge = GUILayoutUtility.GetRect(116, 18, GUILayout.ExpandWidth(false));
                        EditorGUI.DrawRect(badge, new Color(.25f, .84f, .91f));
                        GUI.Label(badge, new GUIContent("Verified Creator", "Creator role confirmed by House of the Wolf within the last 24 hours."),
                            new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.black } });
                    }
                    using (new EditorGUI.DisabledScope(status.busy))
                        if (GUILayout.Button(new GUIContent("Refresh", "Check this signing key's public fingerprint again."), GUILayout.Width(62)))
                            CheckDiscord(account, status);
                    if (status.username != null && GUILayout.Button("My keys", GUILayout.Width(68)))
                        Application.OpenURL(DiscordRegistry + "/account");
                }
            }
            if (status.revoked)
                EditorGUILayout.HelpBox(status.suspended
                    ? "This key is temporarily suspended. Refresh after the suspension ends to use Rycia Signed again."
                    : "This key was revoked. Rycia Signed exports and installations are blocked.", MessageType.Error);
            if (status.username != null && !status.HasBadge(now))
                EditorGUILayout.LabelField("Registered key. Open My keys to refresh your Creator badge.", EditorStyles.wordWrappedMiniLabel);
            return status;
        }

        private void DrawDiscordRegistration(PackageConfiguration config, bool wrongAccount)
        {
            GUILayout.Space(5);
            var identity = DrawDiscordIdentity(config.signingAccount);
            var open = discordPackage == config.id;
            if (identity.username != null)
            {
                if (open) discordPackage = null;
                return;
            }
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
                if (GUILayout.Button("Get my signing key from Rycia’s site")) Application.OpenURL("https://vpm.rycia-soulblight.net/creators/");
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
                            // A signed proof alone does not establish a link. Check again on return from Discord.
                            discordProfiles[config.signingAccount ?? ""] = new DiscordIdentity();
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

        private static readonly GUIContent[] SigningMethods = { new GUIContent("Rycia Signed"), new GUIContent("Self Signed") };

        private void DrawInstallation(PackageConfiguration config, Display display)
        {
            bool embed, both;
            using (new GUILayoutGroupScope(!Compact))
            {
                embed = EditorGUILayout.ToggleLeft(new GUIContent("Embed Hands-Off Installation",
                "Puts the unity package content inside a \"*.packed\" file, inside another package. When imported, the user will be guided through dependency installation. This removes room for error on the end-user's side, but obfuscates the package's contents in the \".packed\" content file. Has potential security benefits when signing is enabled."),
                    config.embedInstaller, EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(!embed))
                    both = EditorGUILayout.ToggleLeft(new GUIContent("Also Export Standard Package",
                        "Enable hands-off installation to save both formats at the same version. Only the importer can be signed."),
                        embed && config.alsoExportStandard);
            }
            if (embed != config.embedInstaller || both != config.alsoExportStandard)
                Change(() => { config.embedInstaller = embed; config.alsoExportStandard = both; if (display != null) display.report = null; }, false);
            if (both && !string.IsNullOrEmpty(display?.preview?.filename))
                EditorGUILayout.LabelField("Standard: " + display.preview.filename + "\nImporter: " +
                    PackageFilename.ImporterName(display.preview.filename), EditorStyles.wordWrappedLabel);
            using (new EditorGUI.DisabledScope(dirty || namesDirty || display?.evaluation == null || display.stale))
            {
                if (GUILayout.Button(new GUIContent("Preview Importer",
                    "Walk through installation in a simulated fresh VCC project, including Poiyomi when selected. No export, installation or signing. Rycia Signed checks the public fingerprint online."), GUILayout.Height(26)))
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(display.preview?.error)) throw new InvalidDataException(display.preview.error);
                        ryPackageImporterPreview.Open(config, display.evaluation, both ? PackageFilename.ImporterName(display.preview.filename) : display.preview.filename);
                    }
                    catch (Exception error) { EditorUtility.DisplayDialog("Cannot preview importer", error.Message, "Close"); }
                }
            }
            if (!embed)
            {
                EditorGUILayout.LabelField("Standard Unity package. Enable this advanced option to include a guided dependency installer for VRChat SDK projects.", EditorStyles.wordWrappedLabel);
                return;
            }
            EditorGUILayout.LabelField("Choose packages and VPM listings in Dependencies. Requires the VRChat SDK.", EditorStyles.wordWrappedLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Signing   •   Recommended", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Signing protects the content and installation plan. Your private key stays on this device.", EditorStyles.wordWrappedMiniLabel);
                if (!config.signInstaller)
                    EditorGUILayout.HelpBox("Recipients can still import after an unsigned package warning.", MessageType.Warning);
                if (Application.platform != RuntimePlatform.WindowsEditor || !CosignTool.Available || CosignTool.Busy)
                {
                    if (config.signInstaller && GUILayout.Button("Disable Signing for this Package"))
                        Change(() => config.signInstaller = false, false);
                    if (Application.platform != RuntimePlatform.WindowsEditor)
                        EditorGUILayout.HelpBox("Creating signatures currently requires the Windows x64 editor.", MessageType.Warning);
                    else using (new EditorGUI.DisabledScope(CosignTool.Busy))
                    {
                        if (GUILayout.Button(CosignTool.Busy ? "Installing SigstoreCosign…" : (Compact ? "Install Sigstore Cosign…" : "Install Sigstore Cosign with Unity Package Manager")))
                            CosignTool.Install();
                        if (CosignTool.Busy) Repaint();
                    }
                    if (GUILayout.Button("View the official \"Cosign\" release")) Application.OpenURL(CosignTool.Release);
                    if (CosignTool.Error != null) EditorGUILayout.HelpBox(CosignTool.Error, MessageType.Error);
                    return;
                }
                GUILayout.Space(4);
                var sign = EditorGUILayout.ToggleLeft("Sign Content & Installation Plan", config.signInstaller, EditorStyles.boldLabel);
                if (sign != config.signInstaller) Change(() => config.signInstaller = sign, false);
                if (!sign) return;
                EditorGUILayout.LabelField("Cosign " + CosignTool.Version + "   •   Windows device key", EditorStyles.miniLabel);
                var method = EditorGUILayout.Popup(new GUIContent("Signing method",
                    "Rycia Signed checks a registered key online. Self Signed uses a separate local key without identity verification or revocation checks."),
                    config.selfSigned ? 1 : 0, SigningMethods);
                if ((method == 1) != config.selfSigned) Change(() => config.selfSigned = method == 1, false);
                if (config.selfSigned)
                    EditorGUILayout.HelpBox("This local key has no registry verification or revocation checks. Recipients see a warning.", MessageType.Warning);
                else
                    EditorGUILayout.LabelField("Register with Discord. Export and import check your key online. The Creator role is optional.", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("New downloads must match signed versions and SHA-256 hashes. Compatible installed versions stay in place.", EditorStyles.wordWrappedMiniLabel);
                var user = SigningAccount.Current();
                var bound = !string.IsNullOrEmpty(config.signingAccount);
                if (!config.selfSigned) DrawDiscordRegistration(config, bound && user?.Id != config.signingAccount);
                SectionBreak();
                GUILayout.Label("VRChat identity   •   Optional", EditorStyles.boldLabel);
                if (user != null)
                {
                    EditorGUILayout.LabelField("Active account", user.Name);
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
                EditorGUILayout.LabelField("Choosing an account includes your display name. VRChat does not certify the key.", EditorStyles.wordWrappedMiniLabel);
            }
        }
    }
}
