# Worldsmith Extension

Open [Worldsmith Studio](docs/studio.md) to draw sprites, animate props, paint collision and arrange MME scenes. Start with [projects and templates](docs/studio-projects.md), [tilesets](docs/studio-tilesets.md), [object editing](docs/studio-objects.md), [animation previews](docs/studio-canvas.md), [jump prediction](docs/studio-jump.md), [translations and Switch Blocks](docs/studio-mods.md) or [live editing](docs/studio-live.md).

Use **Workshop → My Workshop items** in Studio to [manage earlier uploads](docs/studio-play.md#find-a-previous-upload). Keep Worldsmith installed for its templates and compiler.

Worldsmith Extension adds project folders, one-click in-game testing and Steam
Workshop uploads for maps, skins, sets and mods. It works with the regular
Worldsmith release, so publishing no longer requires switching to Legacy.

It also speeds up startup and previews, fixes MP3 compilation, keeps unknown
props intact and backs up assets before replacing or deleting them.

Paint pixel collision in one image through Mega Mapping Expansion's
`level+` format, originally introduced by Zebra's More Block Sizes. See
[pixel collision](docs/index.md#pixel-collision-with-level) for setup and dependencies.
The **Moving platforms...** editor configures MME platform colors, routes, waits, groups and graphics, with a collision overlay and animated preview. See [moving platforms](docs/index.md#moving-platforms).

The **Transitions...** editor validates random screen pools and switchable
routes, with seeded previews. Players need MME 1.0+ and JK Runtime 2.1+ for
[dynamic transitions](docs/index.md#screen-transitions).

Use **MME scene...** to place lights, sounds, mirrors, water, sensors and camera
paths on a room image. [Scene placement](docs/index.md#place-mme-scenery) covers
the XML preview, undo and backups. Choose **Edit room** for multiple selection, copying, effect previews, dialogue testing and the MME 2.3 map audit. These placements need MME 2.3.1+ and JK Runtime 3.0.0 or newer.

Open [Native Objects](docs/index.md#control-existing-objects-with-mme-21)
to inspect a saved prop, scrolling image, hidden wall, NPC or item and copy
its controller to a scene. The new playback options require MME 2.1.

Use [Logic & motion](docs/index.md#add-mme-logic-and-animation) to set up
conditions, counters, state changes and restrictions. Preview keyframes before
inserting the XML. These tools require MME 2.2.0 or later.

[Download Worldsmith Extension 0.3.2](https://github.com/anyalink99/jump-king-mods/releases/tag/worldsmith-extension-v0.3.2)
[User guide](docs/index.md) | [Fixes](docs/fixes.md) | [Changelog](CHANGELOG.md)

## Build sprite sheets for MME

Use `<Animation id="bird" src="images/bird/*.png" fps="12" loop="true"/>` in the map's MappingSettings and add `<Sprite animation="bird"/>` inside a Screen. Use equal-sized PNGs with zero-padded names. The map build sorts names in ordinal order without regard to case, writes a shared atlas under `mme-assets` and updates the XML in the built copy. The editable source stays unchanged. MME 2.5.0 or later reads the result. A cached build can reuse a sheet when the ordered image bytes match.

## Install

1. On Windows x64 with .NET Framework 4.8, extract the ZIP into a writable folder. Keep the files together.
2. Run `WorldsmithStudio.exe` or `WorldsmithExtension.exe`. You can draw without Steam.
3. For builds and tests, install Jump King and Jump King Worldsmith through Steam. Use **File → Studio settings** if you need to locate either executable. Choose **Tools** to find project and scene controls.
4. Install JK Runtime for [live editing](docs/studio-live.md). Press **F5** for the map's spawn, then **F7** to take control without moving the player.

## Updates

Open **Help → Check for updates…** in Studio. The [update panel](docs/studio.md#update-studio)
shows your installed version and lets you turn startup checks on or off.
If you use the classic editor, choose **Extension updates** on its home page.

Moving from Preview 21 or older requires a manual download of the complete ZIP.
Extract it into a new folder. Those versions don't recognize the bundled platform PNG.

## Using the classic editor

Run `WorldsmithExtension.exe --classic`. Choose **Open project...** on the Worldsmith home page or drag a project folder into the
window. **Recent** and **Favorites** make it easy to reopen projects.

Source projects open for editing. You can test or publish a compiled package as
it is, or copy it to a separate folder to recover editable images and audio.
**Test in-game** starts the map in Jump King. **Build / Workshop** in project
details prepares an upload or updates an existing Workshop item. The Workshop
pages also open your items' linked folders and update their files. Existing folder
links from Legacy are recognized automatically.

See the [guide](docs/index.md) for mod projects, recovery limits and
[large-map support](docs/index.md#large-map-support).
For maps beyond the standard 13 by 13 template, enlarge the collision source
and set its authored count in **Build / Workshop**. See
[map expansion](docs/index.md#add-screens-beyond-13-by-13) for atlas and strip
dimensions, screen numbering and the compiled format.
[Development](docs/development.md) covers building from source and the supported
Worldsmith version.
