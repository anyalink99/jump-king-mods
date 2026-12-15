# JK Runtime changelog

## 3.1.0 - 2026-12-14

- Add `JKRuntime.World.MapFiles` (API 3.1, feature `map-files-v1`) so map XML configs
  are discovered by root tag anywhere in a map (map root, any non-vanilla subfolder,
  legacy `jk-runtime/` / `props/` / `screens/` paths, or an optional `<MapConfig version="1">`
  container), rejecting ambiguous duplicates with explicit paths.
- Allow `controlled="true"` directly on `<Mechanic>` inside `<Mechanics>` as an
  alternative to adding `JKRuntime.MapControlled:*` tags in `level_settings.xml`.
- Update `MapIdentity.GameplayV2` to hash all discovered mod configs and their `<Include>`
  files regardless of folder location, and list discovered configs in Mod Inspector and diagnostics.

## 3.0.0 - 2026-12-14

- API 3.0 major cleanup. Dependent SDK packages must rebuild against Runtime 3.0.
- Split third-party mod compatibility shims into lazy sibling `JKRuntime.Compat.dll`
  and the in-game Mod Inspector UI/session into lazy sibling `JKRuntime.Inspector.dll`
  inside the same `jk-runtime` package, keeping startup overhead zero when unused.
- Organize `src/UI/` into domain subfolders (`Core`, `Bindings`, `Menus`, `Grids`,
  `Commerce`), replace duplicated `UIApi` registries with `OrderedRegistry<T>`,
  and return ownership-safe `IDisposable` leases from every `UIApi.Register*` call
  (`scoped-ui-registrations-v1`).
- Replace WinForms/GDI+ usage in clipboard, text-entry subclassing and custom
  cursors with Win32 P/Invoke and isolate Cyrillic GDI+ font generation so
  `System.Drawing.dll` stays unloaded during ordinary ASCII gameplay.
- Centralize core `JumpKing.exe` private field access in `NativeGameMembers` with
  compiled `DynamicMethod` delegates, removing per-tick struct boxing on geometry
  and charge reads.
- Add `JKRuntime.Presentation.FrameCompositors` (`frame-compositors-v1`) so
  cooperating renderers and cameras coordinate through a typed contract instead of
  Harmony patch reflection.
- Surface mod/package load errors directly on the main menu (`! Runtime: N mod
  issues`) opening Diagnostics, cache `ModSettingsCatalog` assembly scans across
  restarts, and add `PackageBuilder.exe --inspect <Mod.dll>` for offline package
  and dependency auditing.
- Retire unused legacy APIs: `SimulationRegistry`/`SimulationSession`,
  `WorldInteractionMap` XML loader, one-time `UIApiPlus` `DataMigration`,
  internal block-catalog DTOs, and 1.x/2.x package schema shims.
- Freeze the API 3.0 surface in `tests/api-3.0.txt` and enforce snapshot freshness
  during every build.

## 2.11.0 - 2026-12-12

- API 2.15 adds Pan, Pitch and SetFilter to PreparedSound. Restarting a voice retains the settings and the native sound bus.

## 2.10.0 - 2026-11-10

- Freeze the complete API 2.13 ABI before adding API 2.14.
- Add bounded compatibility observations to diagnostics, with explicit unknown,
  unsupported and failed outcomes.
- Share versioned map fingerprints. Preserve replay v1 bytes; add gameplay v2
  collision, material, ending and map-module identity for new consumers.
- Report failed inspector state restoration while retaining retryable ownership.
- Separate private dependency checks from shared API identity contracts; preserve
  existing manifests and verify every sibling fallback before loading it.


## 2.9.0 - 2026-11-08

- Add API 2.13 material geometry, stable authored identity and factory/RGB provenance.
- Share bounded native handler preparation and owned registration with map loaders.
- Check relocation paths without executing provider writes; expose a factory
  geometry adapter for blocks whose external state needs provider-owned updates.


## 2.8.0 - 2026-11-07

- Add an owned final-frame sampling service with Sharp and Nearest modes.
  Native presentation and cooperating cameras share the filter without changing
  world drawing, physics or simulation timing. API 2.12 advertises `frame-sampling-v1`.
- Expose safe native menu row reads and replacements through the existing menu adapter.
- Share Smooth Rendering, its saved preference and high-rate controls across
  graphics menus and SFC. Visual consumers retain native Jump snapshots; All
  Inputs explicitly enables Jump buffering. Charge correction and fractional
  physics remain separate.

## 2.7.2 - 2026-11-07

- Base No Walk Off motion evidence on the executed movement step instead of
  Harmony owner allowlists. Inactive native and handler patches preserve ordinary
  walking; altered inputs, skipped calculations and inconsistent results yield
  for the affected step and recover when complete ordinary movement resumes.
- Observe composed position helpers without replaying callbacks or getters.
  Dormant Mapping coordinate hooks remain compatible; executed opaque movement
  paths and independent offsets release protection.
- Keep exact fractional displacement checks and add regressions for unfamiliar
  patch owners, conditional movement and replacements with matching final positions.

## 2.7.1 - 2026-11-07

- Restore No Walk Off with Mega Mapping Expansion 1.7.0 installed. Recognize
  Mapping's coordinate hooks when checking movement patches, including on maps
  using native physics. Exact displacement checks and rejection of unknown
  patches remain in place.

## 2.7.0 - 2026-11-06

- Keep map-only installations disabled outside their controlled maps while preserving
  global preferences after outside use or an explicit enable. History survives
  restarts; existing enabled settings are preserved on upgrade.
- Add API 2.11 preference initialization, explicit-enable and actual-use reporting,
  with conservative recovery when history cannot be read or saved.


## 2.6.3 - 2026-11-06

- Avoid rebuilding the entire map's topology when projecting points within the
  same screen. This removes repeated full-map scans from God mode on large maps
  such as Palace of Tangled Ways. Keep cross-screen links, boundary ownership and
  dynamic geometry invalidation unchanged.

## 2.6.2 - 2026-11-05

- Refresh the intro king preview and camera after switching maps, including when
  the previous save is still at its starting state. Use the loaded save once per
  intro without rereading map files or changing the player's saved position.

## 2.6.1 - 2026-11-05

- Keep mod settings popups intact when compact Workshop grids are enabled. The
  More Saves time editor now keeps its hour, minute and second selectors.

## 2.6.0 - 2026-10-31

- Add API 2.10 shared visual slope contours, filled polygon queries and swept
  particle contacts. Preserve native collision APIs and existing particle defaults.

## 2.5.0 - 2026-10-31

- Expose API 2.9: editors can lease the existing Prompted Jump Power controller
  outside Debug mode. Shared pointer gates keep toolbars from arming it;
  charge decorators and substep settings continue to use the same controller.

## 2.4.2 — 2026-10-28

- Assign the existing map colours to No Walk Off and Powers after their split.
- Use the Powers mechanic ID when Inspector checks an active Warp.


