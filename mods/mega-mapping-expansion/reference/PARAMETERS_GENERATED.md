# Construction reference

Generated from the component registry and embedded recipes. Structural fields require resource preparation; other fields accept typed graph bindings and owned effect contributions.

## appearance

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| enabled | Boolean | true |  | yes | None |  |
| skin | Text |  |  | no | Structural |  |
| equipment | Text | native |  | no | Structural |  |
| tint | Color | 1,1,1,1 |  | yes | Material |  |
| opacity | Number | 1 |  | yes | None |  |

## audio

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| mixer | Text |  |  | no | Structural |  |
| path | Text |  |  | no | Structural |  |
| bus | Text | SFX |  | no | Structural | SFX, Ambience, Music |
| transform | Text |  |  | no | Structural |  |
| listener | Text | player |  | no | Structural | player, camera |
| spatial | Text | global |  | no | Structural | global, distance, stereo, pan, ambient |
| polyphony | Integer | 1 |  | no | Structural |  |
| pitchVariation | Number | 0 |  | yes | None |  |
| volumeVariation | Number | 0 |  | yes | None |  |
| duckBy | Text |  |  | no | Structural |  |
| duckVolume | Number | 0.4 |  | yes | None |  |
| duckAttack | Number | 0.08 |  | yes | None |  |
| duckRelease | Number | 0.4 |  | yes | None |  |
| pan | Number | 0 |  | yes | None |  |
| pitch | Number | 0 |  | yes | None |  |
| panStrength | Number | 0.65 |  | yes | None |  |
| panRange | Number | 120 | px | yes | None |  |
| innerRadius | Number | 0 | px | yes | None |  |
| radius | Number | 180 | px | yes | None |  |
| minVolume | Number | 0 |  | yes | None |  |
| smoothing | Number | 0.06 | seconds | yes | None |  |
| crossScreen | Boolean | false |  | yes | None |  |
| attenuation | Text | smooth |  | no | Structural | smooth, linear, quadratic, custom |
| curve | Text |  |  | no | Structural |  |
| occluders | Text |  |  | no | Structural |  |
| exclude | Text |  |  | no | Structural |  |
| occludedVolume | Number | 0.25 |  | yes | None |  |
| playing | Boolean | false |  | yes | None |  |
| loop | Boolean | false |  | yes | None |  |
| restartOnPlay | Boolean | false |  | yes | None |  |
| volume | Number | 1 |  | yes | None |  |
| fadeIn | Number | 0 | seconds | yes | None |  |
| fadeOut | Number | 0 | seconds | yes | None |  |

## camera

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 1 |  | no | Structural |  |
| position | Vector2 | 240,180 | px | yes | None |  |
| active | Boolean | false |  | yes | None |  |
| minCenter | Vector2 | -100000,-100000 | px | yes | None |  |
| maxCenter | Vector2 | 100000,100000 | px | yes | None |  |
| trackPlayer | Boolean | false |  | yes | None |  |
| transition | Text | cut |  | no | Structural | cut, smooth |
| duration | Number | 1 | seconds | yes | None |  |
| returnDuration | Number | 0.5 | seconds | yes | None |  |
| priority | Integer | 0 |  | no | Structural |  |
| fallback | Text | cut |  | no | Structural | cut, error |

## capture

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| selection | Text |  |  | no | Structural |  |
| exclude | Text |  |  | no | Structural |  |
| stage | Text | world |  | no | Structural | background, world, foreground, ending |
| mode | Text | live |  | no | Structural | live, hold |
| onVictory | Boolean | false |  | yes | None |  |
| enabled | Boolean | true |  | yes | None |  |

## checkpoint

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| position | Vector2 | 0,0 | px | yes | None |  |
| include | Text |  |  | no | Structural |  |
| move | Boolean | true |  | yes | None |  |

## clock

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| rate | Number | 1 |  | yes | None |  |
| paused | Boolean | false |  | yes | None |  |
| period | Number | 0 | seconds | yes | None |  |
| source | Text | gameplay |  | no | Structural | gameplay, presentation, visible |
| onExit | Text | freeze |  | no | Structural | freeze, reset, continue |

## conversation

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| input | Text |  |  | no | Structural |  |
| up | Text |  |  | no | Structural |  |
| down | Text |  |  | no | Structural |  |
| speed | Number | 32 |  | yes | None |  |

## deformation

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| field | Text |  |  | no | Structural |  |
| pin | Vector2 | 0,0 | px | yes | None |  |
| extent | Vector2 | 1,1 | px | yes | None |  |
| strength | Number | 1 |  | yes | None |  |
| falloff | Number | 2 |  | yes | None |  |
| axis | Text | both |  | no | Structural | x, y, both |
| space | Text | local |  | no | Structural | local, world |
| next | Text |  |  | no | Structural |  |

