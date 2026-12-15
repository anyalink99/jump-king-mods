# Choose a random room

[Map guides](README.md)

Make screen 1 lead to either screen 2 or screen 3. Both rooms lead back to
screen 1, so you can try the choice repeatedly.

First make sure [ordinary screen links](teleports.md) work in your map.
Choose three existing screens; the example uses **1, 2 and 3**. Keep your map's
full authored count and grid. If you need to make another room, use an empty
cell first, as shown in [Add screens](large-maps.md).

## 1. Add a choice and the returns

Save this as `screens/mega-mapping-expansion/transitions.xml`. For this test,
it replaces the links from the previous lesson:

```xml screens/mega-mapping-expansion/transitions.xml
<Transitions version="1" seed="auto">
  <Pool id="rooms" screens="2,3" mode="random" avoidLast="0" />
  <Exit screen="1" side="right" pool="rooms" />
  <SideLink screen="2" side="left" target="1" />
  <SideLink screen="3" side="left" target="1" />
</Transitions>
```

- `Pool` names the choices. Here, `rooms` contains screens `2` and `3`.
- `Exit` uses those choices when the King leaves screen 1.
- The two `SideLink` lines bring him back.

As in the two-screen lesson, block screen 1's left edge and screens 2 and 3's
right edges. With only one enabled link on a screen, both edges use it.

## 2. Build and try several crossings

Build, open the map and leave screen 1 on the right. Return and try again.
Either room can be chosen each time, so the same room can appear twice in a row.
The destination is chosen when you cross the edge.

Change `avoidLast="0"` to `avoidLast="1"` to prevent the previous room being
chosen again. **With just two rooms this makes them alternate.** Add a third
destination, such as `screens="2,3,4"`, if you want random choices without
immediate repeats; that also needs a real screen 4 and a return link for it.

## Change how the room is chosen

Change the attributes on the `Pool` line:

| I want to… | Use |
| --- | --- |
| Pick freely, allowing repeats | `mode="random" avoidLast="0"` |
| Avoid the previous room | `mode="random" avoidLast="1"` |
| Visit every room once before starting another batch | `mode="shuffle"` |
| Visit the rooms in list order | `mode="sequence" avoidLast="0"` |
| Make room 3 three times as likely as room 2 | `mode="weighted" weights="1,3" avoidLast="0"` |

Weights follow the order in `screens`. Set `avoidLast="0"` for the weighted
two-room example; preventing repeats would force alternation regardless of weights.

## Vertical and split exits

In MME 2.3, use `Exit` for any of the four edges. This example splits the ceiling of screen 1 at X = 240. The left half alternates between rooms 2 and 3. The right half always leads to room 4. Use it in a four-screen map with open passages.

```xml screens/mega-mapping-expansion/transitions.xml
<Transitions version="1" seed="42">
  <Pool id="rooms" screens="2,3" mode="random" avoidLast="1"/>
  <Pool id="landing" screens="4" mode="random"/>
  <Exit screen="1" side="top" from="0" to="240" pool="rooms"/>
  <Exit screen="1" side="top" from="240" to="480" pool="landing"
        position="180,300" velocity="stop"/>
</Transitions>
```

- The King's center selects the segment. Include `from` and exclude `to`. Measure X on top/bottom edges and Y on left/right edges. The outward velocity must reach the edge on the next step. Leave the passage clear.
- The default arrival is three pixels inside the opposite edge. `mirror="true"` reverses the coordinate along the edge. A fixed `position` gives the top left of the King. Use `velocity="keep"` (default) or `stop`.
- `when="door.enabled"` reads one MME signal. A missing or false signal leaves ordinary movement in place. Put a barrier in the map if this path must be blocked. For a graph expression, use a scene Route.
- Ordinary whole-width left and right exits without new attributes still use Jump King's native side links. Keep static `SideLink` and scheme links horizontal. A custom segment doesn't change Smooth Camera's vertical adjacency.

For a fixed destination or a door, put this in `mapping_settings.xml`. The top segment preserves X and speed. Press Up at the door for the fixed arrival. Use a [camera shot](../game/camera.md) for a separate reveal. `route.history` keeps up to 64 screen numbers and `route.last` records the latest destination of these scene routes and custom exits.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Route id="vent" edge="top" from="60" end="190" relative="true"
           margin="6" to="2" velocity="keep" when="player.present"/>
    <Route id="door" to="3" position="80,210"/>
    <Button id="handle" position="380,300" prompt="Up">
      <OnPress><Teleport target="door"/></OnPress>
    </Button>
  </Screen>
</MappingSettings>
```

## Keep the same choice for an attempt

Add `refresh="attempt"` to `Pool`. MME chooses once at the start of the attempt,
and every crossing uses that choice. Loading a save keeps the saved choice.
Leave this attribute out to choose on every successful crossing.

For a switch that changes the choice, multiple links that change together,
repeatable seeds or save rules, see [all route options](../reference/transitions.md).
Worldsmith Extension's **Transitions...** window can validate the file and
**Preview 30 selections** without changing your in-game route state.

The [three-screen example folder](../../examples/transitions/three-screen/README.md)
also has files you can copy. It uses `avoidLast="1"`, so its two rooms alternate.
