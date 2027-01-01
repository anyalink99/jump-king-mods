# Mega Mapping Expansion changelog

## 2.5.0 - 2027-01-01

- Add shared regions, global placements, HUD anchoring and notification queues. Reuse an existing save flag and choose when a notification counts as shown.
- Animate sprite frames, position, opacity, rotation and scale together. Play sections in reverse, nest clips and emit events on sampled steps.
- Handle landing, grounded state, visits, regions, falls, charging, jumps, idling, collection and custom death events. Delay, queue or cancel actions and commit one-shot flags explicitly.
- Add parameterized templates, data rows and object states with transition actions and material control.
- Accept inline sprite sources, grids and cell dimensions. Worldsmith Extension packs sequences of PNG files when building a map.
- Keep the version 1 XML root. See [compact scenes](docs/scenes/compact-scenes.md).

## 2.4.1 - 2026-12-15

- Fixed long waits when using **Update** in debug mode with More Block Sizes enabled.
  MME now scans the map folder once for the entire collision atlas. Each screen
  uses the loaded texture. The next update picks up added, moved and deleted XML files.
- Reuse the same configuration index while preparing an attempt or reloading a scene.
  No map changes are required.

## 2.4.0 - 2026-12-14

Requires JK Runtime 3.1.0+.

- Discover `MappingSettings`, `Transitions`, `Materials`, `MovingPlatforms` and
  `CollisionShapes` anywhere in the map by root tag (map root, any non-vanilla subfolder,
  legacy `screens/mega-mapping-expansion/` paths, or inside a `<MapConfig version="1">`
  container), rejecting ambiguous duplicates.
- Allow embedding `<Transitions>`, `<Materials>`, `<MovingPlatforms>` and `<CollisionShapes>`
  directly inside `mapping_settings.xml` (or including them via `<Include src="..."/>`)
  for single-file maps.
- Resolve explicit `./` and `../` asset and audio paths relative to the declaring XML file.
- Discover `custom_<role>.xml` ending scripts in `ending/`, the map root, or any non-vanilla subfolder.

## 2.3.1 - 2026-12-14

- Target JK Runtime 3.0.0 (API 3.0) and register the scene compositor through JKRuntime.Presentation.FrameCompositors.

## 2.3.0 - 2026-12-12

Requires JK Runtime 2.11.0. Keep XML version 1. Rebuild compiled caches.

- Keep stitched rooms visible during Smooth Camera scene blends. Visible clocks, animation and freeze targets now follow each tile.
- Add map characters, dialogue, quest stages, custom actions, input sequences, room templates and prepared spawn pools.
- Split exits into edge segments, use vertical random exits, carry velocity and record route history.
- Restore running timers and unique counter history at checkpoints. Inspect renderer costs and run a whole-map audit.

## 2.2.0 - 2026-12-12

Requires JK Runtime 2.11.0. Keep XML version 1 and rebuild compiled caches.

- Bind properties with expressions, group and repeat placements, animate shared tracks and react to spatial conditions.
- Use named counters, switches, timed resources, sequences and state transitions with optional saved progress.
- Control input, pause, window close requests, scene timing and scripted playback. Restore selected fields from checkpoints.
- Start with 25 built-in presets. Fade native weather, land particles on surfaces and shape positional audio with a custom curve.
- Inspect conditions, trial progress and active overrides. Export expanded XML with the scene compiler.

## 2.1.0 - 2026-12-12

Requires JK Runtime 2.11.0. Keep version 1 XML and rebuild compiled scene caches.

