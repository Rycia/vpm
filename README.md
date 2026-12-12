# Rycia

One shared VPM repository for Rycia’s public Unity editor packages.

**Repository URL**

[https://rycia.github.io/vpm/index.json](https://rycia.github.io/vpm/index.json)

Add this URL once in ALCOM or VRChat Creator Companion. Manage a project, enable the **Rycia** source and select the package you want to install.

## Rycia's Package Exporter

**A persistent, rule-based exporter for Unity creators who ship updates.** Set up each product once, then reopen the same configuration for the next release. New assets in an included folder are picked up automatically. Your exclusions and exceptions stay in place.

For example, include your avatar folder, exclude `_SOURCE` and `.spp` files, then add a final exception for the license. When you add an outfit, you can review the new files without rebuilding the selection by hand.

| Before you ship | How the exporter helps |
| --- | --- |
| Catch missing or unwanted dependencies | Trace a texture or clip back to the material, controller or prefab using it. Review conflicts when a rule excludes a required file. |
| Avoid shipping locked paid shaders | Recognized shader caches are excluded by default. Review flagged materials and unlock supported ones before sharing. [Poiyomi Pro's terms](https://www.poiyomi.com/10.0/terms-of-service) prohibit distributing avatar bases with locked Pro materials. |
| Keep releases distinct | Use `ExampleAvatar <version>` for numbered filenames. Keep the saved rules in Git with your project to track changes between releases. |
| Help customers install the package | Optionally generate a dependency guide with versions and sources, plus a repository list for ALCOM. |

Requires Unity 2022.3 or later. No VRChat SDK installation is required. If you previously installed a bundled copy, update or remove that copy first to avoid duplicate editor assemblies. Your project settings stay in place.

Open **Rycia > Package Exporter** in Unity. [Make your first export](Packages/com.rycia.packageexporter/Documentation~/Package%20Exporter.md#your-first-export) · [Compare workflows](Packages/com.rycia.packageexporter/Documentation~/Package%20Exporter.md#when-to-use-it) · [Check locked shaders](Packages/com.rycia.packageexporter/Documentation~/Package%20Exporter.md#check-for-locked-shaders) · [Version your releases](Packages/com.rycia.packageexporter/Documentation~/Package%20Exporter.md#version-your-releases)

## Rycia's Toolbox

Browse local Unity packages, track purchases and dependencies, preview media, and compare package contents with your project before importing. After installation, open **Rycia > Toolbox** and add a library folder in settings. Empty product folders stay hidden until they contain files.

Requires Windows and Unity 2022.3 or later. Unity Package Manager resolves Newtonsoft JSON and the built-in engine modules declared in the package. The VRChat SDK is optional.

[User guide and data storage](Packages/com.rycia.toolbox/Documentation~/Toolbox.md) · [Release downloads](https://github.com/Rycia/vpm/releases) · [Report an issue](https://github.com/Rycia/vpm/issues)

Keep product files, sidecars, purchase records and credentials private when submitting issues.

## Maintaining the listing

1. Work in the package’s folder under `Packages/`. Run the [validation checks](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#automated-checks) and increment the version in `package.json`.
2. Run `./scripts/Build-Release.ps1 -Id com.rycia.toolbox` with PowerShell 7.2 or later. This builds a ZIP in `dist/` and updates `docs/index.json` with its SHA-256 digest. Each package needs its own explicit release file rules in the script.
3. For Toolbox, create a GitHub release tagged `<package-id>-<version>` and upload the matching ZIP unchanged before publishing the index. For Package Exporter, run the same script with `-Id com.rycia.packageexporter`. Commit the source, generated `docs/downloads/` ZIP and index together so Pages publishes them in a single deployment.
4. GitHub Pages serves `docs/`. Check the public listing and compare the hash of the downloaded ZIP with the listing. Retain prior releases for projects pinned to earlier versions.
