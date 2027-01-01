# Edit objects in a room

Choose **Scene** and **Inspect**. Click a placement to edit its properties
on the right. **Apply** updates the draft. Drag a placement to move it.
Shift-click to add or remove a selection, or drag an empty area to select
several objects. Shared transforms move once per gesture.

- Alt-click cycles through overlapping placements, starting with the smallest.
- Double-click opens the selected element's XML. **Source** opens the whole file.
- **Transform** edits a linked pose. Other placements using it move too.
- **Repeat in rooms…** copies the selected placements to a range of rooms.
- Ctrl-drag positions the preview player without adding anything to the map.

Press **Enter** or choose **Focus** to edit the selection in place. Other
objects and artwork dim. Canvas clicks and marquee selection stay inside
the focused group. You can still drag, nudge, edit properties or double-click
to open XML. Choose a smaller selection and press **Enter** again to narrow
the group. **Escape** or **Done** restores the previous selection one level
at a time. Your edits stay in the draft. Changing tools or rooms exits focus.

## Play a gate animation when the player enters

Select the gate or find it in **Native objects**. Click **Play once on entry**.
Studio uses the native placement's room, type and position to create an MME
controller with `startOn="screenEnter"` and `playback="once"`. The same
action works on a scrolling image. The native texture needs animation frames.
Use **Animate** to edit the sheet.

If a direct controller already exists, the action updates its playback settings.
For shared controllers, open the source and check every affected placement.
Start a test with Mega Mapping Expansion enabled to check the result in-game.

## Find an asset

Open **Project files** and type parts of a filename or folder. Star a file
to pin it for this project. **Favorites** limits the list to your pins.
The preview uses unsaved sheets and staged images. Select a WAV or MP3 and
raise the preview volume before pressing **Play**.

Double-click a **Used by** row or press Enter to visit the room and select a
placement. If Studio can only resolve the file, it opens its XML. The index
reads direct native references and MME paths and asset IDs, including draft
XML. A dynamic or generated reference may have no entry. Use the refresh
button after making edits. **Open** returns to an existing sheet tab or
opens the appropriate image, XML or audio editor.

## Adjust a moving platform

Select a platform on the canvas or click **Path** in **Moving platforms**.
The hollow dot marks the authored starting position, even during playback.
Drag it to move the entire platform, including its parts. Drag a filled dot
to move a waypoint. Editing an axis endpoint converts the motion to points
and preserves its timing. Each drag is one undo step.

Use **+ Point** or **− Last** in the inspector. A motion needs at least two
points. A shared motion affects every platform using that motion. Open its
**XML** to edit individual waits or change playback. Color range markers
require a two-point motion.

## Add a recipe or logic

Choose **Scene → Add…** or **+ Add…** in **Objects**. Search by task, type
or ID. Compare a basic tool, a preset and a recipe. A project definition
shows its file. Star a favorite or search for `recent`. **Definition**
shows the original XML. **Copy to project** creates an editable definition
with a new ID. Existing placements keep their original definitions.

- Click for a point. Drag for a region. Use **Coordinates…** for precise
  values. **Snap** follows the drawing grid.
- Choose `surface-reflection` for a polygon. Click its corners and choose
  **Finish polygon** or click the first vertex again. Drag a corner in
  Inspect to reshape it. Drag the yellow anchor to move the whole shape.
- Choose `precipitation` for rain. Drag its area and adjust the rate or
  velocity in Properties. The reset arrow restores the inherited value.
- Use **Keep placing** for repeated clicks. **Escape** cancels the next
  placement without writing it. A nonspatial preset opens its settings or
  adds the configured effect directly.

For a texture argument choose an asset ID or a project PNG. Studio reuses
an existing asset at that path or adds its definition when you apply.
A WAV can be auditioned in the picker. Test compiled XNB audio in Play.

Studio looks for a vector feeding a transform's position. For a custom
recipe with several possible anchors, choose a vector or **Form only**.
You can put `<!-- studio:anchor=basePoint -->` inside the recipe to name
the vector. A recipe without a screen parameter keeps its own scope.

### Find an object again

**Objects** stays open above Properties. Search by layer, type, ID, recipe
or source. Switch between **This room**, **Whole map** and **Inactive**.
**Hidden** includes objects hidden by editor layers. Selecting one keeps
the visibility setting intact. Global and dynamic entries can appear in
several rooms. A generated part points back to its authored instance.

Choose **Reveal** to frame a placement or open its source. For example,
search for `follow-offset` to edit the origin of a transform with no sprite.
Follow **Used by** to the objects using the exported transform. The left
arrow returns to the previous selection. **XML** opens the selected record
and **Source** opens its file. Scene notes identify missing includes,
cycles and ambiguous IDs.

### Repeat objects in several rooms

1. Select single-room MME placements or instances with a screen argument.
2. Choose **Repeat in rooms…**. Enter a range such as `1-4,9` and an X and Y
   offset. The preview includes the original room once and lists ID changes
   and possible overlaps.
3. Choose **Independent copies** to copy effective preset values or give
   each copied instance a separate recipe. **Shared settings** groups equal
   settings into project presets. Recipe copies keep the original recipe ID.
   Coordinates and instance arguments stay local. Review the preview and
   apply. **Ctrl+Z** undoes the batch across its source files.
4. Open **Definition** to change the shared settings. **Make local** detaches
   the selection. Native placements and global rules use their own tools.

### Count visits to a room

1. Open the room. Choose **Logic → + New rule → Counter**. Set **ID** to
   `visits`, **Maximum** to 8 and **On entry** to **Increment**.
2. Click **Test +1** eight times. The preview stops at **8 / 8**. **Reset**
   clears the preview. Neither action runs a game event.
3. Choose **Add**. Studio inserts a counter and a linked `screen.enter`
   rule scoped to this room. Viewing a neighbor leaves the counter alone.
   **Ctrl+Z** removes both edits together.
4. Type `visits` in **Find**. Choose the counter or the rule to adjust it.
   Use **Apply** to update its source. Check references before renaming.
   Studio blocks deletion while the object is still in use.

### Edit other rules

**Logic** lists named rules at the top level and in Screen elements,
including those in active fragments. Pick the entry to edit, duplicate or delete. A new rule goes in
`mapping_settings.xml`. For a binding choose a target, property and signal.
For a zone make a canvas selection and choose **Use canvas selection**.
For a timer the limit is in seconds.

Enter one animation key per row, for example `0 0` followed by `1 1 smooth`.
State machine rows take a state, event and destination, such as
`idle jump active` and `active land idle`. Use the arrows to reorder rows.
To change nested rules, annotated transitions, generated IDs or references
that span files, choose **XML** and review the source. Apply pending field
edits before closing the inspector. Use **Check map** for full validation.