## 2.4.1 - 2026-10-28

- Keep No Walk Off available when a registered movement handler's unsupported
  helper is inactive, including JumpKing Blocks2's NoBrake. Only executing that
  helper yields unknown motion; callbacks still run once and explicit provider
  reports retain their neutral result.
- Preserve motion recording when Subframe Charge adds its reviewed conveyor
  cadence patches. Refreshing their coverage no longer leaves ordinary native
  ticks unobserved between fractional steps.

## 2.4.0 - 2026-10-26

- Add opt-in actor visual snapshots and independent renderers for recordings and multiplayer. Bound provider payloads, isolate failures, reuse unchanged snapshots and keep preparation outside Draw.


## 2.3.3 - 2026-10-23

- Guard Harmony debug logging during native mod discovery, before level callbacks
  run. Third-party mods' direct Harmony calls now survive logging I/O failures
  too, including engines loaded later. Keep writable logs and custom writers,
  preserve existing files at the 4 MiB limit, and show failures in Runtime
  diagnostics. Patch errors still propagate normally.

## 2.3.2 - 2026-10-23

- Validate fractional X movement with the same native-addition rounding as the
  physics adapter. Keep exact rejection of additional displacement and retain
  external-motion evidence, including neutral offsets smaller than a position ULP.

## 2.3.1 - 2026-10-22

- Keep owned patch installation and removal working when Harmony's optional
  debug log can't be written. Cap those file writes at 4 MiB without deleting
  existing logs, preserve custom writers and report the last logging failure
  in Runtime diagnostics.
- Attempt and world teardown now attempt independent releases after a failure,
  retain failed owners for retry and block activation over incomplete cleanup.
- Build foreign IL coverage only when diagnostics request it. Empty Inspector
  configurations no longer attach a player component or snapshot participant.
- Remove CLR profile replay, Harmony compilation observers, early module
  readiness and synthetic XML warmup. Read actual attribution history during
  loading and keep verified file-backed package loading with isolated fallbacks.
- Report background attribution write failures to evidence and diagnostics;
  successful writes clear the error. Reuse immutable compatibility verification
  while still checking the active foreign patches.
- Add a full-mod native menu/intro/restart/map-switch/resume check with the first
  120 presented frames and resource accounting, plus teardown fault injection.

## 2.3.0 - 2026-10-21 update

- API 2.7 adds explicit substep body registrations, a native-controller
  predicate for player scheduling, and scoped fractional movement evidence.
  Existing signatures remain available; new packages require API 2.7.
- Recognize the reviewed SFC physics and Conveyor cadence adapters when
  observing movement. Unknown patches still invalidate automatic evidence.
- Capture player component ownership once per pass and keep control observers
  with the input/tree during form changes.

## 2.3.0 - 2026-10-20

- Resolve CLR type-inspection requests that omit their requesting assembly only
  when manifests agree on the exact dependency identity and payload. Keep sibling
  path, identity and checksum checks; reject ambiguous or undeclared requests.

- Pack the reviewed block catalogue during the build. First use reads the
  prepared binary data without JSON reflection or metadata parsing in the game.
  Colour ownership, conflicts and the source catalogue stay unchanged.

- Ready plain managed mod images before profile replay, so lazy module activation
  doesn't hold up the compilation worker until gameplay. Skip module initializers,
  global methods, mixed-mode and multi-module assemblies; keep class initialization
  and gameplay callbacks at their original points.

- Cache verified SDK implementation images so the CLR can include embedded mod
  code in startup profiles. Preserve shell-relative settings and dependencies,
  native DLL discovery, and isolated loading when a cache or identity conflicts.

- Learn a local CLR compilation profile on first entry and replay it during a
  later launch's intro. Stop and discard unused prepared code before late Harmony
  patches, unpatches, another engine load or attempt teardown. Cache failures
  retain normal compilation; no setting or version change is required.

- Prepare run-attribution XML serialization and dormant world-boundary hooks
  before player handoff. World hooks survive retries and release at world exit.

- Split startup tracing for Conveyor compatibility into binary verification,
  bridge construction and hook installation. Opt-in startup traces also identify
  slow body behaviors without changing their return values or call order.
  A `frames` marker keeps frame and named-stage timings without dispatch probes.

- API 2.6 adds bounded ordered keyboard transitions, coherent held snapshots
  and an epoch for discarded input history. Legacy edge reads remain available.
- Add scoped per-device player input frames that restore native world input
  afterward and respect each device's capture guard.
- Add exclusive player substep leases. Selected components keep native order
  and late updates; entity saves, unrelated components and existing phase
  callbacks retain native cadence. Destruction safely releases ownership.
- Add authoritative simulation callbacks to the shared scheduler with catch-up
  timestamps. Simulation failures propagate instead of silently disabling the
  simulation owner.

## 2.2.1 - 2026-10-16

- API 2.5 adds `MovementSample.HitboxBefore`, captured before the native stage. Contact consumers no longer have to reconstruct a hitbox from a rounded world position.
- Recognize MME's reviewed physics-frame hooks in movement-stage coverage checks. Other unknown patches still invalidate coverage.

## 2.2.0

API 2.4 adds scoped CameraShots, shared draw-only NativeScreenView scopes, prepared XNB sounds, native item pickup notifications and hidden-wall identity/baseline reads. Assembly identity remains 1.0.0.0.

## 2.1.1 - 2026-10-13

- Recover pending module activation before the live player's update if native
  entity clearing destroyed its startup barrier. Explicit teardown still cancels it.
- Save rejected module activation and startup errors before cleanup, including
  failures returned by the module kernel without an exception. Keep preparation,
  scheduling, activation and teardown events in the bounded diagnostic journal.

## 2.1.0 - 2026-10-12

- Add API 2.3 scoped native side-link routers. Prepare a destination at the real
  edge crossing and commit or cancel its state with native execution.
- Allow owners to update their links while retaining shared state and teardown.
- Refuse Warp forecasts that cross dynamic links without spending live random
  state. Static routes and ordinary movement keep their existing behavior.

## 2.0.3 - 2026-10-12

- Recognize MME's collision layout in `mapping_settings.xml` when inspecting
  offline maps. Refuse pixel-map indexing instead of showing its empty scaffold.

## 2.0.2 - 2026-10-12

- Add API 2.2 block creation with source observation for alternate collision loaders.
- Allow native side links on exact-count screen arrays as well as square atlases.
  Existing square-layout calls retain their validation and ownership rules.
- Index legacy level+ sources in the offline map library. Report version 2 maps
  as unindexed instead of reading their stock scaffold as empty geometry.

## 2.0.1 - 2026-10-11

- Let charge providers supply Prompted Jump's effective hold interval. Support
  half, quarter, eighth and millisecond steps, plus authored map intervals.
  Keep the existing quarter-step registration API compatible.