- Chain animations, step and seek frames, pause travel separately and synchronize native objects with sprite sheets.
- Follow moving scenery and player anchors with delays and smoothing. Select controlled objects for reflections, shadows and spatial sound.
- Draw around the King or props, clip and blend scenery and move selected objects past lighting, darkness or camera composition.
- Reveal hidden walls through a flashlight or nearby player, fade between two textures and control a separate collision material.
- See the [capability matrix](docs/game/capabilities.md) for examples and limits.
- Play a native scrolling image from frame zero on every visit or start it from an event. Use the same playback modes, ranges, markers, timing and layer controls as props.
- Select repeated textures by their original position. Reset travel independently with `resetScroll` and keep frame and travel state across snapshots.
- Show scrolling animation frames in the inspector. Find prop types and scrolling textures in the map XML using the [scenery guide](docs/game/scenery.md).

## 2.0.0 - 2026-12-12

Requires JK Runtime 2.11.0. Keep existing version 1 scene files. Rebuild compiled caches and use matching versions for world synchronization.

- Place objects directly in `Screen` blocks. Share presets and repeat placements across rooms.
- Track visits independently of the visible screen. Start animations and timed sequences on entry.
- Control native props, scrolling speeds and hidden wall presentation. Inspect current placements and recent events.
- Control ordinary native item visibility and pickup, NPC facing and weather drawing. Add prompts, map-local collectibles and actor outlines.
- Tint or move individual native screen images. Match steps, landing sounds and footprints to the supporting material.
- Position sounds, mix distance and pan, apply blockers, vary one-shots and duck other sources.
- Reuse item, platform, material and collision selectors across attachments, masks and distance inputs. Override NPC poses, the King's visual layers and wind. Read native weather data.
- Route sounds through shared mixers with filters and adjust native ambience gain. Sample deterministic random values, detect edges and cycle through graph inputs.
- Add breaking waves and depth maps for submerged art. Cache fixed silhouettes, measure mask readbacks and show ranges over gameplay.
- Share clocks, test line crossings, masks and cones, and preview captures and ranges in the inspector.
- Add parallax, camera tracking limits, bloom, room blends, water highlights, foam and refraction. Include 31 placement presets and a twelve-room example.
- Shape lights, sample silhouettes, place mirrors and ripple reflections. Add zoom, shake, letterbox, iris, freeze and color effects to a view.

## 1.9.0 - 2026-12-12

- Set a light's `occluders` to `actor:player` to cast shadows from the live player silhouette. Lights on the same screen share the silhouette and can also use receiver contours.
- Set `nearClip` to cut a beam at a flat fixture while keeping its original direction, reach and falloff.

## 1.8.3 - 2026-12-04

- Ignore unclaimed opaque colours in collision images so screen numbers, guides and backgrounds can stay in the map.
- Report the source ID and RGB with a dependency hint when a material needs a block that no enabled factory provides.
- Clarify that the Infinity Jump and Revoke Walking example only blocks walking on the ground.

## 1.8.2 - 2026-11-12

- Support 1024 control trees and sensors, 32768 graph nodes, 16384 bindings, 2048 variables and 4096 effect definitions per scene. Expanded trees can contain 65536 nodes in total.
- Skip constant expression branches after initialization and preserve their refresh on snapshot restore.
- Cache inherited sensor screens and avoid collecting empty region contacts on other screens while preserving entry, departure and surface-contact behavior.
- Reuse compiled binding lookups and skip property composition when binding values and overrides are unchanged.
- Keep the per-tick execution and shared-state transport budgets bounded.

## 1.8.1 - 2026-11-10

- Guard dynamic and manually registered ending callbacks before Harmony emits their native wrappers. Reconcile later patches and report scoped compatibility evidence.
- Source builds require JK Runtime 2.10.0 / API 2.14.


## 1.8.0 - 2026-11-08

- Add map-local RGB aliases and ordered native material layers in `materials.xml`,
  with inheritance, screen scopes, explicit color replacement and compact regions.
- Add XML rectangles, unions, holes, discs, polygons and alpha-mask regions,
  including surface/empty selection and replacement of rectangular collision.
- Attach source behavior to moving platforms; trigger profiles preserve crossed
  contacts without carrying players. Keep source instances and contact IDs stable.
