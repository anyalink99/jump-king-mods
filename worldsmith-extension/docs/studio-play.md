# Test and deliver a map in Studio

Install Jump King and Jump King Worldsmith through Steam. Keep the complete
portable Studio folder together. If detection fails, use **File → Studio
settings** to locate `JKWorldsmith.exe` and `JumpKing.exe`. The worker
uses the compiler from the Worldsmith installation in the background.

## Test the current draft

1. Open a map. You can play an unsaved draft straight away. Use
   **Play → Check map** when you need to verify a complete standalone
   build. Both commands run in the background.
2. Start Steam, close any running copy of Jump King and press **F5** for the
   authored spawn. To start elsewhere, place the cursor at the center of the
   player's feet in the active room and press **Ctrl+F5**. Leave 18 × 26
   pixels clear. The check rejects overlap with solid, slope, ice, snow and
   sand cells. It treats slope cells as full blocks and can't predict custom
   block behavior.
3. **F6** toggles the game view. Jump King runs in its own process. If the
   preview isn't available, use the game window. With a live connection,
   **F5** returns to the game view, **Ctrl+F5** moves the player and
   **Shift+F5** retries the checkpoint. Moving and retrying don't start a
   compiler. Use **Restart from spawn** to close the test and run the map's
   entry logic again.
4. **Ctrl+Shift+F5** cancels preparation or asks the linked game to close.
   Wait for the process to exit. If Stop expires, check which attempt is
   active and try again. **Disconnect** leaves the game running. Close an
   unlinked game from its own window.

A test includes room edits, shared XML and open image drafts. Custom spawn
settings and the [live adapter](studio-live.md) go into a private test
folder. Studio keeps the source and build separate from anything the game
can write. Install JK Runtime for live editing and enable the required mods.

### Check a slow or failed attempt

Open **Session details** for the current link state, heartbeat ages,
attempt, frame and command details. Use **Refresh** after an action.
Filter the recent event log by room or elapsed seconds. The log holds the
last 2,000 events for this Studio process. General events appear in all
rooms. **Export report** saves a local text file. Studio masks Windows
paths and session keys. Check map names and messages before sharing.

**Build log** shows the compiler output and the content hash.
Use **‹** and **›** to review multiple issues. **Open issue** takes you
to the affected room, source image, audio panel or XML. Studio selects
the reported XML value or tag. If MME only reports an object ID, Studio
looks for a unique match in the active includes. Generated XML opens
read-only. An ambience issue points to the first room of its section.
An external compiler failure without a project path or identifiable
object may only have a message in the log.

### When Studio rebuilds

Studio starts preparing a saved map shortly after you open it. This works
for editable maps with supported PNGs and a plain atlas with 60 × 45 cells per room.
It runs once per active project, without opening Steam or the game.
Hover over **Play** to check progress. Press **Ctrl+Shift+F5** to cancel.
To turn this off, clear **Prepare Play when I open a compatible map** in
[Build storage](studio-storage.md).

Studio skips automatic preparation for provider projects, custom scenes,
compiled inputs, declared mod resources and maps that need more working
space. You can still choose **Play > Prepare test copy** on demand. Check
**Play > Build log** to see what the compiler reused.

**F5** checks the current draft, project files, compiler versions, game
dependencies, installed subscriptions and spawn. It waits for a pending
preparation of this map and checks again for external edits before launch.
A matching test skips compilation.

Try changing a platform or a background, then press **F5** before saving.
On a prepared plain atlas, Studio can replace up to eight existing images
in one test. This includes level.png, foreground, midground and background.
Studio checks the new collision before placing the player. A new platform
paint marker, new files or an unsupported image can require a full build.
The same shortcut applies to small edits saved on disk, even after
restarting Studio. Larger edits to a compatible atlas can still reuse
verified textures. Check **Build log** for the files Studio replaced.

You can also try changes to existing native XML for props, scrolling
images, level settings, locations, earthquakes, weather, ambience, music
events and prop textures. Studio checks the edited references and restores
the original test files before the next build. Includes and generated XML
can require a full build.