- Make every substep reachable with one logical pixel of vertical dragging.
  Retain whole-frame dragging, native execution and exact jump evidence.
- Add API 2.1 package support; API 2.0 and 1.0–1.44 packages remain compatible.

## 2.0.0 - 2026-10-10

- Add scoped world actor draws and explicit per-screen projection for camera
  atlases, including passes without scene effects.

- Skip physical key reads when an input router marks its client inactive.
- Avoid child-array copies in ordinary menus and repeated fitting of unchanged
  dynamic labels. Keep world registration order and collection metadata prepared.
- Reuse Switch Blocks reflection contracts and avoid block-array clones and
  temporary string keys during map topology queries.
- Add shared map topology, bounded unfolding with repeated screen images,
  seamless attachment routes and camera-independent terrain queries.
- Exclude sealed side and vertical boundaries from presentation charts. Keep
  reachable branch images instead of treating screen numbers as spatial layout.
- Place whole vertical regions from authored entrances in a default spatial map.
  Retain conflicting cycles and self wraps as separate winding connections.
- Add dynamic native sibling rows with stable IDs and deferred menu mutation.
- Play the native equipment cue when a pinned-setting binding changes its value,
  including temporary holds, without repeating on held frames or refused edits.
- Add transport-neutral declared world state, transactional restoration, scoped
  authority, actor contexts and a bounded effect journal.
- Move native bird/wind state, hidden-wall contacts, pickup isolation and integer
  side-link ownership into shared Runtime services.
- Add the common behavior-tree executor and portable execution cursors. Mapping
  keeps authored leaf operations and presentation.
- Move the reviewed Switch Blocks compatibility profile out of Expansion. Keep
  the foreign DLL unchanged and separate actor edges from shared state.
- Inventory loaded foreign entity/block boundaries during preparation, including
  constructors and SDK implementations. Report unresolved semantics and bypasses
  without claiming universal deterministic interception.
- Keep assembly identity 1.0.0.0, public ABI and API 1.0–1.44 package loading.
  New packages target API 2.0.
- Review More Block Sizes 1.3.0.1 and retain loader provenance for its unchanged
  custom-size and meshing call sites.

## 1.44.1

- Make the entire native Back arrow clickable in menus, popups and compact Inventory, including its vertical draw offset and selected position.

## 1.44.0

- Share one proportional scroll indicator across lists, Controls+, Binds, debug actions, the merchant and Mod Inspector through `UiTheme.ScrollBar`.
- Keep a stable selected list item visible after data reordering.
- Document which UI services own layout, navigation, feedback and page lifetime, including the separate needs of grids and native variable-height menus.

## 1.43.0

- Reserve separate rows for binding explanations and command hints in Controls+ and Binds, so a full list can't overlap them.
- Restore native equipment feedback on Hold equip/release without repeated sounds.
- Expose the equipment cue to item providers through `UiSound.Equipment`.
- Finalize input coverage after native startup patches, and include installed binding compatibility in integration checks.

## 1.42.1

- Center fixed modes using the same font and layout as editable cells.
- Show menu navigation as Press and keep mode preferences editable during a gameplay fallback.
- Support provider-declared modes on automatically discovered enum bindings.
- Accept covered comparison-only physics rewrites without disabling input conversion.

## 1.42.0

- Put Mode before key slots and support editable choices, fixed modes and Unknown.
- Add Hold/Press conversion for native movement/jump, temporary boots/ring and
  bindable mod-setting toggles. Menus retain physical input.
- Inspect foreign input code and controller patch ownership for supported held
  predicates and fixed edge-triggered actions; refuse unproven conversions.
- Require explicit provider support for Both and expose logical Jump conversion
  to physical-timing consumers.
- Observe per-action mechanic predicates, yield on the first active contact,
  and invalidate stale coverage without replaying foreign callbacks.
- Relinquish temporary equipment ownership when another controller writes it.

## 1.41.0

- Add optional provider-owned Hold / Press / Both modes to binding definitions.
- Show the mode selector in Controls+ and both focused binding page layouts,
  with independent default reset and keyboard, controller and mouse navigation.
- Expose `binding-modes-v1`; providers retain storage and activation behavior.

## 1.40.1

- Keep modal controls exclusive across native polling, Subframe Inputs and fast
  menu publication. Replay HUD, Escape and seek commands no longer reach gameplay.
- Clear existing input on open/close, suppress queued keyboard actions through
  physical release, and retain a release guard after forced teardown.
- Follow current bindings and chord layers, attach hotplugged pads before native
  polling, and keep controller button hints updated inside modal pages.
- Add native/SFC/240 Hz regression coverage for modal routing and input handoff.

## 1.40.0

- Expose `GameClock.ReadVictory()` for the completed attempt's authoritative
  timer, even after native victory resets the current attempt.

## 1.39.0

- Add scoped, exclusive presentation camera targets with frame revisions,
  pause state and explicit seek cuts. Camera consumers can follow a viewer
  without moving the live player.

## 1.38.2

- Refresh setting checkboxes before processing input, so changes from another
  menu or binding can't turn the next click into a no-op before a redraw.

## 1.38.1

- Hide the ModsDebugActions parent menu while Mod Inspector or Registered actions
  is open, so it can't cover the child page.
- Check composed menus through the installed game's factory in graphics tests,
  including main/pause menus, return/reopen and pointer hooks.

## 1.38.0

- Move the former MGE Gimmick Library into ModsDebugActions as Mod Inspector.
- Observe loader call sites without patching foreign factories or constructors.
  Preserve corrected slope lines and finalize saved geometry after native callbacks.
- Add live block/factory diagnostics and explicit material preparation.
- Store inspector configurations and searches independently, without pins or MGE settings migration.
- Add scoped terrain-preparation registration for participating gameplay modules.

## 1.37.3

- Snap centered results attribution text to whole game pixels, matching UIApi+
  modal text. Odd-width headings and mod names retain their complete glyphs.

## 1.37.2

- Add a BoGMod3 adapter under Mod compatibility fixes. Its moving-platform
  updater keeps the original placement and physics without marking new player
  registrations as modified. Disabling restores native registration; existing
  attempt history stays intact.
- Rename the results attribution heading from `Flag sources` to `Modified by:`.

## 1.37.1

- Add an optional Controls+-style list layout to focused binding pages. It uses
  the same primary/secondary slots, capture, Clear and Default behavior.

## 1.37.0

- Add Debug Mode prompted jump power: right-drag to select Jump% hold frames,
  tap Jump to execute, and latch a tapped direction during charge. Drag again
  to adjust the prompt; a stationary right-click restores normal input on
  release. Draw the prompt above the king in MenuFont.
- Support effective Quarter-step Charge and native surface multipliers. Cancel
  pending charges on pause, focus loss, teleport and controller changes.
- Keep direction within the current charge. Earlier movement and previous
  jumps don't affect a neutral prompt; clear its arrow on takeoff or cancellation.