- Add material actions, inspector pages, native save/reset and world snapshot state.
  Report order conflicts and unsupported geometry instead of dropping a layer.
- Require JK Runtime 2.9.0. Use its checked relocation and provider adapter contracts.


## 1.7.1 - 2026-11-07

- Fix map startup with MoreEndingOptions callbacks declared on methods instead
  of classes, including its renamed main ending callback.
- Discover ending overlaps through Harmony targets and registered postfixes.
  Callback names, visibility, parameter order and extra parameters no longer
  determine whether a supported void postfix can be guarded. Roles without a
  foreign postfix don't block map loading. Guards remain scoped to the map and
  ending roles owned by MME.

## 1.7.0 - 2026-11-06

- Add opt-in map physics profiles: `native`, `reference` and `symmetric`.
  Symmetric coordinates retain a fixed binary fraction on both axes, use exact
  bounds for native rectangular contacts and preserve fractions across native
  side links and moving-platform carry. Native slope geometry, intersections
  and normals remain the responsibility of the game and slope mods.
- Keep existing `PhysicsFrame` declarations and their snapshot IDs compatible.
  Maps without physics settings keep their native trajectories.
- Save exact symmetric coordinates alongside the matching native save state;
  practice and shared-world snapshots carry them too. Expose the active profile
  and compatibility scope in Mapping inspector.

## 1.6.1 - 2026-11-06

- Cache mesh projection coordinates and normals during UV animation. Resolve
  material tint and capture addressing once per mesh instead of per vertex.
  UV-only changes reuse vertex positions, colors and mask coordinates.

## 1.6.0 - 2026-11-04

- Audio components can opt into `restartOnPlay` for repeated hits that should replay a sound from the beginning.

- Place recipes, scene components and rectangular map triggers by painting map-local colors in the collision image. Pixel mode creates separate objects; rectangle mode preserves painted coverage.
- Add scoped player capture and release, absolute and additive velocity actions, held directional input and component-wise sign. Timed interactions can now be written in XML.
- Fix native hidden-wall event discovery for control trees containing action and wait leaves. Such scenes could compile but fail during in-game preparation.

## 1.5.1 - 2026-10-31

- When loading a shorter map, move the preview camera to its first screen if
  the previous screen is out of range. This prevents a crash in the first
  weather update before the game places the king.

## 1.5.0 - 2026-10-27

- Add independent per-role ending stages: native credits, picture and statistics can be omitted without skipping completion recording. Authored result pages can replace the native statistics page.
- Add retained captures, explicit capture/clear actions and pre-teardown victory snapshots, including the layered idle King. Native ending actors can hide their normal drawing while remaining available to captures.
- Add an ending layer below native actors/credits, victory/finish scene events, projected arrival positions and typed Number/Vector2/Color interpolation.
- Add scoped borrowed media sources for existing textures and audio. Endings can continue a provider's song without replaying or seeking it; the scene owns pause and cleanup after handoff.

## 1.4.0 - 2026-10-25

- Add map-owned moving platforms through colors and XML: routes, waits, phases, groups, solid/one-way collision, animated graphics, scene commands, saves, snapshots and shared world state.
- Add shared WS authoring/preview support, map validation and a two-room Worldsmith lab.
- Keep native ground contact stable on rising and descending decks, including subpixel gravity steps and jumps from rising support.
- Give the lab side-by-side rooms, a sealed ending room, mineral-stone scenery, crystal lights and marked one-way decks.
- Add opt-in jump momentum, wait/reverse/stop obstruction responses and moving captions, with matching WS Extension fields. Preserve blocked state in snapshots and shared world state.
- Fix the lab's native background names and bind its light occluder to the King. Check the native texture selector and moving shadows in the GPU probe.
- Remove the lab's spare static ledges. Start the circuit automatically, reverse it from a marked floor switch in either room, and check both switches plus its complete native route.
- Load the standard platform tile from a packaged PNG. Give each lab deck its own map-owned PNG and use the same file-based default in WS Extension previews.
- Explain complete PNG artwork, texture fit modes, animation and separate collision shapes with a step-by-step map example.

