# Rycia

[Browse Rycia’s VPM repository](https://vpm.rycia-soulblight.net/) to install Unity editor tools, read the guides or download a specific version.

**Repository URL**

[https://vpm.rycia-soulblight.net/index.json](https://vpm.rycia-soulblight.net/index.json)

Add this URL once in ALCOM or VRChat Creator Companion. Manage a project, enable the **Rycia** source and select the package you want to install.

## Common dependencies

Enable the sources in the matching guide before installing a bundle. VPM downloads the tools from their authors.

- [Rycia's Common Avatar Dependencies](Packages/com.rycia.avatardependencies/Documentation~/Setup.md)
- [Rycia's Common World Dependencies](Packages/com.rycia.worlddependencies/Documentation~/Setup.md)

## Rycia's Minitools

A collection of useful tools too small to warrant their own package.

Install **Rycia's Minitools** (`com.rycia.minitools`) in an avatar or world project using Unity 2022.3 or later. Unity automatically shows commands for the installed VRChat SDK.

| Open in Unity | What it does | SDK |
| --- | --- | --- |
| [Rycia → Materials & Textures → Shaders](Packages/com.rycia.minitools/Documentation~/Minitools.md#lock-relock-or-unlock-selected-shaders) | Lock, relock or unlock materials used by selected objects, folders and assets, including animation and VRCFury swaps. Also available by right-clicking the selection. | Either SDK with a compatible Thry shader |
| [Right-click → Rycia → Copy Full Path](Packages/com.rycia.minitools/Documentation~/Minitools.md#copy-full-path) | Copy a Hierarchy object's full path. | Avatars or Worlds |
| [Right-click → Rycia → Blendshapes](Packages/com.rycia.minitools/Documentation~/Minitools.md#copy-and-paste-blendshape-weights) | Copy and paste weights between Skinned Mesh Renderers by exact name. | Avatars or Worlds |
| [Rycia → Materials & Textures → Bulk Optimize Textures](Packages/com.rycia.minitools/Documentation~/Minitools.md#bulk-texture-optimizer) | Apply avatar texture import rules and mobile overrides. Check the selection first. An unsupported or empty selection searches the entire project. | Avatars |
| [Rycia → Objects → Copy Armature Transforms](Packages/com.rycia.minitools/Documentation~/Minitools.md#copy-armature-transforms) | Copy position, rotation or scale between matching bones. | Avatars or Worlds |
| [Rycia → Objects → Copy Blendshape Values](Packages/com.rycia.minitools/Documentation~/Minitools.md#copy-blendshape-values) | Transfer matching weights from one mesh to multiple targets. | Avatars or Worlds |

[Installation, examples and precautions](Packages/com.rycia.minitools/Documentation~/Minitools.md)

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

[Release downloads](https://vpm.rycia-soulblight.net/) · [Report an issue](https://github.com/Rycia/vpm/issues) — keep product files, purchase records and credentials private.

## Package versioning

All Rycia packages use **year.month.day.build** starting with `2026.12.13.1`. The build count starts at 1 each day (US Central time). Packages released together share a build number. Increment the last number for the next release that day. Packages that did not change keep their last release.

The site and the `ryciaBuild` field in each package manifest show the full label. [Unity](https://docs.unity3d.com/2022.3/Documentation/Manual/upm-manifestPkg.html) and [VPM](https://vcc.docs.vrchat.com/vpm/packages/#versions-and-ranges) use three numeric fields for stable versions. The installable `version` combines month and day as `month × 100 + day`. This keeps updates ordered, including multiple releases on the same day.

| Build label | Unity, VCC and ALCOM | Meaning |
| --- | --- | --- |
| `2026.12.13.1` | `2026.1213.1` | First build on December 13 |
| `2026.12.13.2` | `2026.1213.2` | Second build that day |
| `2027.1.5.1` | `2027.105.1` | First build on January 5, without leading zeroes |

Use the three-part version in dependency ranges. Earlier releases keep their original numbers and download URLs.

## Package references

[Browse the database](database/) · [Submit a database update](https://github.com/Rycia/vpm/issues/new?template=database-update-request.md) · [Contribution instructions](Packages/com.rycia.toolbox/Documentation~/Toolbox.md#contribute-hash-based-metadata)

Each file in `database/` is named after the SHA-256 of one Unity package. Only submit hashes of legally obtained files. Include public pages for the exact product. Keep package files, credentials and receipts private.

The public site lives in `site/`. Run `python scripts/Build-Site.py dist/preview` with Python 3.10+ and an unused output directory to check the listing and generate a preview. The build serves the records at `/package-links/` and generates the prefix list and legacy lookup automatically. The database ships separately from the Unity packages.

## Maintaining the listing

1. Work in the package’s folder under `Packages/`. Run the relevant checks and update both `ryciaBuild` and `version` in `package.json` according to [Package versioning](#package-versioning).
2. Run `./scripts/Build-Release.ps1 -Id com.rycia.toolbox` with PowerShell 7.2 or later. This builds a ZIP in `dist/` and updates `site/index.json` with its SHA-256 digest. Each package needs its own explicit release file rules in the script.
3. Use `-Id com.rycia.minitools` for Minitools or `-Id com.rycia.packageexporter` for Package Exporter. Commit the source, generated `site/downloads/` ZIPs and index together so Pages publishes them in a single deployment. Older Toolbox downloads remain on GitHub Releases.
4. The [Pages workflow](.github/workflows/pages.yml) validates the site and database on pull requests and publishes a clean artifact on main. Check the public listing and compare the hash of the downloaded ZIP with the listing. Retain prior releases for projects pinned to earlier versions.
