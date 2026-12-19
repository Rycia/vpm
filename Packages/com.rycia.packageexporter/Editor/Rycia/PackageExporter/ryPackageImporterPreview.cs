using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Rycia.PackageExporter;
using UnityEditor;
using UnityEngine;

// Instance-local snapshots only. No importer startup hooks, downloads or package operations.
internal sealed partial class ryPackageImporterPreview
{
    private const string Pro = "com.poiyomi.pro", Toon = "com.poiyomi.toon";
    private JObject Recipe;
    private JObject Pins => (JObject)Recipe["pins"];
    private string Title => (string)Recipe["file"];
    private string PackedFile => Path.GetFileNameWithoutExtension(Title) + ".packed";
    private string Restart => "Go to the top bar, under \"Rycia > Package Importer > Run " +
        Path.GetFileNameWithoutExtension(Title) + "\" to run this wizard again.";
    private string SignatureStatus, KeyFingerprint;
    private bool Signed, RegistrySigned, previewReview = true;
    private MessageType TrustLevel = MessageType.Warning;
    private Dictionary<string, bool> choices;
    private readonly List<string> pages = new List<string> { "Review" };
    private int page;
    private string original, edition;
    private string[] manual;

    internal static void Open(PackageConfiguration config, Evaluation evaluation, string filename)
    {
        var report = new DependencyReport(config, evaluation, filename);
        var recipe = CommissionSetup.Recipe(report);
        var assets = new JObject();
        foreach (var path in evaluation.ExportPaths.Concat(evaluation.layout.empty))
            assets[path] = evaluation.layout.Output(path);
        recipe["assets"] = assets;
        var window = CreateInstance<ryPackageImporterPreview>();
        try
        {
            window.Initialize(recipe, config);
            window.titleContent = new GUIContent("Preview • Rycia's Package Importer");
            window.minSize = new Vector2(350, 270);
            var main = EditorGUIUtility.GetMainWindowPosition();
            var size = new Vector2(Mathf.Clamp(main.width - 40, 350, 820), Mathf.Clamp(main.height - 70, 270, 620));
            window.position = new Rect(main.center - size / 2, size);
            window.ShowUtility();
        }
        catch { DestroyImmediate(window); throw; }
    }

    private void Initialize(JObject recipe, PackageConfiguration config)
    {
        Recipe = recipe;
        choices = recipe["extras"].Values<string>().ToDictionary(x => x, x => true);
        if (choices.Count > 0) pages.Add("Optional");
        manual = recipe["manual"].Select(m => ((bool?)m["optional"] == true ? "Optional: " : "") +
            (m["name"] + " " + m["version"] + " " + m["source"]).Trim()).ToArray();
        if (manual.Length > 0) pages.Add("Manual");
        original = Pins[Pro] != null ? Pro : Pins[Toon] != null ? Toon : null;
        edition = original;
        if (original != null && !(bool)recipe["proOnly"]) pages.Add("Poiyomi");
        SelectPage(0);
        Signed = config.signInstaller;
        RegistrySigned = Signed && !config.selfSigned;
        SignatureStatus = Signed ? (RegistrySigned ? "Looking up the registered creator…" :
            "Self Signed - the creator's identity and revocation status are not verified by Rycia.") :
            "Unsigned package. Only install this package if you trust the creator.";
        if (Signed) LoadIdentity(config.signingAccount);
    }

    private async void LoadIdentity(string account)
    {
        try
        {
            KeyFingerprint = PackageSigning.Fingerprint(RegistrySigned ? account : "self:" + account);
            if (KeyFingerprint == null)
            {
                SignatureStatus = RegistrySigned ? "No key registered on this device. Use Link Discord before exporting." :
                    "Self Signed - a local key will be created at export.";
                return;
            }
            if (!RegistrySigned) return;
            var identity = await RyciaPackageSigningPolicy.CheckRegistration(KeyFingerprint);
            if (!this) return;
            SignatureStatus = identity + "\nRegistered key " + KeyFingerprint.Substring(0, 16) + ". This preview is not signed.";
            TrustLevel = MessageType.Info;
        }
        catch (Exception error)
        {
            if (!this) return;
            SignatureStatus = error.Message;
            TrustLevel = MessageType.Error;
        }
        finally
        {
            if (this)
            {
                var current = SigningAccount.Current();
                if (!string.IsNullOrEmpty(account))
                    SignatureStatus += current?.Id == account ? "\nVRChat display name: " + current.Name :
                        "\nThe selected VRChat account must sign in before export.";
                Repaint();
            }
        }
    }

