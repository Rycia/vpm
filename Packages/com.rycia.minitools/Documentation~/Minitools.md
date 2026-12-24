# Rycia's Minitools

A collection of useful tools too small to warrant their own package.

## Install once per project

1. Add [Rycia's repository](https://vpm.rycia-soulblight.net/) to VRChat Creator Companion or ALCOM using `https://vpm.rycia-soulblight.net/index.json`.
2. Manage your avatar, world or Beat Saber project, enable the **Rycia** source and install **Rycia's Minitools** (`com.rycia.minitools`).
3. Open Unity 2021.3 LTS or later and let scripts compile. Use the **Rycia** menu in the main menu bar. Future updates come through the same package.

If you have an older bundle containing these scripts, update it first. Keeping both copies can cause duplicate script GUIDs or menu registrations.

| Unity menu | Avatars | Worlds |
| --- | :---: | :---: |
| [Rycia → Materials & Textures → Shaders](#lock-relock-or-unlock-selected-shaders) | With optimizer | With optimizer |
| [Right-click → Rycia → Copy Full Path](#copy-full-path) | Yes | Yes |
| [Right-click → Rycia → Blendshapes → Copy or Paste](#copy-and-paste-blendshape-weights) | Yes | Yes |
| [Rycia → Materials & Textures → Bulk Optimize Textures](#bulk-texture-optimizer) | Yes | No |
| [Rycia → Objects → Copy Armature Transforms](#copy-armature-transforms) | Yes | Yes |
| [Rycia → Objects → Copy Blendshape Values](#copy-blendshape-values) | Yes | Yes |

Unity checks for `com.vrchat.avatars` and `com.vrchat.worlds` when scripts compile. Minitools installs neither SDK. On Unity 2021.3 LTS, standalone projects such as Beat Saber can use the avatar tools without either SDK. On newer editors with only the Base SDK or no SDK, the commands stay hidden. If a command is missing, check the project's installed SDK and resolve any Unity Console compilation errors.

## Hierarchy menu cleanup

In avatar and world projects, Minitools automatically hides three commands from the Hierarchy right-click menu when present.

- UI Toolkit → UI Document
- XR → Convert Main Camera To XR Rig
- Demigiant → DOTween Manager

Unity shares these commands with the main **GameObject** menu, where they may appear disabled. Other commands in the same submenus remain available. Existing scene objects and installed packages are unchanged.

## Lock, relock or unlock selected shaders

To prepare one avatar for upload, right-click its root in the Hierarchy and choose **Rycia → Shaders → Lock**. Check the material count and confirm. The same submenu works on selections in the Project window. You can select several objects or assets together.

| Hierarchy or Project context menu | Main menu under Rycia → Materials & Textures → Shaders | Result |
| --- | --- | --- |
| Rycia → Shaders → Lock | Lock Selected | Locks eligible unlocked materials. |
| Rycia → Shaders → Relock | Relock Selected | Rebuilds locked shaders and locks eligible unlocked materials. |
| Rycia → Shaders → Unlock | Unlock Selected | Unlocks locked materials for editing. |

The shader menus appear when Unity detects a compatible Thry optimizer and a supported shader, such as Poiyomi. Minitools works without either installed.

- **Hierarchy** selections include inactive descendants, renderer slots, component references and prefab instance overrides. Selecting one child keeps the scan inside that subtree and its referenced assets.
- **Project** selections can include materials, prefabs, clips, controllers and folders. Folders include subfolders. To process objects in a scene, open it and select their roots in the Hierarchy.
- Minitools follows serialized references, including VRCFury material swaps, controllers, animation overrides and object-reference keyframes. It processes a shared material once. Materials created only at build time have no existing asset to edit.

**Shared materials change everywhere they are used**, even when a referenced material lives outside the selected folder. Duplicate a shared material and reassign it first if you need independent settings. The commands skip unsupported shaders, embedded or non-editable materials and material variants. To change a variant's parent, select that parent explicitly. Check the Console for results.

## Copy Full Path

Right-click an object in the Hierarchy and choose **Rycia → Copy Full Path**. The system clipboard receives the complete hierarchy path, including the root, such as `Avatar/Armature/Hips`.

## Copy and paste blendshape weights

1. Right-click the source **Skinned Mesh Renderer** component header in the Inspector and choose **Rycia → Blendshapes → Copy**.
2. Right-click the target renderer header and choose **Rycia → Blendshapes → Paste**. These shortcuts also work on Hierarchy objects with a Skinned Mesh Renderer.

Copy takes a snapshot of the weights. Paste matches exact, case-sensitive names regardless of index. Zero weights transfer, missing names are skipped and target-only weights are preserved. Use Unity Undo to revert. The snapshot lasts until you copy again or Unity reloads scripts. It leaves the system clipboard free for paths.

For several clothing meshes at once, use the [Copy Blendshape Values window](#copy-blendshape-values).

## Bulk Texture Optimizer

**Rycia → Materials & Textures → Bulk Optimize Textures** runs a batch operation in avatar projects. It changes texture import settings and reimports affected assets. All materials using a texture see the result.

1. Back up your import settings or commit the texture `.meta` files so you can restore them.
2. In the Project window, select a small test folder or individual files ending in `.png`, `.jpg`, `.tga` or `.psd` (lowercase). Folders include nested Texture2D assets.
3. Run the command and check the scope and texture count. **If no supported file or folder is selected, the optimizer searches all of `Assets` and `Packages`.** Choose **Cancel** if you intended a smaller selection.
4. Choose **Yes** to apply the settings. Check the Console for updated and skipped paths, then inspect representative materials on your target platform.

### Keep credit artwork sharp

Use `splash.png` or `logo.png` for credit artwork. The optimizer checks the filename without its extension, ignoring case. It sets a **4096-pixel maximum with compression and Crunch off** for the default import and any active Standalone, Android or iOS overrides. Smaller originals keep their native resolution.

- Inside an icon folder, put the image in a `Credit` or `Credits` subfolder or beside a script ending in `CreditComponent.cs`. For example, `Menu Icons/Credits/splash.png` takes priority over the 128-pixel icon rule. These locations also support `splashsimple` and `logosimple` and accept both Sprite and Default imports.
- Outside icon folders, a Sprite named exactly `splash` or `logo` also qualifies.
- For an actual menu button, use a separate file such as `Menu Icons/Icon Logo.png`. A plain `Menu Icons/logo.png` without a credits folder or neighboring credit component also keeps the 128-pixel limit.

To restore existing artwork, select just the affected textures in the Project window and run **Bulk Optimize Textures** once. Unity reimports the original files. The optimizer cannot recover detail lost from an already downsized source file.

### Other texture rules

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
