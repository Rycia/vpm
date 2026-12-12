# Rycia's Toolbox

## Install

1. In ALCOM or VRChat Creator Companion, add the repository [Rycia](https://rycia.github.io/vpm/index.json) using `https://rycia.github.io/vpm/index.json`. You only need to add this source once.
2. Manage your project, enable the **Rycia** source and install **Rycia's Toolbox** (`com.rycia.toolbox`). Remove any older embedded copy of the Toolbox before installing.
3. Open the project in Unity, let Package Manager finish resolving dependencies and choose **Rycia > Toolbox**. Dock the tab anywhere.

The Toolbox runs in the **Windows Unity Editor 2022.3 or later**. The package declares Unity's Newtonsoft JSON 3.2.1 and the audio, video, IMGUI and image conversion modules. Unity may need internet access on first installation. No VRChat SDK, additional Rycia package, store account or API key is required to browse a local library. Windows provides image codecs and per-user credential encryption. Media support depends on the codecs installed on your PC.

## First run

1. Open the cogwheel and choose **Library paths > Add folder**. Start with a small test collection. Choose a local drive folder, a category and a compatibility default. A shader can be in **Shaders** with **Universal** compatibility.
2. Enter comma-separated default tags and exclusions. Patterns such as `*.tmp, Backup*, Sources/*.png` match a name or root-relative path. Add specific roots for nested collections before saving. The deepest enabled root wins and can inherit tags. Disabling a nested root returns its directory to the parent scan. Exclude the directory on its parent to skip it altogether.
3. Click **Save**. This starts discovery and writes JSON sidecars in enabled library folders. Scanning skips junctions, links, drive roots and Unity project trees. Choose folders that are separate from your projects. Use **All** if an unknown compatibility default hides a product under **Auto**.
4. Try a search, switch between Grid and List, then open a product. **Edit Mode** changes the sidecar. Keep dates in YYYY-MM-DD format. A blank category or compatibility override follows discovery. Save a note, refresh, then open the window in another project to check persistence.
5. Choose **Check installation** on a product, then **Contents** for an inspected package. Try **3D** on a supported mesh. Import, reinstall and update each run a fresh check and require confirmation before opening Unity’s interactive importer. Review the package and trust its source before importing. The inspection results cannot guarantee that code is safe.
6. Use **Settings > Maintenance > Check all packages** for a library-wide installation audit. This can be slow. Cancel stops the current background job and remaining queue. Completed sidecars and caches are retained.

Empty product folders and folders containing only Toolbox sidecars or empty subfolders stay out of the library. Add a file and refresh to register them. Existing sidecars remain on disk so an emptied folder keeps its edits when files return.

## Data and privacy

A fresh Windows account starts with no library paths. Settings, receipts and caches live under `%LOCALAPPDATA%\Rycia\Toolbox` by default. Removing the package leaves your library and these files in place.

To reuse an existing configuration, close Unity and place its full local path on one line in `%LOCALAPPDATA%\Rycia\Toolbox\config-path.txt`. Use an existing file ending in `.config.json` outside Unity projects. The Toolbox uses the matching `.Purchases` and `.Cache` folders beside that file. If the path becomes unavailable, restore it or remove the pointer and restart Unity to use the default profile.

| Location | Contents |
| --- | --- |
| `Rycia.Toolbox.config.json` | Shared roots, defaults, custom tags and categories, display and scan preferences, safety limits |
| `Rycia.assetinfo` or `Rycia-<id>.assetinfo` beside the product | Stable ID, editable metadata, package inventory, links and relationships |
| `Rycia.Toolbox.Purchases` | Local copies of order confirmations, receipts and screenshots. Include these files in private backups. |
| `Rycia.Toolbox.Cache` | Regenerable catalog index, scaled thumbnails, package manifests and selected model data |
| Project-path-keyed EditorPrefs | Search, scope, filter states, sorting and recent views |
| Current Unity process | Registered package versions, GUID matches, content comparisons, dependency status and preview objects |

**Keep sidecars private.** Keys, notes and purchase details are readable local JSON. Exclude sidecars from public exports, repositories and shared folders. Detected key-like filenames are candidates until confirmed. Use **Edit Mode > Licensing** to confirm, ignore, associate or remove a key. Use **Information > Licensing** to reveal or copy. The clipboard can retain copied keys. Scanning, searching and indexing work offline. **Refresh store info** is an explicit network action. Opening an external link uses your browser. Playing a YouTube tutorial connects the browser to YouTube and shares playback timing with the Unity companion through a random local loopback address while the window is open. The companion never serves library files or subtitle text.

Schema 2 reads version 1 and preserves unknown top-level fields. Changes use a sibling temporary file and replacement with a per-path lock and revision comparison. If another editor saved first, cancel and refresh before retrying. A damaged or newer sidecar is left in place. Use Settings to reveal it and make a backup before repairing it. Clearing generated caches never removes sidecars. Missing folders can only be remembered while their index survives. Back up sidecars and settings independently.

## Purchase attachments

Under **Edit Mode > Stores > Purchase records**, add a purchase or edit an existing one. Click **Attach files** or drag one or more local files from Explorer onto the drop area. **Save** copies the files into the private purchases directory. The original stays in place. **Cancel** discards pending attachments.

Expand **Information > Acquisition history** to preview images, open supported files or reveal them in Explorer. **Detach** removes the reference when saved and leaves any saved copy on disk. Use Reveal before detaching if you want to manage that copy. Files are stored unencrypted. Keep both the sidecars and the purchases folder private. The Toolbox excludes this directory from scanning and keeps attachment previews out of the disk thumbnail cache.

## Store connections

Open **Library settings > Store connections**. Leave the credentials empty for offline work or public BOOTH lookups. Save to apply replacements or clear a saved key. The Toolbox encrypts credentials with Windows DPAPI for the current user in the local `Rycia.Toolbox.config.json` shared by your Unity projects. Protect this file and your Windows account. If you move to a new machine or account, re-enter the keys. Clearing a key removes the local copy. Revoke compromised credentials at the store.

| Store | Setup and limits |
| --- | --- |
| [Jinxxy](https://support.jinxxy.com/hc/en-us/articles/28052364650637-How-can-I-access-the-Creator-API) | Create a dashboard API key with **products_read**. Use your own store links. For a custom slug, refresh once, select the product under **My products** and refresh again. The picker reads up to ten pages of 50 products. You can also enter the product ID. The Toolbox checks the creator and product URL. The [current API](https://api.creators.jinxxy.com/v1/docs) omits descriptions. |
| [Gumroad](https://gumroad.com/help/article/280-create-application-api) | In **Settings > Advanced**, create a personal application with http://127.0.0.1 as its redirect URI. Choose **Generate access token**. Paste only that token. The Toolbox matches the short URL or custom slug within the first 12 pages of your authorized catalog. |
| [Rycia](https://rycia-soulblight.net/shop/) | No key. **Refresh store info** also checks this shop for products with Rycia credited, including contributors. It matches titles locally, ignoring capitalization and accents. For an ambiguous or different title, add the exact product link, e.g. https://rycia-soulblight.net/shop/sombre/. The draft includes the matching URL, descriptions, pricing, category, thumbnail reference, terms and related links where available. |
| [BOOTH](https://booth.pm/guidelines) | No key. This uses an unofficial public item JSON response with at least three seconds between requests in this editor. The response may change or be unavailable. Use only where permitted and respect creators’ rights. |

1. Open **Store information…** on a product or **Edit Mode > Stores**. Under **Store & documentation links**, choose **Add entry** for each link. Set **Kind** to **Product**. Use public HTTPS URLs without private query parameters. Examples include https://jinxxy.com/Shop/Coat, https://shop.gumroad.com/l/coat and https://booth.pm/en/items/12345. Purchase records are below the comparison area. Each location in a merged listing owns its own sources.
2. Click **Refresh store info**. One draft can check up to 12 distinct product links. Each lookup uses a fixed HTTPS host. Requests omit link queries, fragments, cookies, local files, license keys and purchase data. An API credential goes only to its issuing service. Redirects are blocked. Failures leave previous values available. No background catalog sync runs. [Jinxxy](https://jinxxy.com/terms-of-service) and [Gumroad](https://gumroad.com/terms) storefront pages are never scraped. For purchases outside your creator account, **Enter source details** accepts your own notes or material you have permission to save. Choose a field and click **Add to draft**.
3. Compare versions. Each field prefers **Jinxxy → Gumroad → BOOTH → Rycia**. At equal priority, manual entries take precedence, then the most recent observation. Descriptions with the same ordered words share one entry across sources, ignoring ordinary formatting, punctuation and case. Prices, URLs and version numbers retain significant punctuation. Past values stay available with their source and date.
4. Refresh fills empty name, creator, description, release date, update date and version fields when available. Local edits take precedence. **Use this version** pins a value, **Auto** restores the store order. Check name and creator changes because they affect automatic grouping. Store prices, variants, tags, image references and categories stay separate from your purchases and library classifications. An explicit BOOTH adult flag or a sensitive Rycia shop rating requires age confirmation and marks the draft NSFW. The Toolbox never infers license permissions or automatically downloads product files.
5. **Save** writes the draft to the location’s private sidecar, including comparison history. **Cancel** discards it. Browse alternatives from the product description or **Information > Compare store information**. Switching there only changes the view.

## Discovery and organization

- A bracketed creator and product folder owns supporting files until another product boundary. An avatar's child receives an initial association. **Ignore automatic parent association** removes it. Parent placement never creates a required dependency.
- Tilde folders organize collections by default. Unbracketed loose packages group by an unambiguous trailing numeric version. Correct exceptional cases with **Merge / split**. Folder moves retain identity when the sidecar moves with the folder. Renaming a loose package independently can create a new group. Reassign saved package metadata from **Files** if necessary.
- Start a merge on the product whose ID should remain primary. Pick one or more ungrouped listings. Choose the desired name, description, category and image, then save. The primary sidecar stores membership. Original records supply packages, compatible products, file locations, keys and purchases. Edit them through **Information**. Remove a member to restore its listing. Resolve an existing group before nesting it in another.
- Splitting files creates an independent sidecar with a copy of the metadata and exclusive ownership of selected packages in the same directory. This action saves immediately. Review copied purchase and key associations. No source files move. For a separate, indexed variant folder use a merge. Additional folder references are Explorer shortcuts.
- Click a filter to cycle through include, exclude and neutral. Exclusions win. Alternatives within a group match any by default. Separate groups all have to match. **Match all features** tightens feature, library and custom tag groups. Explicit compatibility filters switch scope to All. Performance thresholds apply to recorded avatar ranks on the selected platform. Price sorting compares raw amounts without currency conversion.

## Browser and product pages

The footer shows progress between the product count and project mode. Hover over shortened progress text to see the whole message. **Cancel** stops the current background work. The indexing summary clears ten seconds after queued checks finish. Warnings stay available separately.

- Click the tall chevron button centered on the sidebar edge to slide it open or closed. Click again during the slide to reverse it. **Settings > Sidebar position** places it on the left or right. On narrow tabs it becomes a drawer. Click a category label to select it, or its small adjacent control to include or exclude multiple categories. Old Clothing and Accessories values display together as **Clothing & Accessories**. Compatibility reads **Avatar SDK** or **World SDK**, and Universal has no extra badge.
- Cards center-crop images. Use **Fit** on the detail image to inspect the complete picture. Wide windows show the gallery alongside package and information tabs. Thumbnails select the largest ICO frame and preserve transparency. The gallery and cards show their own backgrounds through transparent pixels. Older thumbnails regenerate on demand. A 256-pixel source cannot supply extra detail on a larger display.
- Hover a card to animate its first eligible gallery image. Hover an individual gallery thumbnail to animate that image. Leaving returns to the still. GIF and animated WebP playback is bounded to 300 frames, up to 512 pixels per edge and a memory budget. Long animations can loop an excerpt.

## Filters, credits and content warnings

The strip below the sort controls keeps a fixed height. Click any active category or tag to remove only that choice. Use **more** for overflow. The sidebar's search includes licensing and permission tags. **Licensing** separates verification status, license type, usage notes, commercial use and public uploads. Record only known terms. Empty fields leave permission unspecified. The fair use label is a manual note. Original documents remain available under Information.

In **Edit Mode > Product**, set the main creator, then expand **Additional creators & contributors** to add named collaborators and optional roles. Existing comma-separated credits remain searchable. Saving in the editor converts the additional names into credit rows. The main creator determines automatic matches.

Products tagged **NSFW** are hidden by default, including from related products and relationship pickers. In the sidebar open **Content** and include **NSFW** to show them alongside other results. The first opt-in asks whether you are at least 18. Declining leaves the tag neutral and allows another attempt. Confirmation lasts for the current Unity editor session. **Only NSFW** narrows results to those listings. Click the active NSFW filter to hide them again. One restricted location flags the entire group. This works with recorded tags and does not classify untagged images automatically.

## Grouping and paths

Identical nonempty product titles and main creators form one listing across folders, ignoring capitalization and surrounding spaces. Each original record retains its own ID, package files, metadata and avatar associations. Use **Edit Mode > Merge / split > Matching title** to give differently named variants a shared title for matching. Original names remain intact. For example, a product titled “Cape for Base A” can use “Cape” as its matching title. A blank matching title uses the displayed product name. Use **Keep this product separate** on a location to opt out. **Information** lets you edit individual grouped locations. Manually split package records remain separate.

In Settings, expand **Library paths** and click a path to edit it. Use the arrows to reorder it. Reordering affects the list, while the most specific enabled directory still governs discovery. The maintenance grid includes refresh, index rebuild, package checking and cache controls.

## Videos, tutorials and transcripts

Click a play-marked thumbnail or the video title below the gallery. Reopening a local path or YouTube ID focuses the existing player. Local files use a dockable editor player. Audio goes through a 2D AudioSource on Unity’s current output. The player supplies a temporary listener in its preview scene when none is active. The Toolbox leaves your project mixer and device settings alone. With the tab focused, press **Space** or click the video to pause or resume. Scroll over the picture to zoom toward the pointer up to 8×, then drag to pan. Scroll back to the full frame or use **Fit** to reset the view. The playback bar combines Play/Pause, seek, Mute and a short volume slider where supported. For multiple soundtracks, choose a track from the dropdown. The player restores the position when the file supports seeking. File support depends on Unity and Windows codecs. Use **System player** for unsupported media. Put `Demo.srt`, `Demo.en.srt` or `Demo.vtt` beside `Demo.mp4` for automatic pairing. **Load captions** selects a UTF-8 SRT or WebVTT track for this session. **Pop out transcript** opens a searchable window with clickable timecodes and Follow mode.

In **Edit Mode > Media**, add a tutorial, paste a YouTube URL or choose a local file, optionally select a subtitle file, then save. Embedded playback uses the official [YouTube player](https://developers.google.com/youtube/iframe_api_reference) in your browser with a dockable Unity companion. Start playback in the browser first. The companion’s Play/Pause button follows the browser state. Use Space in the focused companion to toggle playback. Zoom and pan apply to local videos. Videos that restrict embedding can be opened on YouTube directly. Use YouTube CC and [Show transcript](https://support.google.com/youtube/answer/15930243?hl=en) when available. The Unity pop-out requires an attached caption file. YouTube [caption downloads](https://developers.google.com/youtube/v3/docs/captions/download) require editing permission. The Toolbox does not scrape captions, download video or generate speech transcripts.

## Checking and updating

**Check installation** reads all variants for the current product. GUIDs follow moved assets. Original paths and **Installation folders** can match copies whose GUIDs changed. Choose a specific product folder under the current project's Assets folder. That location is remembered per project and product location. Reset returns to automatic matching. Repeated ambiguous filenames cannot establish a match. Choose a more specific folder when needed.

Each report lists matched, different and relocated files. Expand **File comparison** for examples. A complete match with different content or metadata is **Installed but modified**. A release change or Unity reserialization can also produce differences. A shared file alone gives a partial result for a multi-file package. Unchecked cards display **Not installed** by default. Use the product page for verified status. Exact installations appear green.

Import, Reinstall and Update always inspect the source again and compare it with the project before asking for confirmation. Mismatches, incomplete verification and conflicting copies trigger an overwrite warning. Back up local changes and review destinations in Unity's dialog. A comparison folder cannot redirect Unity's importer. If the package cannot be inspected, the Toolbox cancels the operation. No automatic installation or dependency update takes place.

## Evidence and limits

- The SDK package combination selects the initial scope. Both SDKs or neither show all products. Folder discovery runs on open, on refresh and at the configured interval while browsing. Zero disables periodic scans. Rescan targets a folder and its children. Metadata revisions and file signatures reuse unchanged data. A refresh still walks the directory tree. Archive checks are lazy. Same-size changes retaining timestamps may require clearing caches and inspecting again.
- Package inspection streams gzip/tar with entry, path, size and time limits. Only the supported Unity GUID layout is read. Asset paths stay in memory. Serialized text is sampled up to 256 KiB per member. Binary references, embedded manifests and complex package layouts can be missed. GUID and text matches are suggestions. Add verified requirements under **Dependencies**. Comma-separated alternative IDs express OR. Ranges support numeric comparisons such as `>=1.2 <2`, exact versions, caret and tilde. Unrecognized syntax or indeterminate installed versions remain unknown.
- GUID presence across non-folder entries distinguishes missing, partial and complete coverage. A complete GUID match can still have modified content. A version label requires matching SHA-256 asset payloads and available metadata and an unambiguous recorded package version. File names can suggest incorrect version or variant labels. Correct them in **Files**. Status is evidence of file presence, never proof of provenance, complete setup or runtime compatibility. Choose a preferred package to resolve variant-specific requirements.
- Windows Imaging Component supplies image decoding. WebP availability depends on installed Windows codecs. ICO uses the largest available frame. Motion starts only while hovering. Unsupported images use category icons. The gallery prioritizes manually selected covers, thumbnail names, icons, square PNGs and preview names. Text and Markdown documents display as plain text up to 256 KiB.
- **3D** builds static geometry from OBJ or supported binary FBX polygon arrays. A prefab can point to a model by GUID. Select that mesh as a proxy. Meshes are drawn directly in a disposable Unity preview with neutral lighting. The project mesh option can reuse a single embedded Standard material’s tint and albedo. Archive previews omit original materials, rigging, object transforms, custom shaders and scripts. Multi-part geometry may overlap. No temporary import, prefab instantiation or shader installation occurs. Unsupported or oversized models fall back to the gallery. Time and memory limits are estimates around parsing. A synchronous Unity mesh load or operating-system codec call cannot be interrupted mid-call.
- Contents and auxiliary lists cap displayed entries to keep the window responsive. Search the contents tree to narrow large results. Image order, hidden images and manually entered terms affect metadata only. Read the original creator documents separately.

## Automated checks

From a source checkout of [Rycia/vpm](https://github.com/Rycia/vpm), run the following in PowerShell with the paths to your Unity executable and a Unity project that has resolved Newtonsoft JSON. The tests are omitted from release ZIPs. The optional sample should be a trusted, standard-layout local package with a supported first model. The runner uses Unity's bundled compiler and Mono without launching the editor. It writes only temporary test output, including an isolated fixture library. The player synchronization checks require localhost access and make no external requests. The optional SampleIcon argument tests a 256-pixel multi-frame ICO alongside SamplePackage.

```powershell
& '.\Packages\com.rycia.toolbox\Tests~\Run-Validation.ps1' -UnityEditorPath $unityExe -ProjectPath $projectRoot
```

Interactive checks still include docking, light and dark themes, the real project GUID comparison, image codecs, browser and local video playback, transcript docking, 3D camera controls and the import dialog. Use a disposable project to test any actual import.

Reference links for [Unity's interactive package import](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AssetDatabase.ImportPackage.html) and [Windows Imaging Component codecs](https://learn.microsoft.com/en-us/windows/win32/wic/-wic-about-windows-imaging-codec).
