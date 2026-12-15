# Build an interactive room

[Handbook](../README.md) / [Native game systems](README.md)

Use MME 2.3.0 with JK Runtime 2.11.0 or later. Each complete example replaces `mapping_settings.xml` for one test. Keep version 1. Rebuild any compiled cache.

## Talk to someone

Stand near 220,260 and press E or X on the first gamepad. Press again to finish typing. Use Up and Down to select an answer, then press the same action to confirm. The conversation remembers completed visits during this attempt. Choosing Yes changes the quest stage.

```xml mapping_settings.xml
<MappingSettings version="1">
  <InputAction id="use" key="E" pad="X"/>
  <Quest id="job">
    <Stage id="waiting"/>
    <Stage id="accepted"/>
  </Quest>
  <Dialogue id="welcome" input="use" speed="28" position="240,210">
    <Line id="first" text="Will you help?" when="welcome.visits == 0" next="end">
      <Translation lang="ru" text="Поможешь?"/>
      <Choice text="Yes" next="end"><SetState target="job" value="accepted"/></Choice>
      <Choice text="Later" next="end"/>
    </Line>
    <Line id="again" text="Welcome back."/>
  </Dialogue>
  <Screen number="1">
    <Button id="desk" position="220,260" radius="32" input="use" prompt="{use.label}">
      <OnPress when="not welcome.active"><Talk target="welcome"/></OnPress>
    </Button>
  </Screen>
</MappingSettings>
```

Use `when` on a line or choice to filter it. `next` names a line or `end`. With no destination, the next eligible line plays. Add a `Translation` to a choice in the same way. Set `speed="0"` for immediate text. Assign `up` and `down` action IDs for custom navigation. The dialogue exposes `.active`, `.line`, `.text`, `.cursor` and `.visits`. Use `Talk`, `Advance`, `SelectNext`, `SelectPrevious` and `EndTalk` in rules. Set `scope="Save"` on Dialogue or Quest and supply a stable root `saveId` to retain visits or quest stage. A room-local conversation cancels on exit.

To replace the desk with an animated character, declare a Sprite asset named `clerkSheet` with at least three frames. Replace the Button and its contents with this placement.

```xml-example
<Character id="clerk" asset="clerkSheet" position="220,260" origin="9,13"
           face="player" input="use" prompt="{use.label}" dialogue="welcome">
  <Idle frame="0"/>
  <Walk frame="1"/>
  <Talk frame="2"/>
</Character>
```

The character follows Sprite motion rules such as FollowPath. The three optional frame selectors pose it when the state changes. Without selectors it plays the sheet normally. Read `clerk.location`, `.near`, `.talking` and `.moving` in expressions. The actor is visual. Use a [native NPC controller](scenery.md) for an existing NPC. Set `portrait` to an asset ID on Dialogue or Line and `voice` to a project sound path on Line. For example, `voice="audio/hello.wav"` plays when the line opens. Add a [gameplay rule](gameplay.md) if movement should stop during the conversation.

## Controls

Use XNA key and button names. Combine up to four buttons with `+`. Set `hold` and `window` in seconds. Read `.pressed`, `.held`, `.released`, `.longPress`, `.longHeld`, `.seconds`, `.doubleTap` and `.label`. The one-tick signals also emit events, so `<On event="use.longPress">` works. Sequence steps reference simple action IDs. Each step must arrive inside the window. Another action resets the sequence or starts it again.

```xml mapping_settings.xml
<MappingSettings version="1">
  <InputAction id="use" key="LeftShift+E" pad="LeftShoulder+X" hold=".6"/>
  <InputAction id="ring" key="Q" pad="Y"/>
  <InputSequence id="secret" steps="ring,use,ring" window=".5"/>
  <Screen number="1">
    <Text value="Press {use.label}" position="240,90"/>
    <Light position="240,130" enabledWhen="use.held" fade=".25"/>
  </Screen>
</MappingSettings>
```

Players can override defaults in `%LOCALAPPDATA%\MegaMappingExpansion\bindings.xml`. Create the directory and file if needed, then reload the map. IDs apply across maps. Omit a device to keep its default. Use an empty attribute to clear it. These actions read the keyboard and XNA player one while the game is active. They don't consume native controls.