- Add scoped quarter-step registration and a decorator yield query through
  `Gameplay.DebugJumpPrompt`.

## 1.36.0

- Added optional PreparedSound and PlayerUpdates helpers for reusable audio and input-phase callbacks.
- Prepared sounds share native pause and reliable restart handling.
- Existing low-level APIs remain available; the SDK includes sound and mod-owned afterimage examples and a task-oriented guide.

Runtime and UI changes share this changelog. Earlier UI-specific release notes
are retained in the [UI history archive](docs/history/ui-changelog.md).

## 1.35.0 - shared player presentation

- Add `JKRuntime.Presentation`: outfit/body/complete samples, scoped provider
  contexts, layer roles, ordered player visuals and appearance publication.
- Resolve native and reviewed active HitboxResizer anchors without deriving
  visual placement from collision size. Mark unknown draw patches approximate.
- Provide owned GPU freezes and explicit detached pixel readback with bounded
  capture surfaces, preserved render state and integer crop offsets.
- Add namespaced cosmetic signals with delivery provenance and an optional typed
  replay actor provider. Keep Runtime independent of Wardrobe's asset format.

## 1.34.1 - exclude Mapping scene activation

- Remove Mega Mapping Expansion from the common screen marker palette and colour reservations.
- Keep the activation contract and existing colours for gameplay mods and Smooth Camera.

## 1.34.0 - map mechanic activation

- Add shared map authority, On/Off/Local screen declarations, bounded XML zones and typed parameters.
- Persist provider enable Off on controlled entry, leaving preparation and inventory unchanged.
- Add an owned native player-boundary observer for safe controller transitions and inspectable denied providers.
- Reserve nonblocking screen colours and reject conflicting factories/authoring before activation.

## 1.33.0 - shared cosmetic particles

- Add actor-owned reusable particle systems with bounded capacity, stable render
  order, explicit simulation clocks and drop/peak counters.
- Share prepared native collision cells across world scopes; refresh foreign
  geometry per update and support off-camera screens, invalidation and live fallback.
- Add bounded ordered sprite submission without changing the caller's render pass.
- Migrate Wardrobe+ and More Items' Jetpack to the shared infrastructure.

## 1.32.1 - dormant foreign movement handlers

- Support managed value-type field addresses and scalar float field reads/writes
  in bounded motion analysis. Registered but inactive CursedIce, SlideOn and
  SideLock handlers no longer disable No Walk Off on unrelated terrain.
- Retain refusal for speed-dependent writes, arbitrary addresses and by-ref
  helper calls; direct body movement remains visible to the existing guards.
- Reproduce ordinary and low-gravity edge walking with the installed foreign
  handlers registered together, including release/repress in both directions.

## 1.32.0 - material contracts and movement evidence

- Add pure, budgeted support queries and scoped typed material declarations with
  optional read-only state capture and links to geometry/state services.
- Observe actual native/additional contact acceptance and before/after changes
  at seven native movement stages, shared by body and dormant without consumers.
- Extract shared Harmony method validity leases and use them in both arithmetic
  and movement-stage observation. Preserve explicit unknown coverage after mutation.
- Add opt-in 256-event movement traces, detached JSON export without overwrite,
  diagnostics coverage, a compiled SDK example and the interop handbook.
- Verify independent providers, actual collision callbacks, ownership, failures,
  mutation, both preparation orders, bounded recording and allocation-free sampling.

## 1.31.0 - observed movement arithmetic

- Add scoped horizontal motion observations, shared per-body capture, on-demand
  handler diagnostics and explicit reports for participating providers.
- Analyze bounded managed arithmetic without provider-name allowlists. Capture
  operands from the single real invocation, including stateful property reads.
  Identity handlers need no method instrumentation. Unknown branches, escaped
  speed, unsupported operations and changed patch graphs remain unknown.
- Check ordered scaling/carry, side effects, exceptions, shared consumers,
  disposal, patch invalidation, steady-state allocations and installed Harmony
  versions. Mega Gameplay Expansion consumes this API for No Walk Off.

## 1.30.5 - persistent activation failures

- Add a standalone LessAutoEquipping migration example with legacy preference
  compatibility, scoped Harmony patches, native-method fixtures and packaged
  menu/data-path checks. Include it in the SDK and its build validation.

- Preserve the original module and preparation errors in
  `JKRuntime.ActivationError.log` beside the Runtime DLL before teardown.
  Steam launches no longer require a captured console to diagnose a missing
  required module. The file holds the latest fatal activation failure.

## 1.30.4 - optional map integrations

- Apply map-owned package ordering only when the target module is installed.
  Capability dependencies and map-policy requirements remain mandatory.
- Allow Stereo Madness to load with Runtime and MME alone, preserving controller
  ordering when Ball King, Casual Jumping, Smooth Camera or Subframe Charge exist.
- Keep standalone module ordering validation unchanged.

## 1.30.3 - Workshop map transitions

- Run world teardown, map-package discovery and SDK preflight at native
  LoadAssets after the Workshop menu selects content, before assets/screens load.
- Detect direct root changes before attempt preparation as a fallback.
- Rebuild authored intros and controller resources for the selected world.

## 1.30.2 - embedded map packages

- Discover SDK packages in `jk-runtime/modules/<package>/*.jkmod` before map
  preparation. Companion dependency DLLs stay beside the package shell.
- Remove map-owned registrations on world exit and restore them on re-entry,
  without adding entries to the native mod or map menus.
- Keep DLLs out of map roots so Worldsmith classifies these bundles as levels.

## 1.30.1 - loaded-map navigation in Jump King Manager

- Add Settings > Mod compatibility fixes, enabled by default and persistent.
- Adapt the reviewed Jump King Manager's area buttons and screen selector to
  loaded location definitions and screen count; refresh on world changes and
  restore its original controls immediately when disabled.
- Navigate using the current player's hitbox and loaded collision data, support
  screens beyond the vanilla enum, and retain the Manager's save/coordinate tools.
- Report unsupported foreign builds and missing Harmony in Runtime diagnostics.

## 1.30.0 - shared page sessions and reproducible SDK builds

- Unify modal/embedded Cancel policy, release boundaries and page ownership.
  Embedded draw failures terminate the lifetime instead of reopening every tick.
- Add UiPageStack for owned nested editors with top-only input/drawing, preserved
  parent state and exhaustive teardown. Keep the existing IUiPage ABI.
- Export a runnable scoped main/pause UI example as the default SDK entry point.
  Align the interaction example and handbook with the same authoring path.
- Check documented entry-point names and current SDK versions against compiled
  metadata. Compile/package examples and build the detached UI template.
- Validate in fresh isolated directories, include Steamworks.NET explicitly,
  and publish DLL/SDK only after checks, retaining previous artifacts for rollback.

## 1.29.0 — map policy and intro preparation