## echo

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| recorder | Text |  |  | no | Structural |  |
| delay | Number | 1.5 |  | yes | None |  |
| tint | Color | 1,1,1,1 |  | yes | Material |  |
| opacity | Number | 0.4 |  | yes | None |  |
| visible | Boolean | true |  | yes | None |  |
| layer | Text | world |  | no | Structural | world, foreground, surface, behindPlayer, abovePlayer |
| z | Number | 0 |  | yes | Membership |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## emitter

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| transform | Text |  |  | no | Structural |  |
| asset | Text |  |  | no | Structural |  |
| material | Text |  |  | no | Structural |  |
| rate | Number | 10 | particles/s | yes | None |  |
| lifetime | Number | 1 | seconds | yes | None |  |
| landOn | Text |  |  | no | Structural |  |
| impact | Text | settle |  | no | Structural | settle, splash |
| wind | Number | 0 |  | yes | None |  |
| velocity | Vector2 | 0,0 | px | yes | None |  |
| acceleration | Vector2 | 0,0 | px | yes | None |  |
| spread | Vector2 | 0,0 | px | yes | None |  |
| area | Vector2 | 0,0 | px | yes | None |  |
| size | Number | 1 |  | yes | None |  |
| seed | Integer | 0 |  | no | Structural |  |
| capacity | Integer | 256 |  | no | Structural |  |
| shape | Text | point |  | no | Structural | point, box, line, disc |
| clock | Text | gameplay |  | no | Structural | gameplay, presentation |
| layer | Text | world |  | no | Structural | background, midground, world, surface, foreground, ending, composite |
| z | Number | 0 |  | yes | Membership |  |
| enabled | Boolean | true |  | yes | None |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## ending

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| role | Text | main |  | no | Structural | main, nbp, owl |
| mode | Text | replace |  | no | Structural | replace, and, or |
| condition | Boolean | false |  | yes | None |  |
| screen | Integer | 0 |  | no | Structural |  |
| position | Vector2 | 0,0 | px | yes | None |  |
| size | Vector2 | 0,0 | px | yes | None |  |
| requireGrounded | Boolean | true |  | yes | None |  |

## endingActor

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| role | Text | king |  | no | Structural | king, babe, cherub, hanging_babe, crow, gargoyle, bird |
| visible | Boolean | true |  | yes | None |  |

## endingPresentation

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| role | Text | main |  | no | Structural | main, nbp, owl |
| credits | Boolean | true |  | yes | None |  |
| picture | Boolean | true |  | yes | None |  |
| statistics | Boolean | true |  | yes | None |  |

## field

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| function | Text | sine |  | no | Structural | sine, noise, curve, spring |
| amplitude | Vector2 | 1,1 | px | yes | None |  |
| frequency | Vector2 | 1,1 | cycles/px | yes | None |  |
| origin | Vector2 | 0,0 | px | yes | None |  |
| phase | Number | 0 | turns | yes | None |  |
| decay | Number | 0 |  | yes | None |  |
| curve | Text |  |  | no | Structural |  |
| seed | Integer | 0 |  | no | Structural |  |
| segments | Integer | 64 |  | no | Structural |  |
| length | Number | 480 | px | yes | None |  |
| direction | Vector2 | 1,0 | ratio | yes | None |  |
| stiffness | Number | 32 |  | yes | None |  |
| propagation | Number | 120 |  | yes | None |  |
| damping | Number | 4 |  | yes | None |  |
| limit | Number | 64 | px | yes | None |  |
| impulseRadius | Number | 0.04 |  | yes | None |  |
| clock | Text | gameplay |  | no | Structural | gameplay, presentation |

## gameplay

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| zone | Text |  |  | no | Structural |  |
| enabled | Boolean | true |  | yes | None |  |
| priority | Number | 0 |  | yes | None |  |
| hold | Number | 0 |  | yes | None |  |
| pause | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| autoPause | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| restart | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| exitToMenu | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| closeRequest | Text |  |  | no | Structural | , allow, confirm, defer, restartTrial, restoreCheckpoint |
| timer | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| hideMenu | Text |  |  | no | Structural |  |
| movement | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| jump | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| left | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| right | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| invert | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| facing | Text |  |  | no | Structural | , left, right, none |
| walk | Text |  |  | no | Structural | , left, right, none |
| visible | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| footsteps | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| sounds | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| equipment | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| pickups | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| npc | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| pose | Text |  |  | no | Structural |  |
| crown | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| gear | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| areaName | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| statistics | Text |  |  | no | Structural | , true, false, enabled, disabled, show, hide, inherit |
| skip | Text |  |  | no | Structural | , enabled, disabled, force |
| worldSpeed | Number | -1 |  | yes | None |  |
| visualSpeed | Number | -1 |  | yes | None |  |
| physicsSpeed | Number | -1 |  | yes | None |  |
| audioSpeed | Number | -1 |  | yes | None |  |

## groupStyle

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| opacity | Number | 1 |  | yes | None |  |

## hiddenWall

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| mode | Text | native |  | no | Structural | native, automatic, manual, permanentReveal, proximity, conditional |
| revealBy | Text |  |  | no | Structural |  |
| viewer | Text | shared |  | no | Structural | shared, local |
| restoreDelay | Number | 0 | seconds | yes | None |  |
| closedTexture | Text |  |  | no | Structural |  |
| openTexture | Text |  |  | no | Structural |  |
| collisionMaterial | Text |  |  | no | Structural |  |
| solid | Boolean | true |  | yes | None |  |
| revealed | Boolean | false |  | yes | None |  |
| frozen | Boolean | false |  | yes | None |  |
| muted | Boolean | false |  | yes | None |  |
| opacity | Number | 1 |  | yes | None |  |
| hiddenOpacity | Number | 0 |  | yes | None |  |
| radius | Number | 80 | px | yes | None |  |
| fadeIn | Number | 0.5 | seconds | yes | None |  |
| fadeOut | Number | 0.5 | seconds | yes | None |  |
| texture | Text |  |  | no | Structural |  |
| position | Vector2 | 0,0 | px | no | Structural |  |
| matchPosition | Boolean | false |  | no | Structural |  |

