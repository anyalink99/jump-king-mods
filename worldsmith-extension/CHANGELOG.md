# Release notes

## 0.3.2

2027-01-01

- Pack numbered PNG frames into shared sprite sheets when building maps for Mega Mapping Expansion 2.5.0. The build checks frame sizes and reuses unchanged sheets without editing the project's XML.
- Keep the saved Worldsmith path unchanged during command-line checks.

## 0.3.1

2026-12-15

- The shared MME layout reader now uses one scan to find layout, physics and screen transition settings. The next read picks up new configuration files in nested folders.
- Install Mega Mapping Expansion 2.4.1 separately to speed up the **Update** command in Jump King's Debug mode.

## 0.3.0

2026-12-14

- Support flexible root-tag map config discovery across builds, editors, Studio Live scene reload and Jump charge profiles: `mapping_settings.xml`, `transitions.xml`, `moving-platforms.xml`, `materials.xml`, `collision-shapes.xml`, `mechanics.xml` and `<MapConfig version="1">` containers now work from the map root, custom subfolders, inline inside `mapping_settings.xml`, or legacy paths.
- Target JK Runtime 3.1.0 (API 3.1) and Mega Mapping Expansion 2.4.0.

## 0.2.0

2026-12-14

- Target JK Runtime 3.0.0 (API 3.0) in `StudioLive` and `StudioJump`, shipping matching `.exe.config` files for both `WorldsmithStudio.exe` and `mapping/StudioJump.exe`.
- Split shared extension infrastructure (`WorldsmithExtension.Core.dll`) from the classic Worldsmith fallback (`WorldsmithExtension.Classic.dll`), keeping `WorldsmithExtension.exe --classic` isolated and thinning launcher binaries.
- Organize Worldsmith Studio sources by domain, unify shared-memory jump trace offsets and centralize safe XML loading.

## 0.1.1

2026-12-13

- Copy `StudioLive.jkmod` without Windows download zone metadata when starting a test from Studio, preventing Jump King from failing with error `0x80131515` after extracting a downloaded ZIP release.
- Package release archives with POSIX forward-slash entry paths so the built-in Studio updater accepts them.

## 0.1.0

2026-12-13

- The first stable release opens Worldsmith Studio by default. Draw layered rooms, animate props, paint collision, preview jumps and test a map alongside the canvas. Open **Workshop → My Workshop items** to update an earlier upload.
- Click an area above the room list or open dialogue from a selected NPC. **Map → Text & languages** links keys to individual uses, including multiple lines in one file.
- **Scene → Add…** brings MME presets and recipes together. Place objects on the canvas, search across rooms and follow shared definitions. **Repeat in rooms…** previews a batch and keeps its edits in one undo step.
- Preview room references and inspect source records in map tools. Search the entire XML document in the project file editor.
- Choose **Help → Check for updates…** in Studio. Startup checks run in the background. Download when you're ready, then restart from Studio. Canceling a save prompt cancels the restart.
- Run `WorldsmithExtension.exe --classic` to use the original Worldsmith interface with the extension's project tools.
- StudioLive 1.6.1 lets a docked test initialize the King before focus loss can pause the game. A first draw on pause uses the current skin's idle pose if animation hasn't started. Keyboard, controller and mouse input still require game control. Restart the test to load the fix.

## 0.1.0 Preview 41 - 2026-12-13

- **Map** groups tools by task. Press **F2** on a location to rename what the player sees. Choose literal text, a built-in name or a map translation. **Text & languages** edits More Text Options keys and shows references and formatting.
- **Play → Jump preview** accepts fractional frames and milliseconds, reads charge zones and lets you drag the curve. Move the feet to a one-pixel overlap, pin a depth in sand or try a custom body size. The player guide starts hidden. Show, lock or move it under **Layers → Guides**.
- **Map → Terrain → Switch Blocks** includes named brushes, group and sequence links, per-room visuals and a temporary state preview. **Map mods** edits level options, monitors installed versions and lets you declare dependencies. The block catalog includes 406 Switch Blocks colors and seven Forced Slope variants.
- StudioLive 1.6 relays timestamped keyboard transitions to supported Subframe Charge builds and clears held input when control returns to Studio. Restart linked tests after updating. This release also includes the local Preview 40 changes below.

