# Rycia's Package Exporter

Open **Rycia > Package Exporter**. The window can float or dock beside other Unity editor tabs. Supports Unity 2022.3 and Unity 6.

## Configure a package

1. Press **+** in the top toolbar. New configurations have no rules or assets.
2. Set the package filename and export location. The filename is also the configuration name. The header previews the next `.unitypackage` filename. An empty location uses `Assets`. Unavailable locations fall back to `Assets` with a warning. Relative locations start at the project root. Browse to an existing folder to use another drive or Downloads.
3. Drag a folder from the Project window into **Tree View**, or add an **Include Folders** rule in **Rule View**.
4. Add exclusions, then any inclusion exceptions. Rules run from top to bottom. The last matching enabled rule wins.
5. Review the evaluated tree, dependency warnings and external package list, then export from the configuration header.

The configuration and rule **⋮** menus provide Duplicate, Move up, Move down and Delete. Deletion and other configuration edits support Unity Undo/Redo. Rules can be disabled without deleting them. Folder rules are recursive, including future files. Explicit references store GUIDs and survive Project-window moves and renames. Deleted GUID references remain marked missing until replaced or removed.

### Example folder rules

1. Use **Include Folders** for `Assets/Avatars/ExampleAvatar`
2. Exclude Folders by Name or Pattern with Contains `_SOURCE`, case sensitive off
3. Use **Include Files** to restore a particular source file as an exception.

Name rules match the filename including its extension, or each folder name for folder rules. Exact, Contains, Starts With, Ends With, Wildcard (`*`, `?`) and Regex matching are supported. Name matching defaults to case-insensitive. Extensions accept `png`, `.png` or `*.png`. Pattern rules can be restricted to a folder. An empty scope means Assets. Regex evaluation has a timeout and invalid patterns block export.

## One rule model, three views

Tree View shows inclusion matches, their dependencies, exclusions within that scope and necessary parent folders. Exclusions alone never add unrelated project files to the tree. The final asset set is calculated, never serialized as an independent selection list.

Selecting rows does not include/exclude them. Use Ctrl/Cmd or Shift for multi-selection, then Add Selected or Remove Selected. Checkboxes perform the same rule edits. Removing a folder creates a recursive folder exclusion. Removing several files creates one grouped file rule. Only the final compatible rule is combined with a later edit, preserving ordering.

Mixed folder checkboxes mean some descendants are included. Exclusions are dimmed. Missing/conflicting assets are flagged. Search matches paths and status labels. Select a row to read the winning rule, matching rules, direct referrers and originating included assets in the explanation pane. Double-click locates an asset in the Project window.

Excluded dependencies stay excluded. Rechecking one appends an inclusion exception. Export requires review of unresolved conflicts. Invalid rules and empty configurations cannot export. **Packages** and **Copy detected packages** show packages whose files are referenced by included project assets, including assets discovered through other project assets. Package manifests and package internals cannot add rows on their own. Only files under Assets can enter the exported archive. Copying a dependency into Assets makes that copy eligible.

## Inspecting and replacing dependencies

Right-click a Tree View row to select it in Project or highlight its direct dependencies or dependents. Folder actions collect the files under that row. The results use the current package graph. **Open first dependent controller** follows dependent blend trees to an Animator controller. For a clip it tries to select the first matching state, show its layer and open the clip in Animation. Framing the Animator graph depends on the editor version.

**Replace dependency with...** points references to a compatible existing file under Assets. **Move & include at...** makes a local copy of a package file and leaves the installed package intact. Choose the existing-file action if you have edited a local animation. Overwriting replaces the destination's contents for all its users, even outside this configuration. It preserves the destination GUID and import settings. Check that you may redistribute any files you copy.

Review the confirmation before writing. The actions update direct references in included, saved Unity text assets, including prefab components, controllers, blend trees, VRCFury GUID wrappers and unlocked materials. Scenes, locked materials, package sources, scripts and binary owners are skipped. Output is included through a final file rule. Changes are file edits outside Unity Undo. Originals and a list of new files are saved under `Library/RyciaPackageExporter/Backups`. Save any pending edits first.

The exporter follows specific state machines and motions referenced inside another controller. When copying such a controller, it keeps the main controller and the linked object graphs with their original local IDs. Standalone blend trees with missing controller motions have a **Replace missing motion** action for selecting the intended local animation. File names alone never trigger a substitution. A VRChat menu's saved `Parameters` reference appears with a note because the SDK can fill it separately from its controls.

## Size estimates

The package header estimates compressed size from file and metadata sizes using approximate compression ratios by source type. Hover to see the raw size. Expand **Estimated VRAM** for all included material textures and a row per prefab. Selecting a prefab also shows its estimate in the details pane.

