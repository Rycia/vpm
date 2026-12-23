# Rycia's Package Exporter

**Set up your export rules once. Reuse them every time you release a `.unitypackage`.**

Imagine you shipped an avatar last month. Since then you added a new outfit, edited its textures, and optimized materials for an upload. Which files belong in the next release? A saved configuration can pick up the new outfit, keep your working files out, flag locked materials and suggest the next filename. You review what changed before you ship.

[Get started](#your-first-export) · [Check dependencies](#check-what-will-ship) · [Review shaders](#check-for-locked-shaders) · [Version your releases](#version-your-releases) · [Troubleshooting](#troubleshooting)

## When to use it

| What you need | What helps |
| --- | --- |
| Send a few assets once | [Unity's built-in Export Package](https://docs.unity3d.com/2022.3/Documentation/Manual/AssetPackagesCreate.html) lets you select assets and include their dependencies. It's a good fit for a one-off handoff. |
| Manage a UPM manifest or version files | [Varneon's Unitypackage Exporter](https://github.com/Varneon/Unitypackage-Exporter) documents saved configurations and automatic updates to those files. |
| Ship the same avatar, prefab or asset collection repeatedly | Rycia's exporter saves ordered rules per project. It recalculates the file list, shows why each dependency is present, checks for generated shaders and numbers the output files. |
| Release several editions | Save separate configurations for the base product and extras. Review them individually, then export them together. |

The biggest time saver is that **the rules persist even as your files change**. Include a folder once and new files under it qualify automatically. Exclude `.spp` once and the next Substance Painter project in that scope stays out too. You can see the effect in Tree View before you write a package.

## Your first export

### Install and open

1. In ALCOM or VRChat Creator Companion, add [Rycia's repository](https://vpm.rycia-soulblight.net/) using `https://vpm.rycia-soulblight.net/index.json`. Skip this step if you already use the Rycia source.
2. Manage your Unity project and install **Rycia's Package Exporter** (`com.rycia.packageexporter`). If an older tool bundle already contains the exporter, update that bundle first to avoid duplicate assemblies.
3. Open your project in Unity 2022.3 or Unity 6. After scripts finish compiling, choose **Rycia > Package Exporter**. No VRChat SDK is required.

### Make a reusable package

This example ships an avatar and its finished textures while keeping editable source files out. Substitute your own product folder and filename.

1. Click **+** in the toolbar. Set **Package filename** to `ExampleAvatar <version>`. The header will show the actual filename, starting with `ExampleAvatar v1.unitypackage` in an empty destination.
2. Beside **Export location**, click **Browse...** and choose an existing release folder outside your Unity project. Keep using that folder so the exporter can find previous versions.
3. In **Tree View**, drag `Assets/Avatars/ExampleAvatar` from Unity's Project window into the tree. Alternatively, start with just a prefab if you only want that prefab and the files it needs.
4. Switch to **Rule View**. The folder you dropped is already there. Use **+ Add Rule** to add the exclusions below. For a rule that targets a specific file or folder, click **+ File** or **+ Folder**, then drag the asset into the new field.
5. Return to **Tree View**. Review dimmed files, conflicts and the **Material shaders** section. If recipients need to install other packages, [prepare a dependency guide](#give-recipients-installation-instructions).
6. Save your Unity changes and click **Export** beside this package. Import the result into a clean test project with the listed prerequisites installed. Check the prefab, materials, animations and any custom UI before sharing.

### Example rules in order

| Order | Choose in Rule View | Enter or drag in | Result |
| --- | --- | --- | --- |
| 1 | **Include Folders (Recursive)** | `Assets/Avatars/ExampleAvatar` | Includes the folder's contents, including future additions. Skip this step if you already dragged the folder into Tree View. |
| 2 | **Exclude Folders by Name or Pattern** | Match **Exact**, pattern `_SOURCE` | Excludes every folder with that name and everything below it. |
| 3 | **Exclude Files by Extension** | `spp` | Excludes Painter projects even if you saved one outside `_SOURCE`. |
| 4 | **Include Files** | Drag in `_SOURCE/License.txt` from your product folder | Restores just the license if you need to distribute it. |

**The last enabled rule that matches a file wins.** Put broad rules first and exceptions last. In this example, a new `Outfit/Coat.png` is included, `Outfit/Coat.spp` is excluded, and `_SOURCE/License.txt` is included. Disable rule 4 and the license goes back to being excluded. Use the rule's **⋮** menu to move it up or down.

- **Extension** accepts `spp`, `.spp` and `*.spp`. Use one extension per row.
- **Name or Pattern** matches the filename including its extension, or a folder name. For example, choose **Wildcard** and enter `Body*.psd` to match `Body.psd` and `Body Blue.psd`. Choose **Contains** for `_SOURCE` if you also want to catch `_SOURCE_OLD`.
- **Match type** also supports **Starts With**, **Ends With** and **Regex**. In a wildcard, `*` matches any number of characters and `?` matches one. Invalid or excessively slow regular expressions block export.
- **Restrict to folder** limits a pattern to one folder and its descendants. Leave it empty to match across Assets. Name matching ignores case by default. Hover over a field for syntax examples.
- **Include Files** and **Include Folders** follow Unity's asset IDs (GUIDs). Moving or renaming an asset in the Project window preserves its rule. Deleting and recreating it can change its ID, so replace any missing rule reference.

## Turn a prefab variant into a standalone prefab

1. Include your finished prefab using Tree View or an inclusion rule.
2. Choose **Rule View > + Add Rule > Force Repack**. Drop a prefab or a folder onto the rule. Folders apply recursively to prefabs already selected for export.
3. Check **Tree View**. Look for **Force Repack** on the parent and verify that its private source and unused assets are absent. An inclusion rule that selects the private files separately will still ship them. Narrow the rule or exclude those files.

For example, if PC is a variant of your private master and Mobile is a variant of PC, include PC and Mobile and target PC. The exported PC becomes standalone, while Mobile remains a variant of PC. Targeting their shared folder also preserves this relationship when both are independently included. A mobile prefab exported on its own can be repacked separately.

Force Repack unpacks a temporary instance in a preview scene. Both Force Repack and Remove EditorOnly stage their edited copies under `Library/RyciaPackageExporter/Prefabs` during export. They clean up those files afterward without adding temporary assets to the Project window. It keeps the original GUID and object IDs in the archive. It stops if it cannot preserve the hierarchy, component identifiers or required script data. Use Unity's **Force Text** serialization. Test your output in a clean project, including inactive objects, animation bindings and variant overrides.

## Remove EditorOnly objects

Choose **Rule View > + Add Rule > Remove EditorOnly**. Drop a prefab or a folder into the rule. Folders match included prefabs recursively. Tag a child GameObject **EditorOnly** to omit it and all its descendants, including inactive objects. A tagged root blocks export. Exclude that prefab instead.

Tree View shows **EditorOnly removed** on changed prefabs. Remove EditorOnly preserves variant and nested prefab links. Target both the parent and variant to strip both copies. Targeting only a variant keeps its parent as a dependency, including the parent’s own assets. Only **Force Repack** can flatten a prefab. Force Active runs afterward. Source prefabs and scenes stay untouched.

Dependencies used only by removed objects drop out automatically. Files selected separately by inclusion rules or referenced elsewhere still ship. Check Tree View before sharing.

## Make prefabs active by default

Choose **Rule View > + Add Rule > Force Active**. Drop individual prefabs or folders into the rule. A folder matches included prefabs in all its subfolders. Check **Tree View** for the **Force Active** label. Dropping a folder here never adds files to the export.

The rule enables the root GameObject in each exported copy. Child objects retain their own active settings. A variant stays linked to its parent unless Force Repack makes it standalone. Target the variant alone if its parent should remain inactive. The rule uses the original project paths and works with path rewrites. The source prefabs and scenes stay unchanged. Use **Force Text** serialization.

## Change where files import

Use **Rule View > + Rewrite folder** to keep your working layout private and give customers a tidy import folder.

1. Drag an existing source folder such as `Assets/~ Materials/Rycia` into **From**.
2. Enter `Assets/Rycia/Moonfang Dragon/Rycia Skin` in **To**. The destination can be new. Enter just `Assets` to place the folder's contents at the project root, preserving its subfolders.
3. Open **Tree View**. The new folder and its contents appear in blue. Hover for the original and exported paths. Double-click still finds the original file.

For example, `Rycia Body.mat` will import under `Rycia Skin`. Subfolders follow the same mapping. Rules and dependency checks run against the original files first. Each path is rewritten once, using the most specific matching source. Two files cannot share an output path. The exporter keeps GUIDs and does not move project assets. Check any scripts that load files by literal path, as those strings stay unchanged.

Empty folders are omitted unless you explicitly select that exact folder with **Include Folders**. Including a parent alone does not preserve its empty children.

## Check what will ship

**Tree View** and **Rule View** edit the same saved rules. **Dependency View** controls the instructions that go alongside the package. Changing those instructions leaves the selected assets alone.

In Tree View, select a row to read the matching rules and see what depends on it. Double-click to locate it in the Project window. Selecting a row alone doesn't change the export. Tick or untick its checkbox to change the rules. For several files, use Ctrl/Cmd or Shift, then **Add Selected** or **Remove Selected**. A mixed checkbox means only some files under that folder are included.

| What you see | What to do |
| --- | --- |
| An unexpected file, even outside your product folder | Select it. **Directly required by** identifies the file that links to it. **Other originating assets** helps trace that link back to an included prefab or other starting asset. |
| **Excluded • required dependency** | An included asset still references a file your rules exclude. Restore it if it should ship, replace the reference, or arrange for the recipient to install it separately. Exporting anyway keeps the exclusion. |
| **External dependency** under **Packages** | An included asset uses a file in an installed package. The exporter leaves that file outside the archive. Review the package in Dependency View. |
| A file is missing from the tree | Check the included folder and the last matching rule. Files outside that scope appear only if the scan finds a dependency. Add an explicit rule for files loaded dynamically. |

**Example of a missing texture.** Suppose a material uses `_SOURCE/Body.png`. Your exclusion protects the source folder, but it would also leave the material without its texture. Select the flagged PNG to see which material uses it. If it's the finished texture, tick just that file to add an exception. If you have a finished copy elsewhere, right-click the PNG and choose **Replace dependency with...**. Review the affected files before confirming. This edits the material in your project. Check that the conflict clears.

### Clean up obsolete prefab overrides

If a source model or prefab changes, old overrides can point to objects that no longer exist. **Clean Up Obsolete Overrides** appears beside the package warnings and in **Review Export Dependencies** when Unity reports a missing target and the exporter can confirm its ID is absent from the source hierarchy.

1. Save and close the prefab. Choose **Clean Up Obsolete Overrides** and select a prefab if several are listed. Starting cleanup during export cancels the current export and any remaining batch items.
2. Check the path and counts. **Back Up and Clean** edits the project prefab wherever it is used. It keeps valid overrides, including assignments whose material or other value is missing. Unavailable sources and unsupported layouts are skipped.
3. Review the refreshed warnings and export again. To restore the original, close the prefab and copy the backup over its original path, keeping the existing .meta file. The Console logs the exact backup path under `Library/RyciaPackageExporter/Backups/`. Unity Undo does not cover this operation. Deleting Library also removes these backups.

## Check for locked shaders

> [!WARNING]
> **Unlock materials before distributing an avatar base that uses Poiyomi Pro.** [Poiyomi's terms](https://www.poiyomi.com/10.0/terms-of-service) prohibit distributing avatar bases with locked Pro materials. Leaving out a generated shader does not unlock the material that references it. That material can import with a missing shader.

The exporter helps prevent accidental redistribution in two ways. It hides and excludes recognized generated shader caches by default, even when you include a parent folder. It also flags detected locked materials and asks for review before export.

1. Expand **Material shaders**. Check the locked material count, protected dependencies and any yellow cache overrides.
2. Save pending changes. Click **Unlock** and review the confirmation. This changes supported, included material files in your project, including shared materials used by other prefabs. **Lock** is for local optimization.
3. Wait for Unity to finish importing, then click **Refresh**. If materials are still locked, use the shader vendor's tools. The buttons require a compatible installed Thry optimizer and skip material variants.
4. Remove unnecessary cache overrides in Rule View. If the export dialog still flags locked shaders, choose **Review materials** and investigate before sharing. List the original shader package in the dependency guide so recipients can install it.

Recognized folders include `_OptimizedShaders` and `_LockedShaderCache`. Only a rule explicitly including the exact protected folder can override that folder's exclusion. Overrides appear in yellow. The exporter also checks for generated shaders outside known folders. Detection depends on recognizable names and optimizer support. Always check the publisher's distribution terms. **Export anyway** can bypass the review prompt.

## Give recipients installation instructions

If a prefab uses a shader or a tool from an external package, your customer needs to know where to get it. You can generate that list with each release.

1. Open **Dependency View** and enable **Save dependency guide and ALCOM repository list**. It starts off for each configuration. You can use **Guide preview** and **Copy guide** without enabling file output.
2. Review **Used packages**. This includes packages referenced by exported files and the installed dependencies of those packages, through every required level. **Indirect** means the package was found through another package's manifest. Hover over a name or expand its row to see **Required by**, which lists each immediate parent. Search for a parent to find its dependencies. Detected packages start checked and required. Untick one to omit it from the guide, or expand it to mark it **Optional**. The exporter stops following that branch unless another required package uses it. Your assets stay unchanged.
3. Check **Unused packages** for optional recommendations. These start unchecked. Both sections come from packages installed in your project's `Packages` folder with a readable `package.json`. VRCFury's generated `com.vrcfury.temp` folder is ignored. VRCFury itself remains available.
4. Use **+ Add manual dependency** for something the scan cannot see, such as FinalIK or a stub. Enter its name, author, minimum version and source. Choose **Required** or **Optional**. Supply a public HTTPS **VPM listing** for a repository, or choose **Website / store / instructions** for a product page or setup note. Keep private links and credentials out of the guide.
5. Read the preview. Detected versions come from the exporting project and are presented as minimums. Check compatibility yourself. If the materials rely on Pro features, turn off **Offer Poiyomi Toon as an alternative to Pro**. This affects both the guide and embedded setup.

For the first example release, you'll have three files together in the export folder.

| File | What the recipient does with it |
| --- | --- |
| [ExampleAvatar v1 Dependencies.txt](Examples/ExampleAvatar%20v1%20Dependencies.txt) | Read this first. Check Unity and package versions, required installs, and any prerelease instructions. The optional section appears only when it has entries. |
| [ExampleAvatar v1.alcomrepositories](Examples/ExampleAvatar%20v1.alcomrepositories) | In ALCOM, choose **Repositories > Import Repository List**, select this file and review the sources. Then install the required packages in the project. Skip an empty list. VCC users can use the links in the text guide. |
| `ExampleAvatar v1.unitypackage` | Import into Unity after installing the dependencies through their intended distribution channels. |

The repository file only adds sources. It does not install packages. Each additional VPM listing appears once. Use **Reset** on a row to restore automatic detection or **Reset overrides** for the configuration.

The guide includes a SHA-256 checksum of the finished .unitypackage, including setup when enabled. The example uses an illustrative hash. On Windows, run `Get-FileHash '.\ExampleAvatar v1.unitypackage'` in PowerShell and compare the result with the guide from the same release.

## Preview the importer

Choose **Installation > Preview Importer** for a package. You can preview with embedding off. The window uses the current filename, evaluated files, rewritten paths and selected dependencies. Follow the prompts as if the recipient had a fresh VCC project with the base SDK. Use **Restart preview** to reset choices or **Jump to review** to inspect the package list immediately. Close and reopen to pick up configuration changes.

1. Choose optional dependencies, read any manual instructions and select a Poiyomi edition when offered. Pro-only packages skip the edition choice.
2. Confirm the package list and simulate a successful installation. The Pro walkthrough simulates the official manager, download and verification. You can switch to Toon when the package allows it.
3. Review the destination file list if enabled, then choose whether to remove setup. With either Poiyomi edition, the preview shows the same shader reminder as the real importer. Opening the manager in preview only describes what would happen.

Preview changes stay in the window. It cannot export, sign, download or install packages. For Rycia Signed it sends the existing public key fingerprint to the registry to show the creator. A checksum is only available after export. The preview uses local versions and manifests. The actual download list depends on the recipient’s installed packages and the versions available at installation.

## Send one file with Rycia's Package Importer

New and duplicated packages export a standard .unitypackage by default. For guided dependency setup, enable the advanced option **Installation > Embed Hands-Off Installation** for that package. You can turn it on without saving a separate guide. Select required packages under **Dependency View**.

Enable **Also Export Standard Package** next to **Embed Hands-Off Installation** to save both formats in one export. For example, `Avatar v3.unitypackage` is the standard package and `Avatar v3 (Rycia's Package Importer).unitypackage` contains the guided installer and the same content. Share either file. Recipients should import only one. Signing applies to the importer only. If enabled, the shared dependency guide lists both SHA-256 checksums.

Bulk export copies both files. Re-exporting with both options enabled updates the pair at the same version. **Show Last Export** selects the exported packages and any generated Dependencies.txt and .alcomrepositories files together in Unity or Windows File Explorer. Missing files are skipped.

1. Check the required packages and their public HTTPS VPM listings. Checked optional VPM packages appear in the importer, selected by default. The recipient can untick extras before approving downloads. For a manual VPM entry, supply the exact **VPM package ID** from package.json. Paid products and entries without a usable listing or ID need separate installation.
2. Export and test in a clean VRChat SDK project using the recipient's Unity version. Send the single .unitypackage. It contains the generated editor script and a verified copy of the content. It does not bundle third-party packages.
3. Tell the recipient to **import both files** and choose a Poiyomi edition if prompted. Review the signing notice, names, versions and sources in the scrollable grid. Package downloads wait for **Yes, install dependencies**. For manual installation, choose **Copy Package List & Sources**, then **No, I’ll install them myself**.
4. If a request fails, use **Retry** for that package. Setup stops if a selected download or verification fails. Manual items are reported separately. To try again, go to the top bar under **Rycia > Package Importer > Run (package name)**.
5. Review the contents in Unity. **Remove setup** removes the importer and its packed copy. **Keep setup** retains the menu entry. Both choices leave installed packages and imported content in place.

On Windows, newly exported installers temporarily pause Unity's Directory Monitoring after approval to reduce the risk of a freeze during package resolution. The importer restores the previous setting after content import, cancellation or an error. If monitoring is already off, it stays off. If Unity is forcibly closed, reopen the project with the importer still present so it can resume and restore the setting. Re-export older packages to include this safeguard.

### Sign an embedded installation

Signing is recommended for shared packages. It is optional and off by default. Recipients need no keys, extra software or accounts for verification. Unsigned installers display a caution in the setup window.

1. In **Installation**, turn on embedding. On Windows x64, choose **Install Sigstore Cosign with Unity Package Manager** and confirm **Install**. The exporter checks the official Cosign 3.1.6 download against a pinned SHA-256 and registers a local tools package under RyciaTools~. The integration is provided by Rycia. Cosign is a separate [Sigstore release](https://github.com/sigstore/cosign/releases/tag/v3.1.6). Keep its binary out of version control.
2. Enable **Sign content and install plan**. Choose a signing method. **Rycia Signed** is the default for new and existing signing configurations. Register your key through Discord before exporting, following the steps below. **Self Signed** creates a separate local key and shows recipients a warning. It skips the registry and has no registry revocation protection.

   The exporter creates your RSA key locally during registration or the first self-signed export. It stores the encrypted key outside the project under the Windows user's local application data in Rycia/PackageExporter/Keys. Windows protects the passphrase for that profile. Keep these files private. A different machine or Windows profile uses a different key.
3. Optionally sign into the VRChat SDK, including through Easy Login. Choose **Verify and use** next to the active display name. The exporter records the selected account ID in this project's settings and checks the active SDK session again at export. If you switch accounts, reselect the desired account or use device-only signing. Recipients see the display name. VRChat does not certify the key or the creator's identity. No login credentials are exported.
4. Export while connected. Review your chosen listings first. The exporter records exact download URLs, versions and SHA-256 hashes for required direct and indirect downloads. When a publisher omits a hash, the exporter downloads the ZIP to calculate it. Cosign signs the plan and the packed content hash locally without posting them to a public transparency log.

Signed setups keep compatible installed versions. New downloads must match the signed plan. An unexpected additional download, failed signature or mismatched hash blocks installation. Ask the creator for an updated export if a pinned version is unavailable. Existing project packages and later updates through other tools are outside this check.

**Always get the original .unitypackage from the creator.** The embedded checks start after Unity loads the importer. Someone replacing the entire package could replace the importer and key too. The displayed fingerprint identifies the included key. It cannot independently authenticate the creator or guarantee safe code.

### Link a signing key to Discord

1. In **Installation**, enable embedded installation and signing. Select **Rycia Signed** and the signing profile you will use when exporting.
2. Open [Creator signing](https://vpm.rycia-soulblight.net/creators/), select **Get my signing key**, and sign in with Discord. Copy the one-time code within 15 minutes.
3. In **Link Discord**, paste the code and choose **Copy signed proof**. Return to **My keys**, paste the proof and confirm publication. Your private key stays on your device.

Return to **Installation** to see your linked Discord username. The exporter checks the public fingerprint of the selected signing key when the signing panel opens. Choose **Refresh** to check again. Windows device keys and VRChat signing profiles have separate registrations. Rycia Signed checks the public key fingerprint online at export and during installation. If the registry is unavailable, retry when connected. The creator signs locally. Rycia operates the registry and does not personally sign the package.

Anyone with the full fingerprint can look up your Discord username and ID. Anyone with Discord can register. Only the Creator role in House of the Wolf adds a **Verified Creator** badge. The badge expires 24 hours after the role check. Your username stays linked. Sign in again through **My keys** to refresh the role or permanently revoke a key.

Rycia Signed automatically fetches the registered creator and badge status before each installation review. Select **Check Signage** to open the full registry record. The key owner or registry administrator can permanently revoke a fingerprint. Revocation blocks Rycia Signed exports and installation through new Rycia Signed importers using that key. Earlier importer versions and completed installations are unaffected.

The registry checks House of the Wolf roles when it looks up a key. The Blacklisted role temporarily blocks all keys and new registrations for that account. Removing the role clears this restriction on the next check. Manual suspensions and permanent revocations remain in effect. Support can look up keys by Discord ID. Admins can browse keys and manage temporary suspensions. Only the registry owner can permanently revoke another person’s key. A matching identity alone cannot guarantee a safe package. Always get the file directly from a trusted creator.

### Versions and optional packages

The importer follows required VPM packages through their own dependencies, even when a parent is already installed. The review grid shows **Required by** for indirect dependencies. Shared packages download once. If a downloaded manifest reveals another requirement, the importer asks for approval before downloading that addition. Unity Package Manager handles normal Unity registry dependencies. An unavailable source can still require manual installation.

Setup requires internet access and a working VRChat SDK project. It keeps installed versions at or above the minimum. If the export needs a newer VRChat Base or Avatars SDK, review the proposed version before accepting. This can include a beta. Setup checks Unity compatibility and only replaces an older SDK in a matching VPM-managed folder. It backs up the old folders and manifest in `Library/Rycia-SDK-backups`. If the project uses an incompatible Unity version, create a project with the required editor first. Update other outdated packages separately. For missing packages, unsigned setup prefers the newest stable version that meets the minimum. If the exported version is a beta and no stable version has caught up, it uses the latest eligible beta.

The importer deliberately treats declared ranges as minimums. It can select AudioLink 3.1.2 for a `2.x.x` declaration. This may exceed the publisher's supported range. Check newer major versions and Unity compatibility warnings before distributing. Optional means the recipient can deselect a recommendation. If another selected package requires it, the review grid includes it as a dependency. Untick a package in Dependency View to omit it. If an omitted package is required and missing, setup stops and explains what to install.

Setup skips FinalIK Stub when it detects FinalIK. For Pro, sign in and download the shaders through **Poi > Package Manager**. The importer remains open without blocking that window. Continue becomes available after Unity loads the Pro shader. Setup also checks the installed file list when available. A downloader alone cannot pass verification.

If you change your mind, cancel the active download and choose **Switch to Poiyomi Toon**. Review Toon and its dependencies. The importer stages them before moving the unfinished Pro downloader to a backup in Library and updating the VPM manifest. This option only applies when setup added the downloader, the creator allows Toon and no other package requires Pro. Choosing Toon does not convert Pro materials.

Before importing content and again before reporting success, setup checks the installation against Unity's registered packages and their package.json files. The final screen lists verified versions. Update the exporter and re-export to include these checks in existing distributions.

### Before uploading an avatar

After Unity finishes importing the content, setup checks the packages again. If Toon or Pro is installed, choose **Open Material Lock Manager** in the final reminder. Clear filters, unlock all shown materials, wait, then lock them again and wait for Unity to finish. **Do not use Mark or Mark All.** Marking properties as animated can break animations that rely on them being left unmarked. If the menu moved, look under Tools, Thry, Poi or Poiyomi. The importer never changes your material settings itself.

### Inspect the files before importing

The `_RyciaPackageImporter` folder contains a readable editor script and a `<package name>.packed` file. The latter is a standard Unity package kept separate until dependencies are ready. To inspect it independently, make a copy outside your project and change the copy's extension to `.unitypackage`. The importer offers **Copy file list and SHA-256** and checks the content hash before import. It checks downloaded package identities and publisher ZIP hashes when available.

Only open packages from creators you trust. Unity editor scripts can run as soon as they compile. A checksum detects changed bytes but cannot authenticate a publisher on its own. Compare the outer package checksum against one the creator sent through a trusted channel.

For future updates, setup records packages in the project's VPM manifest. It saves a Rycia .alcomrepositories file in the project root for the sources it consulted. Import that list into ALCOM or add the corresponding listings in VCC to check for updates. Enable prerelease visibility when needed. Setup leaves global repository preferences alone.

## Version your releases

### Keep the next release separate from the last one

Use `ExampleAvatar <version>` as the filename. The exporter looks in the configured export folder for matching filenames and adds one to the highest number. It supplies the `v` and the `.unitypackage` extension.

| Files already in the release folder | Next filename |
| --- | --- |
| No matching releases | `ExampleAvatar v1.unitypackage` |
| `ExampleAvatar v1.unitypackage` and `ExampleAvatar v3.unitypackage` | `ExampleAvatar v4.unitypackage` |
| Only `ExampleAvatar Extras v8.unitypackage` | `ExampleAvatar v1.unitypackage` |

Keep previous releases in that folder. Moving or deleting the highest one can cause its number to be reused. For dated builds, try `ExampleAvatar <version> - <yyyy/mm/dd>`. A release on January 9, 2026 could become `ExampleAvatar v4 - 2026-01-09.unitypackage`. Dates use your local clock. The same template keeps counting across dates.

Other date formats include `<mm/dd/yyyy>`, `<dd/mm/yyyy>`, `<yy/mm/dd>` and `<yyyy>`. Month and day use two digits. Slashes, backslashes and colons in a date become hyphens.

**For your next update**, open the saved configuration, save your Unity changes and click **Refresh**. Check newly included files, dependency conflicts and shader warnings. Verify the proposed filename in the header and click **Export**. The exporter evaluates the rules again before writing and refuses to overwrite an existing release.

If **Review export dependencies** opens, check **Excluded dependencies** for missing files and the assets that need them. **Inspection warnings** lists references the exporter could not verify. Use **Copy full report** to keep all details, including the originating assets.

- **Export anyway** keeps the exclusions for this package. The next package with warnings will prompt you again.
- **Export and skip batch warnings** appears only when exporting multiple packages. It skips further dependency prompts for the current batch. Locked shaders still trigger their own review.
- **Cancel** stops the current export and any remaining packages. Earlier exports stay on disk.

Force Repack checks the saved, unpacked copy before finalizing the export. A reference found only in that copy appears in the inspection warnings. It follows the same dependency rules and shader checks as other references. If a package fails to export, the exporter names it in a dialog and records the full error in the Unity Console.

### Subreleases and rebuilding a previous version

When your filename contains `<version>`, enable **Subrelease** under the filename. With v3 in the folder, the next exports are v3.1, v3.2 and so on. An empty folder starts at v1.1. Turn it off to move from v3.2 to v4. The header previews the next filename.

Use **⋮ > Re-export last build (same version)...** to rebuild the last file, or **Re-export existing build...** to pick another matching release. Confirm the full path. The exporter uses the current rules, keeps the original filename and date, and updates the matching guide, hash and repository list when enabled. It leaves other bulk copies alone. If the old guide exists, enable companion output or move it first.

### Keep a history of the rules in Git

The settings live in `ProjectSettings/RyciaPackageExporter.asset`. They survive closing the window, restarting Unity and updating the exporter. The settings file stays outside the customers' `.unitypackage`.

- **Working alone?** Back up the settings file with your project. If the configuration is personal, you can ignore it in Git.
- **Working with a team?** Commit the settings file alongside the assets and their `.meta` files. Use a project-relative output folder such as `Releases` and create it on each machine. Review paths and manual dependency links before sharing the file.
- **Need to reproduce a release?** Commit the project state and tag that commit when you ship. Keep the actual archive separately. The filename counter doesn't create commits, update a package manifest or coordinate numbers across separate computers.

### Export multiple editions

Use **⋮ > Duplicate** beside a configuration, give the copy its own filename such as `ExampleAvatar Extras <version>`, then edit its rules. Each configuration has its own rules, destination and guide settings.

- **Export** writes one configuration.
- **Export All** writes each configuration to its own folder.
- **Bulk Export To...** also copies each finished export and enabled companion files to one additional folder. It keeps the original destinations and uses the same filenames and bytes. The extra folder doesn't affect numbering.

## Troubleshooting

| Problem | Try this |
| --- | --- |
| I can't find the export | Choose **⋮ > Show Last Export** on that configuration. Unity remembers the last successful export for each configuration across restarts on this machine, even if you change the output options. Bulk export remembers the original destination. |
| Export stopped | Check Rule View for invalid patterns or missing references, then confirm at least one file is included. Check both destinations for existing package and guide filenames. |
| A dependency appears to be duplicated | Compare the full paths and check which file the prefab or controller references. Two identically named clips can have different GUIDs. See [Inspecting and replacing dependencies](#inspecting-and-replacing-dependencies). |
| A dependency seems unnecessary | Look at the referring asset before excluding it. For example, a VRChat menu can have a saved `Parameters` link that the SDK populated separately from the visible controls. |
| My UI is missing a font or image | Add the file explicitly and test again. The scanner recognizes common literal paths, but code that constructs paths at runtime can escape detection. |
| The list looks stale | Save your edits and click **Refresh** to clear cached results. Automatic scans wait for the window to be visible and group related import events. |
| I want to undo a rule change | Use Unity Undo. Confirmed file replacements and shader operations affect project assets. Back up your work before using them. |

## Advanced reference

The following sections cover changes to source files, estimates, dependency detection and validation for anyone who needs more detail.

### Inspecting and replacing dependencies

Right-click a Tree View row to select it in Project or highlight its direct dependencies or dependents. Folder actions collect the files under that row. The results use the current package graph. **Open first dependent controller** follows dependent blend trees to an Animator controller. For a clip it tries to select the first matching state, show its layer and open the clip in Animation. Framing the Animator graph depends on the editor version.

**Replace dependency with...** points references to a compatible existing file under Assets. **Move & include at...** makes a local copy of a package file and leaves the installed package intact. Choose the existing-file action if you have edited a local animation. Overwriting replaces the destination's contents for all its users, even outside this configuration. It preserves the destination GUID and import settings. Check that you may redistribute any files you copy.

Review the confirmation before writing. The actions update direct references in included, saved Unity text assets, including prefab components, controllers, blend trees, VRCFury GUID wrappers and unlocked materials. Scenes, locked materials, package sources, scripts and binary owners are skipped. Output is included through a final file rule. Changes are file edits outside Unity Undo. Originals and a list of new files are saved under `Library/RyciaPackageExporter/Backups`. Save any pending edits first.

The exporter follows specific state machines and motions referenced inside another controller. When copying such a controller, it keeps the main controller and the linked object graphs with their original local IDs. Standalone blend trees with missing controller motions have a **Replace missing motion** action for selecting the intended local animation. File names alone never trigger a substitution.

### Size estimates

Expand **Estimated VRAM** for a read-only report. Open a category, search by filename or path, and click a column heading to sort within each category. Click an asset to select and highlight its original location in Project. These actions leave the export rules and import settings alone.

| View | What to look for |
| --- | --- |
| **VRAM** | Compare PC and Mobile. Shared textures and meshes count once per category. Categories overlap, so adding their totals would double-count resources. Controller and animation rows show referenced textures, including material swaps. |
| **Package size** | See each file's estimated share of the compressed .unitypackage, including controllers, audio and scripts. Hover for raw size with metadata. The estimate uses typical compression by file type. |
| **Last build** | Read the latest completed VRChat build report in the current editor log. The compressed figure covers the entire build. Rows show uncompressed sizes and percentages for original asset paths that match this export. The build may be a different avatar or world. Click **Read log** after building again. |

For a quick optimization pass, expand **Textures**, sort by **Mobile**, and hover over large entries to check Android resolution, format and potential savings at a 2K limit. In **Prefabs**, switch on **Active renderers** to see the currently enabled renderers without additional swaps. Turn it off to include inactive objects and possible swaps. Hover over a prefab to compare both estimates and see texture and mesh costs separately.

The report draws on [Thry's Avatar Performance Tools](https://github.com/Thryrallo/VRC-Avatar-Performance-Tools) and [MunifiSense's VRChat Build Size Viewer](https://github.com/MunifiSense/VRChat-Build-Size-Viewer). Neither tool is required.

The PC and mobile estimates use Standalone and Android texture settings, including size limits, formats, mipmaps and cubemap faces. Each texture counts once per estimate. For textures without a suitable importer the estimator uses current runtime memory. Prefabs add shared vertex and index buffers and include inactive renderers and possible material swaps. These figures exclude generated content, shader programs, blend shape buffers and runtime changes.

### Archive verification

The built-in Unity dialog has separate **Include all scripts** and **Include dependencies** options. This tool supplies the resolved files under Assets to `AssetDatabase.ExportPackage` with `ExportPackageOptions.Default`. Unity receives no request to expand dependencies, recurse into folders or include Library assets. Before publishing, a streaming archive check verifies every expected pathname, GUID and metadata entry. Unexpected entries left by Unity/importers are filtered out. Missing entries, duplicates, corruption or GUID mismatches block publication. Unity's asset and metadata payloads are preserved, and the result remains compatible with its normal importer. Export leaves source files intact. Editing dependencies is a separate, confirmed action. Export staging is under `Library/RyciaPackageExporter/Exports`. When the exporter opens, it clears abandoned export and prefab staging files after a crash or cancellation. It also moves old `Assets/__RyciaRepack_<32 hex digits>` folders to the trash if empty or containing only a single staged prefab or its metadata. When cleanup removes anything, one Console entry lists the deleted paths and folders moved to the trash. It leaves recovery backups (including .bak files) intact. Only finished files are published to your project’s Assets folder. External destinations keep temporary publication files on the destination drive for atomic replacement. Final copies are published without replacing existing files. `.unitypackage` files are always excluded from exports.

### Dependency coverage and limits

The script scan recognizes literal project paths, script-relative filenames in `Path.Combine`, common literal `Resources.Load` calls, GUID lookups and probable helper types with a unique matching source file. It skips comments. Review inferred helper matches and use explicit rules for dynamically constructed paths.

Animation controllers can retain disconnected blend trees and states after editing. The exporter follows references from the controller through its layers, state machines, behaviours and nested motions. It ignores clips referenced only by disconnected objects. A shared clip stays included if a connected object still uses it or a rule includes it. If the controller graph cannot be resolved, the exporter conservatively keeps the file's dependencies. This inspection leaves the saved controller intact.

The resolver caches direct `AssetDatabase.GetDependencies(path, false)` edges, walks the reachable graph itself, and records reverse edges and root origins. It also inspects serialized object references (including prefab components and managed-reference fields), YAML GUIDs, VRCFury `GuidWrapper.id` references, shader include directives, assembly definitions/references and explicit precompiled assembly references. The VRChat SDK and VRCFury are inspected without a compile-time dependency on either product. Package references are matched to local manifests by package ID.

Code-only helper classes, dynamic `Resources.Load`/Addressables/AssetBundle lookup, reflection, custom shader include search paths, generated assets and other string-based loaders cannot be completely inferred. Referenced scripts under Assets produce a review warning. Include any needed helper/editor source folders explicitly. Assembly metadata is included, but the exporter deliberately does not expand every source file in an assembly or every script in the project. Missing serialized GUIDs and unresolved includes produce warnings. Save intended asset changes in Unity before exporting. Unsaved scene/editor state is not a portable source asset.

Unity's [dependency API](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/AssetDatabase.GetDependencies.html), [export options](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/ExportPackageOptions.html), and [package export manual](https://docs.unity3d.com/2022.3/Documentation/Manual/AssetPackagesCreate.html) describe the underlying behavior and script dependency limitations.

### Development and validation

Implementation is split into configuration/persistence, compiled rules/evaluation, dependency and external package inspection, filename resolution, export execution, archive verification, asset-change notifications, the native TreeView and the editor window. The editor-only assembly is `Rycia.PackageExporter.Editor`.

The [source repository](https://github.com/Rycia/vpm/tree/main/Packages/com.rycia.packageexporter/Tests~/PackageExporter) includes validation scripts that are omitted from the installation ZIP. Run `Run-Validation.ps1` with an installed Unity editor path. It uses disposable projects to test rules, selections, filenames, exports, Undo and persistence across restarts. It verifies archive contents and GUIDs before importing into a clean project with an external test package installed. Python 3 is required for archive inspection.

`PackageExporterIntegration.cs` is a separate integration check for projects with the real VRChat SDK and VRCFury installed. Temporarily compile it alongside the exporter and execute `Rycia.PackageExporter.PackageExporterIntegration.Run`. It creates a uniquely named scratch asset folder, verifies the actual descriptor and VRCFury controller references and package metadata, deletes its scratch assets, and writes `Logs/PackageExporterValidation/integration.json`. Remove the temporary compiled test file afterwards. Integration does not edit avatar prefabs or exporter configurations.