## 0.1.0 Preview 40 - Local build

- Expand Background, Midground or Foreground to paint on separate layers, move art between folders and switch off objects or effects while editing. Each folder exports one image. Props, NPCs, hidden walls, scrolling images and moving platforms keep their own data.
- Studio lists extra rooms when an older project's artwork extends beyond the collision image. Use **Extend** to make a copy with space for the missing collision.
- Edit area names, credits, tags, endings, weather, earthquakes, music events and background sounds in **Map**. **Tools** also includes messages, ravens, world items and wardrobe settings. **Trajectory** sits next to Play.
- StudioLive 1.5 takes input only while you control the dock. The first click activates it. Moving back to the editor or losing the connection releases input. Restart any test left running by an earlier build.

## 0.1.0 Preview 39 - 2026-12-13

- The portable app opens Worldsmith Studio. Draw and animate sprites, edit collision, preview jumps and test a room beside the canvas. Use **Workshop → My Workshop items** to open and update existing projects. The local build notes below cover changes since Preview 30.
- StudioLive 1.4 hides the native game window during a linked test. The game signals Studio when a frame is ready. Supported Direct3D sessions skip the second presentation to the hidden window. **Session details** reports game, capture and editor rates separately.
- Press **F7** to take control. The game uses its own key bindings, including **Esc** for pause by default. **Shift+F7** returns control to Studio. Stop and restart any test started with an earlier version.
- Studio builds its own single-jump preview and live trace. The preview checks the selected takeoff and hold length against the room's collision.

## 0.1.0 Preview 38 - Local build

- StudioLive 1.3 removes MonoGame's idle sleep during a docked test and restores the game's timing settings on release.
- Click or drag in the embedded picture to move the king. Roll the wheel to change rooms. Shift-click sets a checkpoint at the feet. Mouse coordinates follow the displayed camera, image size and screen scaling. Editing the canvas no longer sends the same click to the game's background window.
- Build the stock Worldsmith C# template with Windows .NET Framework MSBuild and read localized compiler messages in the build log.

## 0.1.0 Preview 37 - Local build

- Find previous uploads under **Workshop → My Workshop items**. Search and link levels, skins, sets and mods, then review the package and listing in Studio before submitting.
- Create or open projects, edit settings and assets, test and export from Studio. Edit tilesets, NPCs, dialogue, merchants, starting positions, endings and snow spans. Copy a map to a different screen count or collision resolution.
- Apply artwork and collision to a linked test. StudioLive 1.2 transfers changes to background, midground and foreground, including undo and redo. The game view skips redundant frame copies and returns control when the editor loses focus.
- Reuse checked screen textures after saving a map and reopening Studio. Keep Play and standalone build histories separate within the shared storage limit.

## 0.1.0 Preview 36 - Local build

- Prepare compatible maps in the background. Press F5 to check the latest draft and Steam subscriptions together. Studio can now try local edits to existing screen layers and the collision atlas without rebuilding the other rooms.
- Keep drawing tools, layers, block selection, Undo and Redo beside the game. Open the Inspector for the full controls.
- Share one storage limit of up to 4 GB across maps, cache drives and older Worldsmith Extension builds. Reserve space before building or saving recovery data. Review verified older outputs in **Play > Build storage**.
- Compile ordinary Play textures during the snapshot and pack supported screen layers for the installed game. Keep standalone packages independent of the Play cache.

## 0.1.0 Preview 35 - Local build