## intro

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| order | Integer | 0 |  | no | Structural |  |
| value | Text |  |  | yes | None |  |
| font | Text | menu |  | no | Structural |  |
| color | Color | 1,1,1,1 |  | yes | Material |  |
| fadeIn | Number | 0.7 | seconds | yes | None |  |
| stay | Number | 2.5 | seconds | yes | None |  |
| fadeOut | Number | 0.7 | seconds | yes | None |  |
| enabled | Boolean | true |  | yes | None |  |

## item

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| name | Text |  |  | no | Structural |  |
| screen | Integer | 0 |  | no | Structural |  |
| visible | Boolean | true |  | yes | None |  |
| pickupEnabled | Boolean | true |  | yes | None |  |
| offset | Vector2 | 0,0 | px | yes | None |  |
| tint | Color | 1,1,1,1 |  | yes | Material |  |

## layer

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 1 |  | no | Structural |  |
| name | Text | background |  | no | Structural | background, midground, foreground |
| visible | Boolean | true |  | yes | None |  |
| offset | Vector2 | 0,0 | px | yes | None |  |
| parallax | Vector2 | 0,0 | px | yes | None |  |
| tint | Color | 1,1,1,1 |  | yes | Material |  |
| opacity | Number | 1 |  | yes | None |  |

## light

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| transform | Text |  |  | no | Structural |  |
| color | Color | 1,1,1,1 |  | yes | Material |  |
| intensity | Number | 1 |  | yes | None |  |
| radius | Number | 64 | px | yes | None |  |
| cone | Number | 360 | degrees | yes | None |  |
| softness | Number | 0.5 |  | yes | None |  |
| enabled | Boolean | true |  | yes | None |  |
| staticOccluders | Boolean | false |  | no | Structural |  |
| occluders | Text |  |  | no | Structural |  |
| exclude | Text |  |  | no | Structural |  |
| scatter | Number | 0 |  | yes | None |  |
| nearClip | Number | 0 | px | yes | None |  |
| style | Text | current |  | no | Structural | current, classic, smooth, pixel, toon, custom |
| falloff | Number | 1 |  | yes | None |  |
| edgeSoftness | Number | -1 |  | yes | None |  |
| shadowSoftness | Number | -1 |  | yes | None |  |
| shadowOpacity | Number | 1 |  | yes | None |  |
| sourceWidth | Number | 0 | px | yes | None |  |
| pulse | Number | 0 |  | yes | None |  |
| period | Number | 4 | seconds | yes | None |  |
| phase | Number | 0 |  | yes | None |  |
| flicker | Number | 0 |  | yes | None |  |
| flickerRate | Number | 10 |  | yes | None |  |
| spin | Number | 0 |  | yes | None |  |
| steps | Number | 4 |  | yes | None |  |
| layer | Text | world |  | no | Structural | background, midground, world, foreground, ending |
| z | Number | 0 |  | yes | Membership |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## logic

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| type | Text |  |  | no | Structural |  |
| scope | Text | Attempt |  | no | Structural | Attempt, Save, Screen |
| initial | Number | 0 |  | yes | None |  |
| min | Number | 0 |  | yes | None |  |
| max | Number | 100 |  | yes | None |  |
| step | Number | 1 |  | yes | None |  |
| duration | Number | 1 |  | yes | None |  |
| rate | Number | 1 |  | yes | None |  |
| drain | Number | 1 |  | yes | None |  |
| recovery | Number | 0 |  | yes | None |  |
| source | Text |  |  | no | Structural |  |
| condition | Text |  |  | no | Structural |  |
| autoStart | Boolean | false |  | yes | None |  |
| loop | Boolean | false |  | yes | None |  |
| mode | Text | clamp |  | no | Structural | clamp, wrap, loop, pingpong, reset |
| values | Text |  |  | no | Structural |  |
| weights | Text |  |  | no | Structural |  |
| onMistake | Text | reset |  | no | Structural | reset, ignore, restart |
| value | Number | 0 |  | yes | None |  |
| seed | Number | 0 |  | yes | None |  |
| unique | Boolean | false |  | yes | None |  |
| clock | Text | Gameplay |  | no | Structural | Gameplay, Presentation |

## mapActor

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| sprite | Text |  |  | no | Structural |  |
| dialogue | Text |  |  | no | Structural |  |
| radius | Number | 32 |  | yes | None |  |

## mapInput

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| key | Text |  |  | no | Structural |  |
| pad | Text |  |  | no | Structural |  |
| steps | Text |  |  | no | Structural |  |
| hold | Number | 0.5 |  | yes | None |  |
| window | Number | 0.3 |  | yes | None |  |

## material

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| color | Color | 1,1,1,1 |  | yes | Material |  |
| opacity | Number | 1 |  | yes | None |  |
| emission | Number | 0 |  | yes | None |  |
| sampling | Text | point |  | no | Structural | point, linear |
| blend | Text | alpha |  | no | Structural | alpha, add, multiply |
| address | Text | clamp |  | no | Structural | clamp, wrap |
| channel | Text | rgba |  | no | Structural | rgba, alpha |
| mask | Text |  |  | no | Structural |  |
| maskSpace | Text | local |  | no | Structural | local, screen |
| capture | Text |  |  | no | Structural |  |
| source | Text |  |  | no | Structural |  |
| uvOffset | Vector2 | 0,0 | turns | yes | None |  |
| uvScale | Vector2 | 1,1 | ratio | yes | None |  |
| ambient | Number | 1 |  | yes | None |  |
| diffuse | Number | 0 |  | yes | None |  |
| normalLight | Vector2 | 0,0 | ratio | yes | None |  |