The PC and mobile estimates use Standalone and Android texture settings, including size limits, formats, mipmaps and cubemap faces. Each texture counts once per estimate. For textures without a suitable importer the estimator uses current runtime memory. Prefabs add shared vertex and index buffers and include inactive renderers and possible material swaps. These figures exclude generated content, shader programs, blend shape buffers and runtime changes.

## Dependency View

Open this tab after setting up your rules. Enable **Save dependency guide and ALCOM repository list** for each configuration that needs installation instructions. It starts off. The preview and **Copy guide** also work while saving is off.

Automatic detection reads only direct subfolders of the current project's `Packages` directory containing a readable `package.json` with a package ID. Unity built-ins, registry caches, VCC and ALCOM catalogs, and saved overrides cannot add packages. **Refresh** rescans the project folder.

- **Used packages** have file references in the evaluated Tree View. They start checked and appear under Required. Untick one to omit it from the guide.
- **Unused packages** are the remaining local packages. Tick one to recommend it under Optional. Review this group for tools, manual setup or code-only dependencies.
- Expand a row to see its author, ID and source. Override the source with a public HTTPS listing or store page if needed. Use **Reset** to restore automatic behavior for that ID, or **Reset overrides** for the whole configuration. These choices affect the guide and repository list only.
- Use **+ Add manual dependency** for entries such as FinalIK or a FinalIK stub. Enter a name and, if known, the author, minimum version and source. Choose **Required** or **Optional**. Untick an entry to omit it without deleting it. Manual entries stay with this configuration and never add assets to the export.
- Choose **Website / store / instructions** for a link or a short installation note. Choose **VPM listing** for a public HTTPS repository URL that should also go into the ALCOM file. Listings shared by several dependencies appear once.

