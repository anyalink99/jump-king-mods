# Select drawing, surfaces and cutscene actors

[Handbook](../README.md) / [Reference](README.md)

Selections choose existing objects; they don't create them. Tokens are case-sensitive and separated by semicolons. Use IDs and tags from the [inspector](inspector.md) rather than guessing a native surface identity.

## Capture selection

| Token | Selects |
|---|---|
| `panel` | Scene drawing with component ID panel |
| `tag:lamps` | Scene drawing tagged lamps with Component tags="lamps" |
| `native.background` | Native background drawing |
| `native.midground` | Native midground drawing |
| `native.foreground` | Native foreground drawing |
| `actor:player` | Live gameplay player |
| `actor:player.idle` | Layered idle King with the live player's facing; useful for a victory snapshot |
| `actor:ending.king` | Native cutscene King; corresponding roles listed below |

An empty capture selection copies the available pre-UI world frame. An explicit selection such as `actor:player;tag:lamps` draws those objects into a transparent screen-sized target. The output sprite normally stays at 0,0. Choose a capture stage at or after its selected scene drawing and draw the output afterward. Recursion is invalid.

Ending roles are `king`, `babe`, `cherub`, `hanging_babe`, `crow`, `gargoyle` and `bird`. Available actors depend on the ending and current step. Captures draw their current state, not another simulation.

## Surface-sensor selection

Use an exact surface ID, `type:Full.Namespace.BlockType`, or `tag:name`. Empty selection accepts all observed surfaces. A surface sensor only sees contacts supplied by native movement observation. A picture tagged as a platform isn't automatically a collision surface.

Use `phase=contact` for these contacts. The transform's screen filters the contact's screen, including retained contacts from before a teleport; 0 accepts any observed screen. `minimumSpeed` filters contact speed. [Contact feedback](../scenes/contact-feedback.md) explains blocking impact versus nonblocking entry.

## Light occluders

Set `occluders` on each light that should cast shadows. Separate entries with semicolons, for example `actor:player;tag:walls;door`.

- `actor:player` uses the live player's visible body pixels on the current screen. Transparent gaps let rays through. MME shares one silhouette per frame on that screen and can reuse a live capture that selects only `actor:player`.
- A component ID or `tag:name` selects invisible **receiver** contours with `mode=occlusion`. Native collision and props need explicit contours to block light.

An empty selection leaves the light unobstructed. Each direct ray stops at its first blocker. Other lights and `scatter` can still illuminate the area behind it. For a separate shadow drawn on a surface, use a [receiver](components.md#receiver) in shadow mode.

## Following an ending actor

For positions, use input source `actor:ending.king.position` and test `.present` or availability. `actor:ending.king` by itself is a drawing selector, not a position signal. [Ending choreography](../integration/endings.md#follow-cutscene-actors) explains actor lifetime after the gameplay player is destroyed.