- Play builds one private map. StudioLive 1.1 uses matching installed ambience tracks directly and respects local replacements. Standalone exports still contain all required tracks.
- Compile ordinary PNG art in parallel for tests. Reuse unchanged compiled assets and the previous checked room data where possible. Reject modified cached content and keep the last accepted builds on failure.
- Try unsaved changes to props, scrolling images and other native XML with F5. When the remaining inputs match a checked Play build, Studio validates the edit without rebuilding the textures.
- Open **Play → Build storage** to choose a drive, set the shared size limit and clear verified compiled files. The default limit is 4 GiB. Active sessions, game saves and unfinished work stay protected.
- Keep a pending launch or Workshop submission safe from cache cleanup if Studio closes during handoff.

## 0.1.0 Preview 34 - Local build

- Play beside the canvas. Take control with F7, return with Escape and keep the game visible while working on a scene. Track accepted edits, frame freshness, attempts and recovery in Session details.
- Draw a filled platform, hold Alt to sample it, hold Space to pan and set the zoom percentage or wheel behavior. Right-drag a terrain rectangle to erase.
- Pin a jump, compare hold lengths, find landing intervals and compare an actual jump. The guide reads a local pose or the player's live mask.
- Open Tools for grouped Worldsmith actions. Edit counters and other rules in a side inspector. Add a room-entry increment and its counter in one edit.
- Reuse checked builds for Play. Review a Workshop destination and the package diff from the top bar. Preserve linked metadata by default and reconcile an interrupted submission.

## 0.1.0 Preview 33 - Local build

- Select overlapping objects, edit a platform path on the canvas, play a gate on entry and place built-in recipes across multiple screens.
- Preview actual native slope contacts, moving lights, shadows, mirrors and reveal cones across room boundaries. Inspect draft changes and unsupported effects.
- Search project assets and their uses. Import images into a room. Adjust a ramp by its vertices and check block colors against local installations.
- Save linked tiles, cel positions and opacity. Exchange more ASE artwork, customize shortcuts and switch sidebars on small displays.
- Test more collision materials and slopes through the live adapter. Diagnose missing tracks, mod requirements and resource ownership before launch.
- Review older scene XML without changing it. The source checkout adds project-specific clock controls, imports and local modules.

## 0.1.0 Preview 32 - Local build

- Navigate all rooms in one project tab. Compare rooms, draw through a seam, inspect collision against dark artwork and undo a whole stroke.
- Preview native animation, scrolling images and common MME effects on the canvas. Edit objects and generate surfaces from collision in Studio.
- Check staged dependencies and run the draft straight from Studio. Open the Live panel for a separate Jump King window, checkpoint retry and supported terrain and scene updates.
- Keep shared sources, placement changes and prop sheets in the draft until you save.

## 0.1.0 Preview 31 - Local build

- Open Worldsmith Studio from the portable launcher to draw, animate, edit map layers and work with MME scenes. Use File → Worldsmith home for the existing native editor.
- Save layered drawings, export sheets and put animated props into existing maps. Edit collision at each screen’s resolution.
- Open advanced map tools from the Studio menus or the Map tools section of a native level project.

## 0.1.0 Preview 30 - 2026-12-12

- The bundled scene compiler now embeds the same MME module used by the game and its tests. The portable package still includes everything the editor needs to run the compiler with Jump King installed.
- Source builds reuse a verified ZIP when the package manifest is unchanged. Each release build still checks the archive contents and writes a SHA-256 checksum.

## 0.1.0 Preview 29 - 2026-12-12

- The bundled MME compiler can validate multiple scene directories in one run with `--validate-list`. Each scene gets its own compiler state, and errors identify the failing directory.
- For source builds, Build and Quick leave the portable installation and release ZIP untouched. Quick checks saves, collision and platforms. Release runs the editor checks and packages the ZIP.

## 0.1.0 Preview 28 - 2026-12-12

