# Build compact scenes

[Handbook](../README.md) · [Sequences](room-events.md) · [Save behavior](state.md)

Use MME 2.5.0 or later and keep `version="1"`. You can mix these elements with existing components, graphs and trees. Rebuild any scene cache with the matching compiler.

## Show a title on first contact with the ground

Save this example as `mapping_settings.xml`. Stand on screen 1 for the opening title. On screen 8, the second title uses the same style.

```xml mapping_settings.xml
<MappingSettings version="1" saveId="forest.titles">
  <Notifications>
    <Style id="title" anchor="topRight" offset="-10,10"
           animation="slideLeft" delay="1" duration="3"
           once="save" markShown="entered"/>
    <Notification id="forest" style="title" screen="1" text="Forest"/>
    <Notification id="tower" style="title" screen="8" text="Tower"/>
  </Notifications>
</MappingSettings>
```

A screen number selects a full-room ground sensor, including a player who starts on the floor. Set `event="landed"` for actual landings or use a custom event. Without a screen, the default event is `scene.ready`. Use `screens="2-14"` to restrict the copies that can draw while one sequence runs. Omit it for a global placement.

- Use `text`, `asset` or `src`. Set `position` for exact coordinates or use a HUD anchor and offset. A style supplies defaults. Each notification can override them.
- Use `mode="queue"` to wait for the channel, `replace` to interrupt it or `parallel` to display independent titles. The channel defaults to the style ID or `notifications`. Parallel titles without an explicit offset or position get a 22 px vertical step in declaration order. Use explicit offsets for tall artwork.
- Use `animation="none"` for a still title or normal atlas playback. With `slideLeft`, a sheet advances once per step, holds the last cell for `duration` seconds, then runs backward. The default step is .025 seconds. Each wait ends on a scene tick. Supply `fromX`, `stride` and the final `position` to keep a fixed pixel step and snap the last cell into place. Use 1–120 steps, up to 63 simultaneous screen copies for animated sheets.
- Set `markShown` to `started` before the delay, `entered` at the hold (default) or `completed` after the exit. Use `flag` to reuse an existing Boolean variable ID. Remove its old declaration because the notification declares it. Keep the same `saveId` and scope when converting a map. Assign stable IDs before shipping.
- Inside an event handler use `<Notify text="Unlocked"/>` for a message. The handler continues immediately.

## React to the player

```xml mapping_settings.xml
<MappingSettings version="1" saveId="forest.intro">
  <Region id="forest" screens="1-3,6">
    <Light id="sun" position="200,64" radius="70"/>
  </Region>
  <OnRegionEnter id="hello" region="forest" once="save" delay=".5">
    <Notify text="Forest"/>
    <Commit/>
  </OnRegionEnter>
  <OnLand id="hint" screen="2" once="visit" cancelOnExit="true">
    <Wait seconds="2"/>
    <Notify text="Look up"/>
  </OnLand>
</MappingSettings>
```

Place the following handlers at the map root or inside a single Screen. They run [timeline steps](room-events.md). Time is in seconds unless the attribute specifies a different unit.

| Handler | Trigger |
| --- | --- |
| OnLand, OnJump | Native `landed` or `jump` event |
| OnGrounded | Grounded becomes true, including the first grounded sample in the selected room |
| OnFall | Downward travel reaches `distance="120"` in pixels or `distance="3screens"`. This estimate uses local center movement across 360 px seams. Teleports can change the estimate. |
| OnIdle | Grounded and stationary for `seconds` |
| OnCharge | Charge starts or reaches the requested `frames` |
| OnVisit, OnReturn | Room entry, optionally at a specific visit `count` for OnVisit, or return this attempt |
| OnRegionEnter, OnRegionExit | Player crosses the boundary of the named `region`. Moving between members doesn't count. |
| OnCollect | The named `target` emits `.pickedUp` |
| OnDeath | A mechanic emits `death`. A fall alone doesn't fire it. |

Set `when` for a condition, `chance` from 0 to 1, `cooldown` between trigger requests and `delay` before the first action. Use `retrigger="ignore"` (default), `restart` or `queue`. Queued trees share a limit of 256 waiting requests per scene. A full queue drops new requests. A queued request checks its condition again before it runs. Set `cancelOnExit="true"` with a screen to cancel the sequence when the player leaves.