- Base map guides on Zebra's numbered 60x45-cell grid. Preserve existing screen counts, separate level+ conversion from finer collision, and explain spare cells, grid expansion and old slope scale.

- Simplify map guides into small tasks with a downloadable collision example. Move format and provider details to the reference, and use README landing pages for GitHub browsing.

- Rework the author handbook around installation, seven small lessons and map-author tasks. Add separate lesson files/assets, renderer proof images, an example-combination guide and complete field, recipe, graph, action and event explanations.
- Correct setup requirements and sensor-event spelling. Package all lessons and handbook media in the authoring kit, validate supplied scenes/routes, and add isolated lesson rendering and behavior checks.

## 1.3.0 - 2026-10-16

- Add opt-in `PhysicsFrame` entries for imported rooms. Retain the reference Y fraction through native movement, hitbox conversion and collision snapping, without changing tick cadence or block callback order.
- Carry reference-frame state in Runtime practice and shared-world snapshots. Keep unconfigured screens and foreign position writes under native control.
- Retain pre-resolution contacts when a nonblocking block teleports the player after collision resolution. Read source-screen geometry independently of the destination camera and dispatch surface sensors against the contact's screen.
- Require JK Runtime 2.2.1 for the actual pre-stage hitbox observation. Document coordinate imports and their compatibility limits.

## 1.2.0 - 2026-10-15

- Restore multi-page native intros and additional final statistics pages as construction components. Final rows retain composed values after attempt teardown and can select an ending role.
- Add conditional NPC quote bindings and scoped sprite/bubble presentation controls, five native font presets, exact language observations and reusable typed text templates.
- Recognize automatic full-charge jumps as exact native-limit launches. Clamp in-progress charge displays to the native limit and retain surface multipliers across snapshots.
- Document intro/results authoring, conditional dialogue, localization, templates and font choices with complete examples.

- Prime scene drawing on an owned offscreen target during attempt preparation, before player handoff. The pass doesn't advance clocks, emit events or draw native actors. Startup traces report `mega-mapping.graphics-prime` separately.
- Skip zero-intensity lights, read intensity once per light instead of once per vertex, and test whether a light sample is enclosed once rather than repeating it for every ray.

## 1.1.1 - 2026-10-15

- Retain the source contact of native block relocations for surface effects, even when a nonblocking teleport acts before the next observation pass.
- Clip inherited `IBlock.Intersects` implementations through their declaring type, preserving derived mod blocks such as Anywhere Teleport entrances.

- Manage scene caches automatically in local application data, outside map packages. XML edits and MME updates refresh the cache; damaged or inaccessible caches fall back to current source. Ignore old map-local caches and ship editable XML examples without a compilation step.

- Pause native event sounds used by Hidden Walls and scene sound actions with the scene. Resume continues the same voice; native hitboxes and repeat rules stay in charge of playback.
- Ignore hidden-wall observations while native or Runtime UI pause is active.
- Organize the handbook around setup, scene authoring, observations, native systems, geometry, integration and reference. Remove duplicate redirect chapters, add section navigation and a catalogue of complete examples, and keep map-specific art history with its project.

## 1.1.0

Added native NPC, inventory, hidden-wall, audio, camera and ending adapters. Added player action/motion observations, general impact events and text reveal observations. Native dialogue speed and quote selection remain in the game's files. Added task-oriented guides and complete compiler-checked examples. Requires JK Runtime 2.2.0; smooth scripted views require Smooth Camera 0.13.0.

## 1.0.1 - 2026-10-14

- Freeze Presentation animation on native pause and Runtime UI by default. A view can explicitly enable animateWhilePaused; paused logic and gameplay remain held.
- Expand the handbook into guided lessons and complete compiler-checked examples covering construction, rendering, native triggers, endings, tools and contracts.

