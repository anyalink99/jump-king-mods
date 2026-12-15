# Mod checks

Run from the repository root on Windows with Jump King installed. Use
`-GameDir` for a non-default Steam library.

| Task | Command |
| --- | --- |
| Compile and package | `.\scripts\check-mods.ps1 -Mod powers -Mode Build` |
| Run focused tests (Quick) | `.\scripts\check-mods.ps1 -Mod powers` |
| Run native and graphics checks | `.\scripts\check-mods.ps1 -Mod powers -Integration` |
| Check a release candidate | `.\scripts\check-mods.ps1 -Mod powers -Release` |
| Check SDK examples and historical providers | `.\scripts\check-mods.ps1 -Mod jk-runtime -Full` |
| Check local guide links | `python scripts/check-mod-docs.py` |

Some integration fixtures need a graphics device or installed Workshop content.

Dependencies are built before their consumers. Select interacting mods together
to exercise their composition with fresh outputs. `hammer-king` selects its
current owner, More Items.

Use `-List` to inspect a plan without executing it, `-ExcludeMod` to omit a
mod, or `-ChangedSince <ref>` to select affected mods from a Git comparison.
Content-based caching skips unchanged Build or Quick stages; `-NoCache` forces them to run.
Integration and Full stages always execute.

Use `-Tooling` after changing the planner, caches, documentation checker or
release-candidate tools. It runs their regression suites without building mods.
Full also runs these tests and validates the selected guides.

```powershell
.\scripts\tests\check-mods.Tests.ps1
.\scripts\tests\mod-build-cache.Tests.ps1
.\mods\mega-mapping-expansion\check-docs.ps1
```

Build MME before checking its handbook. Quick builds the package and scene compiler.
Release refreshes the portable kit and loads its minimal scene. Use `-Full`
or `mods/mega-mapping-expansion/build.ps1 -Handbook` to validate all examples in the kit.
Compilation and package validation don't replace testing the mod in the game.

## Reproducible stages and release candidates

PowerShell 7 runs independent Build and Quick stages in up to four workers. Use `-Jobs 1` for a serial run. Windows PowerShell, Release, Integration and Full run serially. The planner waits for Runtime and selected peer binaries before starting consumers.

For MME, add `-Focus Audio`, `-Focus Lighting` or `-Focus Physics` to Quick. `-ChangedSince` also adds matching probes for changed MME source and test file names. These probes extend the scene smoke test. Use `-Integration` to render on the GPU.

`scripts/components.json` declares component ownership, dependencies and check
scripts. Each check has its own stable stage identity. Build and Quick receipts include
arguments, tools, source inputs and output hashes; a failed or skipped check
can't seed a passing receipt. Integration and Full execute their checks again.

Use `-NoCache` to rerun stages. The build can still restore verified binaries,
XML files, symbols, shaders, package wrappers and archives. To rebuild those
too, set `JK_COMPILER_REBUILD=1` for that invocation. Direct builds use the
same compiler cache. Reported time includes scheduled history maintenance.

For a release, select only the packages being released and use `-Release`.
Release runs the selected package checks and rejects skipped stages. It records
installed provider hashes for candidate verification. Use `-Integration` for
graphics, compatibility with installed mods and longer native simulations.
Combine `-Release -Integration` to require those fixtures for a candidate.
Dependencies get Quick checks unless you explicitly select them. A Runtime
dependency supplies its DLL and packaging tool without replacing the SDK.

The result is `build/_work/check-receipts/latest.json`, including
provider hashes and each stage's status. Prepare a fixed candidate immediately:

```powershell
./scripts/check-mods.ps1 -Mod mega-mapping-expansion -Release
. ./scripts/release-candidate.ps1
$candidate = New-ModCandidate -RepoRoot $PWD.Path -CheckReceipt build/_work/check-receipts/latest.json -Components mega-mapping-expansion
./mods/jk-runtime/install-release.ps1 -OnlyRequested -Include mega-mapping-expansion -Candidate $candidate
```

Candidate creation rejects stale inputs, changed packages, missing stages and
weaker stage tiers or arguments. Dependencies support installation; only explicitly
selected release components can be uploaded. To also release Runtime, include
`jk-runtime` in both commands. Installation verifies candidate hashes, freezes the
operation bytes and preserves rollback copies and user settings. A candidate
isn't authorization to upload it. Workshop publication requires an explicit
request and the private workspace's maintained release helper.
