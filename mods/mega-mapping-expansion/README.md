# Mega Mapping Expansion

Add moving scenery, reactions to the King, sound, dialogue changes and scripted scenes to a Jump King map. MME also supports finer collision, larger maps and custom screen connections.

For characters, choices, custom controls, spawn pools and reusable rooms, see [interactive rooms](docs/game/interactive-rooms.md).

For switches, timers and motion, start with [progression](docs/game/progression.md). For pause rules, IGT, trials and sequences, see [gameplay control](docs/game/gameplay.md).

**Start with a lamp.** Put this file next to `level_settings.xml` in a working map. [Build and launch the edited copy](docs/getting-started/worldsmith.md). A warm light should appear in the middle of screen 1. Walk in front of it to see the shadow.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Light position="240,180" radius="86" color="#ffecaf"
           intensity=".55" pulse=".02" occluders="actor:player" />
  </Screen>
</MappingSettings>
```

Already have this file? Copy the `Screen` block inside your existing root. Keep `version="1"` on the root even when using MME 2.

| What are you making? | Open this first |
|---|---|
| Several rooms with the same lamps | [Place and reuse objects](docs/getting-started/rooms.md) |
| Animation, object selectors and draw order | [Capability matrix](docs/game/capabilities.md) |
| An existing door, moving sky or hidden passage | [Control native scenery](docs/game/scenery.md) |
| A costume, an NPC pose or a light attached to a pickup | [Native controls](docs/scenes/native-controls.md) |
| A sound that moves between speakers | [Positional audio](docs/game/positional-audio.md) |
| A flashlight, mirror or lake | [Light, glass and water](docs/scenes/atmosphere.md) |
| A sequence that starts when the King arrives | [Room events and timelines](docs/scenes/room-events.md) |
| A full map or an integration | [Handbook and reference](docs/README.md) |

## Install

Subscribe to **Mega Mapping Expansion** and **JK Runtime** in Jump King's Steam Workshop. Wait for Steam to finish downloading, then start the game with both mods enabled. MME 2.5.0 requires **JK Runtime 3.1.0 or later**.

Smooth Camera 0.13.0 or later is optional: it adds smooth travel to camera shots. Instant cuts work without it. A map using another mod's blocks still needs that mod.

## Make a map

Keep making the ordinary Jump King map in Worldsmith or another map tool. Add `mapping_settings.xml` beside its `level_settings.xml`. MME reads that XML and the images or sounds it references when the map loads. There is no separate scene compilation step to run.

- [Compact scenes](docs/scenes/compact-scenes.md) covers notifications, clips, regions, event handlers, templates, state changes and sprite sheets.
- [First image](docs/getting-started/first-scene.md): exact files, position and how to check a change.
- [Seven small lessons](docs/getting-started/lessons.md): placement, animation, area captions, jump counters, sound and saved totals.
- [Task catalogue](docs/getting-started/examples.md): ready examples and the files they need.
- [Block colors, behaviors and slopes](docs/maps/materials.md): remap RGBs, combine mod effects, shape hitboxes and attach behavior to XML regions or moving blocks.
- [Moving platforms](docs/maps/moving-platforms.md): paint decks or configure routes, groups and graphics in XML.
- [Map physics](docs/maps/physics.md): opt into symmetric coordinates or preserve imported room timing.
- [Collision and screen connections](docs/maps/README.md): these can be used without decorative scenes.
- [All features](docs/reference/features.md): what MME supports and where to learn it.

Worldsmith Extension is an optional editor. [Loading and testing](docs/getting-started/worldsmith.md) covers it, ordinary Worldsmith and direct edits to a playable test folder. Keep static scenery in normal map layers; use MME for things that move or react.

## Inspect a problem

Open **Mapping inspector** in the game's mod settings menu while a map is loaded. [The inspector guide](docs/reference/inspector.md) shows the pages and controls. Start with [troubleshooting](docs/reference/troubleshooting.md) when a scene doesn't appear.

The MME checkbox pauses scene logic and presentation. Map collision, physics profiles and native screen links remain active. [Pause and clocks](docs/scenes/clocks.md) explains the behavior during pause, completion and endings.

## For mod developers and maintainers

[Public API](docs/integration/scene-api.md) | [Architecture](docs/reference/architecture.md) | [Build and documentation checks](docs/reference/maintaining.md) | [Changelog](CHANGELOG.md)

Use `scripts/check-mods.ps1 -Mod mega-mapping-expansion` to build the mod and scene compiler, load a sample and run a scene tick. Add `-Release` to refresh `build/mega-mapping-expansion/AUTHORING_KIT/minimal` and test native discovery of the shipped package. Use `-Integration` for graphics, physics and installed providers. The mod goes in `UPLOAD_TO_WORKSHOP` and the tools go in `_INTERNAL` under the same build root.

Run `mods/mega-mapping-expansion/check-docs.ps1` after editing handbook examples.

## Credits

The `level+` workflow originated in Zebra's More Block Sizes. MME uses its own explicit version 2 layout. See [third-party notices](THIRD_PARTY_NOTICES.md) for credits and licenses.

## Ending-provider compatibility

The custom-ending adapter guards observed More Ending Options postfixes only
while this map owns their ending role. It handles attribute targets, dynamic
target factories and manual patches added after preparation. Discovery doesn't
invoke those factories. A Harmony wrapper-boundary hook installs the guard
before the new wrapper can call it; the ordinary callback returns on map exit.

Unsupported result-changing postfixes refuse the required ending instead of
silently replacing the authored result. Partially loadable provider assemblies
retain an Unknown diagnostic while usable types and actual targets are checked.
Runtime's compatibility report identifies the provider, native game and engine.
This contract doesn't certify arbitrary foreign transpilers or future changes
to Harmony's wrapper implementation. Required release tests exercise the actual
installed provider as well as synthetic changed-provider fixtures.
