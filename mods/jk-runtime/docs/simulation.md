# Simulation utilities

`JKRuntime.Simulation` provides the native ballistic adapter, wind parity helper
and conformance comparison harness used by Warp and test suites. Assembly
identity remains 1.0.0.0.

Runtime 3.0 retired the unused generic `SimulationRegistry` / `SimulationSession`
abstraction. Keep explicit, audited adapters like `NativeFlightSimulation` and
compare them directly with `SimulationConformance`.

## Native wind utility

`NativeWind.Velocity` is a pure port of the installed game's clock conversion and
wind waveform, including float operations, TimeSpan rounding, intensity and fixed
direction. It does not apply wind to a body or model the separate wind-activation
latch, Snow, NoWind regions or camera entry rules. Current-attempt stats returned
by native AchievementManager have no legacy-time offset; pass zero for that path.

The focused tests compare its output exactly with `WindManager.CurrentVelocityRaw`
in a headless installed-game fixture over 17,184 combinations.

## Native ballistic adapter

`NativeFlightSimulation` owns the native-body shadow implementation.
`CreateShadow` constructs separate native behaviors and redirects collision reads
to an `INativeFlightWorld`. It strips audio, particles and native side-transfer
side effects; the world contract must reject unsupported flight conditions.
`AdvanceShadow` accepts only an adapter-created shadow and the audited 1/60 step.
`TryPredict` retains the 7200-tick ceiling and explicit refusal reason. `Commit`
is an intentional live mutation, called only after a caller accepts a forecast.

Native flight forecasts stop at exits owned by an `ISideLinkRouter`, before
asking it to choose a destination. MME's dynamic transitions use that contract
and require a separate reviewed branch adapter before prediction can cross them.

With optional `INativeFlightWind`, supply the captured clock's force for the
requested relative tick and current screen. The adapter preserves the body's
wind latch and native Snow/NoWind gating. `AdvanceShadowFromX` resumes a new
branch captured at BeforeXMovement without replaying wind, velocity cache or
water-state cache.

`INativeFlightTeleports.HandleTeleport(BehaviourContext)` runs at the native
teleport stage after X movement and capping. Implementers must change only the
isolated body/context and their own screen index, preserving native tick order.
Query `RuntimeApi.Supports("native-flight-teleports-v1")` for the capability.

## Conformance comparison

`SimulationConformance.Compare` takes matching initial state readers, the same
`SimulationInput` sequence and explicit reference/candidate step functions. It
stops on the first differing tick and reports differing fields, input and
evidence label. The harness itself never captures or advances the live game.
`ReadBody` supplies native pose/support fields; `CompareFields` also works
inside an existing test loop.
