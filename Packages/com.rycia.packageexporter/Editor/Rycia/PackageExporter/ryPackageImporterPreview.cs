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
    private enum Step { Optional, Manual, Shader, Review, Packages, ProManager, ProDownload,
        ProReady, Files, Cleanup, Reminder, Done, Paused }
    private Step step;
    private string[][] rows;
    private int filePage;
    private string[] files;
    private bool removing;
    private string edition;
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
            window.fitted = true; // Keep room for the longer review and file list after short opening prompts.
            window.ShowUtility();
        }
        catch { DestroyImmediate(window); throw; }
    }

    private void Initialize(JObject recipe, PackageConfiguration config)
    {
        Recipe = recipe;
        choices = recipe["extras"].Values<string>().ToDictionary(x => x, x => true);

        manual = recipe["manual"].Where(m => (string)m["id"] != "com.vrchat.base").Select(m => ((bool?)m["optional"] == true ? "Optional: " : "") +
            (m["name"] + " " + m["version"] + " " + m["source"]).Trim()).ToArray();
        files = ((JObject)recipe["assets"]).Properties().Select(p => (string)p.Value)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        RestartPreview();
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
        var selected = Recipe["roots"].Values<string>()
            .Concat(Recipe["indirect"].Values<string>()).Concat(Recipe["verifyOnly"].Values<string>())
            .Concat(choices.Where(p => p.Value).Select(p => p.Key));
        var pending = new Queue<string>(selected.Where(id => edition != Pro || id != "com.poiyomi.thryeditor"));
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
        // A fresh VCC project already has the base SDK. Still walk its requirements.
        seen.Remove("com.vrchat.base");
        // A selected extra can bring in a shader through its manifest alone.
        if (edition == null) edition = seen.Contains(Pro) ? Pro : seen.Contains(Toon) ? Toon : null;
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

    private void RestartPreview()
    {
        foreach (var id in choices.Keys.ToArray()) choices[id] = true;
        previewReview = true;
        removing = false;
        filePage = 0;
        edition = null;
        if (choices.Count > 0)
        {
            ShowStep(Step.Optional, OptionalPrompt, "Review installation", "Cancel");
            question.choices = choices;
        }
        else AfterOptional();
    }

    private void ShowStep(Step next, string message, params string[] buttons)
    {
        step = next;
        scroll = Vector2.zero;
        question = new Question { message = message, buttons = buttons };
        Repaint();
    }

    private void AfterOptional()
    {
        if (manual.Length == 0) { ChooseEdition(); return; }
        ShowStep(Step.Manual, "Install these separately before continuing.\n\n" + string.Join("\n", manual) +
            "\n\n" + Restart, "Continue with manual items", "Later");
    }

    private void ChooseEdition(bool quickReview = false)
    {
        var roots = Recipe["roots"].Values<string>().Concat(Recipe["indirect"].Values<string>())
            .Concat(choices.Where(p => p.Value).Select(p => p.Key)).ToArray();
        var original = roots.Contains(Pro) ? Pro : roots.Contains(Toon) ? Toon : null;
        edition = original;
        if (original == null) { ReviewPreview(); return; }
        if ((bool)Recipe["proOnly"]) { edition = Pro; ReviewPreview(); return; }
        if (quickReview) { ReviewPreview(); return; }
        ShowStep(Step.Shader, ShaderPrompt((original == Pro ? "Pro " : "Toon ") + Pins[original]["version"]),
            "Poiyomi Toon", "Cancel", "Poiyomi Pro");
    }

    private void ReviewPreview()
    {
        rows = PreviewRows();
        var notes = manual.Length > 0 ? "\n\nManual installation\n" + string.Join("\n", manual) : "";
        ShowStep(Step.Review, (rows.Length == 0 ? "No packages will be installed. Import the content now?" :
            InstallPrompt) + notes, rows.Length == 0 ? new[] { "Import Content", "Later" } : InstallButtons());
        question.rows = rows;
    }

    private void ImportPreview()
    {
        if (!previewReview) { FinishPreview(); return; }
        ShowStep(Step.Files, "Unity would open Import Unity Package here. These are the destination paths for this package.",
            "Import", "Cancel");
    }

    private void DrawPreviewFiles(float width)
    {
        const int count = 20;
        Section("Package contents (" + files.Length + ")", width);
        if (files.Length > count)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(filePage == 0))
                    if (GUILayout.Button("Previous")) { filePage--; GUIUtility.ExitGUI(); }
                GUILayout.Label((filePage + 1) + " / " + ((files.Length + count - 1) / count), EditorStyles.centeredGreyMiniLabel);
                using (new EditorGUI.DisabledScope((filePage + 1) * count >= files.Length))
                    if (GUILayout.Button("Next")) { filePage++; GUIUtility.ExitGUI(); }
            }
        }
        foreach (var path in files.Skip(filePage * count).Take(count)) Label(Wrap(path), detail, width);
    }

    private void FinishPreview()
    {
        string summary = manual.Length == 0 ? "All dependencies for " + Title + " have been installed." :
            "Imported " + Title + ". Review these manual dependencies before use.\n" + string.Join("\n", manual);
        if (rows.Length > 0) summary += "\n\nVerified packages (simulated)\n" +
            string.Join("\n", rows.Select(r => r[0].Split('\n')[0] + "  " + r[1].Split('\n')[0]));
        ShowStep(Step.Cleanup, summary + CleanupPrompt, "Remove Setup", "Keep Setup");
    }

    private void Done(bool openManager)
    {
        ShowStep(Step.Done, "Preview complete. No changes were made to your project.\n\n" +
            (removing ? "The importer would remove the setup files." : "The setup files would stay in the project.") +
            (openManager ? "\nThe Material Lock Manager would open for " + (edition == Pro ? "Poiyomi Pro." : "Poiyomi Toon.") : ""),
            "Start over", "Close");
    }

    private void ShowProManager()
    {
        ShowStep(Step.ProManager, "Waiting for Poiyomi Pro. Sign in with an active subscription and install Pro in Poi > Package Manager. Leave this window open while it downloads.",
            (bool)Recipe["proOnly"] ? new[] { "Open Poiyomi Package Manager", "Finish later" } :
            new[] { "Open Poiyomi Package Manager", "Switch to Poiyomi Toon", "Finish later" });
    }

    private void PreviewAnswer(int button)
    {
        var accepted = button == 0;
        switch (step)
        {
            case Step.Optional:
                if (!accepted) break;
                AfterOptional(); return;
            case Step.Manual:
                if (!accepted) break;
                ChooseEdition(); return;
            case Step.Shader:
                if (button == 1) break;
                edition = accepted ? Toon : Pro;
                ReviewPreview(); return;
            case Step.Review:
                if (!accepted) break;
                if (rows.Length == 0) { ImportPreview(); return; }
                ShowStep(Step.Packages, "The importer would download and verify the selected packages, then wait for Unity to finish resolving them.",
                    "Simulate successful installation", "Cancel"); return;
            case Step.Packages:
                if (!accepted) break;
                if (edition != Pro) { ImportPreview(); return; }
                ShowProManager(); return;
            case Step.ProManager:
                if (button == 1 && !(bool)Recipe["proOnly"]) { edition = Toon; ReviewPreview(); return; }
                if (!accepted) break;
                ShowStep(Step.ProDownload, "Poiyomi\u2019s official window would open here. The importer waits for sign-in, download and shader verification. This simulation needs no account.",
                    "Simulate Pro download", "Back"); return;
            case Step.ProDownload:
                if (!accepted) { ShowProManager(); return; }
                ShowStep(Step.ProReady, "Poiyomi Pro shaders are installed and imported.",
                    "Poiyomi Pro verified - continue", "Finish later"); return;
            case Step.ProReady:
                if (!accepted) break;
                ImportPreview(); return;
            case Step.Files:
                if (!accepted) break;
                FinishPreview(); return;
            case Step.Cleanup:
                removing = accepted;
                if (edition == null) { Done(false); return; }
                ShowStep(Step.Reminder, LockReminder, "Open Material Lock Manager", "Later"); return;
            case Step.Reminder:
                Done(accepted); return;
            case Step.Done:
            case Step.Paused:
                if (accepted) RestartPreview(); else Close();
                return;
        }
        ShowStep(Step.Paused, "Preview stopped. No changes were made.\n\n" + Restart, "Start over", "Close");
    }

    private float PreviewHeader(float width)
    {
        const string note = "Preview only \u2022 Fresh VCC project with the base SDK. Local versions shown. Nothing will be installed.";
        float h = Height(gridText, note, width);
        GUI.Label(new Rect(Margin, 6, width, h), note, gridText);
        float cell = (width - Gap) / 2;
        if (GUI.Button(new Rect(Margin, h + 10, cell, 24), "Restart preview"))
        {
            RestartPreview();
            GUIUtility.ExitGUI();
        }
        if (GUI.Button(new Rect(Margin + cell + Gap, h + 10, cell, 24), "Jump to review"))
        {
            if (step == Step.Optional || step == Step.Manual || step == Step.Shader || step == Step.Paused)
                ChooseEdition(true);
            else ReviewPreview();
            GUIUtility.ExitGUI();
        }
        return h + 42;
    }
}
