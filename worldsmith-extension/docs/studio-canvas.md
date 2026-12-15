# Work across screens in Studio

Open a map and press **Ctrl+L** to find a room. To fix a platform at the
top edge of room 48, go to 48 and press **Ctrl+Up**. The canvas centers the
join with room 49. Choose **Terrain**, pick a block and drag over the seam.
One undo restores both rooms. **Ctrl+Down** centers the lower join.

## Move, zoom and sample

- Hold **Space** and drag or use the middle button to pan. Release to
  resume the current tool. **Shift+wheel** moves horizontally.
- Roll the wheel over the canvas to zoom around the pointer. The default
  step is 15%. Enter a percentage in the top bar or use its presets.
  **F** fits the canvas and keeps fitting on resize. **1:1** and manual
  zoom keep the selected scale. The range is 6.25% to 12,800%.
- Open the menu beside the percentage and choose **Canvas preferences…**
  for step size, direction, integer steps, center anchoring or wheel pan.
  **Ctrl+wheel** zooms while wheel pan is active. **Reset** restores the
  defaults. Choose **Apply** to keep the preferences for future sessions.
- With a drawing tool, hold **Alt** and click or drag to sample visible art.
  **Ctrl+Alt** samples the selected layer. In Terrain, Alt picks the actual
  block RGB, even on a tinted overlay. Selection tools keep Alt subtraction.
  **Inspect** keeps Alt for overlapping objects.

The bottom bar shows the room under the pointer, local pixels and world Y. World Y starts
at 0 in room 1 and decreases by 360 per room. Terrain adds the source cell,
RGB and block type.

## Pick a layout

| View | What you see |
|---|---|
| Room | One 480 × 360 screen |
| Tower | Consecutive screens, higher numbers above the current screen |
| World | The stack plus each visible row’s authored left and right links |
| Side by side or above and below | A pinned comparison with any other room |
| Atlas | An overview for navigating longer maps |

Drag a room from the list to a side of the canvas for a horizontal
comparison, or to the top or bottom for a vertical one. The two comparison
buttons also accept a room number. **Sync** links pan and zoom. Turn it off
to navigate the panes separately. Click the pinned room to swap focus.
Return to **Room**, **Tower** or **World** to end the comparison.

Layouts don't change the map or add a transition. A dashed amber edge marks
a one-way link, a repeated destination or a possible route. The **Inspect**
button on the playback strip lists dynamic candidates. The side preview
uses the pinned candidate if available, otherwise the lowest numbered one.
Vertical portal destinations remain in the list. The tower keeps its
original order. Play the map to test route conditions and random choices.

## Organize room layers

Open **Layers** on the right, or click the layer name above the canvas
during Play. The folders follow the game's drawing order, with Foreground
at the top. Expand a folder to see its art and the objects in this room.

1. Click **+** beside Midground to add a transparent layer. Paint on it,
   then right-click the layer to rename it, change opacity or duplicate it.
   The existing room image appears as **Base art**.
2. Drag a layer onto a folder to move it to the top. Drop it on the upper
   or lower half of an art row to place it above or below that row.
   You can also use **Move to**, **Move up** and **Move down** in its menu.
3. Use the eye to hide an entire folder, a category such as **Hidden walls**,
   or one placement. Expand a category and select a visible object to inspect
   it. **Objects** hides all objects and effects. **Reset** clears the filters.
   Folder and category switches apply across the open map. Each placement
   switch applies in its own room. Hidden objects can't intercept a canvas click.
4. To keep unfinished artwork out of the game, right-click the art and choose
   **Exclude from export**. The layer stays editable as a draft. Click its eye
   to see it again, or choose **Include in export** to put it back in the map.

Eye switches only affect the editor preview. They don't change the linked
game or write into the map. On save, Studio stores the editable layers in
`.worldsmith-extension/studio/room-<number>.wss`. Keep that directory when
copying a project. Each of the three folders supplies one 480 × 360 image
to the game. Props, scrolling images, NPCs, weather, camera effects and
other objects remain separate. References and collision stay outside the
three images. Projects that generate their art still own those images.

### When artwork extends beyond collision

For older maps without a declared MapLayout, Studio also looks for numbered
room images, props, scrolling images and saved layer files. If these reach
past the last collision cell, you can still open and edit those rooms.
The navigator marks them **Art only**. Click **Extend** under the room list
or use **Map → Project → Screen count and resolution** to create a separate copy before
testing or exporting. The extra rooms start with empty collision. Recover
the original collision from a complete source map if you have one. An
explicit MapLayout or source generator determines its own room count.

## Paint and inspect terrain

**Rectangle** fills whole cells by default. Change **Filled** to **Outline**
to draw a border. Studio remembers the choice separately for each shape and
mode during the session. Right-drag a terrain rectangle or ellipse to erase
with the same shape. A preview shows dimensions in cells and pixels. Use
[Trajectory](studio-jump.md) to check where a jump will land before starting Play.

