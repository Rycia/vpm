# Contributing to Rycia VPM

## Choose a starting point

| I want to… | Where to go |
| --- | --- |
| Report a problem with a package, installation or the website | [Bug report](https://github.com/Rycia/vpm/issues/new?template=bug-report.yml) |
| Suggest a change | [Feature request](https://github.com/Rycia/vpm/issues/new?template=feature-request.yml) |
| Add a package hash and its product pages | [Database Update Request](https://github.com/Rycia/vpm/issues/new?template=database-update-request.md) |
| Correct a listing, separate versions or request removal | [Database correction](https://github.com/Rycia/vpm/issues/new?template=database-correction.yml) |
| Report a vulnerability or exposed secret | [Private security reporting](https://github.com/Rycia/vpm/security/advisories/new) |

Search [existing issues](https://github.com/Rycia/vpm/issues) before opening a new one. Include the package name and version when adding details to an existing report.

## Share accurate product links

1. In Toolbox, check **Edit Mode → References → Product**. Each URL must identify the exact product, creator and edition. Multiple storefronts are welcome. A base avatar page cannot identify a separate outfit or face tracking add-on.
2. Open **Files & Listings → Package Versions & Files**. Expand each file you want to exclude, check **Omit from database export** and save. Exclude private builds, edits, bundled dependencies, personalized copies and uncertain matches. Never submit hashes of illegally obtained or otherwise pirated files.
3. Choose **Settings → Database Sync & Contribution → Export Database File for Data Contribution**. Check every line of the text file. A public hash can identify a specific download.
4. Attach only the reviewed text file to a **Database Update Request**. Explain how you verified each version group. Keep purchase records, source files, account links and credentials private.

For direct database edits, follow the [maintainer guide](https://github.com/Rycia/vpm/blob/main/Packages/com.rycia.toolbox/Documentation~/Toolbox.md#maintaining-the-public-directory). Each file in `database/` represents one SHA-256. Link versions only when they represent the same product. The build generates the search index.

## Send a pull request

Fork the repository and make a focused change on a branch. Describe what changes for users, link any relevant issue and list what you tested. Include a cropped screenshot for visual changes when helpful. Leave release ZIPs and version bumps to the maintainer.

| Changed area | How to check it |
| --- | --- |
| Toolbox | Follow the [automated checks](https://github.com/Rycia/vpm/blob/main/Packages/com.rycia.toolbox/Documentation~/Toolbox.md#automated-checks). Test interactive changes in a disposable Unity project. |
| Package Exporter | Run the [exporter validation script](https://github.com/Rycia/vpm/tree/main/Packages/com.rycia.packageexporter/Tests~/PackageExporter) with `-UnityEditorPath` pointing to Unity. It creates disposable projects. |
| Website or database | From the repository root, run `python scripts/Build-Site.py dist/preview` with Python 3.10+ and an unused output folder. For website changes, also run `node --check site/listing.js`. |

If you could only run some checks, mention which ones still need a reviewer. Keep generated previews, personal settings, third-party assets and private project data out of your changes.