Studio checks the original files for matching stock ambience. With
StudioLive 1.4 or later, compatible JK Runtime and Harmony, the game loads those
tracks directly from its installation. Replacements in the map take
precedence. If Studio can't verify support it prepares the physical
files. **Build log** shows which path was used. Older project exports
can require reading the original upload audio to verify the tracks.

Check, Build to folder and Workshop use a separate, complete package.
The test adapter, temporary spawn and audio list stay out of it. Studio
keeps up to two checked Play generations and two standalone generations
per project, subject to the shared storage limit. A missing index triggers
a fresh digest check. Changing the compiler, Studio or game files can
require a new build. Open
[Play → Build storage](studio-storage.md) to review usage or clear the cache.

## Mod dependencies

Play checks local DLLs and asks Steam which Jump King Workshop items
are subscribed, installed and ready. It skips pending updates. This is
a read-only check. **Check map** and **Build to folder** inspect files
offline and can run without the mods. Studio recognizes MME features,
legacy collision and map-owned JK Runtime modules. Keep More Block Sizes
disabled for MME. Convert an old map in a copy before enabling MME. MME 2.3
needs JK Runtime 2.11 or newer. A native map can launch without JK Runtime,
with live editing unavailable.

Block colors can match multiple entries in the bundled registry.
Treat these matches as hints. Choose **Map → Map mods** to require a known
provider or [edit its settings](studio-mods.md). For a minimum version or
custom resource requirement, create
`.worldsmith-extension/mods.xml` in the map root or the project's overlay.

```xml
<MapMods version="1">
  <Mod assembly="Weather" minVersion="1.2">
    <Resource path="weather/settings.xml" />
    <Resource path="weather/fog.xnb" optional="true" />
  </Mod>
  <Mod assembly="Cosmetics" optional="true" />
</MapMods>
```

Use the assembly name without `.dll` and exact paths relative to the
built content folder. A PNG or WAV compiled by the worker can supply an
XNB. Add a `workshop` attribute with the numeric item ID to require that
particular installation. Otherwise a matching local copy also works.
Each resource inherits its mod's `optional` setting unless overridden.
Missing required resources stop the build. Missing, inactive or outdated
required assemblies stop Play. Optional dependencies produce log entries.
The check can establish installation eligibility, but it can't predict a
third-party mod's own settings, startup failures or runtime capabilities.
Studio never subscribes on your behalf.

The compiler checks layout and MME includes. Studio also checks compiled
ambience, event sounds, ending images, prop and scrolling textures and
their sheet grids. A section count mismatch or an unused ending number
above the map is reported for review. These checks don't establish that
a route is playable.

## Missing audio and generated maps

If the log names a missing track, check spelling and case in
`audio/background/data/values.xml`. A section's `screens` value is a
length. For a track called `wind`, Studio expects the compiled key
`audio/background/wind.xnb`. A native project can supply that XNB or a
matching WAV or MP3. Put custom event songs under
`audio/music/event_music`. The game also adds its installed `audio/event_sfx`
sounds to that dictionary. A custom song with the same name will collide.
Studio checks the title, opening and ending tracks in the map first,
then falls back to the installed game.

For a generated map, copy `EDITABLE_SOURCE` outside the export and open
that copy in Studio. Regenerating the map replaces the exported folders.
If you have the generator's source checkout and its Studio provider,
open `project.toml` there to edit the source overlay. Save changes to
generator inputs and run **Map → Source project → Regenerate map** before testing them.

If the export includes `.worldsmith-extension/assets.json`, keep
that file and any `mods.xml` with the export. The receipt records ownership
and SHA-256 hashes for editable and generated inputs, compiled dependencies,
and mod resources at source and content stages. It can describe MME,
JK Runtime modules and JKMods folders, plus explicit resource paths in
`mods.xml`. These local metadata files stay out of the game build.
Studio checks installed-game dependencies against the game content
directory. Compiled-only project dependencies need the matching sibling
`UPLOAD_TO_WORKSHOP` folder. Studio restores these assets only into its
temporary build. Older exports can use their matching
`REPORTS/release.json` and sibling build to identify original game audio.
If that receipt is stale or the installed version differs, rebuild from
the project. Standalone native maps don't need a generator.

