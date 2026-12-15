# Control an existing door, cloud layer or hidden wall

[Handbook](../README.md) / [Native systems](README.md)

[Compare controls and selectors](capabilities.md) for all six object types.

Keep the original object and its files in the map. To identify it without launching the game, look in the map's XML. For screen 12, use these files.

| File | Copy into the MME placement |
|---|---|
| `props/prop12.xml` | Copy `<type>` from the matching `<PropData>` into `type`. To pick one of several copies, use its original `position="318,164"` from X and Y. |
| `screens/scrolling/scroll12.xml` | Copy `<texture>` from the matching `<Layer>` into `texture`. To pick one of several copies, use the layer's single `<position>` value, such as `position="60"`. |

Match the spelling and case. You choose the scene's `id`. Leave it out if nothing references this placement. For a live list, open **Mapping inspector → Props, walls and scrolling images** on that screen.

| In your map | Choose | How it moves |
|---|---|---|
| A door or lamp placed at a point in the native prop editor | `Prop` | Plays a sequence at one position |
| A strip of clouds, mist or moving water | `ScrollingImage` | Repeats along an axis. The image can also have animated frames |
| A wall that fades on contact | `Wall` | Native contact continues while MME controls the picture |
| A PNG you want to add through XML | `Sprite` | MME loads an asset you declare |

## Play the door once on each entry

Replace `gate` with your exact prop type. If it occurs only once on screen 12, omit `position`. Otherwise enter its **original** placement to pick one copy. Use `offset` to move the chosen prop.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="12">
    <Prop id="door" type="gate" position="318,164"
          startOn="screenEnter" playback="once" layer="foreground" />
  </Screen>
</MappingSettings>
```

The first frame is 0. MME reads the native durations. `speed=".5"` runs at half speed and `reverse="true"` reverses the order. The default `holdLastFrame="true"` leaves a finished sequence on the last frame. Choose `loop`, `pingpong`, `once` or `manual`. Manual playback uses `frame`.

| When | Setting |
|---|---|
| When the scene starts | `startOn="load"` |
| Every time the King enters | `startOn="screenEnter"` |
| Only on the first visit in this attempt | `startOn="firstEnter"` |
| After a rule starts the prop | `startOn="event"` with `restart` |
| When a camera shot shows the room | `clock="visible"` |

Set `onExit` to `continue`, `freeze` or `reset`. `clock="screen"` defaults to a restart on player entry unless you set `startOn` explicitly and pauses away from the screen. `delay` is in seconds. Use `firstFrame` and `lastFrame` for an inclusive range, `repeat` for a loop count, or `randomStart="true"` for a stable offset. A shared `syncGroup` locks sequences to the first ID in ordinal order.

To trigger something on frame 3, add `markers="3:unlock"` and listen for `door.unlock`. The range must include frame 3. Other events include `door.started`, `door.frameChanged`, `door.frame.3`, `door.looped` and `door.finished`. Read `door.frame`, `door.loops` or `door.state` as graph inputs.

## Put it behind or in front of the King

Leave `layer="native"` for the game's usual draw call. Pick `background` before the midground, `midground` immediately after it, `world` for normal scenery behind the King, `surface` after world capture, `foreground` over the native foreground or `composite` after foreground capture. Within an MME layer, larger `z` draws later. Native ordering belongs to the game.

Set `visible`, `opacity`, `tint`, `offset`, `scale`, `rotation` in degrees, `flipX` or `flipY` on the prop. These edits affect the picture. The prop keeps its original selector. See [drawing order](../scenes/placement.md).

## Tint or move an entire screen image

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="3">
    <Layer name="background" tint="#afcbff" parallax=".15,0" />
    <Layer id="vines" name="foreground" offset="0,-4" opacity=".8" />
  </Screen>
</MappingSettings>
```

Choose `background`, `midground` or `foreground`. Use one controller per image per screen. `visible="false"` hides that image. Native scrolling images, weather and props keep their own controls. Tween `vines/offset` for a moving canopy. A shifted image leaves its edges uncovered, so check the corners at both ends of a camera move. Collision stays in place.

## Play a scrolling image once on each entry

Requires MME 2.1.0. Suppose the layer has `<texture>clouds</texture>` in `screens/scrolling/scroll12.xml`. Add this placement to the existing screen. It restarts the layer's animation each time the King enters. The last frame stays up while the image keeps moving.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="12">
    <ScrollingImage texture="clouds" startOn="screenEnter" playback="once" />
  </Screen>
