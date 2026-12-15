# Changelog

## 1.2.0 - 2026-12-14

- Discover `<SmoothCamera>` configs anywhere in the map via `JKRuntime.World.MapFiles`
  (map root `camera.xml`, any non-vanilla subfolder, legacy `props/smooth-camera/camera.xml`,
  or inside a `<MapConfig version="1">` container), rejecting duplicate configs. Requires JK Runtime 3.1.0+.

## 1.1.1 - 2026-12-14

- Target JK Runtime 3.0.0 (API 3.0) and coordinate with compatible renderers via FrameCompositors instead of Harmony patch reflection.

## Unreleased

- Keep the presentation clock with the camera hooks. Restarting a level with
  Smooth Camera disabled no longer tries to register a second clock during
  the same game update.

## 1.1.0 - 2026-11-07

- Use Runtime's shared final sampling when Graphics+ is active. Join neighboring
  screen captures before filtering their seams and retain fractional camera offsets.
- Keep previews and frame capture independent of the window filter.
- Require JK Runtime 2.8.0 / API 2.12.

## 1.0.2 - 2026-11-06

- Keep map-only installations disabled outside their controlled maps while preserving
  global preferences after outside use or an explicit enable. History survives
  restarts; existing enabled settings are preserved on upgrade.
- Require JK Runtime 2.7.0 / API 2.11.
- Remove the separate legacy disable-on-entry tag. Use the common Runtime control
  tag for camera activation and conditional preference disabling.


## 1.0.1 - 2026-10-31

- Let God reuse native Debug dragging outside Debug mode, including camera
  framing, screen crossings and cursor reprojection. Preserve the grab offset.

## 1.0.0 - 2026-10-26

- Replace the assembled camera path with an attempt-owned session, shared
  subject timeline, camera rig and explicit visible screen images. Keep early
  horizontal views from neighboring screens and valid destination fragments.
- Preserve the complete pose across native links, self loops, one-way exits and
  fractional MultiWarp crossings. Return from Focus in absolute coordinates;
  equivalent map rules and response edits no longer reset the rig. New stack
  bounds settle instead of moving the camera at zero elapsed time.
- Follow fractional body coordinates on both axes. At high refresh, sample the
  displayed player and camera on the same timeline, or borrow SFC's draw pose.
  Refresh dynamic screen captures before foreground, lighting and water compose.
- Replace the synthetic curve preview with a small primitive world using the
  gameplay camera and compositor. Add automatic routes, manual movement/jump,
  restart, pause, guides and a saved/draft comparison. No native preview process
  or additional live settings overlay is needed.
- Simplify basic axis controls and move specialized controls under Advanced.
  Rename the displayed Classic/Jump King behavior to Comfort, preserving saved
  API mode names. Migrate settings to version 3 and accept camera.xml versions
  1 and 2. Retire continuousFraming math while accepting old attributes; preserve
  axis enable, bindings, personal profiles and activation contracts.
- Add complete-session temporal regressions and real native/MultiWarp crossing
  captures alongside the existing renderer, lifecycle and compatibility checks.
- Preserve shipped Total Eclipse video backdrop hooks across the compositor
  rewrite. Keep map video out of the small settings preview.

## 0.13.1

- Keep the horizontal tracking target continuous through side teleports instead
  of clipping it at half a screen after each crossing. Linked screens and self
  loops retain the same player framing, response and anticipation across the seam.
- Add Continuous framing to both axis settings and map profiles. It defaults off;
  Horizontal Off restores the earlier side framing, while Vertical Off applies
  the same screen-relative tracking style to vertical transitions.

## 0.13.0

Added Runtime CameraShots interpolation, pause, priority interruption and return to player tracking. Shared native draw queries now belong to Runtime. Disconnected vertical stacks cut directly. Requires JK Runtime 2.2.0.

## 0.12.2

- Draw registered multiplayer actors in each visible world screen before its
  foreground. Keep the final native blit behind an explicit call boundary.

- Use Runtime 2.0's shared map topology instead of private link readers. Keep
  continuous framing through repeated self links and cyclic maps.
- Bound vertical framing by observed screen connections, keeping side branches
  beside their entrances instead of revealing unrelated consecutive screens.
- Project multiplayer overlays through the default region map, using alternate
  winding images only when their linked column is actually visible.
- Require JK Runtime 2.0 or newer.

## 0.12.1

- Put Focus first in the camera binding list, followed by Look Up and Look Down.
- Use the first-column Mode selector and explicitly offer Hold, Press and Both.
- Require JK Runtime 1.42 or newer 1.x.

## 0.12.0

- Add a three-action Binds page for Look Up, Look Down and Focus Camera, also
  available in Controls+. Look defaults follow native menu bindings; overrides
  and explicit clears are saved per device.
- Add Hold / Press / Both activation modes to each action. Hold is the default
  for new and existing settings; Both retains the earlier tap/hold behavior.
- Keep binding and mode edits inside Settings in its Apply/Cancel draft.
- Require JK Runtime 1.41 or newer 1.x for shared binding mode selectors.

## 0.11.1

- Update the native physical screen during debug dragging, so releasing after a long climb uses the destination's collisions instead of falling through its platforms.
- Check native landing after ten-screen drags in both directions and Mega Mapping Expansion side links above screen 255.

## 0.11.0

- Extend debug dragging to the horizontal framing window, including diagonal movement, cursor repositioning and continuous native side crossings.
- Recognize Expansion Blocks MultiWarp destinations during ordinary tracking and debug dragging, including height-dependent exits, offset screen numbers and one-way arrivals.
- Hide the previous side view completely before switching between incompatible destinations on the same screen.
- Keep Focus and background-window input guards for both drag axes.

## 0.10.0

- Follow Runtime presentation camera targets during replay viewing, including map ranges, position zones and horizontal tracking.
- Freeze following on replay pause, reframe immediately after seeking and restore the live target when viewing ends.
- Require JK Runtime 1.39 or newer 1.x.

## 0.9.2

- Keep native debug dragging in held or latched Focus mode without capturing the framing window or repositioning the cursor.
- Check the Windows foreground window before debug mouse input and cursor movement. Cancel background dragging and require mouse release after returning to the game.

## 0.9.1

- Fix debug mouse teleports to use the visible camera position and window scaling.
- Keep vertical dragging inside the configured framing window; move the camera and cursor together at its edges or after a click outside it.
- Preserve physical mouse movement across cursor repositioning without drift on extra presentation frames.

## 0.9.0

- Add independent `allow-focus` and `allow-look` map restrictions in mechanics.xml and camera.xml, including screen and zone rules and camera.xml map-wide defaults.
- Clear forbidden manual views and unfinished gestures on entry. Require release and a fresh press after restrictions change, without changing saved bindings or native input.

## 0.8.0 — map-controlled activation

- Use JK Runtime 1.34 authority and shared On/Off/Local screen markers and XML zones.
- Import legacy camera screen rules into common permission, retaining profiles, coverage and clipping.
- Persist global enable Off on controlled map entry and lock the switch until leaving the controlling map.

## 0.7.0

- Added independent axis modes, focus, free windows, directional response,
  anticipation, idle return and configurable manual-view controls.
- Added native-style Settings pages with staged changes, bindings, presets,
  personal map profiles, animated preview and gameplay diagnostics.
- Added temporary and persistent disabling map tags, forced smooth/native screen
  ranges and prioritized rectangular zones. Smooth markers override Enable.
- Added bounded composition, author recommendations, map validation and legacy
  settings migration. Requires JK Runtime 1.32.1 or newer 1.x.