## media

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| source | Text |  |  | no | Structural |  |
| active | Boolean | false |  | yes | None |  |

## mesh

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| transform | Text |  |  | no | Structural |  |
| asset | Text |  |  | no | Structural |  |
| material | Text |  |  | no | Structural |  |
| geometry | Text | grid |  | no | Structural | grid, polygon, disc |
| size | Vector2 | 64,64 | px | yes | Geometry |  |
| outline | Text |  |  | no | Structural |  |
| columns | Integer | 16 |  | no | Structural |  |
| rows | Integer | 16 |  | no | Structural |  |
| projection | Text | planar |  | no | Structural | planar, spherical, cylindrical, perspective |
| projectionTilt | Vector2 | 0,0 | degrees | yes | Geometry |  |
| deformation | Text |  |  | no | Structural |  |
| visible | Boolean | true |  | yes | None |  |
| layer | Text | world |  | no | Structural | background, midground, world, surface, foreground, ending, composite, hud |
| z | Number | 0 |  | yes | Membership |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## mixer

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| ambience | Text |  |  | no | Structural |  |
| muted | Boolean | false |  | yes | None |  |
| gain | Number | 1 |  | yes | None |  |
| pan | Number | 0 |  | yes | None |  |
| pitch | Number | 0 |  | yes | None |  |
| filter | Text | off |  | no | Structural | off, lowPass, bandPass, highPass |
| cutoff | Number | 1200 |  | yes | None |  |
| resonance | Number | 1 |  | yes | None |  |
| bypass | Boolean | false |  | yes | None |  |

## motion

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| type | Text |  |  | no | Structural |  |
| address | Text |  |  | no | Structural |  |
| keys | Text |  |  | no | Structural |  |
| subject | Text | player |  | no | Structural |  |
| autoStart | Boolean | true |  | yes | None |  |
| amplitude | Text | 1 |  | no | Structural |  |
| period | Number | 1 |  | yes | None |  |
| speed | Number | 90 |  | yes | None |  |
| center | Vector2 | 0,0 | px | yes | None |  |
| radius | Vector2 | 30,30 | px | yes | None |  |
| frequency | Number | 1 |  | yes | None |  |
| smooth | Boolean | true |  | yes | None |  |
| phase | Number | 0 |  | yes | None |  |
| delay | Number | 0 |  | yes | None |  |
| clock | Text | Presentation |  | no | Structural | Presentation, Gameplay |
| playback | Text | loop |  | no | Structural | loop, once, pingpong |
| repeat | Integer | 0 |  | no | Structural |  |
| reverse | Boolean | false |  | yes | None |  |
| syncGroup | Text |  |  | no | Structural |  |
| onFinish | Text |  |  | no | Structural |  |
| easing | Text | linear |  | no | Structural | linear, smooth, in, out, step |
| near | Number | 0 |  | yes | None |  |
| far | Number | 100 |  | yes | None |  |
| from | Number | 1 |  | yes | None |  |
| to | Number | 0 |  | yes | None |  |
| distance | Number | 30 |  | yes | None |  |
| offset | Vector2 | 0,0 | px | yes | None |  |

## npc

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| animation | Text | native |  | no | Structural | native, idle, talk, busy, manual |
| animate | Boolean | true |  | yes | None |  |
| speed | Number | 1 |  | yes | None |  |
| frame | Integer | 0 |  | yes | None |  |
| name | Text |  |  | no | Structural |  |
| facing | Text | native |  | no | Structural | native, left, right, player |
| voice | Text |  |  | no | Structural |  |
| muted | Boolean | false |  | yes | None |  |
| linePause | Number | -1 | seconds | yes | None |  |
| forceTalk | Boolean | false |  | yes | None |  |
| interrupt | Boolean | false |  | yes | None |  |
| quoteOverride | Boolean | false |  | yes | None |  |
| quote | Text |  |  | yes | None |  |
| offset | Vector2 | 0,0 | px | yes | None |  |
| tint | Color | 1,1,1,1 |  | yes | Material |  |
| opacity | Number | 1 |  | yes | None |  |
| visible | Boolean | true |  | yes | None |  |
| textVisible | Boolean | true |  | yes | None |  |

## playerControl

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| transform | Text |  |  | no | Structural |  |
| hidePlayer | Boolean | false |  | yes | None |  |