## 1.0.0 - 2026-10-14

- Replace the scene engine with typed components, observations/events, incremental value graphs, bindings and owner-scoped property composition. Remove prior scene formats, specialized runtime objects, flag APIs and cache readers.
- Build planets, gaze, wind panels, weather, reflections and instruments as expandable XML recipes with typed parameters and exported ports. PNG art is the primary authoring workflow.
- Prepare assets and native contracts before player activation, reuse content across attempts, and share one state model for variables, graph/field memory, sensors, effects and control trees. Preserve third-party block/ending discovery.
- Add native ending lifecycle and actor observations/captures. Presentation-clock trees, cooldowns, fields and effects can continue with gameplay stopped.
- Apply masks to sprites, meshes, text and projected surfaces; capture-only groups can mask other drawing, including lights and particles. Keep final geometry on the pixel grid by default; fractional/linear rendering requires an explicit opt-out.
- Reconstruct continuous streams from scene clocks after restore, batch compatible quads, cache unchanged mesh vertices and prepare field-sampling slots.
- Replace the inspector, public scene capability (API 2), compiler, cache, generated reference, handbook and PNG SDK examples. Update authoring adapters to write version 2 layouts.
- Keep compiler/cache identity stable across LF and CRLF source checkouts.
- Older local maps need source migration before using this release. Project-specific directions are recorded beside their source; no runtime compatibility layer is included.


## 0.14.2 - 2026-10-14

- Fix contact decals missing slope aliases when native triangle contact returns
  an unusable intersection rectangle. Keep triangle contact testing and mask
  clipping; use the block bounds only to place the visual stamp.

## 0.14.1 - 2026-10-14

- Fix scene preparation failing when a rolling counter Prop has no XML Track
  children. Treat the absent track array as empty during validation.

## 0.14.0 - 2026-10-14

- Add contact decals for native and mod blocks, sampled before input-phase return
  teleports. Clip sparse PNG animation frames to map-authored collision masks.
- Add contact-phase Regions so a trigger crossed just before a return can still
  update counters and play its native voice clip.
- Roll integer flag digits in whole pixels inside their existing atlas windows.
  Restore and reload clear transient feedback instead of replaying it.

## 0.13.1 - 2026-10-14

- Add synchronized whole-millisecond and tenth-millisecond atlas bindings for
  the fractional charge. Two small dials can display all 170 subframe positions.

## 0.13.0 - 2026-10-14

- Publish the read-only `mega.mapping.charge:1:0` capability with charge phases,
  pause-aware live timing and exact Runtime/SFC launch evidence when available.
- Bind PNG atlas frames to whole/fractional charge or an integer flag's decimal
  digits. Keep bitmap instruments sharp without rotating or filtering textures.
- Restore local charge observations with practice snapshots. Document source
  block hitboxes, triangle clipping and collision/art ownership.

## 0.12.0 - 2026-10-13

- Advance the scene once at the native game-update boundary, independent of
  replaced entity managers. Keep the scene alive through native completion.
- Add map-authored slope aliases for native and mod blocks. Preserve the source
  block instance, type, data and blocking policy; native slopes handle sliding.

## 0.11.0 - 2026-10-12

- Add named destination pools bound to individual screen exits: random with or
  without recent-repeat exclusion, weighted random, shuffled bags and sequences.
- Select per crossing, at attempt initialization or through a reroll trigger.
  Change complete named link schemes together, with touch, screen-entry and
  scene-event triggers. Keep native edge arrival and velocity.
- Support automatic and fixed seeds with independent pool streams. Restore
  history, bag, selected schemes and trigger contacts through native saves,
  practice snapshots and Runtime shared world state.
- Validate ownership, destinations, weights and impossible histories before
  activation. Document basic and advanced setups in the screen teleports guide.