- Select, move and copy scene objects, preview effects and edit room XML with undo. Review shared fragments, references and compiler findings.
- Use the MME 2.3.0 compiler and validate vertical and segmented exits.

## 0.1.0 Preview 27 - 2026-12-12

- Create MME logic, restriction zones, state changes and animations in Scene placement. Preview the first channel of a keyframe curve, copy XML or insert it with undo.
- Validate scenes with the MME 2.2.0 compiler, including built-in presets, direct bindings, cutscenes and progression.

## 0.1.0 Preview 26 - 2026-12-12

- Browse native objects on the loaded MME screen. Inspect source files, coordinates, frame timing and PNGs. Choose playback, layer and appearance and insert or copy a controller.
- Validate scenes with the MME 2.1.0 compiler.

## 0.1.0 Preview 25 - 2026-12-12

- Place MME 2 lights, sounds, mirrors, water, puddles, sensors, darkness and camera paths on a collision image or a 480 × 360 reference PNG.
- Review the XML and undo placements before saving. Keep a backup and detect changes made in other editors.
- Validate compact placements and shared presets with the bundled MME 2.0.0 compiler.

## 0.1.0 Preview 24 - 2026-11-06

- Preserve MME map physics profiles and legacy reference-screen declarations
  when saving or rebuilding layout metadata. Validate reference addresses before
  writing a changed screen count.

## 0.1.0 Preview 23 - 2026-11-04

- Use the collision image selected in MapLayout when importing, previewing and building a map. Both `level.png` and `level+.png` can supply painted marker positions.
- Validate MME 1.6.0 painted areas, reusable player interactions and repeated audio triggers with the bundled compiler. Preserve painted transition templates when saving the layout.

## 0.1.0 Preview 22 - 2026-10-25

- Add moving-platform forms, color profiles, waypoint/compound editing, collision overlays and animated route previews using MME's shared parser and evaluator. Validate platform data before atomic saves and checked builds.
- Create the raven resource folder when building maps, including maps without custom raven assets.
- Edit platform jump momentum, obstruction responses and captions; show captions in route previews.
- Preview the packaged default platform PNG and preserve each lab platform's separate map texture.
- Document whole-platform PNGs, repeating tiles, collision shapes and compound artwork.
- Verify complete update packages through a versioned file manifest, including each file's size and SHA-256. Accept new packaged resources without an updater allowlist change, reject unsafe or changed contents, and remove incomplete downloads. Preserve installation overrides and startup rollback. Preview 21 and older need one manual full-ZIP upgrade.

## 0.1.0 Preview 21

- Validate MME XML during builds without generating a map-local scene cache. MME manages its runtime cache outside the map.

## 0.1.0 Preview 20

- Write MME 1.0 construction metadata with version 2 native/pixel layouts, preserve component settings and compile the current scene format. Remove the MME map.xml fallback from authoring.

## 0.1.0 Preview 19

- Read collision preview pixels in blocks, including mixed-resolution screen
  borders, instead of making a GDI call for each pixel.
- Compile version 2 level+ collision directly to a streamed XNB. Preserve native
  color-key and alpha behavior without the content pipeline's large texture copies.
- Build maps when empty resource folders are absent from the source project,
  including the regular Worldsmith template. Create those folders in the output.
- Show the worker's error and exit code when a checked build fails. Copied reports
  retain recent compiler output and the worker command instead of a generic error.
- Compile available images and audio in mixed packages, even when other resources
  remain compiled-only. A resource named `preview.png` below the root is an asset.
- Skip stale companion XNBs during native background compilation. Archive both
  files when deleting a recovered asset, so a later build can't restore it.
- Keep regular Worldsmith's newer-image choice between `level.png` and
  `visual_level.png` until an explicit collision source is saved. Source selection
  also invalidates cached test builds when only timestamps change.
- Accept compact square and rectangular collision atlases made of whole 60x45
  cells. Repacking preserves their native screen order and editable source.