## prop

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| index | Integer | 0 |  | no | Structural |  |
| all | Boolean | false |  | yes | None |  |
| layer | Text | native |  | no | Structural | native, background, midground, world, surface, foreground, composite, behindPlayer, abovePlayer, behindProps, aboveProps |
| z | Number | 0 |  | yes | Membership |  |
| type | Text |  |  | no | Structural |  |
| screen | Integer | 1 |  | no | Structural |  |
| position | Vector2 | 0,0 | px | no | Structural |  |
| matchPosition | Boolean | false |  | yes | None |  |
| offset | Vector2 | 0,0 | px | yes | None |  |
| scale | Vector2 | 1,1 | ratio | yes | None |  |
| rotation | Number | 0 |  | yes | None |  |
| flipX | Boolean | false |  | yes | None |  |
| flipY | Boolean | false |  | yes | None |  |
| tint | Color | 1,1,1,1 |  | yes | Material |  |
| opacity | Number | 1 |  | yes | None |  |
| visible | Boolean | true |  | yes | None |  |
| frame | Number | 0 | frame | yes | None |  |
| playing | Boolean | true |  | yes | None |  |
| playback | Text | loop |  | no | Structural | loop, once, pingpong, manual |
| speed | Number | 1 |  | yes | None |  |
| reverse | Boolean | false |  | yes | None |  |
| delay | Number | 0 | seconds | yes | None |  |
| clock | Text | gameplay |  | no | Structural | gameplay, presentation, screen, visible |
| startOn | Text | load |  | no | Structural | load, screenEnter, firstEnter, event |
| onExit | Text | continue |  | no | Structural | continue, freeze, reset |
| flipNative | Boolean | true |  | yes | None |  |
| firstFrame | Integer | 0 |  | no | Structural |  |
| lastFrame | Integer | -1 |  | no | Structural |  |
| repeat | Integer | 0 |  | no | Structural |  |
| holdLastFrame | Boolean | true |  | yes | None |  |
| randomStart | Boolean | false |  | yes | None |  |
| syncGroup | Text |  |  | no | Structural |  |
| markers | Text |  |  | no | Structural |  |
| startFrame | Integer | -1 |  | no | Structural |  |
| pauseOnFrame | Integer | -1 |  | no | Structural |  |
| loopDelay | Number | 0 | seconds | yes | None |  |
| hideBeforeStart | Boolean | false |  | yes | None |  |
| hideOnFinish | Boolean | false |  | yes | None |  |
| onFinish | Text |  |  | no | Structural |  |
| animationPaused | Boolean | false |  | yes | None |  |
| ignoreCamera | Boolean | false |  | yes | None |  |
| ignoreDarkness | Boolean | false |  | yes | None |  |
| ignoreLighting | Boolean | false |  | yes | None |  |
| blend | Text | normal |  | no | Structural | normal, alpha, add, additive, multiply, screen |
| mask | Text |  |  | no | Structural |  |
| clip | Text |  |  | no | Structural |  |
| clipRect | Text |  |  | no | Structural |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## receiver

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| transform | Text |  |  | no | Structural |  |
| material | Text |  |  | no | Structural |  |
| outline | Text |  |  | no | Structural |  |
| mode | Text | shadow |  | no | Structural | shadow, reflection, occlusion |
| underwater | Text |  |  | no | Structural |  |
| depthMap | Text |  |  | no | Structural |  |
| breaker | Number | 0 |  | yes | None |  |
| wavelength | Number | 64 |  | yes | None |  |
| waveSpeed | Number | 32 |  | yes | None |  |
| glint | Number | 0 |  | yes | None |  |
| glintX | Number | 240 |  | yes | None |  |
| foam | Number | 0 |  | yes | None |  |
| refraction | Number | 0 |  | yes | None |  |
| ripple | Number | 0 |  | yes | None |  |
| perspective | Number | 0 |  | yes | None |  |
| depthFade | Number | 0 |  | yes | None |  |
| waveField | Text |  |  | no | Structural |  |
| projection | Vector2 | 0,0.35 | ratio | yes | None |  |
| opacity | Number | 0.5 |  | yes | None |  |
| layer | Text | surface |  | no | Structural | background, midground, world, surface, foreground, ending, composite, hud |
| z | Number | 0 |  | yes | Membership |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## recording

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| source | Text |  |  | no | Structural |  |
| event | Text |  |  | no | Structural |  |
| delay | Number | 0.1 |  | yes | None |  |
| capacity | Integer | 600 |  | no | Structural |  |
| autoStart | Boolean | true |  | yes | None |  |

## result

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| page | Text | RESULTS |  | no | Structural |  |
| role | Text | any |  | no | Structural | any, main, nbp, owl |
| order | Integer | 0 |  | no | Structural |  |
| label | Text |  |  | yes | None |  |
| value | Text |  |  | yes | None |  |
| color | Color | 1,1,1,1 |  | yes | Material |  |
| background | Color | 0,0,0,1 |  | yes | None |  |
| enabled | Boolean | true |  | yes | None |  |

## route

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| position | Vector2 | 0,0 | px | yes | None |  |
| to | Number | 1 |  | yes | None |  |
| enabled | Boolean | true |  | yes | None |  |
| edge | Text |  |  | no | Structural | , left, right, top, bottom |
| from | Number | 0 |  | yes | None |  |
| until | Number | 480 |  | yes | None |  |
| velocity | Text | stop |  | no | Structural | stop, keep |
| relative | Boolean | false |  | yes | None |  |
| mirror | Boolean | false |  | yes | None |  |
| locked | Boolean | false |  | yes | None |  |
| margin | Number | 1 |  | yes | None |  |