Use `once="visit"` for the current visit, `attempt` for the current attempt, `save` for the native save or `session` for this loaded game process. Save and session need a stable `saveId`. Session flags share that ID across attempts. Use `commit="started"` (default), `completed` or put a `<Commit/>` step at the exact point you want. An explicit step takes precedence. An interrupted sequence before that point can run again.

## Place a shared object

A Screen places one object. Screens creates independent copies. Global uses a single object at screen 0, repeated in local coordinates on visible screens. Region keeps one instance and gates it by the player's current screen. Use it for sprites, text, lights, emitters, sensors, groups or looping sounds. HUD places sprites and text on the HUD layer. Choose center, a side or a corner such as `bottomLeft`. The anchor is in 480 × 360 coordinates. Text aligns horizontally at that point. An explicit sprite origin overrides automatic image anchoring.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Template id="lamp">
    <Light id="$key" position="$point" radius="60" color="$tint"/>
  </Template>
  <Global>
    <Use template="lamp" key="sky" point="40,50" tint="#ffd890"/>
  </Global>
  <HUD><Text value="Ready" anchor="topRight" offset="-8,8"/></HUD>
  <ForEach>
    <Data room="1" color="#88ddff"/>
    <Data room="2" color="#ffd890"/>
    <Screen number="$room">
      <Use template="lamp" key="light$room" point="240,160" tint="$color"/>
    </Screen>
  </ForEach>
</MappingSettings>
```

Template attributes provide defaults. Use supplies overrides. Parameters substitute into attributes before layout expansion. Give repeated objects unique IDs. The compiler limits expansion to 16 passes and a shared budget of 32,768 generated items. Existing scene and graph limits still apply.

## Play a clip

Copy the sample digits image into `mme-assets`. This clip lasts through the hold and plays the entrance backward. A completed clip releases its overrides.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Animation id="fly">
    <Enter step=".05">
      <Move from="460,20" to="240,20" easing="out"/>
      <Frames from="0" to="9"/>
      <Opacity from="0" to="1"/>
      <Event step="5" name="halfway"/>
    </Enter>
    <Hold seconds="2"/>
    <Exit reverse="enter"/>
  </Animation>
  <Screen number="1">
    <Sprite id="digits" src="mme-assets/digits.png" grid="10,1"
            opacity="0" animation="fly" animationEvent="screen.enter"/>
  </Screen>
</MappingSettings>
```

Use Enter, Segment or Exit with Move, Frames, Scale, Rotate and Opacity. Values use `from` and `to`. Easing accepts linear, in, out or smooth. Frames determines the sample intervals. Otherwise duration × fps rounded up sets the interval count (defaults 1 second and 30 fps). Each section accepts 1–240 intervals. A step sets seconds per interval, otherwise duration is divided across them. Waits round up to scene updates. A section's `repeat` sets its repetition count. The compiled tree has a limit of 1,024 nodes.

Use `<PlayAnimation id="fly" target="digits" reverse="true"/>` in an action list. Inside an Animation use `<PlayAnimation id="other"/>` to include another clip on the same target. Use `blend=".15"` on the top-level Animation to ease from current values to its first sample. A new clip interrupts the old one on that target. The default sprite event is `scene.ready`. Give each clip target a unique ID and use a single Screen, Global or HUD.

Use `grid="columns,rows"` and optional `frames` and `fps` on an Asset or inline source. Alternatively use `cellSize="width,height"` with an evenly divisible PNG or its uncompressed Worldsmith XNB. For a numbered PNG sequence, build in Worldsmith Extension with `<Animation id="bird" src="images/bird/*.png" fps="12" loop="true"/>`. Reference it with `<Sprite animation="bird"/>`. Name the files 001.png, 002.png and so on. The editor packs equal-sized frames into the build. Raw wildcard paths require this build step.

## Switch object states

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Object id="door">
      <State name="closed"><Light position="200,180" color="#ff5030"/></State>
      <State name="open"><Light position="200,180" color="#50ff80"/></State>
      <Transition from="closed" to="open" event="jump">
        <Notify text="Open"/>
      </Transition>
    </Object>
  </Screen>
</MappingSettings>
```

The first state is initially active unless you set `initial`. Use `when` for a guard and `event` or `after` to control transitions. Use Enter and Exit blocks for actions shared across transitions. For collision, define a [material](../maps/materials.md) and add `<Collision target="gate" enabled="true"/>` in the closed state and a matching false entry in the open state. The target defaults to the object ID. The material must already exist and must be safe to enable around the player.