When you include Poiyomi Pro, **Offer Poiyomi Toon as an alternative to Pro** is on by default. This also works for a manual entry named `Poiyomi Pro`. The guide lists the editions as a single choice, with the version attached to Pro only. Both editions share the same VPM listing. Turn off the option for a package that requires Pro features. The exporter does not convert materials or verify Toon compatibility. See [Poiyomi installation instructions](https://www.poiyomi.com/download).

The guide treats each listed version as the minimum you require. For detected packages it uses the version installed at export. The exporter does not test compatibility with other versions.

For `ExampleAvatar v1.unitypackage`, both output folders receive [ExampleAvatar v1 Dependencies.txt](Examples/ExampleAvatar%20v1%20Dependencies.txt) and [ExampleAvatar v1.alcomrepositories](Examples/ExampleAvatar%20v1.alcomrepositories) when bulk copying. The linked samples use an illustrative selection and timestamp. Each export resolves the installed package versions and local time afresh. Existing companion files prevent overwriting. A guide exported under Assets is skipped on future scans.

The exporter reads names, authors and versions from each local manifest. A known public listing URL can fill in a missing link only after the exporter finds a matching local package ID. If the author is missing the guide says “Not listed.” Check automatic links before distribution. Never enter credentials or private download URLs.

The [ALCOM repository file](https://vrc-get.anatawa12.com/en/alcom/releases/) contains one unique VPM listing per line. Built-in VRChat official and curated listings, websites and Unity registry pages stay in the text guide. With no additional listings, the file is empty and no import is necessary. Importing the list adds sources to ALCOM. Recipients still install the packages in their project.

## Material shaders

Use **Unlock** before distribution. **Lock** is for local optimization. Each operation asks for confirmation before using the installed Thry optimizer on compatible included material files, including dependencies. These are shared assets, and Thry can save pending asset changes. Material variants are skipped to avoid editing a parent outside the selection. Wait for imports to finish before exporting. Other optimizers may require their own tools.

The exporter omits generated shader folders such as `OptimizedShaders` and `_LockedShaderCache`, including variations in case, punctuation and spelling. A folder above a cache, a pattern, an individual file or a material reference cannot opt into it. Only an enabled **Include Folders** rule targeting that exact cache can expose it. Overrides appear in yellow and require review before export. Locking never enables an override. Omitting a locked shader does not unlock its material.

The [Poiyomi Pro terms](https://www.poiyomi.com/10.0/terms-of-service) prohibit distributing avatar bases with locked Pro materials. Check each vendor’s license before sharing. The cache filter uses naming conventions across vendors and cannot identify every proprietary format.

## Filenames and exporting

`<version>` is `v1` with no matching releases, otherwise one above the highest numeric version in the effective original destination. Gaps do not matter. Deleting the highest release makes that version available again. Other filename patterns and the bulk destination do not affect numbering.

Supported date formats include `<yyyy/mm/dd>`, `<mm/dd/yyyy>`, `<dd/mm/yyyy>`, `<yy/mm/dd>`, `<yyyy>`, or `ExampleAvatar <version> - <yyyy/mm/dd>`. Dates use the local system date. Month/day output is always two digits. Date slashes, backslashes and colons become hyphens. Version matching spans different dates for the same template. Invalid filenames and unsupported placeholders show errors.

**Export All** uses each configuration's own directory. **Bulk Export To...** exports each configuration once to its original directory, then copies those exact bytes and filename to the additional destination. Original settings are unchanged. Identical normalized paths produce one file. Existing originals or bulk files cause an error, never an overwrite. Adjust the filename/destination or move the old file. A copy failure reports that the original export succeeded. Console output includes per-export destinations and bulk success/failure/skipped counts.

The preview updates after edits and exports, on focus, on Refresh and when the local date changes. Refresh also clears dependency caches. Automatic scans wait for the window to be visible, group import events and revisit affected configurations without a progress dialog. Export always reevaluates before writing.

## Persistence and safety

Configurations and per-configuration UI state are stored in `ProjectSettings/RyciaPackageExporter.asset`. This is local to the project, survives script reloads and package updates, and is outside exported Assets. Copy that file if you want a settings backup. Optionally ignore it in version control for personal configurations. Closing the window does not delete settings.

The built-in Unity dialog has separate **Include all scripts** and **Include dependencies** options. This tool supplies the resolved files under Assets to `AssetDatabase.ExportPackage` with `ExportPackageOptions.Default`. Unity receives no request to expand dependencies, recurse into folders or include Library assets. Before publishing, a streaming archive check verifies every expected pathname, GUID and metadata entry. Unexpected entries left by Unity/importers are filtered out. Missing entries, duplicates, corruption or GUID mismatches block publication. Unity's asset and metadata payloads are preserved, and the result remains compatible with its normal importer. Export leaves source files intact. Editing dependencies is a separate, confirmed action. Export staging is under project `Temp`. Final copies are published without replacing existing files. `.unitypackage` files are always excluded from exports.

## Dependency coverage and limits

The script scan recognizes literal project paths, script-relative filenames in `Path.Combine`, common literal `Resources.Load` calls, GUID lookups and probable helper types with a unique matching source file. It skips comments. Review inferred helper matches and use explicit rules for dynamically constructed paths.

Animation controllers can retain disconnected blend trees and states after editing. The exporter follows references from the controller through its layers, state machines, behaviours and nested motions. It ignores clips referenced only by disconnected objects. A shared clip stays included if a connected object still uses it or a rule includes it. If the controller graph cannot be resolved, the exporter conservatively keeps the file's dependencies. This inspection leaves the saved controller intact.

The resolver caches direct `AssetDatabase.GetDependencies(path, false)` edges, walks the reachable graph itself, and records reverse edges and root origins. It also inspects serialized object references (including prefab components and managed-reference fields), YAML GUIDs, VRCFury `GuidWrapper.id` references, shader include directives, assembly definitions/references and explicit precompiled assembly references. The VRChat SDK and VRCFury are inspected without a compile-time dependency on either product. Package references are matched to local manifests by package ID.

Code-only helper classes, dynamic `Resources.Load`/Addressables/AssetBundle lookup, reflection, custom shader include search paths, generated assets and other string-based loaders cannot be completely inferred. Referenced scripts under Assets produce a review warning. Include any needed helper/editor source folders explicitly. Assembly metadata is included, but the exporter deliberately does not expand every source file in an assembly or every script in the project. Missing serialized GUIDs and unresolved includes produce warnings. Save intended asset changes in Unity before exporting. Unsaved scene/editor state is not a portable source asset.

Unity's [dependency API](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/AssetDatabase.GetDependencies.html), [export options](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/ExportPackageOptions.html), and [package export manual](https://docs.unity3d.com/2022.3/Documentation/Manual/AssetPackagesCreate.html) describe the underlying behavior and script dependency limitations.

## Development and validation

Implementation is split into configuration/persistence, compiled rules/evaluation, dependency and external package inspection, filename resolution, export execution, archive verification, asset-change notifications, the native TreeView and the editor window. The editor-only assembly is `Rycia.PackageExporter.Editor`.

Reproducible fixtures and validation scripts are in `Tests~/PackageExporter` (Unity ignores this folder during normal import). Run `Run-Validation.ps1` with an installed Unity editor path. It uses new disposable projects under the source project's Logs directory, checks rule toggles and multiple selections using the native TreeView, tests filenames, exports and Undo, restarts to test persistence, verifies archive contents/GUIDs, then imports into a clean project with a fixture external package installed. Python 3 is required for archive inspection. Tests do not create a production exporter configuration.

`PackageExporterIntegration.cs` is a separate integration check for projects with the real VRChat SDK and VRCFury installed. Temporarily compile it alongside the exporter and execute `Rycia.PackageExporter.PackageExporterIntegration.Run`. It creates a uniquely named scratch asset folder, verifies the actual descriptor and VRCFury controller references and package metadata, deletes its scratch assets, and writes `Logs/PackageExporterValidation/integration.json`. Remove the temporary compiled test file afterwards. Integration does not edit avatar prefabs or exporter configurations.
