# Rycia

[Browse Rycia’s VPM repository](https://vpm.rycia-soulblight.net/) to install Unity editor tools, read the guides or download a specific version.

**Repository URL**

[https://vpm.rycia-soulblight.net/index.json](https://vpm.rycia-soulblight.net/index.json)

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

**Keep one searchable asset library across Unity projects.** Find a prefab by name or creator, compare the PC and Quest downloads, and open the setup video or license from the same product page. Your library stays on disk, so you can inspect a package before importing it into a project.

| When you want to… | Try this |
| --- | --- |
| Organize a growing downloads folder | Put versions together in `[Creator] Product name`. The Toolbox groups the files on one card and remembers your edits. |
| Update a customized prefab | Run **Check installation** to find moved files and review possible local changes before reinstalling. |
| Keep a record of a purchase | Save the store link, license details and receipts locally. Store API keys are optional and intended for creators looking up their own listings. |

Install **Rycia's Toolbox** (`com.rycia.toolbox`) from the **Rycia** source, then open **Rycia > Toolbox** in Unity. Requires Windows and Unity 2022.3 or later. Local browsing works offline without the VRChat SDK.

[Set up your first prefab](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#first-run) · [Folder examples](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#prefab-folder-layouts) · [Store links](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#store-connections) · [API keys](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#creator-api-keys) · [Privacy](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#keeping-your-data-private) · [Full guide](Packages/com.rycia.toolbox/Documentation~/Toolbox.md)

[Release downloads](https://github.com/Rycia/vpm/releases) · [Report an issue](https://github.com/Rycia/vpm/issues) — keep product files, purchase records and credentials private.

## Package references

[Browse the database](database/) · [Submit a database update](https://github.com/Rycia/vpm/issues/new?template=database-update-request.md) · [Contribution instructions](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#contribute-hash-based-metadata)

Each file in `database/` is named after the SHA-256 of one Unity package. Only submit hashes of legally obtained files. Include public pages for the exact product. Keep package files, credentials and receipts private.

The public site lives in `site/`. Run `python scripts/Build-Site.py dist/preview` with Python 3.10+ and an unused output directory to check the listing and generate a preview. The build serves the records at `/package-links/` and generates the prefix list and legacy lookup automatically. The database ships separately from the Unity packages.

## Maintaining the listing

1. Work in the package’s folder under `Packages/`. Run the [validation checks](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#automated-checks) and increment the version in `package.json`.
2. Run `./scripts/Build-Release.ps1 -Id com.rycia.toolbox` with PowerShell 7.2 or later. This builds a ZIP in `dist/` and updates `site/index.json` with its SHA-256 digest. Each package needs its own explicit release file rules in the script.
3. For Toolbox, create a GitHub release tagged `<package-id>-<version>` and upload the matching ZIP unchanged before publishing the index. For Package Exporter, run the same script with `-Id com.rycia.packageexporter`. Commit the source, generated `site/downloads/` ZIP and index together so Pages publishes them in a single deployment.
4. The [Pages workflow](.github/workflows/pages.yml) validates the site and database on pull requests and publishes a clean artifact on main. Check the public listing and compare the hash of the downloaded ZIP with the listing. Retain prior releases for projects pinned to earlier versions.