- Require JK Runtime 2.1.0 / API 2.3. Warp forecasts stop at dynamic crossings;
  they never advance the live randomizer.

## 0.10.0 - 2026-10-12

- Load optional mapping settings and screen, transition, prop, particle and GUI
  files from the map's familiar folders. Resolve IDs across files and reject
  conflicting legacy/new entry points. Keep legacy scenes, includes and layouts.
- Add `SceneCacheCompiler --migrate` with validation, rollback and original-file
  backups. Convert the handbook and authoring-kit examples to the new layout.
- Read scene textures compiled by ordinary Worldsmith, preserving premultiplied
  alpha and the existing decoded resource budget.
- Hash the combined scene for cache validation. Keep saved IDs and the public
  scene API unchanged. Require JK Runtime 2.0.3 / API 2.2.

## 0.9.0 - 2026-10-12

- Add opt-in `MapLayout version="2"`: one `level+.png` atlas or bottom-up strip,
  60x45 through 480x360 cells, rectangular grids and exact screen counts.
- Allow individual screens to keep a coarser grid in the same image, with
  pixel-group validation and world-aligned sampling across resolution changes.
- Read compiled collision on the CPU and create native blocks with preserved
  materials, neighbour sampling and integer side links. Keep collision active
  when Mapping visuals are disabled; require JK Runtime 2.0.2 / API 2.2.
- Keep legacy More Block Sizes loading intact and skip its size/texture override
  only on version 2 maps. More Block Sizes remains optional for the new format.
- Add explicit custom-factory opt-in, resource limits, format validation and
  a step-by-step authoring guide. Credit More Block Sizes for level+.
- Rebuild `scene.mmgfx` with the updated compiler when upgrading maps that ship
  a scene cache; compiler identity validation remains strict.

## 0.8.0 - Runtime world execution

- Require JK Runtime 2.0 and use its behavior-tree control flow, hidden-wall
  contacts and native side-link lifetime.
- Bind declared scene execution state for shared-world networking and replay:
  running trees, waits, region edges/dwell, effects, flags and queued events.
- Evaluate host regions against any active actor. Receiving scenes restore host
  state without independently advancing actions or publishing personal saves.
- Validate authored scene identity and prepared effects before applying state;
  preserve existing light resources across repeated snapshots.
- Refuse scene-layout reloads while an active world session owns the bindings.

## 0.7.3 - bounded diagnostic logs

- Keep diagnostic logs to three 4 MiB generations. Oversized older logs retain
  their newest bytes instead of continuing to grow.

## 0.7.2 - shared player presentation

- Use Runtime body samples for player shadows, rims and reflections, including animated outfits and forms. Retain integer crop placement and reuse static samples.
- Requires JK Runtime 1.35 or newer 1.x.

## 0.7.1 - user-controlled scene activation

- Restore the ordinary persistent scene checkbox on every map.
- Remove shared map-controlled activation, screen markers and XML zones for Mapping presentation.
- Preserve scene state, public discovery APIs and side-link topology.

## 0.7.0 РІР‚вЂќ map-controlled activation

- Use JK Runtime 1.34 authority, shared screen markers and XML zones for scene presentation.
- Persist presentation Off on controlled map entry and lock the global switch while the map owns activation.
- Keep scene resources, persistent state, public API and side-link topology available while presentation is disabled.

## 0.6.2 РІР‚вЂќ MoreEndingOptions coexistence

- Give MME ownership of its prepared ending roles for the current map without
  removing MoreEndingOptions native patches or changing its settings.
- Skip duplicate foreign tree parsing only for those roles; release the guards
  at world exit. Verify both startup orders and repeated map/vanilla transitions
  with the installed MoreEndingOptions implementation.

## 0.6.1 РІР‚вЂќ visible custom results

- Draw authored result pages through the native statistics text pass, including
  when the game's outer drawing wrapper was inlined before map preparation.