- Read world-owned module requirements, cooperative suspension, mechanic denials
  and explicit foreign-assembly conflicts before map callbacks. Preserve settings.
- Freeze module suspension consent at registration; reject missing/rejected map
  requirements before gameplay rather than silently running a degraded map.
- Prepare attempts before the native intro tree, consuming the following normal
  preparation hook once. Keep direct GameLoop entry covered.
- Add map-policy-v1 and intro-preparation-v1 with unchanged assembly identity.

## 1.27.1 - native inventory spacing and item colors

- Merge mod and cursed items into one column, leaving three unlabeled groups.
- Size columns to their contents and use the native inventory format for frame
  padding, anchoring, row spacing and Back placement. Remove duplicate cursor
  insets and the extra footer reservation.
- Preserve registered inventory item colors, with pixel comparisons against
  original row rendering. Skip inventory layout refresh on idle input ticks.

## 1.27.0 - compact inventory

- Add Compact Inventory to Runtime Settings, on by default, with a persistent
  opt-out to the original list. Keep native ownership conditions and item menus.
- Arrange registered mod items, cursed equipment, cosmetics and miscellaneous
  items in four unlabeled columns. Wrap names and show native equipped marks.
- Add column navigation, independent overflow scrolling and matching mouse hit
  areas. An open item menu retains input ownership; unknown custom row types
  retain native rendering and navigation.
- Add installed-game graphics/input regressions, settings round trips and the
  frozen 1.26 API surface. `UIApi.Supports("compact-inventory")` exposes support.

## 1.26.3 - segmented grid separators and native cursor spacing

- Split horizontal grid separators per column and add vertical segments between
  adjacent entries, limited to their content height. Keep gaps between segments
  and avoid cell outlines.
- Match native cursor geometry: 16-pixel text inset and a five-pixel selected
  shift. Reserve both when wrapping titles and metadata.
- Move Optimizations and Diagnostic mode into JK Runtime Settings in both main
  and pause menus, preserving their saved values and behavior.
- Validate separators and cursor geometry against actual native-font pixels.

## 1.26.2 - menu lifecycle, viewport safety and adaptive grid rows

- Clear interrupted menu decorators on exit/reentry, so Settings and vanilla
  Workshop Next require a fresh confirmation. Preserve genuinely active children
  and close interrupted embedded page lifetimes exactly once.
- Keep native settings and Workshop windows inside the game viewport. Oversized
  lists scroll to the selected row; mouse regions follow the visible rows,
  including native Workshop popup selectors.
- Size each three-column grid row by its tallest wrapped entry. Pack complete
  rows into the available height, add thin horizontal separators and reproduce
  the native five-pixel selected-text shift without changing wrapping.
- Add actual native lifecycle and nested-click regressions, pixel shift checks,
  viewport/scroll hit tests and headless adaptive layout/resource-lifetime tests.

## 1.26.1 — original menu behavior and compact Workshop layout

- Remove global selection/back audio hooks. Keep Move and Back silent, use
  native selectA for accepted actions/settings edits, and leave unavailable
  shared controls silent. Existing consumer binaries inherit this correction.
- Use three columns and up to twelve text entries per page, with the native
  selection arrow, no cell frames/highlights and no duplicate title footer.
- Recover complete Workshop author strings, retain status metadata and native
  completion icons, and wrap names using cached pixel-font layouts.
- Allow focused Runtime-only release installation without rebuilding or
  replacing unrelated installed feature mods.

## 1.26.0 — native UI feedback and readable Workshop names

- Add `UiSounds.Play(UiSound)` and `ui-feedback-v1`: shared native menu assets,
  existing SFX volume, semantic move/confirm/change/back/error cues.
- Add menu navigation/back feedback through menu hooks (removed in 1.26.1);
  complete feedback for debug actions, controls, bindings, text entry, pins,
  merchants, diagnostics and shared list/number/command controls.
- Use white normal text, a separate disabled gray and readable secondary copy.
- Replace the compact Workshop grid with two wide columns, native ornamental
  frames and cursor, wrapped pixel-font names and a selected-title caption.
  Cache name layout and reuse the visibility scratch list between updates.
- Retain the released 1.25 API surface; add native GPU/name-capacity and
  warmed-menu feedback regressions. No gameplay or input binding changes.

## 1.25.0 — infrastructure and composition

- Add protected settings recovery, stale-writer detection and atomic durable commits.
- Add bounded background work, native component ownership and explicit movement leases.
- Share physical keyboard observations and the presentation scheduler across consumers.
- Add scene/camera target ownership and final frame styles; preserve native simulation cadence.
- Move the optional native performance caches and migrated preference into Runtime.
- Add retryable shared Harmony patch groups and an embeddable text editor with bounded asynchronous clipboard work.
- Isolate incomplete discovery metadata and retain the complete released API 1.24 baseline.
- Compile Runtime suites once while keeping process isolation; coordinate content-verified Fast reuse and explicit integration fixtures.


## 1.24.0

- Add per-producer keyboard capture gates with independent release draining and
  capture-generation invalidation for queued action streams.
- Expose `UIApi.AcquireTextInput()` for custom editors using the same ownership
  and cleanup contract as the shared on-screen keyboard.
- Clear cached native keyboard/menu frames on text editor transitions; retain the
  permanent keyboard gate underneath modal input layers, including when no custom
  bindings have previously been configured.
- Preserve gamepad/pointer text entry and update editor focus history while inactive.

## 1.23.0

Append JumpEvidence.BufferedHold for a physically measured release whose charge
starts at native buffer acceptance. Existing enum values remain unchanged.
BufferedNative continues to describe uncorrected native buffers, including
automatic maximum charge and unavailable physical release evidence.

## 1.22.0

Add exact fractional hold-frame counts to JumpResult and an extended constructor.
Existing constructors and integer properties remain binary compatible; fractional
results leave integer counters null instead of silently rounding. Surface-scaled
charge time remains separate from the input-frame count.

## 1.21.1

Diagnostic mode separates map-switch content groups, native texture/audio/font/effect
readers and audio-thread unload synchronization. Each performance window also
records source/destination map paths and the selected title. The hooks are removed
when diagnostics is disabled; loading order, content ownership and saves are unchanged.

## 1.21.0

- Add `UI.MenuTreeSession`: one tree lifetime, explicit native/presentation
  dispatch, sticky completion and failure, and a pending-result handoff retained
  when the clock changes. Presentation updates cannot start or restart a tree.
- Attribute native map-load costs separately in Diagnostic mode: SetContent,
  resource reinitialization/loading, screen loading, intro/entity/prop creation,
  attempt preparation and gameplay handoff. No save or load timing is changed.

## 1.20.0

- Add `NativeWorldGeometry.TryReadNativeBounds` to read stored bounds of exact
  native block types without invoking virtual/custom geometry code. Unknown
  types and subclasses return false; they must not be treated as empty space.
- Keep assembly identity 1.0.0.0. New packages declare API 1.20 through the SDK.