Open the collision dropdown separately from the drawing tool. Hold **~**
to temporarily toggle the overlay. **Grid** adds cell lines.

| Display | Use it for |
|---|---|
| Off | See the artwork and running scene |
| Overlay | Compare patterned blocks with dimmed artwork. Adjust opacity here |
| Only | Isolate the same color key on a dark field |
| Raw | Check the stored pixels, including magenta air |
| Contact | Inspect the outer edges of native solids and the line segments of native slopes |

The solid preview is turquoise, ice has bright stripes, water has waves and
fake blocks use purple checks. Pink hatching marks an unknown RGB. Red and
yellow stripes flag a possible provider conflict in Studio’s bundled block
registry. The picker always reads source pixels on the collision layer.
Preview colors never replace those pixels.

Choose **Mod blocks and custom RGB** to filter by RGB, status, assembly,
factory or Workshop ID. Type a custom six-digit RGB and choose **Select**.
**Label** saves a local name for a swatch. Leave the name blank to remove
it. This doesn't register a gameplay behavior.

- **Known** means there's a catalog entry. Installed DLL versions appear
  when available. Run Play to check Workshop subscriptions.
- **Unavailable** means the local scan couldn't find a matching assembly
  or it doesn't satisfy the declared minimum. Check the project's
  [requirements](studio-play.md#mod-dependencies).
- **Conflict** means several catalog entries use the same color. Inspect
  which providers the map loads before painting.
- **Unassigned** means there's no matching catalog entry. **Suggest room
  RGB** excludes the catalog, your local labels and this room's collision.
  Verify other rooms and custom aliases before assigning the suggested RGB.

In **Contact**, zoom in to see the thin white contact lines. Studio checks
the four neighbors of a red slope in Jump King's order, including support
across the top or bottom of a room. It also reads explicit slope aliases.
Changing a supporting cell or undoing its removal updates the adjacent
room. The stored red block stays unchanged.

The installed game uses the same diagonal for `BottomLeft` and
`BottomRight`. Their normals differ. Contact follows the game's line
segments. The regular overlay shows the intended corner. Water, wind
zones and fake blocks have no blocking edge here. Unresolved mod blocks
and unsupported slopes stay out of the contact lines. Inspect their
actual behavior in the live game.

## Draw a ramp or polygon

Choose a block or paint color, then open **Ramp or polygon** on the
active layer. Drag the corners of the starting triangle. Click an empty
spot to insert a corner along the nearest edge. Right-click a corner or
select it and press Delete to remove it. Keep at least three corners.

Use the X and Y boxes for the selected corner, or paste all the vertices
as `8,48;56,24;56,48`. The arrow keys move one pixel at a time. On
collision, hold Shift to move by one block or enable **Snap** to stay
on the cell grid. **Flip X** and **Flip Y** reverse the shape within its
current bounds. Use the wheel to zoom and middle-drag to pan.

Switch between **Filled** and **Outline**. Toggle **Handles** to see
the result without construction lines. The preview honors the active
selection and expands touched terrain cells to their full size. The
slanted guide describes your drawing. The selected block still determines
the game's collision behavior. **Apply** creates one undo step. Cancel
discards the preview.

## Move a selection across a seam

Strokes, shapes, rectangular and oval selections, lasso, contiguous fill
and selection moves can cross the visible stack and reciprocal side links.
The editor matches the layer name, group and role. Use **Stay in room** to
confine a gesture. Tiled brushes, global fill, the wand, comparison panes
and dashed link previews stay within one room.

Select the area and drag with **Move**. Arrows nudge artwork by one pixel.
On terrain they use one cell, stepping by the larger grid when crossing
between resolutions. Each room keeps its own resolution.

For example, one 8 × 8 solid block becomes 64 single-pixel cells in a
fine-grid room. Moving it back works if all 64 pixels are selected, have
the same block color and land on a complete 8 × 8 cell. The same rule
applies to every cell the selection would cover.

**Orange stripes** mark a partial cell or a mix of colors that the
destination can't store. **Red stripes** mark a locked layer, a missing
layer or a move beyond the displayed rooms. Adjust the drag until the
stripes disappear. Releasing over a warning leaves the entire selection
in place. Zoom out to bring another room into view. The canvas can show up
to 24 distinct rooms at once.

## Preview a scene

The main canvas shows native props, scrolling images and scene objects
while you draw. **Object guides** toggles the object pass. Use **All object
anchors** to see placement guides. In **Scene**, choose **Inspect** and
click an object, Shift-click to toggle another, or drag an empty area to
select a group. Drag a selection or use the arrow keys to move it. Objects
that share a transform move together. **Make unique** stages a separate
image for a placement. A prop also gets its own settings. Split a shared
or indexed controller first.

The playback strip has play, pause, single ticks, seek, speed, loop length
and reset. **Enter 48** simulates entering room 48 at the current time.
Moving the camera or viewing room 49 doesn't trigger its entry. **Event**
accepts a controller or effect ID. You can also enter the name of an
unconditional rule event with a restart or effect action. In Scene inspect
mode, Ctrl-drag the player guide to move the preview player and sound
listener. Drag left or right to turn its hand and flashlight. **Player
guide** also accepts an exact top-left position. A live connection supplies
actual player coordinates.

The Atlas and pinned comparison use the main preview's time, visits and
explicit events. Each visible room has its own camera center, so you can
check parallax and lamps over a join without triggering a gate. Start
playback with collision off and leave Inspect to preview camera zoom,
shake and flips. Pause to return to the editable view with a framing guide.

| Source | Canvas preview |
|---|---|
| Native props and scrolling strips | Row-major sheets, FPS or individual durations, flips, negative scroll, axis, wrap, pass overrides, tint, offset, scale and rectangular clips |
| Native actors and atmosphere | NPC and merchant positions, NPC busy animations, ravens, world items, messages, hidden walls, weather and screen shake |
| Animation controls | Entry, first entry, visibility and events, delays, frame ranges, manual frames, once, loop, ping-pong and reverse. Random starts use a stable preview seed |
| MME | Included XML, bundled and custom presets and recipes, room templates, placement overrides, transforms, bindings and temporary effect values |
| Animation | Shared tracks, numeric, color and vector keys, easing, delays, repeats, spin, orbit, paths, oscillation and noise |
| Graph | Player anchors, facing, camera center, screen and time inputs, scalar and vector math, conditions, curves, color interpolation and constant-rate integration |
| Lighting | Radial and wide lights, cones, near clipping, source width, pulse, flicker, scatter, shadow softness, silhouette and polygon blockers, flashlight and multiple darkness reveals |
| Surfaces | Clipped upright mirrors, water and puddle projections, alpha masks, additive materials, mesh motion and particles |
| Camera | Focus, zoom, shake, mirror, letterbox, fade, flash and iris |
| Platforms and sound | Explicit platform paths and waits, sound radii and listener guides. Use **Audio** for playback |

The preview repeats the same shake at a given time so you can scrub it.
The game's shake varies. Use Play to check dialogue, NPC reactions,
progression and the final rendering of MME text.

Studio uses the open image or staged PNG before the saved sheet. Try this
inside a `MappingSettings` root to check two rooms and a mirror.

```xml
<Screens numbers="12,13">
  <Light preset="ceiling-lamp" position="178,104" />
  <Light preset="ceiling-lamp" position="318,104" />
  <Mirror preset="wall-mirror" rect="166,175,95,31" offset="5,-6" />
</Screens>
```

Place the guide at `180,182`. Move it across the mirror. Its reflection
stays upright and clips at the glass. The player guide, its mirror copy
and its shadow share one pixel silhouette. The offline guide uses the
installed King's standing pose. Live supplies the current pose and equipment
when available. See [Design a jump](studio-jump.md) for the distinction
between a visible pose and the hitbox. Lights use MME's falloff profiles, ray count
and source samples. Smoothing, water distortion, complex meshes, particles,
material blending and camera grading are approximations.

Use the playback strip’s **Inspect** button for missing files, unsupported
signals and effects. Check the actual animation pose, gameplay conditions,
stateful graphs, shader output, mod materials and camera stitching under
**Play** in the game.

## Listen to a sound

1. Switch to **Scene** and select **Inspect**. Open **Audio** on the
   playback strip. The left column lists scene placements on this screen.
   The right column lets you play a source file directly or open audio XML.
2. Select a placement and raise **Volume**. The panel always opens muted.
   Set **Loop** to keep a short sound playing while you check its range.
3. Ctrl-drag the player guide past the source. Watch the distance, output
   level and left or right balance. **Stop** releases the sound. Closing
   the panel also stops playback.

Select a placement to hear its authored volume and pan. The raw file plays
centered. Stereo uses both distance and horizontal separation. Distance
keeps manual pan, pan-only keeps its level, and ambient uses 35% of the
stereo pan movement. A global sound keeps its volume and balance. Studio
uses the inner and outer radii, minimum volume, custom or built-in falloff,
pan range and strength. A camera listener uses the view center. For
cross-screen audio, a room above the player is 360 pixels higher.

The monitor opens one local WAV, MP3 or WMA at a time. If only a compiled
XNB is available, check it in the game. Windows playback is an audition.
Use **Play** to check actual triggers, occlusion, mixer buses, filters,
pitch changes and fade timing.
