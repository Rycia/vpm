# Rycia's Toolbox

Rycia’s Toolbox gives you a searchable shelf of Unity packages inside the Windows Unity Editor. Keep your downloads in one library and open it from each project. You can browse, preview and inspect packages offline. **You can get started without any store accounts or API keys.**

[Install](#install) · [First prefab](#first-run) · [Folder examples](#prefab-folder-layouts) · [Contribute package hashes](#contribute-hash-based-metadata) · [Store links](#store-connections) · [API keys](#creator-api-keys) · [Security](#keeping-your-data-private) · [Troubleshooting](#troubleshooting)

## Why use the Toolbox?

Suppose you bought a lantern prefab, downloaded PC and Quest editions, then adjusted a material in one Unity project. A year later, a new release arrives. Search for **Lantern** to find both editions, the original setup video and the license. Open the product in the customized project and run **Check installation** before deciding whether to update.

| What you want to do | How the Toolbox helps |
| --- | --- |
| Find the right download | Search by product or creator, filter by category and SDK, and keep several versions on one product page. |
| Check what you’re about to import | Read the package’s file list, review dependencies and preview supported geometry while the archive stays outside your project. |
| Protect local edits | Compare the package with files in the current project. Review moved files and differences before opening Unity’s importer. |
| Reuse your work in a second project | Your library, notes and purchase records follow your Windows profile. Installation checks reflect the project you’re looking at. |

The Toolbox works with files you already have. Download purchases from the seller yourself. Store lookups can fill in product details, but they cannot retrieve your purchases or install a product.

## Install

Use **Unity 2022.3 or later on Windows**. Unity Package Manager resolves Newtonsoft JSON 3.2.1 and the built-in audio, video, IMGUI and image conversion modules. The first install may need internet access. The VRChat SDK is optional.

1. Open the [Rycia package listing](https://vpm.rycia-soulblight.net/) and choose **Add repository**, or copy the address below into your package manager. In ALCOM, open **Repositories** and add a VPM repository. In [VRChat Creator Companion](https://vcc.docs.vrchat.com/guides/community-repositories/), use **Settings > Packages > Add Repository**.
2. Confirm the source is **Rycia** and enable it. You only need to add the source once.
3. Manage your Unity project in ALCOM or VCC. Find **Rycia's Toolbox** (`com.rycia.toolbox`) and install it. Repeat this step for each project where you want the Toolbox.
4. Open the project, let Unity finish compiling and choose **Rycia > Toolbox**. Dock the window wherever you like.

```text
https://vpm.rycia-soulblight.net/index.json
```

If an older toolkit already includes the Toolbox, update that toolkit or remove its bundled Toolbox copy first to avoid duplicate scripts. Keep your downloaded products and their `.assetinfo` files.

## First run

Start with **one prefab you already own**. The example names are fictional. Substitute your own drive, creator and product names.

1. **In File Explorer**, create a writable folder outside your Unity projects, such as `D:\Unity Library\Prefabs`. Inside it, create `[Example Studio] Lantern` and put your downloaded `.unitypackage` there. If the download came in a ZIP, extract the ZIP first. Leave the `.unitypackage` intact.
2. **In the Toolbox**, click the gear to open **Library Settings**. Under **Library Paths**, choose **+ Add folder** and select `D:\Unity Library\Prefabs`. Selecting the parent lets you add more products later without changing settings.
3. Set **Default category** to **Prefabs**. Pick **Avatar SDK** for avatar accessories, **World SDK** for world props, or **Universal** for products usable in either. For this example choose **Universal**. Leave **Recursive** on so the scanner can enter the Lantern folder.
4. Click **Save**. The Toolbox scans the folder and writes a small `Rycia.assetinfo` file beside the package. This file holds the product’s identity and your edits. Keep it with the product.
5. Search for **Lantern**. You should see one card by **Example Studio**. Open it and look under **Packages**. Click **Inspect** to read the archive. **Contents** reopens the file list after inspection.
6. To try a local edit, open **Edit Mode > Basic Information**, add a description and **Save**. Refresh the library to see that the description stays. You can stop here without importing anything.

To use the prefab, review **Dependencies**, choose the right package and click **Import…**. Review the confirmation and Unity’s import dialog before accepting. Only import files from a source you trust. Once Unity finishes, locate the imported prefab in the Project window using the path you saw in **Contents**. Follow the creator’s installation guide for any additional setup.

## Prefab folder layouts

### One product with several versions

Use **`[Creator] Product name`** as the folder name. The square brackets go around the creator only. Put versions and platform names in the package filenames so the product title stays the same.

```text
D:\Unity Library\Prefabs\                 ← add this folder in Library paths
└── [Example Studio] Lantern\
    ├── Lantern PC v1.0.unitypackage
    ├── Lantern PC v1.1.unitypackage
    ├── Lantern Quest v1.1.unitypackage
    ├── thumbnail.png
    ├── README.md
    ├── License.txt
    ├── Setup.mp4
    └── Setup.en.srt
```

**Expected result** — one Lantern card with three package choices. Only the package is needed for the first walkthrough. Images, documents, videos and captions are optional.

| File or folder | How to use it |
| --- | --- |
| `Lantern PC v1.1.unitypackage` | The Toolbox suggests **PC** as the variant and **1.1** as the version. Correct guesses or enter a custom base name under **Edit Mode > Files & Listings**. |
| `thumbnail.png` | A convenient cover image. Keep it outside folders named `Textures` or `Masks`, which the gallery skips. You can choose a different cover with **Edit Mode > Media > Primary**. |
| `README.md`, `Install.pdf`, `License.txt` | Recognizable names help the Toolbox separate instructions from license documents. Keep the creator’s original terms. |
| `Setup.mp4` and `Setup.en.srt` | Matching names pair the video with captions. A matching `.vtt` also works. |
| `Rycia.assetinfo` | Generated on scan. Move it with the folder when reorganizing. Leave it out when sharing a product or starting a different one. |

A raw Unity `.prefab` file and a `.unitypackage` serve different purposes. A bracketed folder containing only a loose prefab can get a card, but package inspection, installation checks and **Import…** need a `.unitypackage`. Renaming a prefab or ZIP will not convert it.

### Organize by collection or avatar

For a large library, use folders beginning with `~` as shelves. Leave **Allow ~ products** off. Give each actual product its own bracketed folder.

```text
D:\Unity Library\
├── Prefabs\
│   └── ~ Lighting\
│       ├── [Example Studio] Lantern\
│       │   └── Lantern v1.1.unitypackage
│       └── [Example Studio] Candle\
│           └── Candle v2.0.unitypackage
└── Avatars\
    └── [Example Studio] Robin\
        ├── Robin v1.0.unitypackage
        └── [Tailor] Raincoat\
            └── Raincoat for Robin v1.0.unitypackage
```

Add **Prefabs** and **Avatars** as separate library paths with their matching default categories. The two lights appear separately. Robin and Raincoat also get separate cards. Nesting Raincoat under the avatar gives it an initial association with Robin. You can change that association in the editor. Add a required dependency separately if the product needs one.

### Keep an existing collection

- **Loose downloads** can stay where they are. Files such as `Lantern v1.0.unitypackage` and `Lantern v1.1.unitypackage` can group by a trailing version number. A bracketed product folder is more predictable for multiple platforms and shared media.
- **The same product in several places** can appear as one listing when its title and main creator match. See [Grouping and paths](#grouping-and-paths) to combine different titles or keep similar products separate.
- **Empty folders** wait until a file appears. Old sidecars and empty subfolders alone do not count. Add a file and use the refresh arrow. Previously saved edits return when the sidecar is still there.
- **Mixed libraries** can use multiple paths. The deepest enabled path supplies the defaults. **Inherit parent tags** can keep broader tags. Disabling a nested path lets the parent scan that folder again.
- **Default tags** accept comma-separated values such as `Lighting, Props`. **Exclude** accepts patterns such as `*.tmp, Backup*, Sources/*.png`. Keep the existing exclusions you still need. Patterns with a slash match paths relative to the library folder.

## Product view and editing

In **Basic Information**, Category and Compatibility show inherited values marked **(Default)**. Select a specific value to override the folder, or choose the default entry to follow it again.

The product header shows the creator, installation status and up to two rows of feature tags. **All tags** reveals the complete list, including library and status tags. **Show less…** folds it away. On wide windows the description starts beside the gallery and continues below it. Choose a source beside **Description** when several versions are available, or select **Add one?** to write a missing description.

- Expand **Dependencies** to review requirements, installed versions, alternatives and sources. Open **VCC / ALCOM repositories** to check individual listings. **Archive suggestions & references** contains possible matches, which can include unrelated products.
- **Packages** starts open. Click a filename to inspect its contents, compare files or copy its path. **Import…**, **Update…** and **Reinstall…** are available directly on each row. Use **Installation folders** below the rows to locate moved copies. When a product has several versions, the version selector filters both packages and dependencies.
- Expand **3D Model Preview** to inspect geometry, or **Information** for links, licensing, notes and files. **Available from** opens individual products, **Creators’ Stores** opens storefronts and **Store** compares metadata.

### Packages inside ZIP files

Open **Packages** to see the names of Unity packages inside a ZIP. **Extract ZIP…** asks before expanding the whole archive into a sibling folder named after the ZIP. The original ZIP is deleted only after every file passes length, CRC and read-back checks and the new folder is in place. Back up the archive first if you want to keep it. An existing destination, unsafe path, unsupported compression, cancellation or failed verification stops extraction and keeps the ZIP. The limit is 50,000 entries and 32 GiB expanded. Extract RAR, 7z and nested archives separately. Review unfamiliar files before importing.

After hashing, identical Unity packages in a product share one entry. **Files & Listings** keeps the physical files available for organization. Different versions still have their own entries.

### Group equivalent tags

Open **Settings → Tag Aliases** to review the built-in rules or add your own.

1. Expand an existing rule or click **+ Add tag rule**. Enter a **Preferred tag**, such as `Hats`, and press Enter.
2. Enter comma-separated **Aliases**, such as `Headwear, Caps`, or use **Choose from library** to select the preferred tag or toggle individual spellings.
3. Use **↑** and **↓** to set priority. Rules match whole tags regardless of case. The first match wins. If an earlier rule claims another rule’s preferred name, the later rule is skipped.
4. Click **Save**. The sidebar, product tags and search now group those spellings. Searching for `Caps` also finds products tagged `Headwear`.

Renaming a preferred tag keeps the old name as an alias. Use **−** to remove a rule or **Restore defaults** to replace the list with the built-in rules. **Cancel** discards the draft. Changes apply across projects sharing your local Toolbox settings. They leave original product tags and package files intact. A spelling already replaced by an older version cannot be recovered. Content warnings stay separate, and distinct platform ranks keep their own identities.

### Creators, connections and visibility

Under **Settings → Creator Aliases**, add a preferred name, choose variants from your library or type comma-separated aliases and move higher-priority rules up. The first case-insensitive whole-name match wins. A new profile has no rules. Original credits stay in the product files. **More from the creator** includes products from primary creators and contributors.

**Compatible With** replaces Add-on For. **Related To** includes older Associated links and works in both directions. Add or remove a connection from either product. Other connections stay intact. Use **Remaster Of** to credit an earlier version, or **Material or Texture For** to identify the target of a skin. A single compatible base can appear beside a product name. When all gallery media is hidden, the single avatar base can supply a grayscale placeholder.

Use [Content Warnings](#content-warnings) to control which flagged items appear. Their previews start blurred and gradually sharpen on hover.

For exact **VRCArena** asset pages and **GitHub** project repositories, add the URL under **References → Product**. Use **Enter source details** for information you have permission to keep and add each direct store page separately. These references never trigger scraping. See [VRCArena’s terms](https://www.vrcarena.com/help/terms-of-service).

The cards below these sections group related products by what they do. For example, link a jacket to an avatar with **Edit Mode > Files & Listings > Relationships & Dependencies > Relationships > +** and choose **Compatible With**. The jacket appears under **For this asset** on the avatar, and the avatar appears under **Compatible with** on the jacket. Click a card to open it or use the star to favorite it.

**Edit Mode** identifies the current title and first creator. **Save** writes your changes and keeps your place. Choose **Done** to return or **Cancel** to discard only edits since the last save. **Edit Mode** has five tabs. **Basic Information** holds names, descriptions, tags and dates. **Media** controls previews. **Purchases & Licensing** keeps receipts, gifts, permissions and keys together. **References** holds public pages and store comparisons. **Files & Listings** groups package settings, splits, merges, relationships and dependencies.

## Language and titles

**Settings → Language** follows the system UI language by default. Select English, German, Spanish, French, Portuguese, Japanese, Korean or Simplified Chinese to override it. Main navigation, common filters, editing tabs and gallery controls have translations. Other labels, instructions and diagnostics fall back to English. Product data stays in its original language.

New configurations capitalize title words and display “and” as “&”. Existing saved choices stay in effect. Change either option under **Browsing & Scanning**. To rescan a single product folder, save pending changes and use **Edit Mode → Files & Listings → Rescan this product**.

## Store connections

In **Edit Mode → References → Product**, paste a direct AllVRC product page or a Nexyy creator/product URL. **Refresh store info** requests public page metadata for that product, including available title, author, summary, price and preview URL. Only eligible image hosts can supply a gallery file. These directories are skipped during background and bulk requests. [Nexyy requires users to be 18 or older](https://nexyy.com/-/tos). The reader does not use private endpoints, image proxies or logins.

Discord server channels, threads and message links also belong under **Product**. Copy the link from Discord. Toolbox stores the URL in the local product record, excludes it from public contributions and opens it only on request. Anyone with access to your sidecar can read that URL. Discord controls access to the conversation.


**If you bought an asset, start here.** You can save the public product link, enter details and [attach a receipt](#purchase-attachments) without setting up a developer account. A product license key belongs under **Edit Mode > Purchases & Licensing**. It cannot connect a store.

| Store | What works without credentials | When to add credentials |
| --- | --- | --- |
| BOOTH | Public item lookup where available. This unofficial lookup can change or fail. Respect the [BOOTH guidelines](https://booth.pm/guidelines) and the creator’s terms. | No key is needed. |
| Rycia | When Rycia is a creator or contributor, refresh checks the [public shop](https://rycia-soulblight.net/shop/) by title. Add the exact product link if the title differs or has several matches. | No key is needed. |
| Jinxxy | Keep the product link and enter permitted details manually. | Use a [creator API key](#jinxxy) to look up products in your own store. |
| Gumroad | Keep the product link and enter permitted details manually. | Use a [personal access token](#gumroad) to look up products in your own catalog. |
| itch.io | Keep the project link and add your own details. | Use your [itch.io account](#itchio) to fetch matching creator and owned projects, public details, available uploads and update information. |
| Patreon | Open posts and shop items in your browser and add files you downloaded. | [Connect Patreon](#patreon) to refresh individual posts and optionally check membership. |
| RedSim | Use a direct [RED_SIM](#redsim) asset URL for previews, details, setup instructions, terms and store offers. | No key is needed. |
| Neffertity | Refresh an explicit public `artbyneffertity.com/store/…` link for its public product gallery, title, summary and price. | No key is needed. This lookup reads only public product preview metadata. |

### Add a link and save product details

1. Open the product and click **Edit references…**, or open **Edit Mode > References**. For a grouped listing, choose the location you want to update. Each location keeps its own links.
2. Click **+** beside **Product** and paste the direct purchase page. Click a row to expand or collapse it, or **−** to remove it. **Store** infers the creator’s shop where possible. For example, `jinxxy.com/Rycia/sombre` gives `jinxxy.com/rycia`. Add a shop manually with **+** or use **Names…** for platforms without URLs. **Documentation**, **License** and **Other** hold your additional references. Only **Product** participates in store lookups.
3. For several storefronts for the same listing, copy their addresses and click **Paste links**. Use spaces, commas, new lines or a JSON array of strings. For example, copy `jinxxy.com/Rycia/sombre rycia-soulblight.net/shop/sombre/` to create two rows. The Toolbox supplies the secure prefix and skips duplicates. Avoid order pages, private downloads and login links.
4. For public or authorized lookups, click **Refresh store info**. Review the result under each link. This action contacts stores. The circular refresh arrow rescans the library and can check the public link directory.
5. Compare the returned values, then click **Save** to keep the draft or **Cancel** to discard it. A failed lookup leaves previous values available. You can reopen **Information > Compare store information** to read alternatives later.

### Find a product by package

If you already have a `.unitypackage`, open **Edit Mode > References > Fetch store links**. This compares the visible packages in the selected location with the latest [public directory](https://github.com/Rycia/vpm/tree/main/database) and appends missing purchase pages to your draft. Review them, optionally **Refresh store info** for descriptions and images, then **Save**. A purchase page is a hint about the file’s source. Always verify the creator and your license.

Under **Settings > Browsing & Scanning** both options start enabled.

- **Find product links automatically** reads a small [prefix list](https://vpm.rycia-soulblight.net/package-links/prefixes.txt) from GitHub Pages. For each possible match, Toolbox requests just that SHA-256 file. **GitHub can see your IP address and the full hash in each requested filename.** A matching hash can identify the product. Files with no matching prefix generate no individual request. Toolbox sends no package bytes, local paths, API keys or receipts to GitHub. Turn this setting off to disable automatic directory requests. **Fetch store links** still works on demand and uses the same request format.
- The index and matching records stay in memory for up to 24 hours or until a Unity script reload. **Fetch store links** requests fresh data. Product links you keep, including automatic matches, remain in your local product records. Removing the final product link opts that location out of automatic matching. Offline, saved links and ordinary duplicate detection continue to work. Toolbox 1.5 may have left a generated directory cache on disk. This version ignores it.
- **Fill blank fields after import** uses matched product URLs and your configured connections after a successful import to add missing links and text. Existing values are preserved. Turn this option off to keep store requests manual. For imports started outside Toolbox, Unity can report only a name. Toolbox requires one matching library package and an exact installed-file check. Partial imports and ambiguous names can be skipped. Open Toolbox in the same Unity session to process pending matches.

**Bundled dependencies** stay available to import. When a product ships alongside a recognizable Poiyomi, lilToon, Mochie, UnlitWF, SmartObjectSync or Final IK stub archive, Toolbox skips the dependency during store lookup and database export. It also prevents automatic merging by archive hash for that mixed folder. A standalone dependency can still match its own page. Detection uses package filenames, so check renamed files before exporting.

**Loose models and textures** also work with automatic lookup and **Fetch store links**. Use one folder per product, ideally named `[Creator] Product`. If the only Unity package next to a model is a recognized bundled shader, the model identifies the product. The shader remains importable. With no primary Unity package, Toolbox uses FBX files first, then PNGs excluding common preview names. Rename files freely but keep sets intact. One file uses its SHA-256 directly. Multiple files use the SHA-256 of their sorted lowercase SHA-256 strings joined by a single LF with no trailing newline. Loose files are excluded from contribution exports.

The first scan reads archive bytes in the background. If an inspection is taking a long time, choose Edit Mode, Settings or Refresh to interrupt the queue. Allow extra time on large libraries. Later scans reuse SHA-256 values for unchanged paths, sizes and modification times. **Rebuild index** recomputes them. Repacking or editing a file changes its hash. Extract ZIP downloads to expose their `.unitypackage` files. A missing match simply means you can add the URL by hand.

### Fetch links and missing information for the library

For a directory-only check, save edits and choose **Settings → Database Sync & Contribution → Sync Package Info with GitHub**. It checks all eligible packages across the library and appends missing product links. It skips hidden products and packages, locations where you removed automatic links, and compressed files until extracted. This action shares a one-hour cooldown with the full fetch across projects on this Windows profile.

For store details and previews too, choose **Settings > Database Sync & Contribution > Sync & Download Data from Store Info** and review the confirmation. The command checks the library, including products outside the current search. Content warning visibility still applies. It adds matching product references, then contacts supported stores for those and existing direct URLs. It uses the same GitHub hash requests as manual lookup. Creator-only APIs require your authorized account. Private downloads and arbitrary storefronts are never crawled.

Existing names, credits, dates, versions, descriptions and primary images are kept. New descriptions remain available under **References > Compare store information**. Toolbox compares wording, file hashes and decoded still previews to avoid repeated descriptions and duplicate images, including hidden images. Only approved preview hosts are used. Video previews remain links. Each pass considers up to 24 preview URLs per location and 64 MB of new images per location.

This is a **once-per-hour** action across Unity projects in the same Windows profile. Time starts on confirmation and survives closing Unity. Completed locations save individually. Browse normally or open an editor to pause between locations. The footer lets you cancel. A library rescan stops the run. Cancelling keeps completed saves and the cooldown. Single-product actions remain available.

### Contribute hash-based metadata

A SHA-256 identifies the exact archive bytes. A filename alone cannot identify a release. Repackaging changes the fingerprint. Matching public product URLs group versions automatically. A hash alone cannot prove a purchase or license.

1. Check **References > Product** for each product. Add only direct public pages for the exact item. Each package in that location inherits those URLs for the export. Separate unrelated products first.
2. Expand each package under **Files & Listings > Package Versions & Files**. Check **Omit from database export** for private builds, edits, personalized files, bundled dependencies and any uncertain matches. Save. This exclusion affects contribution files only.
3. In **Settings > Database Sync & Contribution**, click **Export Database File for Data Contribution** and choose a new `.txt` file outside your library. The export contains sorted SHA-256 keys and supported direct URLs. Missing, unlinked, omitted and conflicting matches are skipped. No automatic upload occurs.
4. Open the file and review every pair. Remove anything you do not want publicly associated with your GitHub account. A hash can identify a specific file. Keep receipts, keys, sidecars and packages private.
5. Open a [Database Update Request](https://github.com/Rycia/vpm/issues/new?template=database-update-request.md), attach only the reviewed text file and describe any verified release groups. A maintainer checks the evidence before adding matches. Sharing a store page alone is insufficient to link versions.

### Maintaining the public directory

In a checkout of [Rycia/vpm](https://github.com/Rycia/vpm), use PowerShell 7 to add a verified direct listing. Each record in `database/` is named after the SHA-256 of the exact archive. Only associate storefronts selling the same product. Exclude illegally obtained or otherwise pirated files, personalized copies, unrelated bundles, dependencies and separate add-ons.

```powershell
./scripts/Add-PackageLinks.ps1 -Package 'D:\Downloads\Item-v1.unitypackage' -Url 'https://jinxxy.com/Shop/Item'
./scripts/Add-PackageLinks.ps1 -Package 'D:\Downloads\Item-v2.unitypackage' -Url 'https://jinxxy.com/Shop/Item'

```

Each file contains only a list of verified product links. One shared exact URL joins the records. If A shares a page with B and B shares another page with C, all three receive the same complete set. Avoid linking a base page to an add-on. For manual additions run **python scripts/Build-Site.py --sync-links** and review the database diff. To remove a mistaken page, remove it from every affected record before syncing. Builds reject inconsistent groups. The Pages workflow checks the records and generates the prefix index. The VPM package needs no rebuild for directory-only edits. The build also generates `package-links.json` for legacy readers. If the directory is unavailable on version 1.9.0 or earlier, upgrade to 1.9.1 or later to connect directly to the new domain.

### Descriptions and Markdown

Expand a supported store link. Copy the description as Markdown, click **Paste Markdown**, check **Preview**, then choose **Add to draft** and **Save**. For other fields, choose **Enter source details** and select a field. Dates use `YYYY-MM-DD`. Only save text you have permission to keep.

### Patreon

Add a direct `patreon.com/posts/…` link in **Edit Mode → References → Product**. Use **Refresh store info** and expand that link. The post title, creator, publication date, visibility, tier IDs and any public description, supported inline images or YouTube preview come from data Patreon returns. A post can announce an update, so its publication date stays separate from the product release date.

- To connect, create a v2 client in the [Patreon developer portal](https://www.patreon.com/portal/registration/register-clients). In **Settings → Store Connections → Patreon token**, paste your Creator’s Access Token and save. You can also use an authorized v2 OAuth access token with `campaigns.posts`. Keep client secrets, refresh tokens and cookies out of the Toolbox. Replace expired tokens in Settings.
- **Check membership** requests your memberships and displays the matched campaign status and current tiers in this draft. This needs `identity` and `identity.memberships`. A membership does not guarantee that the API can read a post or that you own a particular file.
- **Download…** appears only for direct ZIP or Unity package links on Patreon’s media host that are present in the authorized post body. Pick a new destination outside the project. Toolbox checks the file signature, never imports the file and never overwrites an existing download. Only use files from creators you trust.
- For protected attachments and shop purchases, choose **Open post** or **Open shop item**. Sign in and download through Patreon, then choose **Add downloaded file…** to copy a ZIP or Unity package into the product folder. File transfers are immediate and survive cancelling the draft. Rescan after editing. For split listings, use the parent folder and assign the package in **Files & Listings**.
- The [v2 post API](https://docs.patreon.com/#post-v2) does not list all native attachments or shop purchases. The Toolbox does not scrape pages or reuse your browser session. Restricted body text, membership results and temporary media links stay in memory during review. Restricted text is excluded from automatic translation. Saved metadata and public preview images are local product data. Keep your library private.

### RedSim

Paste an individual English or Japanese asset page from [SIM.RED](https://sim.red/en/) into **References → Product**. For example, use [GPU Infinite Grass](https://sim.red/en/assets/gpu-infinite-grass/). Choose **Refresh store info**, review the draft and save. The Toolbox reads the description, specifications, setup notes, price, license summary, screenshots and available demos. **Information → Store** keeps the source details. Check the linked license for current terms.

Expand the RedSim link to review storefront offers. Choose **View** to verify the edition before **+ Add link**. Some pages describe both a free tool and a paid preset pack. The Toolbox keeps these offers separate until you choose. Refresh again to fetch the newly added sources with their own permissions.

Both RedSim and Patreon are manual lookups. Bulk sync, automatic import requests and public hash contributions skip these links.

### Kayceecore

In **Edit Mode → References → Product**, add the direct product URL, such as [KAGE](https://kayceecore.com/b/izSB5). Select **Refresh store info**, review the draft and save. Toolbox reads the title, creator, description, price and preview images when available. No API key is needed. Library-wide sync skips Kayceecore pages.

If the store blocks the request, expand the link and choose **Open Kayceecore**. Save the public product page in your browser as HTML only, then choose **Import saved HTML…**. Use a UTF-8 file up to 8 MB. Toolbox checks that the page identifies the linked product and reads its metadata without running scripts. Preview images still need an internet connection. If the page lacks a usable description, use **Paste Markdown** to add one manually.

### shader.gay listings

Add the exact shader.gay product URL under **References → Product**, click **Refresh store info**, review the draft and save. Supported pages can provide a title, creator, description, preview images, a showcase video, documentation and separate purchase links and prices for Lemon Squeezy and Gumroad. Prices come from the publisher’s page. Check the final amount at checkout.

Hover over the main gallery image for half a second to reveal **Fit** or **Fill**. Supported animated GIF and WebP previews play on hover, including in the expanded viewer. Large clips may be shortened by the configured preview limits.

### Automatic description translation

Enable **Settings → Description Translation → Automatically translate descriptions with MyMemory**, then save. No account, billing setup, server or API key is needed. The target is your Toolbox language. This setting starts off so you can choose whether to share descriptions.

[MyMemory](https://mymemory.translated.net/doc/usagelimits.php) allows 5,000 characters per day anonymously or 50,000 with a valid contact email. Paste an address into **Optional email** and save for the higher allowance. The saved address is encrypted for your Windows account. Leave the field blank to keep it or choose **Clear saved** and save to return to anonymous requests.

Toolbox checks the writing system and common words locally in all eight supported languages. A confident match with your selected language skips the network request. Very short, mixed or ambiguous text can still need online detection. Opening a description sends remaining uncached text, including links and any personal information in the description, and the optional email to MyMemory over HTTPS. Avoid enabling this for private descriptions. **Show original** and **Copy Markdown** preserve the source. Translation quality and Markdown formatting can vary.

Toolbox saves translated segments under %LOCALAPPDATA%\Rycia\Toolbox\Translations on this PC. Reopening the same text in the same target language reuses the saved translation across projects and restarts. Editing a description requests only segments without matching cached text. Closing Toolbox and removing the .rycache files clears translations.

The usage counter estimates characters requested on this PC since midnight UTC. MyMemory can enforce its own limits earlier. At the limit, cached translations still work and the original appears for unfinished descriptions. Toolbox can resume on the next UTC day.

**Basic Information > Description** also accepts Markdown directly. **Copy Markdown** copies the complete source even when the preview is shortened. The Unity preview shows common formatting such as headings, emphasis and lists. It displays link labels and image placeholders without loading remote files. For complex tables or nested formatting, check the source in **Edit text**. Gumroad rich text is converted to Markdown on refresh. Refresh older listings to retrieve formatting that earlier versions discarded.

When two stores use identical wording with different formatting, expand **Compare store information > Description**. Use **Copy Markdown** for the preferred source or the store-specific copy button for an alternate format.

### Example public links

| Store | Example URL |
| --- | --- |
| BOOTH | `https://booth.pm/en/items/12345` |
| Jinxxy | `https://jinxxy.com/Shop/Lantern` |
| Gumroad | `https://shop.gumroad.com/l/lantern` |
| Rycia | `https://rycia-soulblight.net/shop/sombre/` |

### When stores disagree

The default order for each available field is **Jinxxy → Gumroad → BOOTH → Rycia → itch.io → Neffertity → Kayceecore → Patreon → RedSim**. The Jinxxy product ID identifies the listing. A description has to be available before it can take priority. A manually recorded Jinxxy description also counts. If only Rycia supplies text, the Rycia description stays visible. If two descriptions contain the same words in the same order, ordinary differences in formatting, punctuation and capitalization share one entry with both sources. Different wording stays available with its source and date.

- **Released** uses one vote per store. Two stores agreeing on 2024 beat one reporting 2022. If votes tie, the earliest date wins. A store’s listing creation date is separate from a release date.
- **Use this version** pins a value across refreshes. **Auto** restores the default order. Switching versions while reading the Information section changes only the view.
- Refresh can fill a missing title, creator, description, release date, update date or version and update unpinned store values. Your hand edits stay in place. For the same store priority, manually recorded values come first, then the most recent observation.
- Review changes to the title and main creator because they affect automatic grouping. A store’s current price is separate from what you paid. Tags, categories, variants and image references stay in the comparison. Check the actual license for usage rights.
- An explicit adult flag from BOOTH or sensitive rating from Rycia triggers age confirmation and marks the draft NSFW. Each refresh accepts up to 12 distinct sources. BOOTH requests are spaced at least three seconds apart in the editor.

## Creator API keys

Creator access is optional. Connect only the stores where you manage listings.

In **Rycia > Toolbox**, click the gear and expand **Store Connections · API Credentials**. The buttons in this panel open the stores’ setup guides. Paste each credential into its own masked field.

### Jinxxy

1. Sign in to your creator dashboard and follow [Jinxxy’s Creator API guide](https://support.jinxxy.com/hc/en-us/articles/28052364650637-How-can-I-access-the-Creator-API) to create a key for the Toolbox.
2. Select the product read permission (`products_read`). Leave unrelated permissions off.
3. Copy the key into **Jinxxy API key** in the Toolbox and click **Save**.
4. [Add one of your product links](#add-a-link-and-save-product-details) and click **Refresh store info**. If the URL ends with a custom name, select the matching entry under **My products** and refresh again. You can also enter **Jinxxy product ID** directly.
5. Verify that the product matches and save the draft. The picker searches up to 10 pages of 50 products. The [Jinxxy creator API](https://api.creators.jinxxy.com/v1/openapi.json) returns listing details for that ID. Copy your description separately from the creator dashboard and use **Paste Markdown**.

### Gumroad

1. Sign in to Gumroad, open **Settings > Advanced** and follow [Gumroad’s personal application instructions](https://gumroad.com/help/article/280-create-application-api).
2. Give the application a recognizable name such as `My Unity Toolbox`, supply the requested icon and enter `http://127.0.0.1` as the redirect URI for your own account. Choose **Create application**.
3. Choose **Generate access token**. Paste only the resulting token into **Gumroad token** in the Toolbox. Keep the application ID, application secret and account password out of this field. Click **Save**.
4. [Add your Gumroad product link](#add-a-link-and-save-product-details), click **Refresh store info** and check the draft before saving. The Toolbox looks for the product’s short link or custom name within the first 12 pages of your authorized catalog.

### itch.io

1. Open [API keys](https://itch.io/user/settings/api-keys) in your itch.io account. Create a personal key and paste it in **Settings → itch.io API key**. Save. A personal key has broad account access. Keep it private and revoke it in itch.io if exposed.
2. Under **References → Product**, enter the public project URL, such as `creator.itch.io/my-project`. Choose **Refresh store info**. Toolbox matches the exact URL against your creator projects, then checks published projects accessible through your [owned keys](https://itch.io/docs/api/serverside). Claims, gifts and purchases can all grant access. Unclaimed bundle items and anonymous free downloads may be absent.
3. Expand the reference to see account access and available uploads. A different file size suggests a change. A renamed file can appear missing. A matching name and size cannot prove a byte-for-byte match. Check the version and update date where available. License text appears only when the source provides it. Check creator terms before assigning commercial rights.
4. Choose **Download…** beside an upload to save it to a new filename outside the project. Toolbox requests a temporary download URL, sends no API key to the file host, checks the byte count and leaves existing files alone. Only direct HTTPS downloads from supported itch.io hosts up to 32 GiB are supported. For external files, redirects or restricted uploads, use the product page. Refresh the library after saving. Downloads never import automatically.

Access reports and download key IDs stay in memory. Only the metadata you choose to save travels with the product. Review the [API scopes](https://itch.io/docs/api/oauth) if using a limited token. Creator, owned-library and upload access are separate permissions.

## Keeping your data private

| Data | Where it goes | What to protect |
| --- | --- | --- |
| Jinxxy and itch.io keys, Gumroad and Patreon tokens | Encrypted with [Windows Data Protection](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata) in the local configuration file shown in **Library Settings**. Shared across your Unity projects for this Windows profile. | Protect your Windows sign-in and only run trusted editor scripts. Software running as you may be able to decrypt the credentials. Expect to re-enter them on another PC or Windows account. |
| Product license keys, purchase details, notes and store history | Readable JSON in `.assetinfo` beside your product. | Masking a license key on screen only hides it from view. Exclude sidecars from public folders, Git, exports and support attachments. |
| Receipt files and screenshots | Unencrypted copies in the local purchases folder. | Keep these private. Check for names, email addresses and order numbers before sharing a screenshot. |

**What gets sent on refresh?** Store lookups use HTTPS. The Jinxxy key goes only to `api.creators.jinxxy.com`, the Gumroad token only to `api.gumroad.com`, the Patreon token only to `www.patreon.com/api/oauth2/v2/` and the itch.io key only to `api.itch.io`. Requests use product identifiers or catalog queries. They exclude license keys, receipts, library files, browser cookies and URL query strings from pasted links. The Toolbox blocks redirects and uses the creator APIs for Jinxxy and Gumroad. Automatic store requests are limited to matched imports when enabled.

**Replace or remove a credential.** Paste a replacement and click **Save**. Leaving a field blank keeps its saved value. To remove it locally, click **Clear saved** beside the field and then **Save**. If a credential may have leaked, revoke it at the issuing store and generate a replacement. Clearing the local copy alone leaves the store credential active.

**Before asking for help**, share the error message and your Unity and Toolbox versions. Keep the settings file, clipboard contents, credentials, sidecars and purchase screenshots private.

## Data and privacy

A fresh Windows account starts with no library paths. Settings, receipts and caches live under `%LOCALAPPDATA%\Rycia\Toolbox` by default. Removing the package leaves your library and these files in place.

To reuse an existing configuration, close Unity and place its full local path on one line in `%LOCALAPPDATA%\Rycia\Toolbox\config-path.txt`. Use an existing file ending in `.config.json` outside Unity projects. The Toolbox uses the matching `.Purchases` and `.Cache` folders beside that file. If the path becomes unavailable, restore it or remove the pointer and restart Unity to use the default profile.

| Location | Contents |
| --- | --- |
| `Rycia.Toolbox.config.json` | Encrypted store credentials, library paths, defaults, custom tags and categories, display and scan preferences, safety limits |
| `Rycia.assetinfo` or `Rycia-<id>.assetinfo` beside the product | Stable ID, editable metadata, package inventory, links and relationships |
| `Rycia.Toolbox.Purchases` | Local copies of order confirmations, receipts and screenshots. Include these files in private backups. |
| `Rycia.Toolbox.Cache` | Regenerable catalog index, scaled thumbnails, package manifests and selected model data |
| Project-path-keyed EditorPrefs | Search, scope, filter states, sorting and recent views |
| Current Unity process | Registered package versions, GUID matches, content comparisons, dependency status and preview objects |

The Toolbox treats filenames that resemble license keys as suggestions until you confirm them. Use **Edit Mode > Purchases & Licensing** to confirm, ignore, associate or remove a key. Use **Information > Licensing** to reveal or copy. The clipboard can retain copied keys. Scanning, searching and indexing work offline. Opening an external link uses your browser. Playing a YouTube tutorial connects the browser to YouTube and shares playback timing with the Unity companion through a random local loopback address while the window is open. The companion never serves library files or subtitle text.

Schema 2 reads version 1 and preserves unknown top-level fields. Changes use a sibling temporary file and replacement with a per-path lock and revision comparison. If another editor saved first, cancel and refresh before retrying. A damaged or newer sidecar is left in place. Use Settings to reveal it and make a backup before repairing it. Clearing generated caches never removes sidecars. Missing folders can only be remembered while their index survives. Back up sidecars and settings independently.

## Purchase attachments

Choose **Received as a gift** if someone supplied the asset. Record the purchase’s **Personal** or **Commercial** tier under **Purchase license**. Use **Purchase note** for details such as “Client supplied this for the winter commission.” These fields are optional. **Information > Acquisition History** shows only the details you filled in. The tier records this transaction and leaves the product’s usage permissions alone.

An attached Rycia shop product link defaults the license to **Rycia's License** with the [latest personal terms](https://rycia-soulblight.net/license/latest/terms-of-use-personal/). Set your own **License type** or **Terms URL** in **Edit Mode > Purchases & Licensing** when a different agreement applies. Verify the terms of your purchase, especially for commercial use.

Under **Edit Mode > Purchases & Licensing > Purchase records**, add a purchase or edit an existing one. Click **Attach files** or drag one or more local files from Explorer onto the drop area. **Save** copies the files into the private purchases directory. The original stays in place. **Cancel** discards pending attachments.

Expand **Information > Acquisition History** to preview images, open supported files or reveal them in Explorer. **Detach** removes the reference when saved and leaves any saved copy on disk. Use Reveal before detaching if you want to manage that copy. Files are stored unencrypted. Keep both the sidecars and the purchases folder private. The Toolbox excludes this directory from scanning and keeps attachment previews out of the disk thumbnail cache.

## Discovery and organization

- Open **Edit Mode > Files & Listings > Relationships & Dependencies** to manage associations and requirements. Expand a row to edit it. Use the arrows to reorder entries within each section and **−** to remove one. Dependencies can be required or optional. Expand **Details, alternatives & notes** for fallback packages and install instructions.
- Nested add-ons and split packages link to their parent as **Compatible With**. Clear **Automatic compatibility with** to remove that suggestion. This relationship alone doesn’t make the parent a required dependency. Use **Edit For** to credit the base of a modified product.
- Choose a product by name, creator or both, in any order. For example, try `komado rusk` or `winterpaw canine`. Recent selections appear first, then avatar bases, then other titles alphabetically. Linked targets are omitted from new relationship searches. Saving keeps one copy of each identical relationship.
- To plan a future link, make an empty product folder in a scanned path and refresh. Select its **Empty folder** entry under **Connections > Relationships**. Keep that path in place until you add the files. The product and its cards appear after the next scan with content. Save the source again after the target appears to bind a path-based link to its permanent product ID before renaming the folder.
- A product with one visible **Compatible With** base shows a small label such as **For Sombre** beside the title when both fit.
- Renaming a loose package independently can create a new group. Reassign saved package metadata from **Files & Listings** if necessary.
- Start a merge on the product whose ID should remain primary. Pick one or more ungrouped listings. Choose the desired name, description, category and image, then save. The primary sidecar stores membership. Original records supply packages, compatible products, file locations, keys and purchases. Edit them through **Information**. Remove a member to restore its listing. Resolve an existing group before nesting it in another.
- To separate a base, face tracking package and outfit, open **Files & Listings > Package Versions & Files**. Click **Split…** beside the face tracking archive, name the new product and choose **Split 1 into a new listing…**. Confirm, return to the base and repeat for the outfit. You can select multiple versions of one add-on together. Nested files can stay in their existing subfolders. Keep at least one package with the original listing.
- Splitting saves edits and creates a separate `.assetinfo` record beside the original. The new listing gets credits, selected package settings and its own identity. Original store pages, receipts, keys and media stay with the base. An avatar split inherits **Compatible With**. You can explicitly select the parent in the picker, even when already suggested by its enclosing folder.
- To show independent listings on one card again, expand **Merge Listings & Automatic Grouping**, choose **Choose listing to merge…**, search by title or creator, and save. The underlying records remain separate.
- Click a filter to cycle through include, exclude and neutral. Exclusions win. Alternatives within a group match any by default. Separate groups all have to match. **Match all features** tightens feature, library and custom tag groups. Explicit compatibility filters switch scope to All. Price sorting compares raw amounts without currency conversion.

## Browser and product pages

Search treats apostrophes as optional and matches `and` with `&`. Under **Basic Information**, leave **Sort Title** blank for automatic sorting or enter your preferred key. For example, `2022 Summer Academy` sorts under S, `A Hat In Time` under H, and `[Free] [For VRChat] Halloween` under H. **Capitalize titles** and **Use & in titles** in library settings change display names only. Your filenames, saved names and matching rules stay intact.

The footer shows progress between the product count and project mode. Hover over shortened progress text to see the whole message. **Cancel** stops the current background work. The indexing summary clears ten seconds after queued checks finish. Warnings stay available separately.

- Click the tall chevron button centered on the sidebar edge to slide it open or closed. Click again during the slide to reverse it. **Settings > Sidebar position** places it on the left or right. On narrow tabs it becomes a drawer. Click a category label to select it, or its small adjacent control to include or exclude multiple categories. Older categories appear under **Clothing & Accessories** and **Materials & Textures**. Saved filters follow the combined categories. Exclusions take priority if two earlier filters conflict. Compatibility reads **Avatar SDK** or **World SDK**, and Universal has no extra badge.
- Scroll the library, sidebar, product pages or settings with the wheel for smooth movement. Drag the scrollbar for immediate jumps.
- Double-click a card image, gallery image, media preview or receipt to open a single dockable image viewer. Another double-click on a different image reuses the same tab. Scroll over the focused image or use **−** and **+** to zoom up to 8×. Drag to pan. Double-click the enlarged image or choose **Reset zoom** to fit it again. The viewer uses a still frame and respects preview limits, up to 4096 pixels on the longest side. Animated WebP uses a smaller preview.
- Cards center-crop images. Use **Fit** on the detail image to inspect the complete picture. Wide windows show the gallery alongside package and information tabs. Thumbnails preserve transparency. The gallery and cards show their own backgrounds through transparent pixels. Older thumbnails regenerate on demand. A 256-pixel source cannot supply extra detail on a larger display.
- Hover a card to animate its first eligible gallery image. Hover an individual gallery thumbnail to animate that image. Leaving returns to the still. GIF and animated WebP playback is bounded to 300 frames, up to 512 pixels per edge and a memory budget. Long animations can loop an excerpt.

## Custom categories and tags

In **Settings → Categories & Tags**, type a name and press Enter or type a comma. You can paste several comma-separated entries. Click **×** on a chip to remove it from the settings list. **Save** keeps any unfinished entry and applies the sorted list. Removing a definition leaves existing product assignments in place.

Categories keep their capitalization. Custom tags use lowercase letters and numbers across languages. Apostrophes disappear and separators become spaces. For example, `Maned_Wolf's-lady` becomes `maned wolfs lady`. Matching ignores duplicate entries. In **Edit Mode → Basic Information**, search **Choose Manual Tags** to apply your tags.

## Filters, credits and content warnings

Use **Platforms** to find PC, Android or iOS products. Under **Performance**, select a rank tag for each platform you care about. For example, selecting **PC · Good or better** and **Android · Medium or better** finds avatars meeting both limits. Changing the PC limit keeps the Android limit. An avatar needs a platform tag to appear under that platform’s **Unknown** rank. Record measured ranks under **Edit Mode → Basic Information → Performance**.

With the default [tag aliases](#group-equivalent-tags), **Quest** and **Android / Quest** appear as **Android** automatically. Searching for Quest still finds Android products. A recorded rank or a package variant named for a platform adds its tag. An explicit package platform takes priority over the variant name. Filenames and variant names stay unchanged. Other aliases include PCVR → PC, PhysBone → PhysBones, FBT → Full Body Tracking and VRC Fury → VRCFury. Mobile stays separate because it could refer to Android or iOS.

The sidebar shows categories and tags used in your library. **Acquired From** shows stores recorded in purchases, while **Available From** uses product sources. Empty sections disappear. Saving a product or rescanning updates the choices. Searching or selecting a category keeps the other choices available. Hidden listings contribute only their content warnings until you allow them. Edit Mode still offers the full set of tags.

To find missing store links, open **Attributes** in the sidebar and click **Store Links** twice from neutral. **− Store Links** shows listings with no valid web address under **References → Product**. **+ Store Links** shows listings with at least one. A product link in any merged location counts, including links to stores without automatic refresh. Creator pages, documentation and purchases alone do not count. The filter checks saved addresses locally without visiting the websites.

The strip below the sort controls keeps a fixed height. Click any active category or tag to remove only that choice. Use **more** for overflow. The sidebar's search includes licensing and permission tags. **Licensing** separates verification status, license type, usage notes, commercial use and public uploads. Record only known terms. Choose **Unknown** to leave a license type or permission unspecified. The fair use label is a manual note. Original documents remain available under Information.

In **Edit Mode > Basic Information**, type a name in **Creators** and press comma or Enter. Drag a name onto another to change the order. The first creator determines automatic matches. Press × to remove a credit. **Reset** beside **Title** restores the name derived from the folder or file group. Saving clears a redundant sort title.

Right-click a card and choose **Hide product**, or select **Hidden** in Basic Information. Under **Visibility**, click **− Hidden** once to include hidden products or twice to see only those products. Right-click a hidden card and choose **Show product** to unhide it permanently. The filter returns to exclusion when Unity restarts. Content warnings still apply.

**Prefabs & Systems** includes both older categories. Vket and V-Ket credits and event tags display as **Virtual Market**. Hover over a truncated card title to read it as it scrolls.

**Mixed packages.** In **Edit Mode > Files & Listings**, expand a package and check **NSFW package**. After saving, the regular listing remains visible with a notice. Set **Content Warnings → NSFW** to neutral or positive to see, edit or unmark the restricted archive. A positive NSFW filter also finds products with a restricted variant. Keep shared covers and descriptions safe for the regular listing. The package flag applies to the archive, and does not classify a shared gallery or hide files in Windows Explorer.

### Content warnings

In **Edit Mode → Basic Information → Content Warnings**, check every warning that applies to your product, then save. You can also put a warning in a library folder’s default tags. A warning on any location applies to the merged listing.

Open **Content Warnings** in the sidebar. Click a warning to cycle through three states.

| State | What you see |
| --- | --- |
| **− Negative** | Hide products carrying this warning. |
| **· Neutral** | Show these products alongside ordinary results. |
| **+ Positive** | Show only products carrying this warning. |

Multiple positive warnings match **any** of the selected warnings. A negative warning always wins. For example, **+ Horror** and **− Violent** finds horror products that are not marked violent. Click a filter chip above the results to return that warning to neutral. **Clear filters** restores the defaults below.

| Warning | Default | Behavior |
| --- | --- | --- |
| NSFW | − Negative | Moving out of negative asks you to confirm you are 18 or older once per Unity session. Declining keeps it negative. You can retry. |
| Epileptic | · Neutral | Hover reveals a still image. Animated previews stay paused because the content may include flashing lights or rapid patterns. |
| Suggestive | − Negative | Use neutral to include suggestive themes or imagery. |
| Horror | · Neutral | Use negative to hide frightening imagery. |
| Violent | − Negative | Use neutral to include depictions of violence or injury. |

Visible products with warnings have a badge and a blurred thumbnail. Hover to reveal the preview gradually. In **Settings**, **Blur NSFW thumbnails until hovered** and **Blur other content warnings until hovered** work independently. When a product has both types of warning, either applicable switch keeps the thumbnail blurred.

Hidden products also stay out of related cards and product pickers. Warnings rely on recorded tags. The Toolbox cannot detect flashing imagery or classify untagged files automatically. Opening a video or expanding a full image is a separate action.

## Grouping and paths

Locations with identical complete sets of package SHA-256 hashes can share one card even if their filenames and creators differ. Packages with synchronized directory links share a group. The package row shows the number of matched product links. Only your local files can be imported. A shared bonus archive alone does not merge otherwise different package sets. Files remain in place. Explicit splits and **Keep this product separate** take precedence.

Identical nonempty product titles and main creators form one listing across folders, ignoring capitalization and surrounding spaces. Each original record retains its own ID, package files, metadata and avatar associations. Use **Edit Mode > Files & Listings > Merge Listings & Automatic Grouping > Matching title** to give differently named variants a shared title for matching. Original names remain intact. For example, a product titled “Cape for Base A” can use “Cape” as its matching title. The displayed title always matches too, even if a matching title is set. **Choose listing to merge** includes groups and shows their location count. Selecting one includes its members and preserves their original records. Use **Keep this product separate** on a location to opt out. **Information** lets you edit individual grouped locations. Manually split package records remain separate.

In Settings, expand **Library Paths** and click a path to edit it. Use the arrows to reorder it. Reordering affects the list, while the most specific enabled directory still governs discovery. The maintenance grid includes refresh, index rebuild, package checking and cache controls.

## Organize gallery images

Use **Make Primary** on several images to rotate visible covers on search, filtering and refresh. **Unpin** returns an image to the gallery. The last explicitly chosen cover supplies the Windows folder icon.

Choose **Crop** beside an image. Drag the preview or adjust the zoom, horizontal and vertical sliders. **Apply** stages the framing. **Save** also applies an open crop before storing the product sidecar. A blue border marks the active preview. **Switch to Uncropped** keeps the saved framing for later. **Reset** removes it. The original file and expanded image remain intact.


In **Edit Mode > Media**, the cover stays above the collapsible **Shown** and **Hidden** sections. Use **Preview size** to resize the previews. Drag the handle within a section or use the arrows. **Make Primary** reveals the image and pins it as the cover. Hiding a cover shows the next visible image.

**Remove** detaches an existing image from this listing or discards a pending download. Original files remain on disk. Reassociate a local file to restore it. The ten-minute option confirms this removal and skips further image prompts for the session until the timer expires. Save to keep changes or cancel the draft to undo them.

Use **Hide all** beside **Shown** to hide every image and video, including the cover. **Show all** beside **Hidden** restores them. These buttons also work when the sections are collapsed.

At the bottom of **Media**, use **3D Model Preview → Choose model file...** to pick a local OBJ or FBX. You can also type a relative path or a model path from an inspected package.

## Add an image from a URL

**Gallery visibility.** The Gallery total in **Edit Mode > Media** counts shown and hidden images and videos, including the primary thumbnail, automatic discoveries and unsaved previews. A grayscale image borrowed from a base is a placeholder and does not count toward the product’s own media. Use **Shown**, **Hidden**, **Hide all** and **Show all** to control the gallery without deleting files. Choose **Fetch missing media from metadata...** for images and preview links without updating other fields. Review and save the draft. An add-on or edit with no media and one visible avatar base uses a grayscale copy of that avatar’s thumbnail. Hiding a gallery intentionally leaves it hidden.

**Windows folder icons.** Choose **Make Primary** and save to set a centered square crop as the product folder icon. Toolbox writes a hidden `.rycia-toolbox.ico` and updates the icon entries in `desktop.ini`. Windows folders have one icon, so listings sharing a folder share the most recently selected icon. Refresh Explorer if necessary. Scanning removes old ICO media references while leaving the original files alone.

**Store previews.** Choose **References > Refresh store info**, review **Media**, then **Save**. Supported Rycia-hosted gallery images and animations become local gallery files. The first visible shop image supplies the card cover unless you selected a cover with **Make Primary**. Existing local files are checked by content and a small decoded preview before another copy is added. An animation can coexist with its still image. Removing a staged download or cancelling the edit leaves your originals untouched. The refresh checks up to 24 URLs, 16 MB per image and 64 MB in a draft.

Only approved preview hosts from creator API results are requested for itch.io, Jinxxy and Gumroad. Supported video preview links open in the browser. The gallery fetch skips embedded players and private files. Download an authorized itch.io upload separately from References. Third-party CDN links embedded in a Rycia page are skipped. For a missing preview, use a local file you can keep. Review [Jinxxy’s API requirements](https://jinxxy.com/terms-of-service), [Gumroad’s terms](https://gumroad.com/terms) and [Neffertity’s terms](https://www.artbyneffertity.com/tos) before reusing content.

In **Edit Mode > Media > Gallery**, paste a direct public image link into **Image URL** and click **Add from URL**. This contacts the image host without store credentials. Review the thumbnail, then choose **Make Primary** for a cover, **Remove** to discard it, or **Save** to keep it in the product folder. The Toolbox keeps the image bytes and a local filename. It does not store the web address or contact the host again when browsing.

Use an image you have permission to keep. The download limit is 16 MB per image or your configured file limit, whichever is lower. Redirects, sign-in screens and links to web pages are unsupported. Use **Add Image from Files...** for a local file.

## Videos, tutorials and transcripts

Click a play-marked thumbnail or the video title below the gallery. Reopening a direct video URL, local path or YouTube ID focuses the existing player. Local files use a dockable editor player. Audio goes through a 2D AudioSource on Unity’s current output. The player supplies a temporary listener in its preview scene when none is active. The Toolbox leaves your project mixer and device settings alone. With the tab focused, press **Space** or click the video to pause or resume. Scroll over the picture to zoom toward the pointer up to 8×, then drag to pan. Scroll back to the full frame or use **Fit** to reset the view. The playback bar combines Play/Pause, seek, Mute and a short volume slider where supported. For multiple soundtracks, choose a track from the dropdown. The player restores the position when the file supports seeking. File support depends on Unity and Windows codecs. Use **System player** for unsupported media. Put `Demo.srt`, `Demo.en.srt` or `Demo.vtt` beside `Demo.mp4` for automatic pairing. **Load captions** selects a UTF-8 SRT or WebVTT track for this session. **Pop out transcript** opens a searchable window with clickable timecodes and Follow mode.

In **Edit Mode > Media > Videos & Tutorials**, add a tutorial, paste a YouTube or direct HTTPS video URL or choose a local file, optionally select a subtitle file, then save. Direct video links stream only when opened. MP4, WebM, AV1 and other formats depend on the player and codecs available on your PC. Try **Open in browser** if playback fails. YouTube playback uses the official [YouTube player](https://developers.google.com/youtube/iframe_api_reference) in your browser with a dockable Unity companion. Start playback in the browser first. The companion’s Play/Pause button follows the browser state. Use Space in the focused companion to toggle playback. Zoom and pan apply to local videos. Videos that restrict embedding can be opened on YouTube directly. Use YouTube CC and [Show transcript](https://support.google.com/youtube/answer/15930243?hl=en) when available. The Unity pop-out requires an attached caption file. YouTube [caption downloads](https://developers.google.com/youtube/v3/docs/captions/download) require editing permission. The Toolbox does not scrape captions, download video or generate speech transcripts.

## Detect dependencies inside packages

Open a product’s **Dependencies** tab. The Toolbox inspects archives it hasn’t checked yet, without importing files or running package scripts. You can also use **Inspect**, **Check installation**, or **Library Settings > Maintenance > Check all packages**. The last option can take time on large libraries. Results are cached locally.

The Toolbox can identify these requirements even in an empty project. It checks installation separately using the current project's package registry and known Unity asset IDs.

| Evidence in the archive | What you’ll see |
| --- | --- |
| A material references lilToon or Mochie | A requirement for the shader family and a material path. Products in **Shaders** and recognized shader distributions skip automatic shader requirements. |
| A material references Poiyomi Toon, Pro or both | The detected edition is shown. Either installed edition satisfies this check. Pro-only effects may still need Pro. For optimized copies, the original shader can be useful for editing. |
| A prefab uses FinalIK | FinalIK or FinalIK Stub satisfies the check. Some component IDs are shared, so the Toolbox may report a shared component without naming the installed edition. |
| A prefab uses Modular Avatar, VRCFury or d4rkAvatarOptimizer | A requirement for each detected tool, with an example prefab path. A matching script supplied inside the same package is excluded. |

Use **Edit Mode > Files & Listings** and expand a package to **Ignore detection** or **Restore detection** for that file. Ignoring a detection leaves explicit guide and manual requirements intact. To correct a missing requirement, add it under **Edit Mode > Files & Listings > Relationships & Dependencies > Dependencies**.

Detection uses known shader and script IDs and selected serialized Unity fields. Binary files, new or changed IDs, nested references outside the archive and custom shader builds can be missed. Check the creator’s instructions before importing.

## Package Exporter dependencies

Keep the files supplied by the creator together. For example, a product folder might contain these files.

```text
[Rycia] Sombre/
├── Sombre v1.unitypackage
├── Sombre v1 Dependencies.txt
├── Sombre v1.alcomrepositories
└── Sombre v2.unitypackage
```

1. Refresh the library. The Toolbox recognizes [Package Exporter](https://github.com/Rycia/vpm/blob/main/Packages/com.rycia.packageexporter/Documentation~/Package%20Exporter.md) guides by their filename and generated header. You can use the Toolbox without installing Package Exporter.
2. Open **Dependencies** and choose a version. The guide supplies the Unity version, export time, minimum package versions, alternatives, optional items, authors, sources and installation notes where available. A package ID is checked against packages registered in this Unity project. A manual instruction with no package ID may require your own verification.
3. Review **VCC / ALCOM repositories**. A configured source can still have missing packages. A repository list alone tells you which sources to add. It cannot identify required packages. The Toolbox reads your local repository settings during a scan and never installs packages or changes those settings. Review unfamiliar sources before adding them. Use **Copy URL** or **Reveal repository file**, then import the list in ALCOM and refresh the library.
4. In this example, v2 uses the earlier v1 guide until you add its own. The Toolbox looks for an exact filename first, then the closest earlier matching numeric release. A guide explicitly listing no requirements supersedes earlier requirements. Check the displayed source before relying on an older guide.
5. Use **Edit Mode > Files & Listings > Relationships & Dependencies > Dependencies** for requirements across all releases. Expand **Version-Specific Dependencies** to add, remove or restore requirements for one release. **Reset version to automatic** discards that release’s overrides. Your changes stay in the product metadata and leave the creator’s files untouched. Use **Edit Mode > Files & Listings** to add requirements for just one package variant. In the absence of a guide and current file requirements, earlier file requirements can carry forward for a matching variant.

## Checking and updating

Right-click a product card and choose **Check installation status**. To check many products, use **Check installations** on the library toolbar. **Current results** includes every matching listing even off screen. **Entire library** ignores the search and category filters. Both respect content warnings. Large comparisons can take time. Checking only reads files.

### Events and Furality Asset Manager

Known Furality downloads link to the [account portal](https://furality.online/accounts). This shared address never groups unrelated packages into one product. Open the [Furality Asset License](https://furality.org/asset-license) from Purchases & Licensing to check the current terms.

Use **Events** to filter by convention or series. A third-party outfit named Furality Ultra matches both event tags. **Available From > Furality** identifies the source separately. You can also add event tags manually in Basic Information.

1. Open an event product and select **Get Furality Asset Manager** if needed. Import the [official installer](https://furality.org/ultra/assets) yourself and sign in through **Open FAM**. The SDK is optional.
2. Click **Check FAM versions** to read the signed-in catalog. Shorten the search if the local title differs. Compare the event, registration and supporter tier, and version. FAM reports installed versions it recognizes. An unknown version can also mean the files were installed outside FAM.
3. **Use details from this entry** stages the association, missing description, tags and eligible public preview. Review the draft and save. **References > Product > Unlink** forgets the match. Toolbox reads the SDK’s public members and keeps account credentials in FAM.
4. Back up local changes before installing. Public entries can request installation through the SDK. For restricted assets, [FAM](https://help.furality.org/articles/3522621-furality-asset-manager-fam-quick-guide) checks your access and handles the download. Refresh FAM before checking again if the catalog is outdated.


To review one product, open its page and click **Check installation**. To review the whole library, use **Library Settings > Maintenance > Check all packages**. This can take time. Cancel stops the current job and the remaining queue. Completed checks and generated files are retained.

A product check reads all variants. GUIDs follow moved assets. Original paths and **Installation folders** can match copies whose GUIDs changed. Choose a specific product folder under the current project's Assets folder. That location is remembered per project and product location. Reset returns to automatic matching. Repeated ambiguous filenames cannot establish a match. Choose a more specific folder when needed.

Each report lists matched, different and relocated files. Expand **File comparison** for examples. A complete match with different content or metadata is **Installed but modified**. A release change or Unity reserialization can also produce differences. A shared file alone gives a partial result for a multi-file package. Unchecked cards display **Not installed** by default. Use the product page for verified status. Exact installations appear green.

Import, Reinstall and Update always inspect the source again and compare it with the project before asking for confirmation. Mismatches, incomplete verification and conflicting copies trigger an overwrite warning. Back up local changes and review destinations in Unity's dialog. A comparison folder cannot redirect Unity's importer. If the package cannot be inspected, the Toolbox cancels the operation. No automatic installation or dependency update takes place.

## Troubleshooting

| What you see | What to try |
| --- | --- |
| No **Rycia > Toolbox** menu | Confirm **Rycia's Toolbox** is installed in this project, wait for Unity to finish resolving packages and check the Console for compilation errors. Check for a second copy in an older toolkit. |
| No cards after a scan | Choose **Clear filters**, then change **Auto** to **All**. Check that the path is enabled, writable and recursive. Choose a local folder outside Unity projects. The scanner skips drive roots, links and junctions. |
| Deeply nested files are missing or unreadable | Try a shorter library path such as `D:\Library`. Long paths can cause file errors in some Windows and Unity setups. Move each whole product folder with its sidecar, update the library path and refresh. |
| One product has no import button | Check that you extracted the seller’s ZIP and kept the actual `.unitypackage`. Check **Exclude** patterns and click **Rescan**. |
| Products are combined unexpectedly | Check the first name in **Creators** and the product title. For matching titles from the same creator, see [Grouping and paths](#grouping-and-paths). If several unrelated files share a product folder, use **Files & Listings** or organize them in separate product folders. |
| A known installation says **Not installed** | Unchecked cards start with this label. Run **Check installation**. For a moved copy, set **Installation folders** to its specific folder under this project’s `Assets` and check again. |
| **Installed but modified** | Expand **File comparison**. Back up local work before reinstalling. A different release or Unity rewriting a file can also cause this result. |
| A store lookup is unavailable | Check that the link is under **Product** in References, then verify the public URL and which account owns the listing. For a purchase from another seller, use **Enter source details**. If Windows cannot unlock your own credential, re-enter it in settings and save. |
| The library looks empty after switching computers | Restore the products with their sidecars, add the new library paths, then refresh. Restore purchase attachments separately and re-enter any creator credentials. See [Data and privacy](#data-and-privacy). |

## Evidence and limits

- The SDK package combination selects the initial scope. Both SDKs or neither show all products. Folder discovery runs on open, on refresh and at the configured interval while browsing. Zero disables periodic scans. Rescan targets a folder and its children. Metadata revisions and file signatures reuse unchanged data. A refresh still walks the directory tree. Archive checks are lazy. Same-size changes retaining timestamps may require clearing caches and inspecting again.
- Package inspection streams gzip/tar with entry, path, size and time limits. Only the supported Unity GUID layout is read. For known dependencies the scanner reads material and prefab text throughout each file, skipping lines longer than 2 KiB. General GUID and manifest suggestions use a sample of up to 256 KiB per member. Comma-separated alternative IDs express OR. Ranges support numeric comparisons such as `>=1.2 <2`, exact versions, caret and tilde. Unrecognized syntax or indeterminate installed versions remain unknown.
- GUID presence across non-folder entries distinguishes missing, partial and complete coverage. A complete GUID match can still have modified content. A version label requires matching SHA-256 asset payloads and available metadata and an unambiguous recorded package version. File names can suggest incorrect version or variant labels. Correct them in **Files & Listings**. Status is evidence of file presence, never proof of provenance, complete setup or runtime compatibility. Choose a preferred package to resolve variant-specific requirements.
- Windows Imaging Component supplies image decoding. WebP availability depends on installed Windows codecs. ICO files are excluded from the gallery. Motion starts only while hovering. Unsupported images use category icons. The gallery prioritizes manually selected covers, thumbnail names, icons, square PNGs and preview names. Text and Markdown documents display as plain text up to 256 KiB.
- **3D** builds static geometry from OBJ or supported binary FBX polygon arrays. A prefab can point to a model by GUID. Select that mesh as a proxy. Meshes are drawn directly in a disposable Unity preview with neutral lighting. The project mesh option can reuse a single embedded Standard material’s tint and albedo. Archive previews omit original materials, rigging, object transforms, custom shaders and scripts. Multi-part geometry may overlap. No temporary import, prefab instantiation or shader installation occurs. Unsupported or oversized models fall back to the gallery. Time and memory limits are estimates around parsing. A synchronous Unity mesh load or operating-system codec call cannot be interrupted mid-call.
- Contents and auxiliary lists cap displayed entries to keep the window responsive. Search the contents tree to narrow large results. Image order, hidden images and manually entered terms affect metadata only. Read the original creator documents separately.

## Automated checks

From a source checkout of [Rycia/vpm](https://github.com/Rycia/vpm), run the following in PowerShell with the paths to your Unity executable and a Unity project that has resolved Newtonsoft JSON. The tests are omitted from release ZIPs. The optional sample should be a trusted, standard-layout local package with a supported first model. Repository checks also require Python 3.10 or later on your PATH. The runner uses Unity's bundled compiler and Mono without launching the editor. It writes only temporary test output, including an isolated fixture library. The player synchronization checks require localhost access and make no external requests. The optional SampleIcon argument checks that an ICO path is excluded from the gallery.

```powershell
& '.\Packages\com.rycia.toolbox\Tests~\Run-Validation.ps1' -UnityEditorPath $unityExe -ProjectPath $projectRoot
```

Interactive checks still include docking, light and dark themes, the real project GUID comparison, image codecs, browser and local video playback, transcript docking, 3D camera controls and the import dialog. Use a disposable project to test any actual import.

Reference links for [Unity's interactive package import](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AssetDatabase.ImportPackage.html) and [Windows Imaging Component codecs](https://learn.microsoft.com/en-us/windows/win32/wic/-wic-about-windows-imaging-codec).
