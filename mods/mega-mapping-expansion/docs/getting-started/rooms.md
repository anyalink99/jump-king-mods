# Three lamps in two rooms

[Handbook](../README.md) / [Set up a test map](README.md)

Use a working map that has at least two screens. Save this as `mapping_settings.xml` beside `level_settings.xml`. If the file exists, merge the sections under the existing root.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Presets>
    <Light id="warm" radius="46" color="#fff9a6" intensity=".5"
           pulse=".015" period="4" occluders="actor:player" />
    <Light id="red" extends="warm" color="#ff4025" radius="82" />
  </Presets>
  <Screens numbers="1-2">
    <Light preset="warm" position="84,164" />
    <Light preset="warm" position="240,164" />
    <Light preset="warm" position="395,164" />
  </Screens>
</MappingSettings>
```

[Build the map and open your edited copy](worldsmith.md). You should see three pools of light on each screen. Change just the last `preset` to `red`. Now the rightmost lamp should turn red in both rooms.

## Read the numbers

- Screens start at 1. Coordinates are always local to a **480 × 360** room, including rooms high up the tower.
- `position="84,164"` means 84 pixels right and 164 down from the top left. Use the center of the glowing pixel cluster. Ignore black margins around a scaled game window.
- Write `<Screen number="12">` for one room. Use `<Screens numbers="1-3,7,12">` for copies. Each group supplies its own screen. A repeated `id="lamp"` becomes `lamp.s1`, `lamp.s2` and so on. Use `lamp.s{screen}` to refer to the current copy in an attribute.
- A preset contains defaults for a placement of the same kind. A child preset can `extend` a parent with `extends="warm"`. Values on the placement win. Use a unique `id` when you want to target it later. Otherwise MME assigns one.
- `intensity` accepts 0 through 8. Pulse adds to this value. A binding that sets intensity replaces the base value, which explains why different lamps can look equally bright when they share a brightness binding.

## Keep your own recipes

A recipe can build several parts and connect them. A preset fills in attributes. For an existing recipe named `warm-wall-bulb` with `screen` and `position` parameters, this works inside the root.

```xml-fragment
<Screens numbers="1-10">
  <Instance id="hall" recipe="warm-wall-bulb" position="240,164" />
</Screens>
```

You can also write `<Instance id="hall" recipe="warm-wall-bulb" screen="2" position="240,164" />` inside `Instances`. The longer `Arg` form still works. Inside a custom recipe, put `screen` on the transform used by the light. An unused parameter won't move it. See [recipes and ports](../scenes/recipes.md).

## Find a starting point

Copy [presets.xml](../../examples/atmosphere/presets.xml) into your map root. Add `<Include src="presets.xml" />` once under `MappingSettings`. [The lab](../../examples/atmosphere/mapping_settings.xml) shows the placement syntax. Choose only the rooms you need.

| Kind | Preset IDs | Supply on the placement |
|---|---|---|
| Light | bulb, alarm, candle, ceiling, moon, beacon, lantern | position, except for the attached lantern |
| Mirror, Water, Puddle, Flashlight | silver, garden, stone, torch | rect, except for the flashlight |
| Sound | radio, shore, footstep | path and a position for stationary sources |
| Prop, Wall | door, secret | the actual type or texture in your map |
| Sensor, Text, View | zone, caption, cinema, underwater, shake, lightning | position for a zone or caption, value for a caption |
| Emitter | dust, fireflies, fog, ash, rain, snow, steam, trail, spray | asset ID for a particle PNG and position unless attached |

`shake` keeps shaking until you tween `shake` to zero. `lightning` starts with a bright flash. Copy the `strike` timeline from room 9 in the lab to fade it out and repeat it on each visit.

The [full field list](../../reference/PARAMETERS_GENERATED.md) uses component names. `Sound` maps to `audio` and `Wall` maps to `hiddenWall`. A light named `bulb` has a transform named `bulb.pose`. You can animate `bulb.pose/position` with [an action](../scenes/room-events.md).
