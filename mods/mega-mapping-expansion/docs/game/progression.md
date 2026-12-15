# Give a room a goal

Use MME 2.2.0 and JK Runtime 2.11.0 or later. Keep `version="1"` on the root. Start in a copy of the map with no compiled cache. You only need `mapping_settings.xml` for the examples below.

## Count visits to a switch

Walk into the strip near the bottom of screen 1. Leave it before stepping back in. The number stops at 10 and the light comes on. Set `max="8"` to shorten the puzzle.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Counter id="steps" max="10"/>
  <Screen number="1">
    <Sensor id="pad" rect="160,280,48,54" phase="scene" initial="fire">
      <OnEnter><Increment target="steps"/></OnEnter>
    </Sensor>
    <Text position="240,32" value="Switch {steps.value:00}"/>
    <Light position="184,255" enabled="{steps.completed}"/>
    <ProgressBar source="steps.progress" rect="190,50,100,5" color="#f0c98e"/>
  </Screen>
</MappingSettings>
```

Use `<On event="mistake"><Reset target="steps"/></On>` to require consecutive successes. Count correct rooms by listening to your puzzle's success event. To count distinct switches set `unique="true"` on the counter and pass a different `value` on every Increment, such as `value="north"`. Reset clears the set. This counter doesn't edit another mod's collision blocks. Activate a wall, prop, material or route with a rule.

| Object | Configuration | Read or change |
|---|---|---|
| Counter, Progress | min, max, initial, step, mode clamp, loop or pingpong | value, progress, completed. Increment, Decrement, Set, Reset |
| Switch, Flag, Latch | initial true or false | enabled, active. Toggle, Enable, Disable, Reset |
| Gate, TriggerGroup | when expression, or require a comma list with mode all or any | enabled |
| Timer, Cooldown, Stopwatch | duration in seconds, startOn event, autoStart, loop, clock Gameplay or Presentation | active, remaining, time. Start, Pause, Resume, Stop |
| Sequence | order, onMistake reset, ignore or restart | Submit with a value, listen for mistake and completed |
| Meter, Accumulator | max, drain, recovery, draining expression, or rate and optional source | value, progress, empty and full events |
| Threshold, Lookup | source and value threshold, or source index and values list | enabled or choice |
| RandomChoice, WeightedChoice, ShuffleBag, MultiGate | options separated by commas, optional seed, matching weights for WeightedChoice | Next or Choose, read choice or listen for chosen |
| RandomRange | min, max, seed | Choose, read value |
| DoOnce, FlipFlop | optional initial value | Trigger and Reset, listen for fired or on and off |

The default lifetime is Attempt. Screen resets on room changes. Save needs a stable `saveId` on MappingSettings. Keep IDs unique across included files. Use `Blackboard` to collect ordinary Variable entries. Saved data belongs to the map. Changing an ID starts a new value.

## Turn a sequence into a door control

The example uses test events. Replace them with actual sensor names or fire them from Mapping Inspector in a local debug run. After red, blue, red, the machine starts and waits half a second before it enables the light.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Sequence id="code" order="red,blue,red" onMistake="reset"/>
  <On event="red"><Submit target="code" value="red"/></On>
  <On event="blue"><Submit target="code" value="blue"/></On>
  <StateMachine id="door" initial="closed">
    <State id="closed"><Transition event="code.completed" to="starting"/></State>
    <State id="starting"><Transition after=".5" to="open"/></State>
    <State id="open"><Transition event="close" to="closed"/></State>
  </StateMachine>
  <Screen number="1">
    <Light position="300,180" enabled="{door.state == 'open'}"/>
  </Screen>
</MappingSettings>
```

Add `Enter` and `Exit` action lists to a State. A transition can use `when`, `event` or `after`. When two timed departures qualify together, the first one processed changes the state. The second checks its guard again. Keep transitions mutually exclusive where possible. `RoomState` defaults to the first State. Use `<SetState target="door" value="open"/>` to request a transition with exit and entry actions. Events raised by an action run in the next delivery batch. Direct assignment to the state variable bypasses these actions.

## Read the scene

Put braces around a dynamic property. A named Condition uses `when` without braces. A separate `Binding` takes id, source expression and target such as `lamp/intensity`. Raw Graph nodes, Bindings and Rules still work. Use spaces around subtraction so a hyphen in an ID stays part of the name.