## scrollingImage

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 1 |  | no | Structural |  |
| texture | Text |  |  | no | Structural |  |
| visible | Boolean | true |  | yes | None |  |
| scrollSpeed | Number | 1 |  | yes | None |  |
| animationSpeed | Number | 1 |  | yes | None |  |
| paused | Boolean | false |  | yes | None |  |
| scrollPaused | Boolean | false |  | yes | None |  |
| resetScroll | Boolean | false |  | yes | None |  |
| position | Integer | 0 |  | no | Structural |  |
| index | Integer | 0 |  | no | Structural |  |
| all | Boolean | false |  | yes | None |  |
| layer | Text | native |  | no | Structural | native, background, midground, world, surface, foreground, composite, behindPlayer, abovePlayer, behindProps, aboveProps |
| z | Number | 0 |  | yes | Membership |  |
| matchPosition | Boolean | false |  | yes | None |  |
| offset | Vector2 | 0,0 | px | yes | None |  |
| scale | Vector2 | 1,1 | ratio | yes | None |  |
| rotation | Number | 0 |  | yes | None |  |
| flipX | Boolean | false |  | yes | None |  |
| flipY | Boolean | false |  | yes | None |  |
| tint | Color | 1,1,1,1 |  | yes | Material |  |
| opacity | Number | 1 |  | yes | None |  |
| frame | Number | 0 | frame | yes | None |  |
| playing | Boolean | true |  | yes | None |  |
| playback | Text | loop |  | no | Structural | loop, once, pingpong, manual |
| speed | Number | 1 |  | yes | None |  |
| reverse | Boolean | false |  | yes | None |  |
| delay | Number | 0 | seconds | yes | None |  |
| clock | Text | gameplay |  | no | Structural | gameplay, presentation, screen, visible |
| startOn | Text | load |  | no | Structural | load, screenEnter, firstEnter, event |
| onExit | Text | continue |  | no | Structural | continue, freeze, reset |
| flipNative | Boolean | true |  | yes | None |  |
| firstFrame | Integer | 0 |  | no | Structural |  |
| lastFrame | Integer | -1 |  | no | Structural |  |
| repeat | Integer | 0 |  | no | Structural |  |
| holdLastFrame | Boolean | true |  | yes | None |  |
| randomStart | Boolean | false |  | yes | None |  |
| syncGroup | Text |  |  | no | Structural |  |
| markers | Text |  |  | no | Structural |  |
| startFrame | Integer | -1 |  | no | Structural |  |
| pauseOnFrame | Integer | -1 |  | no | Structural |  |
| loopDelay | Number | 0 | seconds | yes | None |  |
| hideBeforeStart | Boolean | false |  | yes | None |  |
| hideOnFinish | Boolean | false |  | yes | None |  |
| onFinish | Text |  |  | no | Structural |  |
| animationPaused | Boolean | false |  | yes | None |  |
| ignoreCamera | Boolean | false |  | yes | None |  |
| ignoreDarkness | Boolean | false |  | yes | None |  |
| ignoreLighting | Boolean | false |  | yes | None |  |
| blend | Text | normal |  | no | Structural | normal, alpha, add, additive, multiply, screen |
| mask | Text |  |  | no | Structural |  |
| clip | Text |  |  | no | Structural |  |
| clipRect | Text |  |  | no | Structural |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## sensor

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| transform | Text |  |  | no | Structural |  |
| shape | Text | box |  | no | Structural | box, disc, polygon, surface, line, light, mask |
| mask | Text |  |  | no | Structural |  |
| light | Text |  |  | no | Structural |  |
| requireFacing | Boolean | false |  | yes | None |  |
| requireVisible | Boolean | false |  | yes | None |  |
| size | Vector2 | 8,8 | px | yes | None |  |
| outline | Text |  |  | no | Structural |  |
| selection | Text |  |  | no | Structural |  |
| actor | Text | player |  | no | Structural |  |
| phase | Text | contact |  | no | Structural | contact, scene |
| hysteresis | Number | 0 |  | yes | None |  |
| dwell | Number | 0 | seconds | yes | None |  |
| minimumSpeed | Number | 0 | px/s | yes | None |  |
| initial | Text | baseline |  | no | Structural | baseline, fire |
| enabled | Boolean | true |  | yes | None |  |

## spatialQuery

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| query | Text |  |  | no | Structural |  |
| first | Text |  |  | no | Structural |  |
| second | Text |  |  | no | Structural |  |

## spawnPool

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| capacity | Integer | 1 |  | no | Structural |  |
| position | Vector2 | 0,0 | px | yes | None |  |
| velocity | Vector2 | 0,0 | px | yes | None |  |
| spread | Vector2 | 0,0 | px | yes | None |  |
| radius | Number | 12 |  | yes | None |  |
| lifetime | Number | 0 |  | yes | None |  |
| offscreen | Boolean | false |  | yes | None |  |
| overflow | Text | reject |  | no | Structural | reject, oldest |

## spawnRequest

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| pool | Text |  |  | no | Structural |  |
| position | Vector2 | 0,0 | px | yes | None |  |
| velocity | Vector2 | 0,0 | px | yes | None |  |
| spread | Vector2 | 0,0 | px | yes | None |  |
| count | Integer | 1 |  | no | Structural |  |
| lifetime | Number | 0 |  | yes | None |  |

## speech

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| owner | Text |  |  | no | Structural |  |
| type | Text |  |  | no | Structural |  |
| tag | Text |  |  | no | Structural |  |
| message | Text |  |  | no | Structural |  |
| next | Text |  |  | no | Structural |  |
| guard | Text |  |  | no | Structural |  |

