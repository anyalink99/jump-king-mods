# Start with a built-in preset

Use MME 2.2.0. Copy this into `mapping_settings.xml`. You can remove any of the Screen sections. The lamps share their settings and cast shadows from the player's silhouette. The mirror clips the reflection to the glass. Screen 8 reveals the room through a soft cone, leaving the room and the player 95% dark outside it.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screens numbers="1-2">
    <Light preset="wall-lamp" position="84,164"/>
    <Light preset="wall-lamp" position="240,164"/>
    <Light preset="wall-lamp" position="395,164"/>
  </Screens>
  <Screen number="8">
    <Flashlight preset="player-flashlight"/>
  </Screen>
  <Screen number="12">
    <Mirror preset="wall-mirror" rect="166,175,95,31"/>
    <Light preset="ceiling-lamp" position="178,105"/>
    <Light preset="ceiling-lamp" position="318,105"/>
  </Screen>
</MappingSettings>
```

Coordinates are in the 480 × 360 room. Override any value on the placement. To reuse an override, add `<Presets><Light id="blue" extends="wall-lamp" color="#8ee8ff"/></Presets>` at the root and use `preset="blue"`. A map's own preset wins if the names match. Existing recipe instances and explicit includes still work.

| Placement | Presets | Supply |
|---|---|---|
| Light | wall-lamp, ceiling-lamp, flickering-light, player-shadow | position. The last preset adds a player blocker to a light. |
| Flashlight | player-flashlight | Optional amount, playerAmount, cone, softness and radius |
| Mirror, Water, Puddle | wall-mirror, water-surface, puddle | rect |
| Sound, AudioZone | spatial-audio, audio-zone | position and path to a sound |
| SurfaceSound | footstep-sounds | path and selection |
| Prop | animated-prop, play-on-entry | native type and a selector if multiple copies match |
| Text | screen-caption | position and value |
| View | camera-shake, lightning | Animate shake or flash back to zero for a short effect. |
| Emitter | ambient-fog, floating-dust, fireflies, player-trail, surface-rain, surface-snow | position except for the player trail. Add an asset to replace the white particle. |
| Interactable | interactive-door | id and position. Listen for `id.interact` to open a door. |
| Proximity | proximity-fade | scalar property, such as intensity |
| Oscillate | moving-elevator | position of a visual element. Use [moving platforms](../README.md) for collision and riders. |

## Combine motion, interaction and weather

Walk up to the panel and press Up to flash the light. The light moves vertically and fades as you move away. Bind a camera position to a midpoint to frame two subjects. The example uses a fixed point and the King's center.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Interactable id="panel" preset="interactive-door" position="180,260" prompt="Signal"/>
    <On event="panel.interact"><Flash target="lamp" value=".8" duration=".3"/></On>
    <Light id="lamp" position="180,200">
      <Oscillate preset="moving-elevator" property="position"/>
      <Proximity preset="proximity-fade" property="intensity"/>
    </Light>
    <Camera id="watch" active="true" position="{lerp(player.center,vec(180,200),.5)}"/>
    <Weather opacity=".4"/>
    <Emitter preset="surface-snow" position="240,0"/>
  </Screen>
</MappingSettings>
```

`Weather opacity` scales native weather drawing from 0 to 1. It leaves wind alone. For steady emitter streams use `landOn="collision:*"`, `material:id`, `platform:id` or `item:id`. The renderer intersects the straight segment from spawn to the current point with the tops of the current bounding boxes. Use constant velocity for stable contact. Slopes, accelerating particles and moving surfaces are approximate. `impact="settle"` holds a flake until its lifetime ends. `splash` gives a short bounce. Neither changes collision.

[Scenery controls](scenery.md) · [Logic and animation](progression.md) · [All capabilities](capabilities.md)