| Need | Expression |
|---|---|
| Player state | `player.grounded and not charge.active` |
| Range | `between(player.screen, 2, 5)`, `onScreen(3)`, `visited(3)` |
| Switch or inventory | `inside(pad)`, `hasItem(ring)`, `equipped(boots)` with the corresponding controller IDs |
| Number | `clamp(keys.value / 8, 0, 1)`, `player.grounded ? 1 : .4` |
| Position or color | `vec(120, 80)`, `lerp(#ff0000, #00ff00, keys.progress)` |
| Missing observation | `fallback(player.center, vec(240,180))`. The signal must be declared. |
| Geometry | `near(lamp, 50)`, `distance(player, lamp)`, `lookingAt(player, lamp)`, `approaching(lamp)`, `receding(lamp)`, `leftOf(player, lamp)` |
| Light and sight | `illuminated(player)`, `dark(player)`, `inCone(lamp, player)`, `visibleTo(player, lamp)` |
| Property | `property(lamp,intensity)` reads the last composed field |
| Label | `{clock.time:mm:ss}`, `{air.progress:percent}`, `{steps.value:00}` |

Use `touching('material:stone')` with a declared material and `brightness(player)` for a numeric light estimate. Inside a Screen, add `<LightSensor id="cell" position="140,80" threshold=".5"/>` and read `cell.enabled`. See [presets](presets.md) for an interactive control.

Sight tests use authored occlusion receiver outlines. Light tests use position, radius and cone geometry. They don't sample the final image. Add a receiver for solid scenery that should obstruct a ray.

Use `OnChanged`, `OnReached`, `OnTrue`, `OnFalse`, `OnHeld` or `OnCrossed` with a source. Set `value` for a threshold, `direction="up"` or `down` for one-way crossings and `seconds` for held conditions. `Every` and `After` use seconds. `Every` catches up on missed intervals, up to 64 per update. Use `OnFirstVisit`, `OnLoad`, `OnRestart` or `OnCompleted target="id"` for lifecycle events. `OnLoad` means MME loaded saved scene variables. `OnRestart` is the fresh scene path. Use `chance=".25"` on a handler for one draw per event and `cooldown=".2"` or `debounce=".2"` to suppress repeated actions.

## Animate a group

The lights orbit together while their brightness changes independently. The repeated group adds a row of indicators.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Counter id="score" max="8"/>
  <On event="player.jump"><Increment target="score"/></On>
  <Screen number="1">
    <Group id="pair" opacity=".8">
      <Orbit center="240,130" radius="50,20" period="8"/>
      <Light position="-30,0"><Oscillate property="intensity" amplitude=".15" period="3"/></Light>
      <Light position="30,0"><Noise property="intensity" amplitude=".1" frequency="2"/></Light>
    </Group>
    <Repeat count="8" offset="32,0">
      <Light position="128,48" radius="12" enabled="{score.value > index}"/>
    </Repeat>
  </Screen>
</MappingSettings>
```

Use `<Pulse property="intensity" amount=".015" period="4"/>` inside a light for a four-second cycle. Use `Spin speed="90"` for degrees per second. Set `Proximity` with property, near, far, from and to. `LookAt` and `MaintainDistance` take a target. `FollowNearest` takes a tag. Use `Animate` with a property inside a placement or with `target="object/property"` outside it. Times are seconds, phase is in turns. Use a shared KeyframeTrack with `track` or a Path with `FollowPath path="..."`.

```xml mapping_settings.xml
<MappingSettings version="1">
  <KeyframeTrack id="rise" duration="2" playback="pingpong">
    <Key time="0" value="120,240"/>
    <Key time="2" value="120,100" easing="smooth"/>
  </KeyframeTrack>
  <Screen number="1">
    <Light id="spot"><Animate property="position" track="rise"/></Light>
    <Echo target="actor:player" delay="1.5" opacity=".4" tint="#88ccff"/>
  </Screen>
</MappingSettings>
```

Playback supports loop, once and pingpong. Repeat zero loops indefinitely. Use delay, reverse, syncGroup, startOn, clock and onFinish to coordinate tracks. Key easing accepts linear, smooth, in, out and step. Track time uses Presentation by default. Give the animation an id for Play, Pause, Resume and Stop.

For an atlas with the digits 0 through 9 in order, add `<NumberDisplay id="scoreboard" source="score.value" asset="digits" digits="3" position="200,32" spacing="8" transition="slide"/>`. Use `leadingZeros="true"` to show 007. Choose slide, crossfade or none and set duration in seconds. Give a Notification an event and a value. AreaName defaults to screen entry at 240,60.

Echo stores a bounded history of native player frames, with no disk recording. It draws the sampled base sprite and may omit cosmetic layers. For manual playback declare a Recorder, use Start, Stop and Play and set `recorder` on Echo. History records a source or event. Read `previous` as text. Buffers clear on snapshot restore.

For a digit sheet use `NumberDisplay` with an asset containing frames 0 through 9, a numeric source, digits, spacing, leadingZeros and transition slide or crossfade. For a timed caption use Notification with event, value, position and duration.

[Gameplay and trials](gameplay.md) · [Native object matrix](capabilities.md) · [Handbook](../README.md)
