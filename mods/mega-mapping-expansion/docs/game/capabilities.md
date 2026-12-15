# Which object should I control?

[Handbook](../README.md) / [Native scenery](scenery.md)

[Built-in presets](presets.md) · [Logic, displays and animation](progression.md) · [Gameplay, trials and cutscenes](gameplay.md)

[Interactive rooms and controls](interactive-rooms.md) · [Segmented exits](../maps/random-rooms.md#vertical-and-split-exits)

| Task | Authoring element | Limit |
|---|---|---|
| Give a new character lines and choices | `Character`, `Dialogue`, `Quest` | One active conversation per scene |
| Read a custom input | `InputAction`, `InputSequence` | Keyboard and first XNA gamepad |
| Create temporary objects | `SpawnPool`, `Spawn` | 128 per pool, 512 total, within the recipe expansion budget |
| Reuse a layout | `RoomTemplate`, `Object` | Give each room its own IDs |
| Choose an edge or a door | `Exit` or `Route` | A segmented edge needs non-overlapping intervals |
| Find expensive draws | Mapping inspector → Renderer profiler | CPU submission time including nested calls |

Use MME **2.3.0** with JK Runtime **2.11.0** or later. Keep `<MappingSettings version="1">`. If a map ships a compiled cache, rebuild it. Use matching builds for synchronized worlds.

| I want to… | Prop | ScrollingImage | Sprite | Wall | Npc | Item |
|---|---|---|---|---|---|---|
| Find the original | `type` | `texture` | declare `asset` | `texture` | `name` | `name` |
| Choose a copy | X,Y or index | axis position or index | unique ID | X,Y | name and screen | name and screen |
| Control matching copies together | `all` | `all` | tags | tags | tags | tags |
| Play once on entry, use markers and chain clips | yes | yes | sheet | no | separate animation controls | no |
| Pause travel separately | fixed | yes | fixed | fixed | no | no |
| Change layer, blend, mask and clip | yes | yes | yes | no | no | no |
| Follow with light or audio | `prop:id` | `scroll:id` | `sprite:id` | `wall:id` | `npc:id` | `item:id` |
| Select for a mirror or light shadow | `prop:id` | `scroll:id` | `sprite:id` | `wall:id` | `actor:npc.id` | `item:id` |
| Muffle sound behind it | bounds | both wrapped bounds | bounds | bounds | no | target bounds |
| Open with a light or contact | rules | rules | rules | built in | no | no |
| Change gameplay | visual only | visual only | visual only | linked material | dialogue | pickup |

`id` stands for an ID you choose in the scene. The native name stays in `type`, `texture` or `name`. The [file lookup guide](scenery.md) lists the original XML. In Worldsmith Extension, open **MME scene… → Native Objects** to inspect the loaded screen and insert a controller.

## Pick the second copy, then follow it

`index` starts at **1** in file order after filtering by type or texture and optional original position. Animation frames start at **0**. Omit the index for a unique match. For identical animations use `all="true"` instead. Copies share a playhead and retain their own placement and scroll multiplier. Follow uses the first match. A strip uses the copy whose center has wrapped into the room.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="12">
    <ScrollingImage id="mist" texture="clouds" index="2"
                    startOn="screenEnter" playback="once" layer="abovePlayer" />
    <Prop id="lamps" type="lamp" all="true" />
    <Light id="glow" follow="scroll:mist" anchor="bottom" offset="0,-4"
           radius="45" occluders="native.props;actor:player" exclude="prop:lamps" />
  </Screen>
</MappingSettings>
```

`native.props`, `native.scrollingImages` and `native.hiddenWalls` expand to **controlled** objects only. Use `propType:lamp` for one type. Combine selectors with `;`. `exclude` removes matches after expansion. Use `selection` on captures and `occluders` on lights or spatial sounds. Light masks follow visible pixels. Sound tests the line from listener to source against the transformed rectangle. A gap in a PNG lets light through but can still muffle sound.

## Start the next clip when the first ends

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="3">
    <Prop id="lever" type="switch" playback="once" startOn="screenEnter"
          startFrame="0" onFinish="door" />
    <ScrollingImage id="door" texture="gate" playback="once" startOn="event"
                    hideBeforeStart="true" scrollSpeed="0" layer="foreground" />
  </Screen>
</MappingSettings>
```

- Set `firstFrame` and `lastFrame` for the inclusive range. Use `startFrame` for the initial frame and `pauseOnFrame` to wait there. `loopDelay` adds seconds between repeats. `hideOnFinish` hides the result.
- With `clock="screen"` or `clock="visible"` the default start is entry. Explicit `startOn` wins, including `firstEnter` and `event`. Set `onExit="freeze"` to hold progress off screen.
- In a rule, target the ID with `restart`, `play`, `playReverse`, `stop`, `pause`, `nextFrame`, `previousFrame` or `seek`. For example, `<Action op="seek" target="door" value=".4" />` seeks to 0.4 seconds.
- Use `pauseAnimation` and `resumeAnimation` for frames alone. Use `pauseScroll`, `resumeScroll` and `resetScroll` for motion alone. Initial switches are `animationPaused` and `scrollPaused`.
- Set the same `syncGroup` to follow the normalized phase of the first ID in ordinal order, even across different FPS. Send playback commands to that leader. Keep sequential clips in different groups.

## Attach a picture, sound or light

Use `follow="actor:player.hand"`. Other player points include `center`, `feet`, `leftFoot`, `rightFoot`, `head`, `crown`, `face` and `back`. Pose offsets estimate the King's charge, stride and jump from gameplay. Adjust `offset` for a custom skin.

For scenery, choose `anchor="center"`, `origin`, `left`, `right`, `top`, `bottom` or a corner such as `topRight`. `inheritFacing` mirrors the offset. `inheritScale` and `inheritRotation` take the source transform. `direction="motion"` points along the path. `followDelay` trails by up to two seconds. `followSmoothing` is an exponential time constant in seconds. `smoothing` is shorthand except on Sound, where it controls volume and pan.

## Draw order and cutouts

`behindProps` and `aboveProps` bracket the game's looping props. With no props both run before entities. `behindPlayer` and `abovePlayer` bracket the player draw. Use `z` within a layer. [Native order](scenery.md#put-it-behind-or-in-front-of-the-king) depends on the object.

Set `blend` to `normal` (inherit material), `alpha`, `add`, `multiply` or `screen`. `mask` takes a declared image ID and uses its alpha. `clipRect="0,0,20,16"` uses local X,Y,width,height. `clip="0,0;20,0;10,16"` cuts out a polygon. Overlapping cuts keep only their intersection.

An exemption moves the entire drawing to a later pass. `ignoreLighting` draws after the foreground and before composite darkness. `ignoreDarkness` draws after composite. `ignoreCamera` uses the HUD pass and wins over both. This changes stacking. It cannot remove a light drawn in an even later pass.

## Reveal part of a hidden wall

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="8">
    <Flashlight id="torch" radius="145" cone="52" softness=".3" />
    <Wall id="passage" texture="plaster" revealBy="flashlight"
          fadeOut=".12" restoreDelay=".4" fadeIn=".65" />
  </Screen>
</MappingSettings>
```

Choose `player` with `radius` for a circle or `light:lamp` for a named light. `flashlight` uses the room's single flashlight. Coverage uses cone, distance and radial softness, independent of shadow masks. `fadeOut` reveals the image underneath. `restoreDelay` holds revealed pixels before `fadeIn` closes them. Use `closedTexture` and `openTexture` for two declared asset IDs matching the native frame size. The scene budget for dynamic walls is 1,048,576 pixels.

`viewer="local"` uses each viewer's own player for the circle or flashlight. The host owns gameplay. `open` and `close` override automatic reveal. Use `<Action op="release" target="passage/revealed" />` to resume it.

Native hidden walls are pictures. To control a barrier, provide an existing MME `collisionMaterial` ID and bind `solid` separately. `<Action op="hide" target="passage/solid" />` disables the linked material. `show` retries until the King is clear. Leave the field out to keep the original collision unchanged. Revealing a pixel never cuts a hole in the level.
