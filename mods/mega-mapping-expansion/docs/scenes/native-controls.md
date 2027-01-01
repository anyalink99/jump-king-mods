# Follow objects, change a costume or direct an NPC

[Handbook](../README.md) / [Native scenery](../game/scenery.md)

Start with the item already in your map. Give it a short ID, then reuse the ID anywhere you need its location. Screen numbers start at 1. Positions are local to the 480 × 360 screen.

## Attach light to a pickup

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Item id="prize" name="Crown" />
    <Light id="halo" follow="item:prize" radius="46" intensity=".32"
           occluders="collision:*;item:prize" exclude="item:prize" />
  </Screen>
  <Graph>
    <Node id="here" op="input" source="item:prize.present" />
    <Node id="range" op="input" source="item:prize.distance" />
    <Node id="gone" op="fallingEdge" inputs="here" />
  </Graph>
</MappingSettings>
```

Replace `Crown` with the native name of a basic world item. `Item` identifies an existing pickup. If none matches, the attached light stays hidden. Removing the pickup from the screen and collecting it can both cause `gone`. For proof of a pickup use [item events](../game/interactions.md#items).

| Target | What to put after the colon |
|---|---|
| `item:prize` | The scene's `Item` ID, not the inventory name |
| `platform:lift` | The ID of an MME moving platform |
| `material:rock` | The material definition ID, shared by its enabled instances |
| `collision:*` | All hitboxes on this screen. Replace `*` with a fully qualified block type name to narrow the match |

Use one target for `follow`. For a graph input, append `.present`, `.position` or `.distance`. MME picks the matching box whose center is closest to the King. Distance is in pixels to that center. Check presence before using the numbers, since absence returns zero.

For a mirror's `selection` or a light or sound's `occluders`, separate targets with semicolons. These operations use the group. `exclude` removes selected entries by selector. It won't cut a hole in a different selector's pixels. Captures draw item sprites and platform art. Material and collision targets draw solid rectangles. Audio checks a line against the boxes. Reuse targets across effects, up to 128 distinct groups.

## Give the King a costume

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Appearance id="royal" equipment="Crown" tint="#ffdfb0" />
  </Screen>
</MappingSettings>
```

This draws a crown even if the player hasn't collected one. Inventory, stats and saves stay unchanged. Choose `equipment="native"` to keep equipped layers, `none` to hide them or list native item names with sheets in draw order, separated by semicolons. Tint and opacity affect the base sprite. Set `enabled` to false to restore normal drawing.

For a custom body, declare your PNG under `Assets` and put its asset ID in `skin`. Use the base King sheet's exact dimensions and frame layout. A single portrait won't work. The override follows regular player poses. Other actors and ending art keep their own sprites.

## Start a native animation

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Npc id="guide" name="Guide" animation="busy" speed=".8" />
  </Screen>
</MappingSettings>
```

Use the NPC's exact name and home screen. Check its native animation data first. `talk` and `busy` loop the corresponding timed frames. `idle` cycles the idle set at two frames per second before speed scaling. For a still pose use `animation="manual" frame="0"` and change the zero-based frame number. `native` leaves pose selection to the game. Changing the pose alone doesn't start a conversation.

Use `play`, `pause`, `restart`, `stop` or `seek` on the adapter's ID for the override clock. Read `guide.animationTime` in seconds and `guide.running` as a Boolean. Pausing holds the pose. Set `animate` to false to give sprite selection back to the NPC. For native props, use [the prop clock](../game/scenery.md).

## Change the wind

```xml mapping_settings.xml
<MappingSettings version="1">
  <Components>
    <Component id="breeze" kind="weather">
      <Value name="overrideWind" value="true" />
      <Value name="wind" value=".012" />
    </Component>
  </Components>
  <Screen number="2">
    <Weather visible="false" overrideWind="true" wind="0" />
  </Screen>
</MappingSettings>
```

The component with no screen is the default across the map. A room's `Weather` replaces it. Here the second room hides the native weather and stops wind drift. Set the emitter's `wind` multiplier to 1 to use the scene wind. `physics="true"` also overrides the game's wind velocity when `overrideWind` is on. This can change jumps. Keep it off for visual effects.

Read `wind.raw` for the game's raw value and `wind.velocity` for emitter drift. Read `weather.present` before using `weather.name`, `weather.fps` or `weather.foreground`. `weather.visible` includes the scene visibility switch.

## Choose a value on each visit

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Light id="lamp" position="240,100" radius="90" />
  </Screen>
  <Graph>
    <Node id="visit" op="input" source="screen.visitCount" />
    <Node id="index" op="number" inputs="visit" />
    <Node id="seed" op="constant" value="17" />
    <Node id="variation" op="random" inputs="index;seed" />
    <Node id="dim" op="constant" value=".18" />
    <Node id="bright" op="constant" value=".44" />
    <Node id="level" op="sequence" inputs="index;dim;bright" />
  </Graph>
  <Bindings>
    <Bind id="switch" source="level" target="lamp/intensity" />
  </Bindings>
</MappingSettings>
```

The first visit has index 1, so it selects `bright`. The next wraps to `dim`. `sequence` rounds the index down and wraps negative indices too. Choices must have matching types and units. To vary brightness instead, bind `variation`. `random` returns a reproducible number from 0 inclusive to 1 exclusive. It rounds the index and optional seed down. Change the index to get another sample.

For a Boolean, `edge` fires on a transition to true and `fallingEdge` on a transition to false. Both last one tick and ignore the initial sample. Use [room events](room-events.md) when you need the first entry itself.
