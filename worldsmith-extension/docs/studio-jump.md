# Design a jump

Press **J** or choose **Play → Jump preview**. Click where the King's feet
should start. Drag the pin to move it. Snapping searches up to 48 px vertically
and keeps the X position. It checks the full width of the feet, including a
single pixel of support. The default body is 18 × 26. Map hitbox tags change
the clearance check. Red means a blocked or unsupported start or a read error.

For a one-pixel start on a platform ending at X 407 inclusive, put the center
at X 416. The left foot touches X 407. At 417 the King misses the platform.
Use **Placement and handles → Free** to try an unsupported fall. Click inside
sand to keep the depth. **Sand depth** sets an exact pixel offset, returns to
the surface or advances the simulation a chosen number of ticks before charging.

Drag the apex or another sample on the curve to aim. Crossing the pin switches
direction. Lock it under **Placement and handles** to change strength alone.
Escape cancels the gesture. The worker samples nearby holds, so a point can
remain out of reach.

Choose **←**, **↑** or **→**. Drag the F slider, type a value and press Enter,
use the arrow keys in the number field or roll the wheel over the F row.
The wheel over the canvas still zooms. The main curve marks the apex,
impacts, room changes and the first landing. Its horizontal landing bar
covers the width of the feet. **Hitbox** shows the physical body separately.

## Check a landing

1. Right-click a target ledge, or choose **Pick target** and click it.
   Use Tower, World or a comparison view to reach another room. The
   inspector lists separate successful F intervals, adjacent misses and
   the smallest edge margin. A negative margin means part of the body
   hangs over the edge.
2. **Range ±3F** adds nearby paths. **Sensitivity** compares the adjacent
   holds and moves the starting feet one collision cell either way.
   A cell is the native step for the takeoff room.
3. Choose **Lock path** to keep a pale reference curve. To edit the platform, enable
   **Placement and handles → Platform edges → Resize** and drag a gold end. This resizes one row of collision cells.
   Other materials and locked layers stop the edit. Release to commit one
   undo step. Escape cancels the gesture.
4. Choose **Test from pin** for a pin inside the active room. In a linked
   test this moves the player to the pin. Otherwise Studio prepares the
   test copy with that start. Perform the jump yourself. **Last jump**
   displays the recorded motion in orange. The comparison starts at
   launch, reports initial velocity and shows the first differing tick
   or agreement through contact. Try both ends of a promising interval.

**Supported +3** means three more supported physics updates after contact.
Slides may continue. A slide-off, an unresolved contact or a fall outside
the loaded area doesn't count as a stable hit. A stable hit doesn't
guarantee the next jump or completion of the route.

## What F measures

F counts held input samples. Ordinary 17F includes 17 held updates and the
release update, nominally 18/36 power on dry ground. The native input
period is 17 ms. Physics integrates in 1/60 s steps. Water changes the
charge rate, snow can reject a small jump and ice can preserve horizontal
speed. The slider covers 1–35F on land and up to 72F in water. The native
timer determines automatic release. Click **F** to switch to milliseconds. Type a decimal
with a point or comma. **Substep** offers free input, half, quarter, eighth,
1 ms, 17 ms and a custom 0.1–17 ms interval. The requested value stays in
the box. The summary shows the effective hold and simulated power. For
example, 17.25F at quarter steps is 293.25 ms and gives 18.25/36 dry power.

**Use map timing** reads the pin's charge marker, room and zone from
`jk-runtime/mechanics.xml` and the installed Subframe Charge preferences.
A map-controlled tag turns off unmarked rooms. The pin determines the initial
profile. The preview doesn't change player settings, replay a timed press or
model changes of timing zone during a hold. Check input timing in Play.

**Player** follows the live body, including a running charge when the game
reports it. In midair it predicts the remaining flight. **Checkpoint**
copies the last linked start into the pin. Use **Pin** to return to drawing
a fixed jump. On windy screens set the draft's **Wind start tick** to
compare phases. A live sample supplies the game's own clock.

## Reading the result

| Status | What was tested |
| --- | --- |
| Draft | The isolated worker stepped the installed game's supported native profile against a snapshot of the collision layers, including pending pixels. |
| Game checked | A recorded jump in the same live build, attempt and applied revision matches the draft and the native airborne shadow through contact. Studio also observed continued support. This applies to that jump only. |
| Approximate | The inspector names a limitation such as a moving platform, a custom force, random links or an estimate from live motion. Check the result in play. |
| Unavailable | The requested start, material, game build or required file couldn't be used. Fix the indicated issue and retry. |

Studio includes the jump preview. It reads your installed game's physics
and uses the collision you have open, including unsaved edits. Each curve
follows one jump through nearby rooms, static links and native blocks.
Prediction stops at an unknown contact, an unloaded room, 480 updates or
the transition limit. Custom forces, controller mods and moving geometry
can change the result in play.

**Last jump** reads the actual motion and compares it with a separate
prediction from takeoff. The comparison never sends input or moves the
live player.

## King silhouette

The player guide starts hidden. Use **Layers → Guides** to show or lock it.
Drag the silhouette or the feet when unlocked. Spawn, live player and hitboxes
have separate switches. These preferences stay on this computer. The scene
preview can use the player even while the guide is hidden.

Studio reads alpha from the local game's regular King sheet for standing,
charging and airborne guides. Live uses the resolved pose and equipment
when available. The flat tint follows the actual alpha, including holes
and details outside the body. The same coverage drives mirrors, darkness
and shadow rays. With no valid pose Studio shows a foot anchor and the
measured hitbox. Guide pixels never enter collision. The masks stay in
memory and aren't packaged with the level.
