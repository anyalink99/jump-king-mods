# More Items

More Items adds a persistent inventory, Rewinder, Jetpack, Hammer and a few new
Bargainburg offers. Items carry between worlds, while placed pickups return when
you restart a run. Version **2.8.0** requires
[JK Runtime 3.1.0+](../jk-runtime/README.md).
The shared visual bridge also needs one loaded Harmony 2 engine, such as the
copy supplied by Subframe Charge or Mega Mapping Expansion.

[Technical guides](docs/index.md) · [Map setup](docs/map-authoring.md) ·
[Item API](docs/api.md)

## Install and open

Close Jump King and put the release `MoreItems.dll` in `Content/JKMods/`, with
Runtime installed separately. Keep one active copy, including Workshop copies.
Remove the obsolete standalone `Jetpack.dll` and `HammerKing.dll`; the coordinated
installer retains backups when doing this migration.

Open **Mods > More Items** for module switches and **Binds**. Buy equipment from
the merchant or place pickups in a map; installing the mod doesn't grant it.
The Debug actions below can grant items for testing.

## Items and controls

- **Rewinder** returns the King to the takeoff point of the current or most
  recently completed jump. The default Controls+ binding is `R`.
- **Jetpack** is permanent equipment. Buy it for 12 Ghost Fragments, then use
  Inventory's `Equip` action or its equipment hotkey. After takeoff, release Jump and
  press and hold it again while airborne to apply thrust.
- **Hammer** is permanent equipment costing **3 Silver Coins** at the
  Bargainburg merchant. Equip it in Inventory or with its hotkey and move the mouse to climb.
  Unequip it to restore normal walking and jumping. Its compact sprite, contact
  physics, native landing effects and wood/stone/snow sounds come from Hammer King.

Open **More Items → Binds** in the main or pause menu to assign equipment keys.
Rewinder, Jetpack and Hammer appear together in a Controls+-style list with
Mode, Primary and Secondary columns. The same actions appear in **Controls+**.
The shared binding editor supports single buttons, two-button chords,
Clear and Default. Equipment bindings start unassigned. Press once to equip
and again to unequip; ownership, module state and map restrictions still apply.
Successful equipment changes play the native equipment sound, through both
hotkeys and Inventory. Rejected requests and unchanged states stay silent.

Every registered gameplay equipment item gets this binding automatically,
including items from other providers. Decorative equipment stays in Inventory
without an equipment hotkey. Rewinder keeps its existing `R` default.

Owned stacks are shared across worlds. Restarting a run respawns that world's
placed pickups without clearing the inventory. Debug actions include
`Add Jetpack`, `Add Hammer` and `Add 10 Rewinders`. Granting a Hammer does not
automatically equip it, and repeated grants do not duplicate it.

## Settings

`Enable Rewinders`, `Enable Jetpack` and `Enable Hammer` control the modules.
`Items Settings` opens a card for each enabled module: Rewinder's path display,
or Jetpack's visibility, fire trail and volume. Jetpack settings can be edited
while it is unequipped; ownership and equipment state are managed in Inventory.

**ModsDebugActions → Hammer: 100%** changes hammer force with Left/Right or
the arrow buttons, in 5% steps from 50% to 125%. Confirm resets it to 100%.
**100% matches the former Hammer King 120%**; the upper endpoint
125% retains the former 150% maximum. Changing force does not reset the planted
hammer. Force and equipment choice are saved in `MoreItems.Settings.xml`;
`HammerSensitivity` defaults to 1 and can be edited with the game closed.

## Integration

Map authors can add `AllowHammer` to `Tags` in `level_settings.xml`, alongside
`AllowJetpack` and `AllowRewinder`. These tags authorize each item's contribution
to native run eligibility; they do not restrict ownership, purchase or use.
Without `AllowHammer`, equipping Hammer marks the run as modified because it
immediately replaces movement. With the tag, Hammer adds no modified-run mark.
Unequipping never clears existing run history or another mod's markers.
The permission is read again when equipment is installed in the next world.

Runtime prefetches the inventory before player handoff. Pickup resets and saves
occur at activation, so cancelling an intro does not change a saved attempt.
Menu and API writes invalidate older reads.

Jetpack fire uses Runtime's shared particle pool, prepared multi-screen collision
index and ordered sprite submission. Its thrust physics and fire appearance are unchanged. Fire now uses filled visual
surfaces and swept contacts to bounce along slope normals.

Jetpack publishes the runtime's `player.thrust:1:0` capability and cooperates
with form and movement controllers. Rewinder restores registered
Casual/Ball/Jetpack movement state, but not world state, inventory or the clock.

The former standalone Jetpack and Hammer King mods are replaced by More Items.
Do not install `Jetpack.dll` or `HammerKing.dll` alongside `MoreItems.dll`; the
installer backs up and removes those obsolete DLLs. Old standalone settings are
retained but no longer read. No item is granted or equipped by the migration.
See [Hammer physics and checks](docs/hammer.md).

## Build

Packages built from this source require the [current Runtime SDK](../jk-runtime/README.md#install).
From the repository root:

```powershell
.\mods\more-items\build.ps1
```

The script builds and verifies JK Runtime first, then writes
`build/more-items/UPLOAD_TO_WORKSHOP/MoreItems.dll`. Install it with
`JKRuntime.dll` (Workshop item 3793086563).

`scripts/check-mods.ps1 -Mod more-items -Integration` additionally checks Hammer
audio, sprite layering and real inventory equip/unequip, module and level
lifecycle. `mods/jk-runtime/verify-ui-graphics.ps1` verifies the native Debug
Actions arrows/value and merchant presentation. The `hammer-king` check alias
also selects More Items; it no longer builds a separate DLL.

## Map-controlled activation

Add the relevant exact tag to `Tags` in `level_settings.xml`:

- `JKRuntime.MapControlled:more-items.jetpack`
- `JKRuntime.MapControlled:more-items.hammer`
- `JKRuntime.MapControlled:more-items.rewinder`

| Mechanic | ID | On RGB | Off RGB | Local RGB |
| --- | --- | --- | --- | --- |
| Jetpack | `more-items.jetpack` | `(173,95,211)` | `(173,96,211)` | `(173,97,211)` |
| Hammer | `more-items.hammer` | `(173,98,211)` | `(173,99,211)` | `(173,100,211)` |
| Rewinder | `more-items.rewinder` | `(173,101,211)` | `(173,102,211)` | `(173,103,211)` |

Colours are opaque nonblocking screen metadata. On enables the screen; Off denies
activation; Local permits only local triggers or XML zones. On a tagged map,
unmarked screens are off and manual enabling is locked. Entry disables a map-only global
preference; prior use or explicit enabling outside tagged maps protects it.

**Screen markers and XML Screens declarations are alternatives for the same
On/Off/Local rule: use either one, without duplicating it in the other.** XML also
supports ranges, zones and supported parameters. If both are used for the same
screen/mechanic, they must agree; XML does not override a marker. The map tag
remains separate and is not added automatically by either method.

Optional screen/zone declarations live in `mechanics.xml` (and placed pickups in
`items.xml`), placed in the map root, any non-vanilla subfolder such as `mods/`,
legacy `jk-runtime/mechanics.xml` / `props/more-items/items.xml`, or a `<MapConfig version="1">`
container. Screens start at 1; coordinates use 480 x 360 screen-local pixels.
Pixel and XML declarations must agree.

[Map authoring: tags, exact colours, complete XML and More Items rules](docs/map-authoring.md)
contains the full instructions within this mod.