## 1.19.0

- Add `Input.NativeInputFrames` for complete native pad snapshots and menu input
  scopes that clear consumed input on exit, including exception cleanup.
- Preserve active menu rows by identity when pinning or updating integrations;
  defer removal of an open row and compose later edits with the pending list.
- Forward pinned wrapper resets to native child settings, preventing old open
  pages from reopening without confirmation. Pinning refreshes only the pins.
- Preserve disabled rows, prepare layout before publication, and restore pinned
  settings in memory if persistence fails.

## 1.18.0

- Add a persistent native Diagnostic mode toggle: reversible measurement hooks,
  bounded rolling performance reports, startup tracing and callback profiling.
- Add `RuntimeApi.MeasurePerformance` for game-thread module substages, and
  `NativeFrameDispatch` for explicit non-inlined presentation-scheduler boundaries.
- Add a native `CanChange` dependency overload to `SettingToggle`, retaining the
  existing constructor and assembly identity for binary compatibility.


## 1.17.0 — shared text entry

- Add `UiTextEntryPage` for modal, embedded and composed pages: native Windows
  character input, caret/selection, paste, and gamepad/pointer character keys.
- Isolate typing from native keyboard bindings and Runtime shortcuts; wait for
  release on normal close and drain held keyboard input after forced teardown.
- Add page-owned Latin/Cyrillic fallback rendering and `text-entry-v1` discovery.
  Existing page contracts and stable assembly identity remain compatible.

## 1.16.2 — preserve flag sources across native resets

- Observe native save reset and teardown to retain the sources of an inherited
  modifier count. Do not carry removed handlers or assume matching counts imply
  matching provenance. Unknown/unobserved resets remain conservative.
- Display `Flag sources` with a registration explanation. Every native marker
  follows the same attribution policy; no per-mod usage filters or exemptions.
- Persist inherited sources separately and expose them in diagnostics. Native
  saves, counters, achievements and third-party mod registration are unchanged.

## 1.16.1 — run modifier diagnostics

- Preserve the reason for unknown native flags in the attribution sidecar and
  explicit diagnostics report. Older unknown records remain unknown, with a
  legacy-history explanation.
- Add opt-in bounded registration tracing with call stacks, behaviour types,
  before/after native counters, attempt identity and observer status. Each launch
  writes a separate local file through a background worker.
- Clarify that attribution records handler registration, not actual feature use.
  Native flags, achievement policy and mod gameplay remain unchanged.

## 1.16.0 — focused binding pages

- Add public UiBindingsPage and binding-pages-v1 capability for an explicit list
  of registered IDs. Keep constructors idle and use existing binding storage.
- Share primary/secondary slot editing with Controls+; support clear/default,
  mouse navigation, one/two-button capture and device/focus cancellation.
- Migrate Smooth Camera, MGE and Ball King to this common component.
- Preserve previous API signatures, binding IDs and device profiles.

## 1.15.2 — conveyor jump discovery

- Repair the reviewed ConveyorBlockMod exit lookup in memory. Native exact-type
  discovery cannot find JumpState subclasses; resolve the unique live node.
- Preserve conveyor reset conditions and horizontal momentum. Do not patch shared
  generic native methods or suppress exceptions from unrelated conveyor logic.
- Prepare compatibility before gameplay, recheck at activation and refuse managed
  jump replacement before graph mutation when a loaded conveyor cannot be protected.
- Report adapter state and test the original installed DLL across installed Harmony
  engines, native/subclass graphs, restoration and actual compiled SFC state.

## Documentation maintenance (unreleased)

- Added a developer handbook, lifecycle/ownership reference, settings/commands,
  state/time, packaging, troubleshooting and verification guides.
- Clarified preparation boundaries, disabled-path costs, native pause observations,
  command inline/deferred failures, snapshot epochs and durable-file limitations.
- Export all example sources and handbook dependencies in the standalone SDK.
  Generate a public signature index from the built assembly and validate source/SDK
  links, anchors, guide routes and matching exported copies during the build.
- Compile and exercise preparation/state examples; move the UI integration sample's
  map reads into attempt preparation. Runtime gameplay behavior is unchanged.

## 1.15.1 — Controls+ discovery inside SDK packages

- Inspect the loaded implementation behind each SDK shell for legacy bindings.
  Ball King's Morph binding is visible again without per-mod registration code.
- Preserve the shell-based binding ID and saved Controls+ assignments; keep
  cached metadata, retry uninitialized settings and read replacement settings live.

## 1.15.0 — scoped preparation before player handoff

- Add optional SDK OnWorldReady and BeforeAttempt callbacks with RuntimeScope
  ownership, dependency ordering, cancelled-intro cleanup and retryable failures.
- Share native intro/world-exit hooks across mods; retain synchronous fallback
  for loaders without an early preparation callback.
- Prime native item reads and dialogue compatibility before intro entities.
- Add allocation-free opt-in startup substage scopes. Capture preparation and
  native handoff without spending the gameplay trace budget on intro frames.
- Migrate Camera, Replays, Mapping, Mega Gameplay/Ball audio and More Items inventory.
  Keep player attachment, save changes and native simulation at their existing stages.

## 1.14.0 — adjustable Debug Actions

- Add live labels, Left/Right adjustment callbacks and confirm hints to debug
  actions without changing the existing constructor or plain action behavior.
- Support mouse arrow targets and native binding hints for value actions.
- Retire standalone Hammer King DLLs when installing More Items, retaining
  rollback backups and user settings.

## 1.13.6 — cache repeated menu discovery

- Remember file assemblies without SDK manifests instead of probing them again
  for every settings entry. Newly loaded assemblies still participate in discovery.
- Cache the static metadata used to find legacy Controls+ binding containers.
  Retry null/failed getters and partial type loads; retain live settings getters
  for replacement containers. Dynamic assemblies remain discoverable.
- Validate those discovery/retry contracts and compare native menu construction
  with the installed mod set using the temporary automatic menu probe.
- No changes to native input, physics, behavior-tree order or frame scheduling.

## 1.13.5 — remove restart I/O while retaining native scheduling

- Queue immutable run-modifier records on one background writer. Coalesce pending
  changes, preserve current attempt evidence before persistence, retain atomic
  durable writes and wait briefly on normal process exit.
- Prime missing native inventory/settings cache entries at level start, using
  the existing forecast cache adapter. Preserve native writes and restart resets.
- Remove the elapsed-time reset introduced in 1.13.3: Runtime again leaves the
  native update accumulator and first-frame scheduling untouched.
- Verify background-write coalescing/races, resume/new-attempt isolation, storage
  failures, native cache results/writes and unchanged inventory file contents.

## 1.13.4 — identify slow callbacks in opt-in restart traces

- Separate native update phases and retain the type of entity/component callbacks
  taking at least 0.5 ms; increase bounded capture storage to avoid losing the end
  of a restart with many catch-up updates.
