# Test a room while editing

Close any running copy of Jump King and start Steam. Open the map in Studio.
For a linked test, install [JK Runtime](https://steamcommunity.com/sharedfiles/filedetails/?id=3793086563)
with SDK API 2.15 or later in the 2.x series and a compatible Harmony 2 engine.
Scene reloads need a compatible Mega Mapping Expansion (MME). God is optional.

While the game is visible, press **Shift+F7** to return input to the editor.
The tool strip keeps drawing, Undo and Redo available. Click the layer name
to change layers or toggle visibility. Click the swatch for a color or a
terrain block. **Inspector** opens the full controls. On narrow windows,
use the game menu for **Follow** and **Auto apply artwork and terrain**. Browsing to
another room turns off Follow.

1. Press **F5** for the map's spawn. To start at the canvas cursor, press
   **Ctrl+F5**. The cursor marks the center of the king's feet. Leave
   space above it for the player's body, normally 18 × 26 pixels.
2. Click the picture once, choose **Control game** or press **F7** to take
   control. The first click only focuses the game. Jump King uses
   its own keyboard and controller bindings. With the default keyboard
   settings, use the arrows to move, **Space** to jump and **Esc** to pause.
   Navigate the menu with the arrows, **Enter** to confirm and **Backspace**
   to go back. Studio keeps **Stop test** and **Release game input**.
   You can reassign both under **View → Keyboard shortcuts**.
3. Choose **Actual collision** to compare native blocks with your draft.
   **Follow player** switches the canvas to the player's room. Use
   **Here** on the canvas or Shift-click the picture while you have
   control to move the player and set a checkpoint. **Return to takeoff** in the **•••**
   menu returns the editor to the checkpoint room without moving the king.
   **Retry** (**Shift+F5**) returns
   there with zero velocity. It keeps scene timers and terrain changes.
4. Paint the room or change collision. **Auto apply** sends completed strokes,
   undo and redo after a short pause. Turn it off to send changes together
   with **Apply** or **Play → Apply artwork and collision**. Saving is optional.
   Hover over **Apply** to check this session's available materials.
   For an edit to the main MME scene, choose **Reload scene**.
5. The **×** hides the view and leaves the test running. **Stop test**
   requests a normal game exit. Closing the linked project or Studio
   also requests an exit. To keep the game running independently,
   choose **Disconnect** first. Close unlinked sessions in the game.

The dock relays key presses, including short taps, to the game. Choose
**Open game window** for a mod that needs a separate Windows dialog or
direct subframe keyboard sampling.

## Use the mouse in the game view

Start a fresh linked test after updating Studio. When the editor has input,
the wheel over the picture does nothing. Click once to focus the game or
press **F7**. Even a Shift-click or right-click only focuses the game on
that first click. Once you have control, the picture uses the camera for
the frame you see.

| Action inside the picture | Result |
| --- | --- |
| Left-click or drag | Move the center of the king to the pointer. This debug move can put him inside a solid block. |
| Wheel up or down | Move up or down a room. Partial wheel steps accumulate. The wheel over the editor canvas still controls its zoom or pan. |
| Shift-click | Place the king's feet at the pointer and set the retry checkpoint. Leave enough clearance for the whole body. |
| Right-click | Use the game's debug jump prompt when available. |

Moving outside the picture stops a drag. Click the canvas or a toolbar
button, press **Shift+F7**, or switch away from Studio to release control.
If the picture stalls, Studio releases control too. When you return,
click once or press **F7** and press the keys again. Let go of held
controller buttons before pressing them again.

The window mirror is read-only. In the separate game window, use Jump
King's own controls.

## If you lose the picture or controls

Open **Session details** to compare the process, adapter heartbeat,
player updates and frame age. Compare game draws, captured frames and
frames accepted by the editor. If only the last number is low, look for
work that blocks Studio. The editor keeps up to 12 timing samples in
`%LOCALAPPDATA%\WorldsmithExtension\Studio\play-performance.txt`.
The samples stay on your machine and omit paths, map names and keystrokes.
The report includes the last command, edit
revisions, pause and attempt changes. Filter the events by room or time.

- If the game is paused, take control and press **Esc**, or open the game
  window. A map can restrict pausing.
- If the view stalls, choose **Open game window**. **Use window mirror**
  displays the Windows desktop thumbnail in read-only mode. **Window
  beside Studio** lets you play directly in Jump King. Select **Dock game
  window** to return to the embedded view. Studio releases the window if
  the link expires, so you can still reach the game.
- **Reconnect** checks the same test and its last reply. It won't replay
  a teleport. After a crash or a version mismatch, start a fresh test.
- An unconfirmed **Stop test** expires after 15 seconds in a linked
  attempt or 90 seconds during launch. Check the game window before
  trying again. Once the game acknowledges Stop, Studio waits for it
  to exit normally.
- If Studio reports a pending edit, move the player or checkpoint out of
  the marked cell and use **Apply** again. Choose **Retry accepted version**
  to return to the checkpoint without applying pending changes.

## Which changes reach the game?

| Change | How to test it |
| --- | --- |
| Background, midground or foreground artwork | Paint an existing 480 × 360 room layer. Apply sends the visible composite for each changed pass. Reference layers stay in Studio. |
| Empty space ↔ ordinary solid (`#000000`) | Auto apply or Apply. Empty means transparent or `#FF00FF`. Complete cells only, at steps of 1, 2, 4 or 8 pixels. |
| Ice, snow, sand, water, no wind and quark | Apply a whole cell. You can replace one native material with another or undo the change. |
| Native red slope (`#FF0000`) | Place one horizontal and one vertical solid neighbor to define the corner. Apply the three cells together. Changing the neighbors also updates the slope. |
| A light, a binding or another eligible scene edit | Reload scene sends the current `mapping_settings.xml` to MME. The XML limit is 4 MiB. Referenced files must already exist in the test. |
| Ambiguous slopes, slopes crossing the top or bottom edge, custom colors, MME materials, moving platforms, layout, physics, other XML, prop sheets, scrolling images or audio | Stop and Play again to rebuild the test. |
| A changed mod or runtime | Close the game before replacing the module, then start a new test. |

Live terrain uses the same geometry and midground transaction as God.
New blocks may borrow art from a matching platform or use a plain
fill. A room without a midground texture can change collision without gaining
visible artwork. Turn on **Actual collision** to check it. Studio doesn't load
God's saved overlays. Terrain changes are limited
to 32 touched rooms per test. A batch can include up to 24 rooms. The game
checks all affected rooms before applying the batch. If a room fails
verification, the adapter restores the whole batch. If restoration fails,
restart the test.

A combined artwork and terrain command holds up to 4 MiB. Six full screen
layers fit if there's room for the rest of the changes. Studio sends a
batch together and waits for confirmation. If the batch is too large,
choose **Restart test** to load the full draft. You can also undo some
changes and apply smaller groups.

The overlay reads the native level screen's block array and the slope
lines loaded by the game. A bottom corner can differ from the estimated
shape in the drawing. Native materials use the editor palette. External
and overlapping blocks have a separate tint. The overlay
can't show every dynamic contact supplied by another mod. The adapter rejects
edits across overlapping blocks, a changed owner, a cell occupied by the king
or a stale revision. Choose **Show cell** to locate the first reported
conflict. Move the checkpoint with **Here**, change the cell or undo.
**Retry** during an active patch waits for its acknowledgement. A rejection,
new edit or lost attempt cancels the queued retry. **Retry accepted version**
in the game menu uses the last accepted state.
The adapter reads back both block types and contours before
accepting a change. A mismatch rolls back the edit.
Moving the checkpoint through a slope's bounding box
also fails. Leave replay or world synchronization before making changes.
MME validates a candidate scene and restores the previous one on rejection.

## Reading edit status

**Draft** tracks local edits. **Sent** identifies the latest edit sent to
the game. **Applied** means the game accepted that revision. **Visible**
means Studio received a matching frame of the affected room, or each
room in a batch. A collision change can still have no artwork. Teleports,
retry and heartbeats don't advance the edit revision. A rejected edit
stays in your draft. Running a test doesn't save the project.

## How the link works

Studio copies `mapping/StudioLive.jkmod` into the temporary play folder.
JK Runtime loads it only for the matching native `-debug` path and a fresh
local token. The channel checks process start times, map identity, protocol
version and attempt. A linked attempt registers a run modifier. Normal builds
and Workshop packages exclude the adapter.

For compatible linked tests, Studio checks the map's stock ambience against
the installed `Content/audio/background` files. StudioLive 1.1 registers
those tracks directly from Jump King before the game loads the screens.
The map's own tracks and fade settings take precedence. **Session details**
shows the number of stock tracks. They keep working if you disconnect.
When Studio can't verify support during preparation, it copies the required
tracks into the test instead. Exported maps still include their files.

Commands and frames use separate bounded areas in shared memory. The game
checks commands on the game thread. After four seconds without a reply,
Studio asks for the disposition of the original request. A late command
that hasn't started yet expires. A new attempt rejects old commands.

The embedded view reads the 480 × 360 game image directly when the final
draw only scales it. For additional overlays it samples the final back
buffer and crops the game rectangle. On Direct3D 11, Studio skips
busy GPU copies. A slower MonoGame fallback limits the capture rate.
The game can appear briefly while it starts. Once the adapter connects,
it hides the native window and signals Studio for each completed frame.
In a supported fixed-step Direct3D session, **Studio only** means the game
skips the second presentation to the hidden window. **Open game window**
restores native presentation. The adapter limits back buffers to
4096 × 2560. Studio stops sending input when it loses focus, the view
expires or the link closes. The adapter also checks the foreground process
and expires input after 250 ms without renewal.

Shift-click uses the camera transform paired with the displayed frame.
It can target the current room and its two vertical neighbors when their
projections are available. For custom cameras, mirrored effects, disconnected
rooms or an interrupted picture, use **Here** on the canvas. The guide uses
the current sprite's alpha for supported static sprite layers. A custom
renderer may only expose the collision box.

## Optional developer checks

The adapter's `-Test` build runs focused checks against local game assemblies.
Set `STUDIO_LINK_SOAK=1` for the two-process test with a 15-second editor
stall and two minutes in the native paused state without a player.
`STUDIO_LINK_BENCH=1` adds 20 timed Here and Retry round trips and a
60 Hz frame delivery check in the Studio test suite.
`STUDIO_GPU_PROBE=1` exercises shared textures and staging on a hardware
Direct3D 11 device. These probes run without a game window. They don't
exercise Steam launch, physical input or a real map's rendering.
