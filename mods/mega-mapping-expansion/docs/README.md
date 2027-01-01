# Make maps with Mega Mapping Expansion

## Your first five minutes

1. [Prepare a playable test map](getting-started/README.md). Find the folder containing `level_settings.xml`.
2. [Add three lamps](getting-started/rooms.md) with one small XML file. You can try it without downloading art.
3. [Build and reload](getting-started/worldsmith.md). Change a single position to confirm which copy the game reads.
4. Choose a task below. Use [the first image](getting-started/first-scene.md) and [seven lessons](getting-started/lessons.md) to learn the underlying component format when you need custom logic.

## Add logic without a graph

- [Build compact scenes with MME 2.5](scenes/compact-scenes.md)

- [Count switches, react to conditions and animate properties](game/progression.md)
- [Restrict controls, restore a checkpoint and play a cutscene](game/gameplay.md)

## Room cookbook

| Task | Guide |
|---|---|
| Reuse one design across screens | [Coordinates, presets and recipe arguments](getting-started/rooms.md) |
| Compare native objects, animation, masks and attachments | [Capability matrix](game/capabilities.md) |
| Start a Jump King prop on entry, put it in front of the King or pause the sky | [Props and scrolling images](game/scenery.md) |
| Open a hidden wall from a trigger | [Wall selectors, contact and sound](game/scenery.md#hidden-walls) |
| Follow an item, change an outfit, pose an NPC or control the wind | [Targets and native controls](scenes/native-controls.md) |
| Pan a sound, muffle it or fade between loops | [Positional audio and mixing](game/positional-audio.md) |
| Cast a shadow, cut a flashlight beam or reflect a sprite | [Light, mirrors and water](scenes/atmosphere.md) |
| Wait for a visit, then move or fade several objects | [Events, actions and timelines](scenes/room-events.md) |
| Try a working collection | [Twelve room examples](../examples/atmosphere/mapping_settings.xml) and [31 reusable presets](../examples/atmosphere/presets.xml) |

## Find the thing you want to make

| I want to... | Guide |
|---|---|
| Find where to put files and how to launch my edit | [Files](getting-started/files.md), [loading and testing](getting-started/worldsmith.md) |
| Place repeated objects or zones by collision color | [Painted areas](maps/painted-areas.md) |
| Remap RGBs, combine mod effects or shape a block | [Block colors, behaviors and slopes](maps/materials.md) |
| Hold or launch the player without writing C# | [Build a gimmick](scenes/gimmicks.md) |
| Place, rotate, resize or group images | [Images and coordinates](scenes/placement.md) |
| Animate a prop or show a number with rolling digits | [Animation and counters](scenes/texture-animation.md) |
| React to a jump, an area or a particular block | [Reactions](scenes/behaviors.md), [sensors](scenes/contact-feedback.md) |
| Add light, masks, reflections, moving cloth or particles | [Drawing and effects](scenes/README.md) |
| Display a message or translate it | [Text](scenes/narrative.md), [languages and templates](scenes/localized-text.md) |
| Play sound, change NPC speech or react to an item | [Native game systems](game/README.md) |
| Show a distant change with the camera | [Remote scenes](scenes/remote-scenes.md), [camera shots](game/camera.md) |
| Add an opening sequence, win condition or final results | [Intro/results](game/results.md), [victory](game/interactions.md#victory-conditions), [ending choreography](integration/endings.md) |
| Draw finer collision, make slopes or add screens | [Geometry](maps/README.md) |
| Connect screens or randomize routes | [Side links](maps/teleports.md) |
| Save a counter or sequence state | [Saves and snapshots](scenes/state.md) |
| Reuse a ready-made planet, gaze, wind or reflection | [Recipes](scenes/recipes.md) |
| Fix an error or understand an inspector value | [Troubleshooting](reference/troubleshooting.md), [inspector](reference/inspector.md) |

## Browse the handbook

- [Getting started](getting-started/README.md): installation, first result, lessons, example files and editors.
- [Scene authoring](scenes/README.md): images, animation, reactions, effects, sequences and reusable recipes.
- [Game observations](observations/README.md): what you can read about the King and native interactions.
- [Native game systems](game/README.md): sound, NPCs, inventory, hidden walls, cameras and victory.
- [Geometry and navigation](maps/README.md): collision, layouts, links and map requirements.
- [Integration](integration/README.md): native ending files and the C# API.
- [Reference](reference/README.md): all fields, XML structure, events, limits and diagnostics.

Use the [example catalogue](getting-started/examples.md) for something to copy. Use [capabilities](reference/features.md) for a full feature checklist and [component fields](reference/components.md) to understand a setting. The [generated tables](../reference/PARAMETERS_GENERATED.md) give exact types and defaults.