</MappingSettings>
```

Keep the native sheet, frame durations or FPS, direction and scroll multiplier in Worldsmith. A single still image has no extra frames to play. For a stationary animation in front of the King, add `scrollSpeed="0" layer="foreground"`.

A scrolling image uses the same frame controls, clocks, markers and playback events as a [prop](#play-the-door-once-on-each-entry). It also accepts the same layer, ordering, tint, opacity, offset, scale, rotation and flip settings. The default `layer="native"` keeps the game's original draw order. Ordinary scrolling backgrounds draw between the background and midground images. Native foreground strips draw after the foreground image. The game's global foreground setting and per-layer mode decide which pass draws each strip. A prop normally draws as a world entity.

### Control movement independently

- `speed` and `animationSpeed` multiply the animation rate together. `reverse` changes the frame order. `delay` postpones frame advancement. None of these settings reverses or delays travel.
- `scrollSpeed` multiplies travel speed. Use a negative value to reverse it. Horizontal travel wraps every 480 pixels and vertical travel every 360. Read `sky.scrollOffset` in pixels for a layer with `id="sky"`.
- `resetScroll="true"` returns the strip to its original position whenever the animation restarts. Leave it off to preserve the travel phase. To reset only the position, use `<Action op="resetScroll" target="sky" />` in a rule.
- `paused="true"` pauses motion and frame changes. Use `play` to resume. `pause` and `stop` affect both. `restart` restarts the animation and respects `resetScroll`. Finishing a one-shot alone doesn't stop the movement.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="12">
    <ScrollingImage id="sky" texture="clouds" position="60"
                    startOn="screenEnter" playback="pingpong"
                    resetScroll="true" onExit="freeze" layer="foreground" />
  </Screen>
  <Rules>
    <Rule id="alignSky" event="jump" screen="12">
      <Action op="resetScroll" target="sky" />
    </Rule>
  </Rules>
</MappingSettings>
```

## Pause scrolling while frames keep playing

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="3">
    <ScrollingImage id="clouds" texture="clouds" scrollSpeed="0" animationSpeed="1" />
  </Screen>
</MappingSettings>
```

For the opposite effect, set `animationSpeed="0"` and keep `scrollSpeed="1"`. Use `visible="false"` to hide the layer while it keeps advancing.

## Items, weather and NPCs

This screen starts with pickup disabled for the normal ring. Standing on the pad enables pickup. The image stays visible. To hide ordinary item sprites too, change `visible` independently. Special actors that draw their own item graphics can keep those graphics.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Item id="ring" name="GoldRing" pickupEnabled="false" />
    <Sensor id="switch" position="180,250" size="60,40" phase="scene" />
    <Weather visible="false" />
  </Screen>
  <Rules>
    <Rule id="unlock" event="switch.enter">
      <Action op="show" target="ring/pickupEnabled" />
    </Rule>
  </Rules>
</MappingSettings>
```

An item uses the exact native inventory name. The pickup switch applies to the contact component of that item on the selected screen. It doesn't grant or remove inventory. See [inventory observations](interactions.md). `Weather` controls native drawing on this screen. Animate `opacity` between 0 and 1 or add [particles with surface contact](presets.md). See [wind, NPC animation and costumes](../scenes/native-controls.md) for room overrides and observations.

On an existing `npc` component, set `facing` to `left`, `right` or `player` to turn the sprite. `native` keeps its normal orientation. This changes the picture while leaving speech bubbles and conversation state alone.

## A local pickup and a prompt

Copy [mote.png](../../examples/minimal/mme-assets/mote.png) to `mme-assets/mote.png`. Approach the marker to see a message, then touch the center. The marker disappears. React to `star.pickedUp` with a sound, light or door action.

```xml mapping_settings.xml
<MappingSettings version="1" saveId="star-demo">
  <Assets><Asset id="spark" path="mme-assets/mote.png" /></Assets>
  <Screen number="1">
    <Prompt position="240,180" size="120,56" value="Touch the star" />
    <Collectible id="star" position="240,180" asset="spark" scope="Save" />
    <Outline color="#86d5ff" width="1" opacity=".65" />
  </Screen>
</MappingSettings>
```

`star.collected` is a Boolean scene variable. Use `scope="Attempt"` for a temporary collectible. The prompt follows the area independently and disappears when you leave it. Outline draws shifted copies of an alpha silhouette behind the actor. Use `selection="prop:door"` for a controlled door.

## Hidden walls

Replace `brick` with the hidden wall's texture name. This example reveals it while the King is inside a centered rectangle.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="4">
    <Wall id="passage" texture="brick" mode="manual" fadeOut=".35" fadeIn=".6" muted="true" />
    <Sensor id="pad" position="180,265" size="52,36" phase="scene" initial="fire" />
  </Screen>
  <Rules>
    <Rule id="open" event="pad.enter"><Action op="reveal" target="passage" /></Rule>
    <Rule id="shut" event="pad.exit"><Action op="close" target="passage" /></Rule>
  </Rules>
</MappingSettings>
```

- `native` leaves native drawing alone. `automatic` follows native contact. `conditional` requires both contact and `revealed`. `manual` follows `revealed` alone.
- `permanentReveal` stays open through the rest of the attempt after contact. Use a [saved variable](../scenes/state.md) bound to `revealed` in manual mode to persist across launches. `proximity` uses `radius` in pixels.
- `frozen` holds MME's current opacity. `opacity` and `hiddenOpacity` set the closed and open endpoints. `muted` silences the wall's native sound. Use `passage.opened` and `passage.closed` with `playAudio` for replacement cues. `passage.enter` and `passage.exit` report physical contact.
- Screen placements use local coordinates. Existing long-form wall selectors without a screen still use canonical world coordinates. Revealing a picture leaves collision intact.