```xml-example
<Bindings>
  <Bind id="use" key="F" pad="B"/>
</Bindings>
```

## Repeat a room with small changes

```xml mapping_settings.xml
<MappingSettings version="1">
  <RoomTemplate id="hotel">
    <Param name="shade" default="#fff6ca"/>
    <Object id="fixture{screen}" position="120,100">
      <Variable name="lit" kind="Boolean" value="true"/>
      <Light id="lamp{screen}" color="${shade}" radius="65"
             enabledWhen="self.lit" fade=".3" occluders="actor:player"/>
    </Object>
  </RoomTemplate>
  <Screen number="1" template="hotel"/>
  <Screen number="2" template="hotel" shade="#ffa07a"/>
</MappingSettings>
```

The compiler expands `self.lit` to `fixture1.lit` in the first room. Give objects and children distinct IDs. With Screens, include `{screen}` in child IDs to keep them distinct. `follow="player.head"` and `follow="door.center"` are shortcuts for a player anchor and a named scenery controller. Use `PlaySound path="audio/chime.wav"` inside OnPress for a one-shot sound.

## Spawn prepared objects

Jump on screen 1 to create three sparks. A spark turns off after 1.2 seconds or on contact with the King. Each pool reserves its slots when the scene loads.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Recipes>
    <Recipe id="spark">
      <Components>
        <Component id="origin" kind="transform"/>
        <Component id="glow" kind="light">
          <Value name="transform" value="@origin"/>
          <Value name="radius" value="18"/>
        </Component>
      </Components>
    </Recipe>
  </Recipes>
  <Screen number="1">
    <SpawnPool id="sparks" recipe="spark" capacity="12" lifetime="1.2"
               radius="5" offscreen="true" overflow="oldest">
      <OnContact><Despawn target="@self"/></OnContact>
    </SpawnPool>
    <On event="jump">
      <Spawn pool="sparks" position="{player.head}" count="3" velocity="0,-24" spread="60,8"/>
    </On>
  </Screen>
</MappingSettings>
```

A pool places its recipe's root transforms relative to a slot. Set recipe arguments with Arg children. Keep gameplay inside pool hooks because unrelated rules in a recipe stay live even while its transforms are hidden.

- Use 1–128 slots per pool and up to 512 per map within normal scene budgets. By default a full pool emits `.full` and rejects the extra request. `oldest` recycles the oldest active slot.
- Velocity is in pixels per second. Spread is a deterministic rectangle centered on the requested position. A lifetime of zero keeps the slot active. Offscreen retirement checks the room and the slot center against 480 × 360.
- Read `sparks.count`, `.nearest` (slot ID) and `.distance` (−1 when empty). Use `Despawn` to recycle a slot and `Destroy` to retire it for the attempt. Target a pool, `sparks.nearest` or an explicit ID such as `sparks.s1`.
- Inside OnSpawn, OnContact, OnLeave and OnDespawn, use `@self` as a target. `SetLocal` writes a numeric `self.state` reset at spawn. Read `self.age`, `self.location`, `self.generation`, `self.active` and `self.touching`. Contact tests use the King's center.

## Check a map

Run `SceneCacheCompiler.exe --audit "path-to-level-root"` from the authoring kit. It validates the map and resources, then prints source locations for findings. Check possible immediate event loops, unused variables, overlapping bindings, unreachable stages, zone bounds, save keys and input restrictions. Conditional logic and externally triggered actions can make a warning harmless. Screen counts are estimates from authored XML. A budget message flags over 16 lights, 4 surfaces, 64 reserved slots or 256 XML elements in a room. None of these warnings changes the scene.

Open **Mapping inspector → Renderer profiler → Start recording**, resume play, then reopen the page. It retains 120 frame samples and ranks objects by total CPU draw time. Nested draws count toward their parent's cost. The memory column shows thread allocations if the runtime exposes them, otherwise the change in managed heap size. GPU execution time is outside this measurement.
