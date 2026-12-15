# Build MME and check the handbook

[Handbook](../README.md) / [Reference](README.md)

These commands are for maintainers working in the source workspace. Map authors can [edit XML and load the map](../getting-started/worldsmith.md) without building MME or running a separate compiler.

## Build and validate

Choose one command from the repository root. Start with Quick if you don't have a scene compiler yet.

| Task | Command |
| --- | --- |
| Compile the package and scene compiler | `.\scripts\check-mods.ps1 -Mod mega-mapping-expansion -Mode Build` |
| Test authoring, load a sample and tick the scene | `.\scripts\check-mods.ps1 -Mod mega-mapping-expansion` |
| Check the source handbook with the current compiler | `.\mods\mega-mapping-expansion\check-docs.ps1` |
| Build and check the staged authoring kit | `.\mods\mega-mapping-expansion\build.ps1 -Handbook` |
| Check a previously exported kit | `.\mods\mega-mapping-expansion\check-docs.ps1 -DocumentationRoot build/mega-mapping-expansion/AUTHORING_KIT/minimal` |
| Prepare a release | `.\scripts\check-mods.ps1 -Mod mega-mapping-expansion -Release` |

Build and Quick leave the last portable kit untouched. A direct build or release reuses the field registry and XSD when the compiler, dependencies and generated files still match. It checks them against the repository and loads the minimal map in the staged kit. Only `-Handbook` or the planner's `-Full` also checks every handbook example during a build.

The handbook checker passes all complete scenes to one `SceneCacheCompiler --validate-list` process. Each example has its own directory and compiler state. If one fails, the error names its directory. The UTF-8 list contains one level directory per line.

Complete Markdown scenes use an `xml` fence followed by the map-relative output filename. A multi-file example is wrapped in `mme-example:start`/`mme-example:end` HTML comments. Native snippets use `xml-fragment`; Runtime policies use `xml-policy`. These distinctions tell the checker which files belong together and which snippets need a native surrounding map.

Quick accepts `-Focus Audio`, `-Focus Lighting` or `-Focus Physics` for extra
checks. Release tests native discovery of the packaged DLL. Use `-Integration`
for both API load orders, the graphics fixture, physics and installed providers.
`-Full` also audits Runtime and the handbook. Use the separate
`scripts/check-mods.ps1 -Tooling` command after changing the shared check tools.

`verify-authoring.ps1` writes reports/proof images under `build/_work/`. With `-ExportImages`, it deliberately refreshes the checked-in lesson proof PNGs after rendering and assertions pass. Inspect them at 480 by 360 before committing. Images are renderer proofs on a blank canvas, not gameplay screenshots.

## Other focused checks

```powershell
.\mods\mega-mapping-expansion\verify-construction-graphics.ps1
.\mods\mega-mapping-expansion\verify-scene-api.ps1
.\mods\mega-mapping-expansion\verify-ending-compatibility.ps1
```

Graphics tests exercise GPU paths. API checks verify consumer/package discovery. Ending compatibility uses the installed provider and reports its actual test result; it doesn't certify choreography. Use the selected-mod Integration tier when changing native integration or release packages. Build outputs stay under `build/mega-mapping-expansion`; ad hoc investigations belong under `build/_work/`.

For foreign Harmony integrations, identify callbacks by their native targets and
patch metadata, not private callback names. Combine class and method attributes
when discovery precedes `PatchAll`; registered patches also cover dynamic targets.
Only guard the overlapping behavior for the current map, and release those guards
on exit. Missing optional overlaps aren't missing dependencies. If a changed
contract cannot be adapted safely, report the provider, callback and affected
feature rather than accepting it without validation. Test against the installed
provider as well as renamed callbacks and unrelated targets.

## Update documentation with behavior

Update the [task guide](../getting-started/examples.md), [feature checklist](features.md), [field explanations](components.md) and relevant XML/graph/event reference. Keep exact numeric defaults in the generated catalog. Avoid a repeated release number on every page: the setup page owns general requirements; feature-specific requirements belong with that feature.

Don't claim a route is playable or a native sequence is tested from compiler validation alone. Keep source, build, renderer and final in-game checks distinct when reporting evidence.