## sprite

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| tint | Color | 1,1,1,1 |  | yes | Material |  |
| opacity | Number | 1 |  | yes | None |  |
| transform | Text |  |  | no | Structural |  |
| asset | Text |  |  | no | Structural |  |
| material | Text |  |  | no | Structural |  |
| origin | Vector2 | 0,0 | px | yes | None |  |
| frame | Number | 0 | frame | yes | None |  |
| frameTransition | Number | 0 | seconds | yes | None |  |
| transition | Text | none |  | no | Structural | none, slide, crossfade |
| playback | Text | loop |  | no | Structural | manual, loop, once, pingpong |
| clock | Text | gameplay |  | no | Structural | gameplay, presentation, screen, visible |
| startOn | Text | load |  | no | Structural | load, screenEnter, firstEnter, event |
| onExit | Text | continue |  | no | Structural | continue, freeze, reset |
| speed | Number | 1 |  | yes | None |  |
| reverse | Boolean | false |  | yes | None |  |
| delay | Number | 0 | seconds | yes | None |  |
| playing | Boolean | true |  | yes | None |  |
| layer | Text | world |  | no | Structural | background, midground, world, surface, foreground, ending, composite, hud, behindPlayer, abovePlayer, behindProps, aboveProps |
| z | Number | 0 |  | yes | Membership |  |
| visible | Boolean | true |  | yes | None |  |
| firstFrame | Integer | 0 |  | no | Structural |  |
| lastFrame | Integer | -1 |  | no | Structural |  |
| repeat | Integer | 0 |  | no | Structural |  |
| holdLastFrame | Boolean | true |  | yes | None |  |
| randomStart | Boolean | false |  | yes | None |  |
| syncGroup | Text |  |  | no | Structural |  |
| markers | Text |  |  | no | Structural |  |
| startFrame | Integer | -1 |  | no | Structural |  |
| pauseOnFrame | Integer | -1 |  | no | Structural |  |
| loopDelay | Number | 0 | seconds | yes | None |  |
| hideBeforeStart | Boolean | false |  | yes | None |  |
| hideOnFinish | Boolean | false |  | yes | None |  |
| onFinish | Text |  |  | no | Structural |  |
| animationPaused | Boolean | false |  | yes | None |  |
| ignoreCamera | Boolean | false |  | yes | None |  |
| ignoreDarkness | Boolean | false |  | yes | None |  |
| ignoreLighting | Boolean | false |  | yes | None |  |
| blend | Text | normal |  | no | Structural | normal, alpha, add, additive, multiply, screen |
| mask | Text |  |  | no | Structural |  |
| clip | Text |  |  | no | Structural |  |
| clipRect | Text |  |  | no | Structural |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## stamp

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| asset | Text |  |  | no | Structural |  |
| material | Text |  |  | no | Structural |  |
| mask | Text |  |  | no | Structural |  |
| duration | Number | 1 | seconds | yes | None |  |
| capacity | Integer | 8 |  | no | Structural |  |
| clock | Text | gameplay |  | no | Structural | gameplay, presentation |
| layer | Text | world |  | no | Structural | background, midground, world, surface, foreground, ending, composite, hud |
| z | Number | 0 |  | yes | Membership |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## text

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| transform | Text |  |  | no | Structural |  |
| material | Text |  |  | no | Structural |  |
| font | Text | menu |  | no | Structural |  |
| characters | Text | 0123456789+- .:ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz |  | no | Structural |  |
| spacing | Number | 0 |  | yes | None |  |
| value | Text |  |  | yes | None |  |
| visibleCharacters | Number | 65535 | characters | yes | None |  |
| width | Number | 440 |  | yes | None |  |
| align | Text | center |  | no | Structural | left, center, right |
| layer | Text | world |  | no | Structural | background, midground, world, surface, foreground, ending, composite, hud |
| z | Number | 0 |  | yes | Membership |  |
| captureOnly | Boolean | false |  | yes | Membership |  |

## transform

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| position | Vector2 | 0,0 | px | yes | Pose |  |
| scale | Vector2 | 1,1 | ratio | yes | Pose |  |
| rotation | Number | 0 | degrees | yes | Pose |  |
| attachment | Text |  |  | no | Structural |  |
| anchor | Text | center |  | no | Structural | origin, center, left, right, top, bottom, topLeft, topRight, bottomLeft, bottomRight |
| inheritFacing | Boolean | false |  | yes | None |  |
| inheritRotation | Boolean | false |  | yes | None |  |
| inheritScale | Boolean | false |  | yes | None |  |
| orientToMotion | Boolean | false |  | yes | None |  |
| followDelay | Number | 0 | seconds | yes | None |  |
| followSmoothing | Number | 0 | seconds | yes | None |  |
| parent | Text |  |  | no | Structural |  |
| screen | Integer | 1 | screen | yes | Membership |  |
| visible | Boolean | true |  | yes | None |  |
| pixelSnap | Boolean | true |  | yes | None |  |

## trial

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| checkpoint | Text |  |  | no | Structural |  |
| onFailure | Text | restart |  | no | Structural | restart, stop, restore |
| onReload | Text | resume |  | no | Structural | resume, restart, restore, stop |
| saved | Boolean | false |  | yes | None |  |

