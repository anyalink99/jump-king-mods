# Subframe Charge validation

Run from the repository root with Jump King installed:

```powershell
.\scripts\check-mods.ps1 -Mod subframe-charge
.\scripts\check-mods.ps1 -Mod subframe-charge -Integration
```

Quick covers charge quantization, input evidence, settings, diagnostics and
disabled-mode behavior. Integration adds native startup, buffered jumps,
physics, measurement display, graphics and installed maps. It samples all
seven reported input scenarios in both directions. Use Full for every
device, surface, correction and refresh combination. The detailed
[testing guide](testing.md) describes each group and optional dependencies.

## Compatibility checks

Select related mods together to pass freshly built implementations to the
combined fixtures:

```powershell
.\scripts\check-mods.ps1 -Mod subframe-charge,smooth-camera -Integration
.\scripts\check-mods.ps1 -Mod subframe-charge,more-items,morph-ball -Integration
```

These cover presentation-clock handoff, charge ownership and restoration across
movement modes. Missing optional Workshop fixtures are reported as skips.
A passing build isn't evidence that a skipped integration ran.

## In-game checks

Test short taps, buffered holds, maximum charge, water, ice, snow and slopes.
Repeat after focus loss, pause, restart, map changes and controller reconnects.
Check quarter-step charge, measurement-only mode and fully disabled operation,
as well as transitions to other movement controllers.

Unsupported measurements keep the native jump. To investigate one, collect
`SubframeCharge.log` and its rotated files following the
[diagnostics guide](diagnostic-build.md). Keep the build ID, settings,
controller transport and approximate incident time with the report.

Automated fixtures don't measure physical input latency or establish
compatibility with every Workshop mod. GPU captures and local timing samples
remain under `build/subframe-charge/_INTERNAL/`; they aren't full-game FPS
measurements. Release history is in [CHANGELOG.md](../CHANGELOG.md).