- Separate run-modifier snapshot reads, sidecar reads and writes. Extra native
  hooks remain opt-in and names are formatted off the gameplay thread.
- Verify actual native dispatch records slow callbacks. This diagnostic update
  leaves the remaining live restart hitch for further profiling.

## 1.13.3 — prevent simulation catch-up after restart initialization

- Reset the native elapsed-time accumulator once after all startup callbacks
  finish, at the end of the outer update. Expensive initialization no longer
  creates a burst of gameplay updates with no intervening draw.
- Retain the configured simulation interval and total game clock. Verify the
  actual native reset removes accumulated startup time and leaves ordinary
  update accumulation intact.

## 1.13.2 — opt-in restart tracing

- Add bounded in-process startup measurements for diagnosing remaining live
  restart stalls: module activation, Runtime setup, updates, draws/presentation,
  frame spacing and GC counts. Capture first 120 draws, retain six reports.
- Keep tracing off unless explicitly enabled before process startup; snapshot
  formatting and disk writes occur on a bounded background worker.

## 1.13.1 — remove diagnostic work from playable frames

- Stop collecting assembly/Harmony inventories and exporting files during the
  first entity update of every attempt. Explicit diagnostics export remains.
- Coalesce pointer status snapshots on a bounded background writer; avoid
  building unchanged diagnostic text every frame. Contain storage failures.
- Verify no automatic report files on activation/restart and retain manual
  text/JSON exports, pending-write coalescing and failure isolation.

## 1.13.0 — controller and charge-policy ownership

- Add independent native charge suspension leases with load-order-independent
  policy registration, settings refresh, release and unload.
- Reattach only after the final reservation is released; suppress native charge
  observations while another controller owns jumping.
- Clean partially acquired policies, retain both errors when controller changes
  and reattachment fail, and refuse controller mutation after failed detach.
- Test overlapping reservations, load orders, unload/reload, retry, thread and
  reentrancy guards, and failed cleanup. Retain the shipped 1.x assembly identity.

## 1.12.0 — scoped pages and reliable shared ownership

- Add ScopedUiPage, measured UiPageLayout, shared UiPageCommand routing/hints,
  stable-ID UiList and bounded UiNumberControl with captured pointer drag.
- Wrap all footer rows inside GuiFrame; wrap long text by text elements.
- Coordinate modal suspension with other owners, clean partial opens, preserve
  same-owner replacement registrations, and retain retryable failed cleanup.
- Cancel drags on page close, surface/focus changes and keyboard takeover.
- Freeze the 1.11 public ABI alongside 1.2/1.3 and update the SDK task guides.

## 1.11.2 — keep the cursor when pressing Escape

- Any physical keyboard key except Escape hides the cursor, including unbound
  keys and modifiers. Escape keeps mouse mode active while navigating back.
- Escape combined with another key still hides the cursor; Escape alone never
  reveals a hidden cursor. Controller input continues to hide it.

## 1.11.1 — responsive cursor movement

- Move the pixel cursor to the native Windows cursor plane instead of rendering
  it into the game's 60 Hz scene. Preserve the artwork, tip hotspot, integer
  scaling and first-click activation without changing simulation timing.
- Restore the previous window cursor on focus loss, UI exit and teardown;
  retain a software fallback if native cursor creation fails.
- Check native cursor colors, sizes, hotspot, reuse and ownership alongside
  existing activation, click, wheel and list-hover regressions.

## 1.11.0 — stable lists under the mouse

- Add `UiListViewport` to store scroll position separately from selected rows.
- Hover and clicks leave the viewport stationary; wheel explicitly scrolls it,
  and keyboard/controller navigation explicitly follows selection.
- Apply this to Controls+, debug actions, merchant lists, Replays and Wardrobe+.
  Wardrobe keeps an independent viewport for every page in its navigation history.
- Regress repeated edge-row hovering, wheel scrolling, keyboard wrapping and
  shrinking/empty lists, including real menu rendering and pointer dispatch.

## 1.10.2 — mouse in the initial main menu

- Initialize pointer hooks during native BeforeLevelLoad, before the title menu
  is built, instead of waiting for OnLevelStart and the first playable run.
- Keep pointer hooks across level-service teardown; title and Workshop menus
  do not need a player or an active Runtime module session.
- Write `JKRuntime.Pointer.txt` beside the DLL with startup, focus, viewport,
  surface and input status, including before the level report exists.
- Graphics tests invoke the native startup entry with Runtime idle and no
  player, then exercise the warmed scene loop and real menu click routing.

## 1.10.1 — activate mouse hooks after game warm-up

- Hook the real `JumpGame.Update/Draw` loop. The old `Game1.MyUpdate/MyDraw`
  forwarding methods could be inlined before mod startup, silently bypassing
  pointer input and hit-region registration despite successful patch installation.
- Exercise an optimized, already-warmed native caller in graphics regression
  tests, using the same shared Harmony version as the installed game.

## 1.10.0 — mouse navigation

- The first left click reveals a cream and gold pixel cursor; a subsequent click
  activates the hovered item. Keyboard/controller input hides it again.
- Wheel navigation and right-click Back cover native menus, Workshop/mod grids,
  Controls+, pinned settings, merchant pages, Wardrobe+ and Replays.
- `UiPointer` lets pages register hover, click, action and scroll regions during
  Draw; callbacks execute in Update. Only the top surface receives input.
- Map window coordinates through the actual game viewport, ignore letterboxes,
  release mouse controls on focus loss and let Controls+ capture mouse bindings.

## 1.9.0 — frame-aware footers

- Add `UiTheme.FooterRow` with 16 px frame padding and 4 px row spacing.
- Anchor controls, mod settings, merchant and replay footers to their owning
  frames. Wardrobe reserves room above its two footer rows for status and hints.
- Check footer containment and rendered empty space above the frame border.

## 1.8.0 — consistent pixel UI