## view

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| ambient | Color | 1,1,1,1 |  | yes | Material |  |
| tint | Color | 1,1,1,1 |  | yes | Material |  |
| tintAmount | Number | 0 |  | yes | None |  |
| exposure | Number | 1 |  | yes | None |  |
| bloom | Number | 0 |  | yes | None |  |
| threshold | Number | 0.72 |  | yes | None |  |
| blendDuration | Number | 0 |  | yes | None |  |
| visualSpeed | Number | 1 |  | yes | None |  |
| zoom | Number | 1 |  | yes | None |  |
| focus | Vector2 | 240,180 | px | yes | None |  |
| shake | Number | 0 |  | yes | None |  |
| shakeRate | Number | 18 |  | yes | None |  |
| letterbox | Number | 0 |  | yes | None |  |
| fade | Number | 0 |  | yes | None |  |
| flash | Number | 0 |  | yes | None |  |
| flashColor | Color | 1,1,1,1 |  | yes | Material |  |
| iris | Number | 1 |  | yes | None |  |
| distortion | Number | 0 |  | yes | None |  |
| freeze | Boolean | false |  | yes | None |  |
| mirror | Text | none |  | no | Structural | none, horizontal, vertical, both |
| timer | Text | inherit |  | no | Structural | inherit, show, hide |
| intro | Text |  |  | no | Structural |  |
| animateWhilePaused | Boolean | false |  | yes | None |  |

## watch

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| eventType | Text |  |  | no | Structural |  |
| source | Text |  |  | no | Structural |  |
| duration | Number | 0 |  | yes | None |  |
| value | Number | 0 |  | yes | None |  |
| direction | Text | both |  | no | Structural | both, up, down |
| clock | Text | Gameplay |  | no | Structural | Gameplay, Presentation |

## weather

| Property | Type | Default | Units | Bindable | Impact | Choices |
|---|---|---|---|---|---|---|
| screen | Integer | 0 |  | no | Structural |  |
| visible | Boolean | true |  | yes | None |  |
| opacity | Number | 1 |  | yes | None |  |
| overrideWind | Boolean | false |  | yes | None |  |
| wind | Number | 0 |  | yes | None |  |
| physics | Boolean | false |  | yes | None |  |

## Graph operations

`constant` `input` `pass` `add` `subtract` `multiply` `divide` `vector` `x` `y` `length` `normalize` `dot` `angle` `sin` `cos` `abs` `floor` `round` `minimum` `maximum` `clamp` `remap` `wrap` `curve` `select` `less` `greater` `equal` `and` `or` `not` `smooth` `spring` `integrate` `delay` `number` `integer` `format` `template` `power` `hysteresis` `available` `quality` `lerp` `sign` `distance` `direction` `anglebetween` `lookat` `smoothstep` `inverselerp` `pulse` `noise` `flicker` `countdown` `random` `edge` `fallingedge` `sequence` `coerce` `display` `flexequal`

## Recipes

Recipes expand to ordinary components, graph nodes and bindings. They have no dedicated runtime objects.

### atlas-display

- `asset` (Text): required
- `source` (Text): default `charge.heldFrames`
- `position` (Vector2): default `240,180`
- `origin` (Vector2): default `0,0`
- `screen` (Number): default `1`
- `minimum` (Number): default `1`
- `maximum` (Number): default `35`
- `frames` (Number): default `35`
- `rounding` (Text): default `floor`

### atlas-digit

- `asset` (Text): required
- `source` (Text): required
- `position` (Vector2): default `240,180`
- `screen` (Number): default `1`
- `digit` (Number): default `0`
- `roll` (Number): default `0.24`

### follow-offset

- `clock` (Text): default `Gameplay`
- `target` (Text): default `player.center`
- `origin` (Vector2): default `240,180`
- `extent` (Vector2): default `3,2`
- `response` (Number): default `7`
- `nearRadius` (Number): default `24`
- `screen` (Number): default `1`

### planet

- `clock` (Text): default `Gameplay`
- `surface` (Text): default ``
- `overlay` (Text): default ``
- `position` (Vector2): default `240,180`
- `size` (Vector2): default `240,240`
- `screen` (Number): default `1`
- `rate` (Number): default `0.008333333333333333`
- `overlayRate` (Number): default `0.0070921985815602835`
- `sampling` (Text): default `point`
- `tilt` (Vector2): default `0,0`

### precipitation

- `clock` (Text): default `gameplay`
- `asset` (Text): default ``
- `screen` (Integer): default `1`
- `position` (Vector2): default `240,-16`
- `area` (Vector2): default `600,0`
- `velocity` (Vector2): default `-12,180`
- `spread` (Vector2): default `16,40`
- `rate` (Number): default `80`
- `lifetime` (Number): default `3`
- `seed` (Integer): default `1`
- `size` (Number): default `1`

### surface-reflection

- `screen` (Integer): default `1`
- `position` (Vector2): default `0,280`
- `outline` (Text): default `0,0;480,0;480,80;0,80`
- `selection` (Text): default `actor:player`
- `projection` (Vector2): default `0,0.6`
- `opacity` (Number): default `0.4`
- `tint` (Color): default `#80B8D8`

### wind-panel

- `clock` (Text): default `Gameplay`
- `asset` (Text): default ``
- `position` (Vector2): default `240,180`
- `size` (Vector2): default `64,96`
- `screen` (Integer): default `1`
- `amplitude` (Vector2): default `4,0`
- `rate` (Number): default `0.3`
- `layer` (Text): default `world`