    // Follow the same local manifest edges as the recipe, including dependencies
    // shared by checked and unchecked extras. Never query remote package catalogs.
    private string[][] PreviewRows()
    {
        var omitted = new HashSet<string>(Recipe["omitted"].Values<string>());
        var pending = new Queue<string>(Recipe["roots"].Values<string>()
            .Concat(Recipe["indirect"].Values<string>()).Concat(Recipe["verifyOnly"].Values<string>())
            .Concat(choices.Where(p => p.Value).Select(p => p.Key)));
        var parents = new Dictionary<string, HashSet<string>>();
        var seen = new HashSet<string>();
        while (pending.Count > 0)
        {
            var id = pending.Dequeue();
            if (omitted.Contains(id) || id == "com.vrcfury.temp") continue;
            if (id == Pro || id == Toon) id = edition ?? id;
            if (!seen.Add(id)) continue;
            if (!(Pins[id]?["requires"] is JObject deps)) continue;
            foreach (var dep in deps.Properties())
            {
                if (!parents.TryGetValue(dep.Name, out var list)) parents[dep.Name] = list = new HashSet<string>();
                list.Add(id);
                pending.Enqueue(dep.Name);
            }
        }
        return seen.Select(id =>
        {
            var pin = Pins[id];
            var name = (string)pin?["name"] ?? (id == Toon ? "Poiyomi Toon" : id == Pro ? "Poiyomi Pro" : id);
            var version = (string)pin?["version"];
            var url = (string)pin?["url"] ?? (id == Toon || id == Pro ? (string)Recipe["poiyomi"] : null);
            string via = parents.TryGetValue(id, out var list) ? "\nRequired by " + string.Join(", ", list.OrderBy(n => n)) : "";
            return new[] { name + (name == id ? "" : "\n" + id) + via,
                string.IsNullOrWhiteSpace(version) ? "At install" : version + (version.Contains("-") ? "\nPrerelease" : ""),
                url ?? "Resolve at installation" };
        }).OrderBy(row => row[0], StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void SelectPage(int index)
    {
        page = index;
        scroll = Vector2.zero;
        switch (pages[index])
        {
            case "Optional":
                question = new Question { choices = choices, message = OptionalPrompt, buttons = new[] { "Review installation", "Cancel" } };
                break;
            case "Manual":
                question = new Question { message = "Install these separately before continuing.\n\n" + string.Join("\n", manual) +
                    "\n\n" + Restart, buttons = new[] { "Continue with manual items", "Later" } };
                break;
            case "Poiyomi":
                question = new Question { message = ShaderPrompt((original == Pro ? "Pro " : "Toon ") + Pins[original]["version"]),
                    buttons = new[] { "Poiyomi Toon", "Cancel", "Poiyomi Pro" } };
                break;
            default:
                var rows = PreviewRows();
                question = new Question { rows = rows, message = (rows.Length == 0 ? "No packages will be installed. Import the content now?" : InstallPrompt)
                    + (manual.Length > 0 ? "\n\nManual installation\n" + string.Join("\n", manual) : ""),
                    buttons = rows.Length == 0 ? new[] { "Import Content", "Later" } : InstallButtons() };
                break;
        }
    }

    private void PreviewAnswer(int button)
    {
        if (pages[page] == "Poiyomi" && button != 1) edition = button == 0 ? Toon : Pro;
        SelectPage(0);
    }

    private float PreviewHeader(float width)
    {
        const string note = "Preview only. Project versions shown. Downloads depend on the recipient’s project.";
        float h = Height(gridText, note, width);
        GUI.Label(new Rect(Margin, 6, width, h), note, gridText);
        if (pages.Count == 1) return h + 14;
        int selected = GUI.Toolbar(new Rect(Margin, h + 10, width, 24), page, pages.ToArray());
        if (selected != page) { SelectPage(selected); GUIUtility.ExitGUI(); }
        return h + 42;
    }
}
