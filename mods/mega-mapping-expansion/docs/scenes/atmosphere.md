# Light, glass and water

[Handbook](../README.md) / [Scenes](README.md)

## Two ceiling lamps and a mirror on screen 12

```xml mapping_settings.xml
<MappingSettings version="1">
  <Presets>
    <Light id="ceiling" direction="90" sourceWidth="32" cone="38"
           radius="122" color="#fffce1" intensity=".64" pulse=".012"
           edgeSoftness="0" shadowSoftness=".25" occluders="actor:player" />
  </Presets>
  <Screen number="12">
    <Mirror rect="166,175,95,31" offset="5,-6" opacity=".62" />
    <Light preset="ceiling" position="179,105" />
    <Light preset="ceiling" position="318,105" />
  </Screen>
</MappingSettings>
```

The mirror samples the current sprite inside `x,y,width,height`. The image follows horizontal movement with a small shift, like glass on the rear wall. It stays clipped to the glass. It doesn't simulate a 3D room. A floor reflection uses `Water` or `Puddle` instead.

The lamps project a shadow along rays blocked by opaque sprite pixels. The shadow is the missing contribution from this lamp. Other lamps can still light those pixels. Increase `sourceWidth` for a wider fixture and `shadowSoftness` for softer shadows. A direction of 0 points right, 90 down. `shadowOpacity="0"` removes the shadow. `nearClip` trims a cone at a flat cut.

| Style | Use it for |
|---|---|
| `current` | Existing maps. The default falloff depends on softness |
| `classic` | A smoothstep gradient with full-resolution edges |
| `smooth` | A half-size light map enlarged with linear filtering |
| `pixel` | A hard radius |
| `toon` | Bands controlled by `steps` |
| `custom` | A power curve controlled by `falloff` |

`pulse` is an additive amplitude. `period` is in seconds and `phase` in turns. `flicker` varies brightness by a fraction at `flickerRate`. `spin` rotates the cone in degrees per second. `scatter` lets some light through blockers.

## Reveal the room through a flashlight

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="8">
    <Flashlight id="torch" radius="140" cone="52" softness=".3"
                amount=".95" playerAmount=".95" />
  </Screen>
</MappingSettings>
```

The cone follows the King's estimated hand and turns with him. It restores existing colors with distance falloff. The rest of the room keeps 5% brightness. `playerAmount` is a separate darkness setting. Omit it to treat the King like other scene pixels. The final mask includes props drawn before the composite pass. Player restoration accounts for the native foreground texture. Check any custom foreground objects covering the King in your own scene.

Use `Darkness` to combine several openings. A sunken pool below the beam reflects the world before foreground drawing.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Darkness amount=".86">
      <Reveal position="110,140" radius="78" />
      <Reveal follow="actor:player.hand" direction="player.facing" radius="120" cone="48" />
    </Darkness>
    <Water rect="0,240,480,120" ripple="1.45" perspective=".045"
           depthFade=".62" projection="0,.41" opacity=".67" />
  </Screen>
</MappingSettings>
```

The waterline is the top edge of the rectangle. `ripple` changes the sample coordinates. `depthFade` reduces reflected brightness towards the bottom. Connect `waveField` to a [spring field](../reference/components.md) for impacts. `Puddle` uses a shorter, fainter projection. Neither changes native swimming physics. Keep a decorative contour separate so you can remove it.

Use `glint=".17" glintX="182"` for a narrow moon reflection at screen X 182. `foam=".32"` brightens spring crests when waves pass. `refraction=".08"` mixes in a displaced sample of the captured scene below the waterline. Without a separate underwater image it can only show objects in that capture. For splashes that respond to speed, read `player.velocity`, take its `length`, multiply by a gain and `clamp` it. Pass the result as `source` on the spring's `impulse` and scale it down for the emitter's `burst`.

## Break waves over a lake bed

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Water rect="0,240,480,120" breaker="4" wavelength="84" waveSpeed="-28"
           refraction=".3" ripple="1.2" foam=".35" depthFade=".6" />
  </Screen>
</MappingSettings>
```

`breaker` adds curling crests. Set it to 0 for calm water. Wavelength is in pixels and speed in pixels per second. A negative speed sends the crests left. Foam follows the crest and its lip.

To reveal a submerged floor, declare two image assets and add `underwater="lakeBed" depthMap="depth"` to the water. Use your own asset IDs. Paint the lake bed as it would look without water. In a matching grayscale image, paint shallow areas black and deep areas white. MME reads the red channel and displaces deeper samples more. Both images stretch over the water rectangle. Without a depth image, the lake bed gets deeper from top to bottom. Keep `refraction` above zero to see it. These are visual effects on a 2D surface.

## Check the coverage

Inside `Darkness` add `<Reveal rect="160,70,80,40" amount="1" />` to keep a window bright. You can combine that rectangle with round and cone reveals.

Open **Mapping inspector → Previews**. The range diagram shows lights in gold, positional audio in cyan and the King in white. The circles show maximum range. Choose **Show ranges in game** to keep them on the live frame. Return here to hide them. **Shadow readbacks** shows the number and cost of mask transfers and how many were reused. Choose a capture, its alpha or a mask to see the last available image. Go to the relevant screen first so that the capture has a frame.

## Choose what casts a shadow or appears in a capture

| Selector | What MME reads |
|---|---|
| `actor:player`, `actor:player.idle` | Actual player frame or idle pose |
| `actor:npc.bob`, `actor:ending.king` | A configured NPC by adapter ID or an ending actor by role |
| `prop:door`, `propType:gate`, `native.props` | One controlled prop, all controlled props of a type or all controlled props |
| `wall:passage`, `native.hiddenWalls` | One or all controlled hidden walls |
| `native.background`, `native.midground`, `native.foreground` | Native screen layers |
| `item:prize`, `platform:lift` | Ordinary native pickup by adapter ID or MME platform by ID |
| `material:rock`, `collision:*` | Material boxes or all room hitboxes |
| Component ID or `tag:stone` | Drawn components for captures, occlusion receivers for lights and audio |

Separate selectors with a semicolon. To omit one controlled prop from a group, set `occluders="propType:gate" exclude="prop:west"`. Exclusion filters an explicit selection. It cannot remove pixels from an already composed room. Captures use `selection`. Lights use `occluders`. Use [native adapters](../game/scenery.md) for prop and wall IDs. Attachments use `follow` with `actor:player`, `actor:player.head`, `actor:player.hand`, `actor:player.feet`, `prop:door` or `npc:bob`. The default player anchor is his center.

For a fixed shadow, try `occluders="collision:*" staticOccluders="true"`. MME reuses the silhouette across frames until the screen or scene resets. Only fixed collision, background and midground masks qualify. Leave caching off if any pixels can move, fade or change. See [target selection](native-controls.md) for distance and attachment examples.

Each distinct native blocker group needs a mask. Share groups across lamps. A scene supports eight groups, 64 lights and 32 captures. A mirror uses one capture, a standalone flashlight uses one and an independent player setting adds three. For detailed layer ordering see [placement](placement.md).
