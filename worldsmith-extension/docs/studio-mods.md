# Map mods and translations

Choose **Map → Map mods** to inspect installed providers and edit map tags.
Check a provider under **Required mods** only when Play and the build should
require it. This writes `.worldsmith-extension/mods.xml` in your project.
It doesn't install that mod, subscribe a player or add a Steam dependency.
Keep the Workshop requirements on the listing up to date. Zebra's Blocks is a
collection. Require the individual providers that supply the blocks you use. Use **Ctrl+K** to
find any of the commands below.

## Rename an area

Click the name above the room list or open **Map → Areas**. Two buttons
mean the room belongs to two ranges. Pick the exact range. **F2** and
double-click offer the same choice. **Add area** starts a new range in a gap.
Both ends count. Changing the name keeps the unlock room and range order.

Click the displayed name to change it. **Store text / key** writes the
input as entered. **Choose key…** lists installed game strings and map
translations. **Keep key** leaves the stored value alone. Click a key to copy
it. **LanguageJK.dll** shows the read-only English resource. For example,
`LOCATION_BLACK_SANCTUM` displays as **Black Sanctum**. Studio retries a
known game key with trailing whitespace removed for display only.

**Make local** creates a key in `language.xml` for this occurrence.
It keeps the other translations if the key already exists. This requires
More Text Options. Click **language.xml** under the name to edit individual
languages. Review the uses before choosing **Apply to all**. **Only here**
makes a separate copy. Apply the enclosing page to keep your draft.

## Find a spoken line

Select an NPC in Scene or Layers. Choose **Dialogue** next to **Placement**
and **Animation**. Each quote keeps its own conditions and ordered lines.
Click the text to edit one line. The plus inserts a blank line. **Copy**
duplicates it. **Paste lines** appends the clipboard, including blank rows.
Merchant dialogue and wall messages have the same controls.

**Map → Text & languages** searches room numbers, characters, conditions,
keys, player-facing text and translations across the project. Double-click
a match to open its occurrence. The back arrow returns to the list.
The language button changes this project's preview. Save edits with
**Apply** before following a reference. A partial scan means some dynamic
or unreadable sources need a manual check.

| Field | What the game reads |
| --- | --- |
| Location | A literal name or game key in `gui/location_settings.xml`. More Text Options can translate the whole value. |
| Dialogue, merchant quotes, messages | One line per row. Use a whole map key in place of a line. Test each entity in Play. |
| Credits | Section headings and names are literal. Each section needs a heading and at least one person. |
| NPC types, item rewards, fonts, sound and image names | These are identifiers or asset references. Keep them intact when translating. |
| Project, map and Workshop titles | The local project name identifies your files. Map settings edit the level title. Edit the online title separately under **Workshop → My Workshop items**. |

## Add a second language

Open **Map → Text & languages → language.xml**. Choose **+ Key**. Enter a key such as
`gate_open` and an English line. Add **russian** or another Steam language
name with **+ Language**. Click the locale beside a row to preview that
language. Save and enter the key as a complete line in the room. A resulting
`language.xml` can look like this.

```xml
<language>
  <gate_open>
    <english>The gate is open.</english>
    <russian>Ворота открыты.</russian>
  </gate_open>
</language>
```

A missing language falls back to English. An empty translation stays empty.
Without either element, More Text Options uses the entry's combined text.
**Rename** shows the direct references it can update. Check unlisted files
and scripted references separately. **Style** inserts a color and a font at
the selection. Studio checks the tag and looks for custom fonts in `font/*.xnb`.
The label previews color in an editor font. Verify glyphs, wrapping, timing and
the player's Steam language in Play.

## Paint a switch and test both states

1. Open **Map → Terrain → Switch Blocks**. Choose **Basic**, select
   **BasicOn** and click **Paint**. Draw a platform in Terrain.
2. Select **BasicLever** and paint it where the player can touch it.
   Basic uses a shared switch. No group ID or scene graph is needed.
3. Click **Preview**, then **Toggle**. Check the solid tiles and press **J**
   to try a jump against that state. Return to Switch Blocks and click
   **Preview** again to turn off the overlay. Preview never rewrites the
   collision or the player's save.
4. To show a custom sprite, choose **Switch visuals** and the role. Supply
   the texture and set the drawing position in pixels. For a linked visual,
   enter the destination room and use **Pick link on map**. Link X and Y
   count 8 px tiles, starting at zero. Select **Apply**, save and start Play
   with Switch Blocks installed. Touch the lever and try both states.

For independent groups, use **Group** A–D tiles. Choose **View room**, click
a tile on the miniature, enter a group ID and choose **Assign**. Reuse an ID
in a different room to share the group. **New ID** picks an unused number.
**Sequence** uses the same controls for order. Review the seed list after
moving or pasting tiles. Visuals, seeds and painted tiles are separate records.

Use **Tile rules** to give a Basic or Countdown single-use trigger an ID,
set the IDs targeted by a reset or Group deactivation, assign a duration in
seconds or supply an Auto warp destination. The source uses 8 px tiles.
Warp X and Y set the top left of the body in room pixels. Enter reset targets
as a comma-separated list. Save and restart Play to check these rules.

| Family | What to check in Play |
| --- | --- |
| Basic | Lever contacts, single-use behavior, resets and carried state |
| Group and Sequence | Matching A–D tiles, propagation across seams, order and reset behavior |
| Auto and Countdown | Duration, warnings, expiry and switches deferred while unsafe |
| Jump and Sand | Jump timing, air jumps and contact while sinking |
| Threshold | Stat or equipment selection and its effect on the platform |

## What changes during testing

The versions here identify the installed readers inspected on 2026-12-13.
The version shown by Studio comes from your installation. A detected file
doesn't prove that a running game loaded it.

| Feature | Saved data and dependencies | Preview and Play |
| --- | --- | --- |
| [Jump preview](studio-jump.md) | No map files. Optional Subframe Charge settings and HitboxResizer 1.0 body tags | Recalculates after changes. Verify custom physics, moving platforms and charge timing in Play. |
| Switch Blocks 1.37 | 406 brush colors, `switchBlocksMod/blocks.xml`, per-room visuals, audio and group or sequence seed files | Temporary state, timeline, stat and fixed collision preview. Restart Play for settings, seeds, visual files and audio. Conveyor motion, warps, remote propagation and safety delays require Play. |
| More Text Options 1.8.2 | `language.xml`, level tags and selected references | Search, formatting and approximate display. Restart Play for text changes. |
| More Entity Options 1.3.7 and Less Game SFX 1.1 | Draw order, raven rules and room ranges in `level_settings.xml` | Restart Play and check the affected rooms. |
| More Ending Options 1.3 | Ending tags and `ending/custom_*.xml` trees | Edit sequences and individual nodes. Test an ending after rebuilding. |
| Forced Slope 1.3, Checkpoint 1.1.2, Movement Control 1.4.1, Anti Blocks 1.2, Trap Sand 1.1.2 and Mute Jump Sfx 1.1 | Named collision colors and applicable level tags | Inspect the material in Terrain. Verify contacts, sounds, equipment and checkpoint behavior with the provider active. |
| Sprinting, weather and player options | Explicit map tags such as `AllowSprinting` and `FlipWindParticles` | Restart Play with the relevant mod. Studio leaves personal mod preferences alone. |

Use [Play and build](studio-play.md) for a fresh test or a required resource.
The map package excludes personal switch saves. Preserve any legacy project
before converting its collision. More Block Sizes conflicts with MME.
