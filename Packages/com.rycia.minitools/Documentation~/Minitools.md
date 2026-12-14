# Rycia's Minitools

A collection of useful tools too small to warrant their own package.

## Install once per project

1. Add [Rycia's repository](https://vpm.rycia-soulblight.net/) to VRChat Creator Companion or ALCOM using `https://vpm.rycia-soulblight.net/index.json`.
2. Manage your avatar or world project, enable the **Rycia** source and install **Rycia's Minitools** (`com.rycia.minitools`).
3. Open Unity 2022.3 or later and let scripts compile. Use the **Rycia** menu in the main menu bar. Future updates come through the same package.

If you have an older bundle containing these scripts, update it first. Keeping both copies can cause duplicate script GUIDs or menu registrations.

| Unity menu | Avatars | Worlds |
| --- | :---: | :---: |
| [Rycia → Materials & Textures → Bulk Optimize Textures](#bulk-texture-optimizer) | Yes | No |
| [Rycia → Objects → Copy Armature Transforms](#copy-armature-transforms) | Yes | Yes |
| [Rycia → Objects → Copy Blendshape Values](#copy-blendshape-values) | Yes | Yes |

Unity checks for `com.vrchat.avatars` and `com.vrchat.worlds` when scripts compile. Minitools installs neither SDK. With only the Base SDK or no SDK, all three commands stay hidden. If a command is missing, check the project's installed SDK and resolve any Unity Console compilation errors.

## Bulk Texture Optimizer

**Rycia → Materials & Textures → Bulk Optimize Textures** runs a batch operation in avatar projects. It changes texture import settings and reimports affected assets. All materials using a texture see the result.

1. Back up your import settings or commit the texture `.meta` files so you can restore them.
2. In the Project window, select a small test folder or individual files ending in `.png`, `.jpg`, `.tga` or `.psd` (lowercase). Folders include nested Texture2D assets.
3. Run the command and check the scope and texture count. **If no supported file or folder is selected, the optimizer searches all of `Assets` and `Packages`.** Choose **Cancel** if you intended a smaller selection.
4. Choose **Yes** to apply the settings. Check the Console for updated and skipped paths, then inspect representative materials on your target platform.

The rules use filenames, folders and texture types. Most textures are capped at 2048 pixels by default. Normal maps and single-channel textures normally cap at 1024. The `_hq` marker allows up to 4096 in the general rule. Android and iPhone overrides usually use half the default limit, capped at 1024.

Special rules include 128-pixel icons imported as single sprites, 128-pixel ramps and gradients, and 512-pixel cubemaps, matcaps, noise and ambient occlusion maps. Exact names such as `Body Base Color` can set a 4096 limit. Names ending in `_font` use uncompressed 2048 settings. Rules can also change mipmaps, compression and readability. Review the [full rules](../Editor/ryTexturesBulkOptimize.cs) before running across a project.

## Copy Armature Transforms

**Rycia → Objects → Copy Armature Transforms** transfers a pose or proportions between hierarchies.

1. Assign the rig to read from as **Source Armature** and the rig to change as **Target Armature**.
2. Leave the multipliers at 1 for an unscaled copy. Leave **Use World Space** off for local transforms. Turn it on to match scene-space position and rotation and derive local scale from the target parent.
3. Choose **Copy Position**, **Copy Rotation**, **Copy Scale** or **Copy All Transforms**. Review the match count. Unity Undo can revert the changes.

Matching uses exact object names, including the roots and inactive children. **Ignore Hierarchy & Match By Name** keeps the first occurrence of each duplicate name. With it off, the last matching target receives the values and later source duplicates can overwrite earlier ones. Both modes use names, so check rigs with repeated bone names carefully.

## Copy Blendshape Values

**Rycia → Objects → Copy Blendshape Values** copies current weights to one or more skinned meshes. For example, fit several clothing meshes to a body after changing its sliders.

1. Assign the source Skinned Mesh Renderer to **Base Mesh (Body)**.
2. Use **Add** or **Array Size** to create target slots. Assign one Skinned Mesh Renderer per slot.
3. Choose **Copy Blendshapes**. The result reports copied values and affected meshes. Use Unity Undo to revert.

Only exact blendshape names match. A weight of zero copies too. Missing shapes and empty targets are skipped. Target-only shapes keep their current values. The command creates no new shapes or animation clips.
