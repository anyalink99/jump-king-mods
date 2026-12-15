# Put sound at a point in the room

[Handbook](../README.md) / [Native systems](README.md)

Copy [chime.wav](../../examples/minimal/mme-assets/chime.wav) to `mme-assets/chime.wav` in your test map. Enter screen 1 and walk past x = 340 near y = 250. You'll hear the tone on your right as you approach, then on your left as you walk past. Use headphones or stereo speakers.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Sound id="radio" path="mme-assets/chime.wav" position="340,250"
           playing="true" loop="true" volume=".45" spatial="stereo"
           innerRadius="24" radius="180" panRange="120" panStrength=".65" />
  </Screen>
</MappingSettings>
```

At 24 pixels or closer you get full source volume. Between 24 and 180 pixels it fades out. Pan uses horizontal separation only. A source 120 pixels to the right reaches the selected rightward strength. Try a mono WAV for a point source.

| `spatial` | Result |
|---|---|
| `stereo` | Both distance and left/right balance. Default on a compact Sound |
| `distance` | Volume changes while the manual pan stays fixed |
| `pan` | Left/right balance changes at constant distance gain |
| `ambient` | Distance with 35% of the usual pan movement |
| `global` | Fixed volume and pan across screens. Default on a long-form audio component |

Use `listener="camera"` for a remote shot. The default listener is the King. `crossScreen="true"` treats successive rooms as 360 pixels apart vertically. Side links and teleports don't shorten that distance. A loop may keep playing silently off-screen. Use rules to start and stop it if you want the file to restart.

## Start a loop inside a rectangle

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <AudioZone id="sea" position="240,285" size="280,100"
               path="mme-assets/chime.wav" volume=".3" fadeIn=".45" fadeOut=".65" />
  </Screen>
</MappingSettings>
```

The rectangle is centered on `position`. A zone controls playback and fades, while a point source continuously tracks distance and pan.

## Give a floor its own footsteps

```xml mapping_settings.xml
<MappingSettings version="1">
  <Assets><Asset id="print" path="mme-assets/mote.png" /></Assets>
  <Screen number="1">
    <SurfaceSound id="boots" on="step" selection="material:wood"
                  path="mme-assets/chime.wav" volume=".2" pitchVariation=".08" />
    <SurfaceSound id="impact" on="land" selection="material:wood"
                  path="mme-assets/chime.wav" volume=".35" pitch="-.4" />
    <Footprints asset="print" selection="material:wood" duration="1.2" />
  </Screen>
</MappingSettings>
```

Replace `wood` with your MME material ID. For a first test, omit `selection` on each line to accept any blocking floor. Copy the sample [mote](../../examples/minimal/mme-assets/mote.png) or use your own footprint PNG. The example uses a chime so you can test both triggers with one file.

`player.step` fires when grounded walking starts and about every quarter second while it continues. It estimates the rhythm independently of the visible sprite frame. `on="land"` listens to the native `landed` event. Both sample a one-pixel strip under the grounded player's hitbox. At a join, two matching surfaces can play two cues. These cues mix with native sounds. For collision evidence before a warp, use a [contact sensor](../scenes/contact-feedback.md).

## Tune the mix

- A spatial loop requested out of range starts when you can hear it. Once started it keeps its phase when you walk away. A one-shot triggered out of range is skipped.
- `attenuation` accepts `smooth`, `linear`, `quadratic` and `custom`. For a custom response, set `curve="0:1;.5:.25;1:0"`. Each pair gives normalized distance and gain. This example drops to a quarter of full gain halfway between the inner and outer radii. `minVolume` sets the remaining fraction beyond the radius. `smoothing` is a response time in seconds.
- `pan` and `pitch` range from −1 to 1. Zero is neutral. Pitch changes playback speed. `volume` ranges from 0 to 1. Choose `bus="SFX"`, `Ambience` or `Music` to respect the player's settings.
- Give an ambience source `duckBy="voice" duckVolume=".25"` to reduce it while the audio component `voice` is audible. `duckAttack` and `duckRelease` control the transition. Crossfade two loops by issuing `stop` and `play` together with `fadeOut` and `fadeIn` on the respective sources.
- For overlapping `playAudio` cues, choose `polyphony="4"`. Set `pitchVariation=".06" volumeVariation=".1"` for small differences between triggers. MME prepares up to eight channels per source and 128 per scene.
- `follow="prop:door"` follows a controlled prop. `follow="actor:player.feet"` is useful for a landing sound. Use `offset` to move an attached source.

## Muffle a sound behind a wall

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Receiver id="pillar" mode="occlusion" position="220,120"
              outline="0,0;20,0;20,200;0,200" />
    <Sound id="fan" path="mme-assets/chime.wav" position="310,220"
           loop="true" playing="true" radius="400"
           occluders="pillar" occludedVolume=".2" />
  </Screen>
</MappingSettings>
```

When a same-room line from the listener to the fan hits the contour, its volume falls to 20%. This changes gain. For a softer tone, route the sound through a mixer. See [audio zones](audio.md) for a complete trigger example.

## Filter several sounds together

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Mixer id="submerged" gain=".75" filter="lowPass" cutoff="1000" resonance=".9" />
    <Sound id="bell" path="mme-assets/chime.wav" mixer="submerged"
           position="310,220" playing="true" loop="true" radius="400" />
  </Screen>
</MappingSettings>
```

Give each sound the same `mixer` ID. Set `bypass` to true to hear the unfiltered signal while keeping gain, pan and pitch. Use `muted` to silence the group. MME multiplies source gain and adds the mixer pan and pitch offsets. Final volume is capped at 1. Choose `lowPass` for a duller sound, `highPass` to cut bass, `bandPass` to keep a band or `off`. Cutoff is in Hz (20–20000). Resonance ranges from .667 to 10.

To control a native ambience track, set `ambience` on a mixer to the exact key in the map's ambience dictionary. It works without a `Sound`. Only gain and mute affect that track. Jump King still starts, stops and fades it. Active mixers targeting the same track multiply their gains. A screen mixer applies while the King is on that screen. For all screens use a long-form `mixer` component with the default screen 0.

Use [a moving platform or world item](../scenes/native-controls.md) as a source with `follow`. For example, `follow="platform:lift"` follows the nearest part of the platform. Try `occluders="material:rock"` for box-based muffling.

If it stays silent, check the exact relative path, source screen, listener, radii, player settings and **Mapping inspector → Audio sources and stereo balance**. A one-shot needs `playAudio`. A continuous source needs `playing="true"`.
