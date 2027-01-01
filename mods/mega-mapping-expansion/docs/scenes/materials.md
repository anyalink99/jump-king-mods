# Color, fade, scroll and light an image

[Handbook](../README.md) / [Scene authoring](../scenes/README.md)

A material holds drawing settings that can be shared by sprites, meshes, text or receivers. Create a `material` component and put its ID in the drawing component's `material` field.

For collision RGBs, native effects and slope hitboxes, see
[block colors, behaviors and slopes](../maps/materials.md). Those definitions
live in `materials.xml`; this page covers the scene's drawing components.

## Fade or recolor a sprite

Copy `mme-assets/panel.png` from lesson 1. This complete scene draws a blue-tinted panel at half opacity:

```xml mapping_settings.xml
<MappingSettings version="1">
  <Assets>
    <Asset id="panelArt" path="mme-assets/panel.png" />
  </Assets>
  <Components>
    <Component id="pose" kind="transform">
      <Value name="position" value="200,140" />
    </Component>
    <Component id="paint" kind="material">
      <Value name="color" value="#88BBFF" />
      <Value name="opacity" value="0.5" />
    </Component>
    <Component id="panel" kind="sprite">
      <Value name="transform" value="pose" />
      <Value name="asset" value="panelArt" />
      <Value name="material" value="paint" />
    </Component>
  </Components>
</MappingSettings>
```

1. Load it in your test map. Compare with lesson 1.
2. Change opacity to `1`: the image becomes fully visible.
3. Change color to `#FFFFFF`: the original colors return.

Color multiplies the image's colors. It won't paint a black pixel white. If several drawings share `paint`, changing it affects all of them. Bind `paint/opacity` to a graph for a continuous fade, or use a short effect for a pulse.

## Blending and texture channels

`blend=alpha` is normal transparent drawing. `add` adds light and can quickly wash out the image. `multiply` darkens using the source. `channel=rgba` uses the picture's colors; `channel=alpha` uses its alpha as a mask-shaped source that can be tinted. This is useful when you want a silhouette instead of the original colors.

`emission` adds an emissive contribution. It does not create a light illuminating other drawings. `ambient`, `diffuse` and `normalLight` control shading on projected surfaces. Check them first in a small [planet recipe](recipes.md) instead of adding several lights at once.

## Scroll a texture

`uvOffset` moves the sampled texture, measured in turns: `1,0` is one full width. `uvScale` changes repetition. Set `address=wrap` for repeatable scrolling; clamp holds the edge color instead. See the full [scrolling example](patterns.md#scroll-a-material).

## Add a light

Place a ceiling lamp on screen 1. Jump through the beam and watch the shadow move away from the lamp. The King blocks the direct light wherever his sprite has visible pixels. The rest of the room keeps its original colors.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Components>
    <Component id="aim" kind="transform">
      <Value name="screen" value="1" />
      <Value name="position" value="240,55" />
      <Value name="rotation" value="90" />
    </Component>
    <Component id="lamp" kind="light">
      <Value name="transform" value="aim" />
      <Value name="color" value="#FFFCF5" />
      <Value name="intensity" value="0.63" />
      <Value name="cone" value="38" />
      <Value name="radius" value="163" />
      <Value name="nearClip" value="51" />
      <Value name="softness" value="0" />
      <Value name="occluders" value="actor:player" />
    </Component>
  </Components>
</MappingSettings>
```

The tip sits at y=55 and points down. With `nearClip=51`, the beam starts at y=106, about 35 pixels wide. Distance and falloff still start at the tip, so the center fades out at y=218. A cut at or beyond the radius hides the light.

For a round wall bulb, put the transform at the bulb, remove `nearClip` and set `cone` to `360`. Try `radius=45`, `intensity=0.22` and `softness=0.5`. Keep `occluders` to cast the player's shadow. Leave it empty on a flashlight attached to the King, since his own body could block it.

Use [occluder selections](../reference/selections.md#light-occluders) to add walls. See the [light fields](../reference/components.md#light) and [jump flash](behaviors.md#count-jumps-and-flash-a-light) for more controls.

Use [masks](masks.md) to clip drawing, and [screen views](views.md) to grade an entire screen. [Pixel policy](objects.md#keep-pixels-whole) explains point/linear sampling.