- Preserve resource subfolders named `bin`, `temp`, `obj`, `saves` or `savesperma`.
  Ignore generated root folders before checking for links inside them.
- Map collision-strip file operations to `bin/level.xnb`, matching compilation.
  Allow zero-length audio sections without blocking existing screen audio.
- Find the editor and game in secondary Steam libraries. Keep local path overrides
  when replacing the developer portable build.
- Check stock map, skin, set and tileset builds, partial-source packages, native
  collision selection and file-change handling against the installed editor.

## 0.1.0 Preview 18

- Add a Transitions editor with validation, an editable random-pool example and
  deterministic previews for destination pools and complete link schemes.
- Preserve dynamic pools, exits, reroll triggers, seeds and save IDs when saving
  layouts and compiling into a fresh folder. Reject conflicting exit owners.
- Include the MME 0.11 authoring compiler and document random screen transitions.

## 0.1.0 Preview 17

- Write new layouts to `mapping_settings.xml` and edge links to `transitions.xml`.
  Preserve the other settings when saving and retain existing legacy layouts.
- Validate and compile MME's optional screen, prop, particle and GUI files during
  checked builds. Preserve their paths in ordinary builds and recovered projects.

## 0.1.0 Preview 16

- Add level+ atlas/strip settings, four collision resolutions, blank-image
  creation, native screen previews and checked compilation for Mapping's version 2 format.
- Preserve the declared grid and exact count, validate dimensions and alpha,
  and retain version 2 metadata when recovering a working copy.
- Allow coarse screen resolutions inside the same image and validate their
  nearest-neighbour pixel groups. Preview legacy More Block Sizes atlases and
  size offsets without converting their sources.
- Document ordinary Worldsmith compilation, required game mods and the origin
  of level+ in Zebra's More Block Sizes. The old source formats remain supported.
- Decode legacy More Block Sizes pixels in a separate authoring module and
  share native slope rendering across previews. Preview 15 and older need one
  manual ZIP upgrade because the package includes the new decoder DLL.

## 0.1.0 Preview 15

- Bound diagnostic logs to three 4 MiB generations, including oversized files
  left by older versions.
- Trim generated publication and test-build history while preserving active
  builds, current test copies, saves, replays and recovery backups.

## 0.1.0 Preview 14

- Keep the fixes reference focused on changed behavior and move the project-title
  loading fix to the end of the project history and loading list.

## 0.1.0 Preview 13

- Keep each scrolling background tied to its original XML file. A malformed or
  duplicate screen file no longer shifts later saves onto another screen; unreadable
  files stay intact until repaired and reloaded.
- Append audio beyond the last configured section without moving earlier sections.
  Keep screen boundaries and the newly added sound's editor binding intact.
- Clear audio metadata when loading a project, so identically named sounds don't
  inherit another project's category or accumulate duplicate settings on reload.
- Add a consolidated [fixes reference](docs/fixes.md) covering the extension's
  current corrections, safeguards and limits.

## 0.1.0 Preview 12

- Load Recent and Favorites titles containing characters such as `>` without
  treating them as folder names. Keep valid entries when another entry is invalid,
  try history backups when a file cannot be read, and preserve recovery files
  before saving the repaired list.

## 0.1.0 Preview 11

- Keep test builds at a stable path and reuse unchanged, verified content. Launch
  tests through the Steam client command line.
- Preserve Favorites membership and Workshop links when reopening projects, and
  avoid duplicate Recent entries for compiled packages.
- Wait for external editors to finish writing files before refreshing their assets.
- Keep a project's saved name when reopening it, even when its map settings still
  contain the template title or its Workshop item uses a different title.
- Load scrolling layers with an omitted animation frame list without failing with
  `Value cannot be null. Parameter name: list`.

## 0.1.0 Preview 10

