# Worldsmith Studio

Start `WorldsmithStudio.exe` on Windows x64 with .NET Framework 4.8. The
portable launcher `WorldsmithExtension.exe` also opens Studio. You can draw
without a game installation. Keep the whole package together. Open
[Projects](studio-projects.md) to create a map, skin, set, tileset or mod.
Choose **Workshop → My Workshop items** to [find a previous upload](studio-play.md#find-a-previous-upload).
Keep Worldsmith installed for its compiler and templates. To open the
classic editor separately, start the launcher with `--classic`.

[Rooms and animation](studio-canvas.md) · [Objects](studio-objects.md) · [ASE exchange](studio-exchange.md) · [Surface recipes](studio-surface.md) · [Design a jump](studio-jump.md) · [Play and export](studio-play.md) · [Live editing](studio-live.md)

## Update Studio

Choose **Help → Check for updates…**. Studio checks GitHub in the background
when it starts. Clear **Check on startup** to check manually. The classic
editor shares this preference. Stable builds offer only stable releases.

1. Click **Update** in the toolbar when a new release is available, or open
   the same panel from **Help**.
2. Choose **Download update**. Studio checks the ZIP's SHA-256 digest and
   verifies each file against the package manifest in a separate folder.
3. Stop any running test, finish your build or upload and choose **Restart Studio**.
   The normal save prompts still apply. Canceling one cancels the restart.

Both launchers use the selected version on later starts. To open a previous
installation directly, run its `WorldsmithStudio.exe --ignore-updates`.

## Fix a seam and try the jump

1. Open the map folder. With **Ctrl+L**, type the lower screen number and
   press **Enter**. Use **Ctrl+Up** to center the seam with the next room.
2. Choose **Terrain → Rectangle**. Drag across the boundary to make a filled
   platform. Right-drag erases it. Select **Trajectory** or press **J** and click at the king's
   feet. Right-click a target ledge and adjust **F** to test a landing.
3. Press **Enter** on the terrain canvas to play the preview. Click **Enter** with
   the screen number on the time bar to simulate a player entering it.
4. Choose **Play → Check map** to check assets and compile. Once Steam is
   running, point where the player's feet should go and press **Ctrl+F5**.
   The game opens on the right. **F7** takes control. **Shift+F7** returns to
   the canvas. **Shift+F5** retries. Use **F6** to hide or restore the view.
5. Press **Ctrl+Z** to undo the stroke on both sides. Check **Changes**
   and save only when you're ready. Navigation and Play leave source files
   alone.

## Draw a sprite

1. Use the blank 64 × 64 canvas, press **Ctrl+N** for another size or drop
   an image on the window. **Ctrl+K** searches tools and commands.
2. Pick a swatch or type a hex color and press **Enter**. Use **B** for the
   pencil, **E** to erase, **G** to fill and **I** to pick. Right-click a
   swatch to set the secondary color. Right-drag on the canvas to paint with
   it. **X** swaps colors. Hex accepts `#RRGGBB` or `#AARRGGBB`.
3. Hold **Alt** to sample the visible image or **Ctrl+Alt** to sample the
   active layer. The wheel zooms around the pointer. Pan with the middle button or hold
   **Space** and drag. **F** fits the canvas. **Tab** hides the side panels.
   **View → Split preview** pins a drawing in an independent window.
4. **M** selects a rectangle, **L** a lasso and **W** a connected color.
   Hold **Shift** to add, **Alt** to subtract or both to intersect.
   Move pixels with **V** or the arrow keys. **Ctrl+D** clears selection.
   **Ctrl+Z** and **Ctrl+Y** undo and redo document edits.
5. Press **Ctrl+Shift+N** for another layer. The left dot changes visibility for this view,
   **L** on the layer locks pixels and **α** protects transparency.
   **Layer properties** controls visibility in exports, group, opacity and blend. Use
   **Layer → Mask from selection** to hide pixels without erasing them.
   A reference appears over the canvas but stays out of normal exports.
6. **Ctrl+S** saves a Studio drawing. Keep the `.wss` as your editable
   original. A simple, single-layer PNG can save in place. Use **Export PNG**
   to write the current frame as a flat image.

### Brushes, tiles and color

Use **[** and **]** for brush size. **Soft** feathers a color brush in RGBA.
**Pixel perfect** removes one-pixel corners in a pencil stroke. Hold **Shift**
for a square, circle or snapped line. Drag the curve along its bend. Use
**Edit → Polygon** to enter precise vertices. Set the grid size and guide
coordinates in **View**. **Edit → Brush presets** saves settings locally.
**Toggle pen pressure** varies the brush size with pen pressure during a
stroke. The selected size is the upper limit.

For a repeating tile, enable **View → Tile and wrap strokes**. Select the tile
and use **Edit → Brush from selection**. **T** stamps it on a grid aligned to
the image origin. **Transform stamp** rotates or flips the brush. To replace
matching tiles, keep the old brush, paint a new tile, select it and choose
**Update matching tiles**. This compares pixels on the current layer and
frame.

For persistent links choose **Edit → Link matching tiles**. Enter the width
and height of a grid cell. Matching artwork on this layer shares a tile
across frames. Hover to read its number. Select complete cells and use
**Fill with linked tile** to place more copies. Painting one updates the
others. **Make tiles unique** detaches the selected cells. If one stroke
changes copies in different ways, Studio detaches those edits to keep
both results. **Release tile links** keeps the pixels and clears the links
on this layer. Save the original as WSS before resizing or exporting to ASE.

**Color → Indexed mode** uses a transparent entry at zero and up to 255 more
entries. If needed, extract a palette and quantize before converting. To keep
two equal colors independently editable, duplicate a palette entry, click
the desired swatch and paint. **Edit palette entry** recolors that index.
Return to RGBA for soft brushes and layer merging.

## Bring artwork into a room

On an editable map, use **+** beside **Midground** to paint above the
existing image. Add as many layers as you need within the drawing size
limit. **Background** and **Foreground** work the same way. Drag art to
another folder or right-click it for layer properties and export options.
Studio keeps your [editable layers](studio-canvas.md#organize-room-layers)
and gives the game a single image per folder.

Click the area name above the room list or press **F2**. Open **Map → Areas**
to edit the range. **Map → Text & languages** finds a name or line across the map. Use **Map → Text and story → Credits**
to edit the ending credits. **Map → Map settings** brings the title, tags,
start and all three ending slots together. **Tools** searches the complete
list of map and project editors. Use **Ctrl+K** to find a command by name.

See [map mods and translations](studio-mods.md) to link a lever, edit a translated
area or choose dependencies for Play.

Drop a PNG or GIF onto the room canvas. Choose a placement or a separate
drawing. On an editable native map you can also add an artwork layer. For an animated placement, use a GIF, split a PNG
into equal frames, or supply matching PNG and JSON sheet files. A scrolling
image repeats and moves in its own drawing pass. A prop stays anchored
unless controlled by a script or scene. See [import options](studio-exchange.md)
for native limits.

## Animate a prop

- Use **+ Frame** for a blank frame, **Duplicate** for independent copies
  and **Link** to share drawings across frames. The arrow marks linked cels.
  Click a cel and press **Unlink** to detach only that drawing.
- Double-click a cel or use **Frame → Cel properties** to change its X
  and Y offset and opacity (0–255). Set the first and last frame to apply
  those values across a range. A linked drawing can move without moving
  its other uses. **Bake cel positions** crops moved artwork to the canvas
  and writes the visible positions into this layer's pixels.
- Click the duration or tag to edit a frame range. **Enter** plays the
  animation. Try **Onion**, **Tag loop** and **Ping-pong**. **Edit → Move
  frame range** moves the active layer across several frames. Linked cels
  change together even if another use is outside the range.
- **Frame → Split sheet into frames** reads equal cells in row order.
  **File → Export sheet + JSON** writes positions, durations, tags and named
  slices with pivots. Choose **Trim all frames together** to remove a common
  transparent border. The JSON \`source\` object records the crop origin
  and original dimensions. Slice coordinates still use the original canvas.
  Enter a preset name to reuse columns, padding and trim options. A name
  you've already used updates that preset. Native prop sheets keep full
  cells. PNG sequences and GIF export are also available.
  GIF uses palette colors and rounds timing to centiseconds.
- With a room and a sprite open in separate tabs, select the sprite and
  choose **Map → Objects → Make native prop**. Enter a new type and the placement in
  room pixels. Save the map to write its staged PNG sheet, prop settings
  and placement together. Studio writes per-frame timing for clips with
  different frame lengths.
- To repaint a shared texture, choose **Map → Objects → Native objects**, pick
  the prop or scrolling image and choose **Animate**. Use **Update sheet**
  to stage the shared PNG for all placements. Save the map to write it. Dimensions, frame count and
  timing in the map stay unchanged. Save a separate WSS to retain layers.

### File exchange

Keep the original ASE file. Read the [format table](studio-exchange.md)
before moving a drawing between editors. Studio keeps per-cel positions,
opacity and links in WSS and supports a subset of ASE. The current WSS
writer uses version 3. Studio still reads versions 1 and 2. Keep a copy
before opening a drawing on an older build.

To export sheets without a window, specify a destination and one or more
drawings. Existing output names cause the command to fail.

```powershell
.\WorldsmithStudio.exe --export C:\Art\Sheets C:\Art\lamp.wss C:\Art\gate.wss
```

## Arrange the editor

**Ctrl+Tab** and **Ctrl+Shift+Tab** cycle through open tabs. **Ctrl+K**
searches actions, tools, rooms, dialogue and scene objects. Type part of a name, use the arrows, then press **Enter**.
Press **Escape** to cancel. Choose **View → Keyboard shortcuts** to reassign
a command. Clear the field to remove the binding. **Shortcut profiles**
imports and exports local `.keys` files or restores defaults.

Drag the dividers beside the room list and inspector to resize them.
**Mirror panels** swaps sides. Studio remembers both widths and the side
when you close the editor. **Reset layout** restores the original widths.
In a narrow map window, choose **Rooms** or **Inspector** in the top bar.
**F4** switches between them.
**Ctrl+L** opens the navigator and focuses its search box. Press **Tab**
from the canvas to hide the panels.

## Find a Worldsmith tool

Choose **Tools** in the top bar. Type a name or browse by task. **Ctrl+K**
finds individual commands too. The list follows the active document.

| Task | Where to start |
| --- | --- |
| Change map settings, area names, credits, endings or wardrobe entries | Project |
| Edit props, art layers, scrolling images, hidden walls or items | Screens |
| Find weather, particles, music or background sounds | Atmosphere |
| Paint collision, set up tiles or generate art | Terrain and tiles |
| Place a recipe, repeat selected objects, edit a rule or open the source | Scene → Add…, Repeat in rooms…, Scene logic or Mapping XML |
| Preview a jump, run a test, inspect a session or build a map | Play and build |
| Configure providers or use project-specific tools | Extensions |
| Create a character, edit dialogue, change the start or ending, or draw snow spans | Screens |
| Create or reopen a project, [edit a tileset](studio-tilesets.md) or locate the installed tools | Projects |
| Find and update previous uploads | Workshop |

Most map edits stay in the Studio draft. Some entries filter project files
for a specific resource. Apply text edits before switching panels. The
**Projects** and **Workshop** groups are available without a map.

## Edit a map

Open a folder, `level_settings.xml` or `mapping_settings.xml`. For a new
source map, choose an empty folder. A width of 60 uses standard collision.
Widths 120, 240 and 480 create finer MME layouts. New projects are starting
points. Supply artwork, a playable spawn, endings and any required assets
before distributing them.

The navigator shows every screen in the project. Type a room number or
area name with **Ctrl+L**. Use **Alt+Left** and **Alt+Right** for history.
**Ctrl+Shift+D** bookmarks a room for the session. Use the star by the search
box to filter bookmarks. The first screen is 1. Each room uses 480 × 360 game
pixels. **Atlas** loads visible rows on demand. Drag a room from the list to
an edge of the canvas to compare it alongside the current one. See
[room views](studio-canvas.md) for seams, controls, timing and preview limits.

Each project occupies one tab. Its history includes other screens, scene
sources and staged assets. **Changes** compares saved and draft revisions and
can revert individual resources. Reverting one part of a prop can leave an
incomplete reference. Run **Check map** before testing.

| Workspace | What to do |
| --- | --- |
| Draw | Select Background, Midground or Foreground. Add layers in that pass. Save to composite the pass to the native PNG. |
| Terrain | Pick a block or search the RGB registry. Pencil, line, fill, polygon, selection and move follow the room's cell size. A custom RGB needs a game or mod implementation. The registry lists known owners, not installed mods. |
| Jump | Pin the feet, choose a direction and adjust F. Pick a target to see intervals and misses. |
| Logic | Edit an existing rule or add a counter with a linked room event. |
| Scene | Drag to place a light or sound with a radius, a mirror or water rectangle, a zone or a camera path. **Inspect** moves direct placements and props. Click an anchor or select its row to edit it. |

[Surface recipe](studio-surface.md) generates a Midground layer from occupied collision cells.
Use a separate layer for retouching. Run the recipe again after changing the
geometry. A polygon rasterizes into whole cells. It doesn't change the game's
sliding or landing physics. Standard red slopes depend on the neighbors.
**MME slope brush** creates an explicit slope alias on a pixel map. Check
[layout and mod requirements](index.md#pixel-collision-with-level) before
testing. To change the screen count, atlas arrangement or collision
resolution, save the map and choose **Screen count and resolution** in
**Tools → Project**. **Create copy** writes a separate editable project.
Review the converted cells and references to other rooms before playing.

### Put the same lamps on ten screens

On room 1, choose **Scene → Add…**, search for `wall-lamp`, check **Keep
placing** and choose the preset. Click three positions and press **Escape**.
Shift-click the lights in Inspect or drag a selection around them. Choose
**Repeat in rooms…**, enter `1-10` and choose **Shared settings**. Check
the preview for 30 lights including the originals, then apply. Open their
shared definition to change the color. **Make local** detaches one light.
See [object controls](studio-objects.md) for recipes and placement handles.

**Scene → Inspect** lets you select an animated placement and choose
**Play once on entry**. **Map → Objects → Native objects** lists native objects. Choose **Controller** next to
an animated prop or scrolling image, then **screenEnter** and **once**
to restart it on entry. Choose a drawing pass if needed. Save the map and
build it with a compatible MME and JK Runtime.

Select objects directly in **Scene → Inspect**. The inspector shows the
fields on the selected element. Use **Apply** to update the draft. **Source**
opens the owning XML. **Make unique** stages a separate sheet and retargets
one placement. The time bar plays native sheets, scrolling planes and a
subset of MME. **Inspect** on the time bar lists preview gaps.

**Map → Objects → Transitions** and **Moving platforms** open panels for adding or
editing side links and platform definitions. Use **Source** for nested paths
and advanced rules. **Project files** searches artwork, audio and XML. Select a resource to
see its preview and **Used by**. Double-click a use to visit the owning
placement or file. Generated or dynamic references can be absent. Capture
text edits with **Apply** before leaving an editor panel.

### Build and test

[Check the current map and run it](studio-play.md) without opening the
classic home. The [game view](studio-live.md) shows frames from the test
process beside the canvas. Open its **•••** menu for Follow, actual collision,
session details and window controls. Drag the divider to resize both halves.
Double-click to equalize. Choose **Publish** beside Play to open the map's
build and upload panel. Review the destination and file changes before confirming.

## Storage and recovery

Open [Build storage](studio-storage.md) from **Play** or **File** to see
disk usage, move future test builds to another drive or clear compiled
files. Recovery and editable drawings keep their existing locations.

- Studio keeps editable room layers in
  `.worldsmith-extension/studio/room-N.wss`. Keep that folder with the source
  project. It stays out of compiled packages. If a pass PNG changes outside
  Studio, back up both versions before choosing which source to keep.
- Studio checks each source revision before saving. It can merge changes
  to different collision cells, XML attributes and uniquely identified
  elements. If edits conflict, keep the draft and compare the external
  version before reloading. Each save stages replacements and records a
  rollback journal. Studio checks unfinished saves at startup.
- Dirty tabs get local recovery copies every 45 seconds. Use **File → Recover
  drawings**. For a map, open the unchanged original project before picking a
  checkpoint. Studio groups recovered rooms from one session. It asks the
  original provider to validate each patch again and compares the output
  with the checkpoint. A changed input or different result stops recovery.
  Keep an independent project backup.
- Shortcuts, recent paths, brush settings and recovery copies live under
  `%LOCALAPPDATA%\WorldsmithExtension\Studio`. Undo history stays in memory.
  A document supports up to 16,384 pixels per side and 67,108,864 pixel
  slots across all layers and frames.