- Use the native GuiFrame gray (#727272) for neutral button, card and panel borders.
- Size command groups to their content, with fixed gaps and centered text.
- Snap shared text and centered grid labels to integer game pixels.
- Resolve physical hints in Controls+, mod settings and merchant pages. Native
  menus can request distinct Confirm and Jump bindings without modal fallbacks.
- Mod settings use Boots for Make bindable, avoiding the default Jump/Confirm
  binding collision while keeping the displayed button and action consistent.
- Replays and More Items adopt the shared renderer and control hints.

## 1.7.0 — Workshop pages and physical button hints

- Add `UiMainMenuPlacement.Workshop` for pages inside the Workshop submenu,
  preserving Mods and Back without adding a Pause entry.
- Add `UiInputHints` to resolve modal actions to current device bindings and
  Controls+ chords. Shared command badges allow longer physical key names.
- Document the button-and-action hint standard and use it in the SDK example.

## 1.6.0 — isolated flight teleports

- Add optional `INativeFlightTeleports` at the native body teleport stage.
  Worlds without it retain side-exit refusal; live teleport behavior is unchanged.
- Mega Gameplay Expansion 0.7 follows native link destinations, coordinates and
  camera rules in its private forecast world, within the ordinary flight budget.

## 1.5.1 — restart forecast cost

- Populate missing native inventory/equipment read-cache entries during flight
  forecasts. Preserve existing entries and updates; write no saves. Avoid
  repeated inventory reads after a restart clears the native cache.

## 1.5.0 — native flight continuation and wind

- Add an optional clocked wind world for ballistic forecasts, with native
  activation, NoWind and snow rules. Preserve the wind latch on transfer.
- Resume a captured BeforeXMovement tick without applying wind or the water
  cache twice. Clone collision-frame containers instead of sharing them.
- Mega Gameplay Expansion 0.5 uses this contract for cooperative Warp forecasts
  and water/sand/wind regression coverage. Older wind-free worlds remain valid.

## 1.4.0 — shared gameplay contracts

- Observe native gameplay without SFC; attach its physical timing to one jump
  event while retaining the existing Jump% hook and buffered-jump behavior.
- Add cached logical actions and shared physical action streams with independent
  bounded queues, one binding authority and unchanged backend quality rules.
- Share native pause observations and multi-owner component suspension. SFC and
  Warp use these services; no high-rate reader or simulation starts by default.
- Add mechanic composition/conflict metadata and first-party activation reports.
  Keep Ball King's contour correction local and preserve native geometry.
- Embed the shared colour catalogue and register existing Ball/Mega variants,
  keeping scope separate from solidity and rejecting conflicting colours.
- Move Warp's reviewed native ballistic adapter into Runtime. Add first-differing
  tick/field conformance and compare Mega flight against each native body tick.
- Add bounded owner-labelled history, opt-in callback trace in Runtime diagnostics
  and outstanding-resource reporting. Preserve explicit unsafe-rollback failures.
- Freeze the 1.3 ABI alongside 1.2 and run an unchanged old-reference consumer.
  Expand SDK examples, XML service documentation and author/player guides.

## 1.3.0 — scoped geometry and SDK safeguards

- Add explicit versioned geometry profiles without global collision replacement.
  Ball King exports its existing contour and keeps third-party geometry providers.
- Centralize native screen/block reads and constructor-free slope copies. Preserve
  the loaded native geometry, including intentional third-party corrections.
- Add an on-demand mechanic inventory to diagnostic reports; Ball King registers
  its current form. Inventory entries do not grant simulation coverage.
- Add actor-local presentation leases. Warp and Replays use them to retain ticks
  while the body's physics is suspended; replay particles are not serialized.
- Guard scope teardown against reentrancy and new registrations during cleanup.
- Freeze the previously installed 1.2 public ABI and check it during every build.
  Keep assembly identity 1.0.0.0. Structural ABI checks do not prove all semantics.
- Stamp package minimum API from the SDK version instead of always claiming 1.0.
- Build a standalone SDK template and XML documentation alongside the payload.
- Extend coordinated installation to both Mega mods, with dependency collision
  checks and an explicit, backed-up local Screen Solver removal option.

## 1.2.0 — simulation foundation (unpublished)

- Harden body registration thread/lifetime checks; reject unknown phases and
  continue cleanup after individual failures, retaining failed leases for retry.
- Drain all pending command cancellations even when callbacks throw, preserve
  their errors and tear down the command pump. Reject work during cancellation.
- Enforce game-thread jump event subscription, delivery and unsubscription.
- Add lazy, explicitly driven simulation sessions; no idle capture or update hook.
- Resolve exact-version coverage, provider conflicts and phase/dependency order.
- Copy serialized branch state, bound payloads/events and reject expired contexts.
- Invalidate sessions on provider changes and level teardown; retain the 1.0 ABI.
- Add native wind-waveform parity tests. Full player/world and mod adapters remain
  in development.

## 1.0.1 — foreign run-modifier attribution (unpublished)

- Observe native registration/removal through an already loaded Harmony 2;
  no extra Harmony DLL or compile-time dependency.
- Match behaviour assemblies to native mod names; label shared libraries as
  unresolved authors instead of guessing. Capture pre-start/same-tick markers.
- Share evidence with the explicit API: deduplicate overlapping observations,
  preserve native registration multiplicity, permissions, results and exceptions.
- Prefer the engine already patching registration methods, refuse independent
  conflicting patch tables, and detect later hook loss without fighting other mods.
- Add actual native-call fixtures on Harmony 2.2.2/2.3.3/2.3.6, both patch orders,
  nested calls, skipped/throwing foreign patches and mixed-engine conflict tests.
- Keep the 1.0 assembly/API ABI; no dependent-mod migration is required.

## 1.0.0 — clean-break runtime migration (unpublished)

- Add native results-screen contributor names, persistent per-attempt history,
  bounded paginated foreground layout and an opt-in attribution API for other mods.
- Preserve the vanilla legitimacy flag, map permissions and historical contributions;
  label unidentifiable foreign/previous-session causes instead of guessing names.
- One JKRuntime.dll and JKRuntime.* API; UI/Controls+ fully included.
- Common generated package SDK and native-discovered manifest loader.
- All five feature mods require the runtime; no first-party reflection bridges.
- Shared input evidence, body phases, native jump ownership and jump events.
- Typed settings, queued safe application, common checkbox UI and atomic XML.
- Transactional movement snapshots, exclusive replay clock and owned lifetimes.
- Module/dependency failure isolation and explicit unsafe-cleanup diagnostics.
- One-time backed-up UI data conversion, coordinated release installer.
- Native-game regressions, adverse discovery orders, actual participant schema
  checks and migration/rollback tests. These do not replace in-game testing.

## 0.1.0 — superseded prototype: unified runtime and UIApi+

- Merge UIApi+ into one JK Runtime mod and source tree. Retain UIApiPlus.dll,
  assembly version 2.1.0.0, public UI API 2.1 and existing settings/control IDs.
- Add deterministic module/capability resolution, version constraints, explicit
  ordering, exclusive resource checks, level contexts and tracked rollback.
- Resolve after synchronous level-start callbacks; preserve early registration
  and process definitions across reloads. Block reactivation after failed cleanup.
- Add read-only installed-game contract/fingerprint checks, Runtime diagnostics
  menu page, text/JSON exports and non-mutating Harmony version/patch inspection.
- Keep the old UI development commands as forwarding wrappers, update first-party
  build references and prevent duplicate UI/runtime installs in the installer.
- Add frozen ABI, precompiled UI consumer, graph permutation, failure injection,
  reload and real Harmony inspection fixtures; retain existing UI tests/examples.
- No gameplay-provider migration, snapshot service or generic load-order fix is
  claimed in this release. No game executable changes or bundled Harmony.

Earlier UI changes: [UI history archive](docs/history/ui-changelog.md).