## Export or publish

Choose **Workshop → My Workshop items** to manage previous uploads,
even when no map is open. To prepare the current map offline, choose
**Publish** beside Play or **Workshop → Build / Workshop**. This pane
reads the local link and preview. **Check map** and **Build to folder**
work without Steam.

**Build to folder** writes a checked `content` directory in an empty
folder outside the project. Studio verifies a temporary copy before
renaming it. **Cancel** in the build log stops preparation without
publishing a partial folder.

### Find a previous upload

1. Sign in to Steam with the account that published the item. Choose
   **Workshop → My Workshop items**. Filter by Level, Skin, Set or Mod.
   Search for a title, tag, visibility or numeric ID.
2. Select an item to see its Steam ID, listing and project folder.
   **Open project** opens the local project in Studio. **Choose folder**
   associates another source or release folder with that item. If the
   map is already open, use **Link open map**. Confirm the title,
   account and ID. Linking doesn't publish anything.
3. Choose **Update** to check the destination, prepare the files and
   review the package. **Steam page** opens the public listing or your
   private item. **Installed files** opens the copy managed by Steam
   when available. Choose a separate folder for editing or uploading.

**Refresh** queries your published items again. **Saved list** reads
the local Workshop library shared with Worldsmith Extension. It can
contain older entries from different accounts. Check the account in
the details pane. Studio verifies the signed-in owner before linking
or uploading, even if you selected a saved entry.

### Choose the destination

- **Link by ID** takes a numeric level ID. If Studio found a previous
  folder association, **Review link** checks that destination for you.
- **Create private level** starts a listing for an unlinked map.
  **Publish new** in My Workshop items also supports skins, sets and
  mods. Creation waits for your final confirmation.
- **Upload to Steam** updates a linked level. By default only the files
  change. Choose **Edit listing and preview** to edit the title,
  description, visibility or tags. Choose a PNG or JPEG under 1 MiB to
  replace the preview. Leaving it blank preserves the previous image.
  Studio keeps the Workshop category and dependencies.

Studio checks the owner, Jump King app ID and category before building
an update. It verifies the destination again at submission. A different
linked ID blocks the operation.

### Review and confirm

For editable maps, choose **Current draft** to include unsaved edits or
**Last saved version** to use the project on disk. For compiled maps,
skins and sets, save your files first. For mods, choose a release folder
containing the managed DLL or a trusted project with one C# project file.
Studio asks before running MSBuild. Review the compiled Release files,
including any dependencies, before approving the upload.

Enter a change note. Check the destination,
revision, size, included drafts, warnings, exclusions and file list. The
first review shows the whole package. Later reviews compare it with the
last upload recorded on this computer. Use **Build log → Open issue** to
fix a reported resource or XML error.

The package excludes test settings, the live adapter, session tokens,
diagnostics, saves and editor metadata. Studio reads the complete package
for review and verifies the submitted copy against its receipt. A changed
draft or external edit can invalidate a review. Cancel before the final
upload button to leave Steam unchanged.

### Recover an interrupted upload

Wait for the Steam callback. A slow upload may still complete. Studio
writes a new item ID as soon as Steam assigns it and keeps the confirmed
receipt in `.worldsmith-extension/workshop.xml`. **View level** opens the
item on Steam.

A pending receipt blocks duplicate submissions. Choose **Reconcile**
on the map panel or reopen the package's Workshop action. Then
compare the item, account, update time, package size and change history
with the attempted upload. A matching size alone doesn't prove delivery.
Record success only after verifying the change on Steam. If creation
stopped before the ID was saved, check your own Workshop items for a
new private item. Enter its ID if you find it. Leave the operation
pending whenever you're unsure.

If Studio closes during package review, it can reclaim the abandoned
temporary copy after an hour during cleanup or the next package review.
It leaves active reviews and uncertain submissions alone.