- Inspect project folders in the background and reuse the result when opening the editor.
- Speed up file scans and preserve empty resource folders in native build output.
- Open maps with missing or empty optional prop and wardrobe settings without writing defaults to disk.
- Show underlying project-load errors with file context; copied reports include the full exception details.
- Release the loading state when project initialization fails so another project can be opened.

## 0.1.0 Preview 9

- Accept ordinary `level.png` sources with 13 rows and extra columns on the right. Preview and checked builds preserve screen numbers while repacking collision into the square atlas required by the game.
- Keep the selected atlas source intact during native preview regeneration and editable-copy recovery. Document how to enlarge atlas and strip sources in Worldsmith and Mega Mapping guides.

## 0.1.0 Preview 8

- Restore Worldsmith's embedded fonts when starting through the extension.
- Use the editor's text style in extension windows and added page controls.
- Organize source files by subsystem.

## 0.1.0 Preview 7

- Check source and build files in the background before publishing.
- Apply Workshop details received while a build is running.
- Use the same build rules for projects opened through the editor or Workshop.
- Retain newly created Workshop item IDs when local saving fails, so uploads can be retried.
- Recover damaged Workshop library data from its backup and preserve the damaged file.
- Continue restoring other mod files if one rollback operation fails.
- Separate publication state, native editor adapters, file installation and patch handlers.

## 0.1.0 Preview 6

- Recognize Legacy upload-folder links and open linked projects with their Workshop titles.
- Add Publish new, Open project, Open folder and Update actions to Workshop pages.
- Fill update forms with the item's title, description, tags and visibility.
- Remember replacement project folders and offer installed Workshop copies for subscribed items.
- Select existing publications by name and check the owner and project type before updating.
- Compile source folders opened from Workshop and preserve compiled release packages.

## 0.1.0 Preview 5

- Correct dates and chronological ordering for extension news, including cached posts.
- Credit extension release notes to Niotid.

## 0.1.0 Preview 4

- Load extension changelogs from the published release tag to avoid stale cached notes.
- Show the installed version's bundled changelog while newer posts are unavailable.

## 0.1.0 Preview 3

- Restore developer posts on the home page, with their source labels and full articles.
- Add Worldsmith Extension release notes alongside Worldsmith and Jump King news.
- Keep the latest posts available offline and retry loading when returning home.

## 0.1.0 Preview 2

- Test compiled maps and skins directly from the package browser.
- Open mixed projects in the editor when the required image sources are available.
- Include hidden-wall textures when deciding whether a project needs recovery.
- Check for extension updates in the background, download verified release archives,
  and restart into the selected version while retaining the previous copy.

## 0.1.0 Preview 1

### Projects and publishing

- Open project folders directly, drag them into the editor, or use Recent and Favorites.
- Build and upload/update maps, skins, sets and mods from the project page in Worldsmith.
- Identify source, compiled and mixed formats; recover supported PNG/WAV assets into a separate working copy.
- Open compiled mods directly from their release folders; build C# projects with a compatible installed SDK.
- Run checked builds in a hidden worker with progress and errors. Changes to sources or output require a new build before upload.
- Retain newly created Workshop IDs for retries and report Steam operation progress.

### Responsiveness and data safety

- Replace recursive editor-icon searches and move news fetching off the UI thread.
- Limit collision preview work to the visible screen and pause hidden animated thumbnails.
- Preserve unresolved prop placements; suppress loading-time wardrobe saves.
- Use atomic XML/image writes with rollback copies and show completed XML saves.
- Archive supported deleted assets and local projects for recovery.
- Correct MP3 compiler parameters and propagate build failures.
- Preserve empty resource folders when building, packaging and recovering projects, including the NPC folders required by Jump King.

### Distribution

- Load bundled assemblies when Windows retains Internet-zone metadata after extracting a downloaded ZIP.
- Packaged the extension as a Windows x64 ZIP.
- Loads game and editor dependencies from the installed copies.
- Includes optional large-map compilation support; see the user guide for format limits.
