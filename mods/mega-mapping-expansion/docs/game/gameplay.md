# Control gameplay during a scene

Use MME 2.2.0 with JK Runtime 2.11.0 or later. These rules apply only while the scene is active. Test in an offline copy first. A restrictive scene should always have a clear end.

## Hide the timer and restrict a room

The timer stays hidden everywhere. Screen 8 disables manual pause, focus-loss pause, restart and return to menu. Walking into the strip also disables jumping.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Gameplay timer="hide"/>
  <Screen number="8">
    <Gameplay pause="disabled" autoPause="false" restart="disabled"
              exitToMenu="disabled" closeRequest="confirm"/>
    <Zone id="passage" rect="80,120,240,40">
      <Player jump="disabled"/>
    </Zone>
  </Screen>
</MappingSettings>
```

An explicit field overrides the same field on the map, then the screen, then in a zone. Within a level, higher priority wins. A condition on the rule's `when` controls activation. For temporary changes give a rule an ID and `enabled="false"`. Run `Enable` with that target and an optional duration. `Release` returns to the authored setting.

| Control | Values and effect |
|---|---|
| pause, autoPause | Manual pause and loss of focus are independent. Use disabled and false respectively. |
| restart, exitToMenu | Restrict the restart shortcut, restart action or return to menu. |
| hideMenu | Comma-separated positions in the current pause menu, numbered from 1. Mods can change the order. The last visible choice stays available. |
| timer, areaName, statistics | Hide IGT, area text or native result statistics. Use Notification for a timed custom location name. |
| movement, jump, left, right, invert | Restrict player input or reverse directions. Use walk or facing left or right to direct the actor. |
| pose, visible, crown, gear | Use a native pose such as idle or jump_charge. Hide the body or individual cosmetic groups. Skin packs can combine layers. |
| footsteps, sounds | Silence scene step triggers or the King's native jump, impact and landing sounds. |
| equipment, pickups, npc | Suppress equipment changes, pickups and native dialogue progression. Item offset and tint only change drawing. Use `id.attempt` for first contact, including denied pickups. |
| worldSpeed, physicsSpeed | Entity update delta and a further body delta multiplier. Zero skips the corresponding update. Fixed-frame mechanics may respond differently. |
| visualSpeed, audioSpeed | Scene presentation speed and MME voice rate. Audio playback changes pitch, clamps to one octave either way and pauses at zero. |

Use `TimeControl` for speed settings. `freeze="true"` sets worldSpeed to zero. Use `Hitstop` with the control ID and a duration of at most two seconds. A Presentation clock lets the scene continue during a world freeze.

## Let the player leave

Hold Escape for three seconds to release restrictions for this scene and open the pause menu. Window close requests, including Alt+F4, use the following policies when the game exposes a Windows Forms window.

| closeRequest | Behavior |
|---|---|
| allow | The window closes normally. |
| confirm | The title requests a second close within four seconds. |
| defer | The first request waits 750 ms. A second request closes immediately. |
| restartTrial | Accept the close. Recover an active saved trial on reload. |
| restoreCheckpoint | Accept the close. Restore the checkpoint on reload and leave the trial inactive. |

System shutdown and forced termination can bypass these callbacks. Never depend on a closing event to record progress. Save operations run separately and an interrupted disk write may leave the last committed state.

## Resume an interrupted trial

Give the map a stable saveId. The starting event captures the listed state. On failure or reload the King returns to screen 7. A successful run stops recovery. Fire the events from sensors or use the inspector in a local debug run.

```xml mapping_settings.xml
<MappingSettings version="1" saveId="climb-demo">
  <Counter id="score" max="8" scope="Save"/>
  <Checkpoint id="start" screen="7" position="120,280" include="score"/>
  <Trial id="trial" checkpoint="start" startOn="begin" failureOn="mistake"
         successOn="score.completed" onReload="restart" onFailure="restart"/>
  <On event="correct"><Increment target="score"/></On>
  <Route id="nextRoom" to="{score.value + 1}" position="120,280"/>
  <On event="continue"><Teleport target="nextRoom"/></On>
</MappingSettings>
```

Use only destinations that exist in the map. A position is the top left of the player in screen pixels. Check that the body has clear space at the destination. Use `Route` with an edge (left, right, top, bottom), margin and a bound `locked` value to guard a boundary. This checks sampled positions and doesn't replace solid collision. Use `RestartRoom` or `ReturnPrevious` with target player and an optional position in value. Use `RestartArea` with a checkpoint ID.

`SavePoint` captures the same selection without moving the King. Use `SavePoint` and `RestorePoint` actions with its ID. Checkpoint actions are SaveCheckpoint and RestoreCheckpoint. Include comma-separated variable names, logic IDs and dynamic fields such as `lamp/intensity`, `gate/visible` or `motor/playing`. A snapshot holds up to 4096 encoded characters. It saves field values, not a native audio cursor or a physics simulation. Use `OnLoad` to reset selected variables. Avoid changing the types of saved fields.

## Run a short introduction

The movement and pause locks end after one second or when the player skips the scene. The scene cancels when the room changes. Add `scope="Save"` and a saveId to remember playback across sessions.

```xml mapping_settings.xml
<MappingSettings version="1">
  <Screen number="1">
    <Cutscene id="arrival" startOn="screenEnter" skippable="true">
      <Lock movement="true" pause="true"/>
      <Parallel>
        <Say speaker="Guide" text="Welcome." duration="1"/>
        <Wait seconds="1"/>
      </Parallel>
      <Unlock/>
    </Cutscene>
  </Screen>
</MappingSettings>
```

Use `If when` with Then and Else, `Loop count`, WaitEvent with event, WaitAnimation with target, WaitUntil with condition or WaitInput with when. WaitInput defaults to charging a jump. Say shows a timed caption. For a camera pan use Move with target camera, to and duration. Walk takes a destination and a direction and waits for the horizontal coordinate. Give the player a reachable path. Place FadeOut, Teleport and FadeIn in a global Timeline for a cross-room transition. A Cutscene can listen for a stopEvent. Its default is `id.skip`. Escape respects skippable. A SkipScene action with target player cancels running scripted scenes.

A Timeline can also use absolute cues such as `<At time=".4" action="playAudio" target="bell"/>`. Use only At entries in that timeline. Keep sequential steps in a separate timeline.

Use `StartDialogue` or `StopDialogue` in an On handler with a native NPC controller ID as target. These override the supported old man's proximity check and speech step. Clear the override with Release on the controller's forceTalk and interrupt properties. Use Say for an independent timed line. Set `skip="disabled"` or `skip="force"` on Gameplay for the native credits skip check. The skippable setting on a scripted Cutscene is independent. A ForceWin action sets its target Ending's condition.

Combine an Ending placement with a bound Boolean condition and an EndingPresentation placement for credits, picture and statistics. See the [handbook](../README.md) for native ending restrictions.

## Inspect a problem

Open Mapping Inspector and select **Progress, restrictions and conditions**. Read the owner of each active override and the inputs of a false condition. Refresh after changing a value. In a local `-debug` session you can fire events and change counters. These changes can reach saved values. The range preview also shows sensors, receivers, cone directions and listener lines.

Run `SceneCacheCompiler.exe --expand "path to map"` to inspect the generated scene XML. Run `--validate` against the map root before shipping. Keep the handwritten settings as the source. Rebuild any old compiled cache and use matching versions for synchronized play.

[Progression and motion](progression.md) · [Native object matrix](capabilities.md)