- Verify native confirmation, drawing and final-counter retention after scene
  disposal with an optimized caller compiled before adapters are installed.

## 0.6.0 РІР‚вЂќ shared behavior orchestration

- Add typed, reusable scene trees with sequence/selector/parallel/decorator nodes,
  waits, flags, native sound and scoped effects; inline bounded nonrecursive subtrees.
- Share region, native gameplay, Hidden Kingdom and NPC dialogue events with Rules;
  connect native ending trees through explicit scene event/flag bridge nodes.
- Snapshot cursors, timers, event waits and once state; cancel effects on preemption,
  completion and faults; suspend queued gameplay actions during pause.
- Prepare authored effects once instead of serializing XML on every activation.
  Own gameplay subscriptions by scene so hot reload updates tree/rule interests.
- Include trees in reusable Objects, generated XSD/field catalogs and the inspector.
  Ship a node/lifecycle handbook and a compiled scene/ending handshake example.

## 0.5.0 РІР‚вЂќ reusable objects and native narrative

- Compile parameterized Object definitions into independent ordinary components,
  with instance-local IDs, events, flags and effect ownership.
- Add exact-culture strings, world/screen text, native intro pages and integer
  counters; retain native statistics and append map-owned result pages.
- Bind existing Old Man and Merchant entities for visual effects, attachments and
  selected reflections; add conditional Old Man quotes and native dialogue events.
- Require Runtime 1.29 for preparation before native intro construction and
  world-scoped module/mechanic policy. Do not unpatch foreign mods.
- Generate the complete XML field/default/live-edit catalog from the model and
  shared property registry; ship the XSD, narrative fixture and task-oriented docs.
- Keep source syntax in the one authoring pipeline, with strict validation and no
  alternate legacy runtime. Existing component IDs and graphics remain intact.

## 0.4.0 РІР‚вЂќ native authoring infrastructure

- Observe original Hidden Walls contact events; add native standing tests and
  Anchor references without replacing collision or inventing a new block palette.
- Retain originating screen metadata on native events; add native event sound cues.
- Extend the existing effect/property infrastructure to water, puddles, surf,
  planets, bushes, shadow receivers and rectangular light blockers.
- Rerender explicitly selected Prop/Node/player reflection participants using
  their live pose, deformation and equipment-aware sprite composition.
- Support all 15 custom-ending actor/controller files documented in ENDINGS.md,
  using MME's XML parser and native BT nodes; validate before binding. External
  prototype documentation is not the specification for this implementation.
- Partition ordinary prop/water/puddle work by screen, avoid unchanged light
  membership rebuilds and skip uniform-ambient copy/light-map passes.
- Require successful preparation; report invalid custom files/caches explicitly
  instead of substituting another execution path. Cache upgrades require rebuild.
- Document manual native workflows and ending contracts; compile documentation
  examples and test native ending adapters, rendering passes and teardown.

## 0.3.0 РІР‚вЂќ Runtime preparation

- Prepare layout, scene and GPU resources through Runtime before attempts;
  retain dormant rendering adapters within a world and release on world exit.
- Require JK Runtime 1.25 while retaining the scene API 1.0 ABI.

## 0.2.0 РІР‚вЂќ interactive scenes

- Add typed scene API, region/event rules, conditional flags, owned effects,
  repeat policies, fades, gameplay/presentation clocks and preloaded variants.
- Attach lights and props to the King or other props; update moving-light caches
  in place and exclude the carrying actor from its own light occlusion.
- Restore semantic scene state with Runtime snapshots; save declared flags at
  native save boundaries with context identity, migration and reset epochs.
- Add native inspector, property metadata, numeric drag editing, region views,
  world outlines, timer stepping, event simulation and recipe export.
- Reject non-finite input, retain authoring origins and ship compiled examples,
  an external API consumer, validation-only tooling and expanded XML schema.
- Require JK Runtime 1.12; preserve version-1 XML and native collision behavior.
