# Start an action when the King enters a room

[Handbook](../README.md) / [Scenes](README.md)

Use `startOn="screenEnter"` on a [native prop](../game/scenery.md), a [scrolling image](../game/scenery.md#play-a-scrolling-image-once-on-each-entry) or an animated [sprite](texture-animation.md). Use a rule for a single response and a timeline for a sequence.

## Fade in, wait and move a light

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="2">
    <View id="lens" />
    <Light id="spot" position="80,180" radius="65" />
  </Screen>
  <Timeline id="arrival" event="screen.enter" screen="2" retrigger="restart">
    <Action op="tween" target="lens/letterbox" value="18" duration=".4" />
    <Wait seconds=".4" />
    <Action op="tween" target="spot.pose/position" value="320,180" duration="1.2" easing="smooth" />
    <Wait seconds="1.2" />
    <Action op="tween" target="lens/letterbox" value="0" duration=".4" />
    <Wait seconds=".4" />
    <Action op="release" target="spot.pose/position" />
  </Timeline>
</MappingSettings>
```

A tween starts immediately. Insert `Wait` to hold the next step. `release` returns the light to its original position at the end. `cancelTween` holds the current value instead. For parallel branches, see [behavior trees](behavior-trees.md).

## Which event?

| Event | When it fires |
|---|---|
| `screen.enter`, `screen.exit` | Player arrival, including the first room, or departure from the previous room |
| `screen.firstEnter`, `screen.return` | First visit this attempt or a later visit |
| `screen.enterFromLeft`, `screen.enterFromRight`, `screen.enterFromAbove`, `screen.enterFromBelow` | Entry near an edge, estimated from the arrival position. Interior teleports have no edge event |
| `screen.visible`, `screen.hidden` | The camera changes its selected room |

Filter `Rule` or `Timeline` with `screen="2"`. A remote camera can show the second room while the King stays in the first. Use `screen.visible` for the shot. Use `screen.enter` for the King.

Read `screen.current`, `screen.previous`, `screen.visitCount`, `screen.visited`, `screen.elapsed`, `screen.jumps`, `screen.entryPosition`, `screen.entryVelocity` and `screen.entryDirection` in the graph. The visited flag means the room had already been visited before this entry. Elapsed time is gameplay time in seconds. Other inputs include `camera.screen`, `camera.center`, `player.airTime`, `player.fallTime`, `player.groundTime`, `player.idleTime` and `wind.velocity`.

## Action targets

| Operation | Target |
|---|---|
| `show`, `hide`, `toggle` | A component with visible or enabled, or an explicit boolean such as `shot/active` |
| `play`, `pause`, `restart`, `stop` | A tracked animation. For looping audio use play and stop, for one-shots use playAudio |
| `reveal`, `close` | A hidden wall in manual mode |
| `fadeIn`, `fadeOut` | Opacity, light intensity or sound volume. Supply `duration` in seconds |
| `tween` | A numeric or vector property such as `lamp/intensity` or `door/offset` |
| `release`, `cancelTween` | A full property path |

Use `tags="lamps"` on several objects and `target="tag:lamps/intensity"` to change them together. Commands hold their result at priority 100 until another command replaces it or `release` removes it. Tweens accept `relative="true"`, `delay` in seconds, `repeat` for additional cycles and `easing="linear"`, `smooth`, `in` or `out`. Listen for `lamp.tweenComplete` on completion.

## Share a clock and detect a crossing

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Clock id="dial" period="4" rate="1" onExit="freeze" />
    <Light id="spot" position="100,100" parallax=".5,0" radius="25" />
    <Sensor id="beam" shape="light" light="spot" />
    <Sensor id="trip" shape="line" position="110,100" size="60,1" />
  </Screen>
  <Rules>
    <Rule id="hold" event="trip.crossPositive">
      <Action op="pause" target="dial" />
      <Action op="seek" target="dial" value=".45" />
    </Rule>
    <Rule id="resume" event="trip.crossNegative">
      <Action op="play" target="dial" />
    </Rule>
  </Rules>
</MappingSettings>
```

Read `dial.time` in seconds from as many graph inputs as you need. `period` makes the clock wrap and emit `dial.looped`. Omit it for an open-ended clock. `stop` returns to zero and pauses. `restart` returns to zero and plays. A separate `paused` property can temporarily gate the clock. Choose `source="gameplay"` for player visits, `visible` for camera visits or `presentation` for visual time. On exit, choose `freeze`, `reset` or `continue`.

- A line spans `size.x` pixels around its center. Crossing towards positive local Y (down by default) emits `crossPositive`. The opposite direction emits `crossNegative`. Rotate the sensor for a vertical line.
- Listen for `beam.enter` or read `beam.touching`. A light sensor checks the player's center against the enabled light's range and cone, including spin and near clipping. Shadows don't change that test.
- For an irregular zone, set `shape="mask" mask="yourAsset"`. Position the PNG by its top left. The sensor tests the player's center against opaque pixels.
- On region sensors, `requireFacing="true"` checks which way the King faces relative to the sensor origin. `requireVisible="true"` requires the camera to be on the player's screen.

## Change the picture

Use a single `View` per screen. Animate `zoom` around `focus`, set `shake` in pixels, add top and bottom bars with `letterbox` or close the picture with `iris` from 1 to 0. `flash` uses `flashColor`. `fade` goes to black. `distortion` shifts horizontal strips for heat or water. `freeze` holds the picture while simulation continues. A camera position is in local pixels and needs the [camera setup](../game/camera.md).

For a soft glow, try `bloom=".3" threshold=".74"`. Lower the threshold to include dimmer colors. Set `blendDuration=".35"` on both rooms' views for a short crossfade between captured scenes. `visualSpeed` scales MME presentation time, leaving jumps and collisions alone.

On a camera, set `trackPlayer="true"` and clamp its center with `minCenter` and `maxCenter`. On a placed light, `parallax=".5,0"` moves it 10 pixels right when the camera center moves 20 pixels right from (240,180). Choose one of `parallax` and `follow` on that placement.

For math in [graphs](../reference/components.md), use `distance` and `direction` between points, `lookAt` for an angle in degrees or `angleBetween` for a signed difference. `smoothstep` takes a fraction. `pulse` takes elapsed time and a period. `countdown` takes elapsed time and a duration. `noise` samples a smooth repeatable value and `flicker` scales the sample time by a rate.
