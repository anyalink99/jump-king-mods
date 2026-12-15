$ErrorActionPreference = 'Stop'
$taskCheck = Join-Path $PSScriptRoot '..\check-mods.ps1'
function Assert-Plan([bool]$Condition,[string]$Message) { if (-not $Condition) { throw $Message } }

# use the read-only plan so we don't build mods or touch installed files
$fast = @(& $taskCheck -Mod powers -List)
Assert-Plan (@($fast | Where-Object { $_.Mod -notin @('jk-runtime','no-walk-off','powers') }).Count -eq 0) 'Targeted checks included unrelated mods'
Assert-Plan ($fast[0].Mod -eq 'jk-runtime') 'Runtime dependency must precede its consumer'
$mega = @($fast | Where-Object Mod -eq 'powers')
Assert-Plan ($mega.Count -eq 1 -and $mega[0].Arguments.Tier -eq 'Fast') 'Targeted fast tier was not forwarded'
$dedup = @(& $taskCheck -Mod @('powers','powers','JK-RUNTIME') -List)
Assert-Plan (@($dedup | Where-Object Mod -eq 'powers').Count -eq 1) 'Duplicate requests would rebuild the same mod'
Assert-Plan (@($dedup | Group-Object Script | Where-Object Count -gt 1).Count -eq 0) 'Dependencies were scheduled more than once'
$allFast = @(& $taskCheck -List)
Assert-Plan (@($allFast | Where-Object Profile -ne 'Quick').Count -eq 0) 'Daily checks should default to Quick'
$build = @(& $taskCheck -Mode Build -Mod more-items -List)
Assert-Plan ($build[-1].Arguments.SkipTests -and $build[0].Profile -eq 'Build') 'Build should bypass the example and dependency test suites'
$release = @(& $taskCheck -Mode Release -Mod mega-mapping-expansion -List)
Assert-Plan ($release[0].Profile -eq 'Quick' -and $release[-1].Profile -eq 'Release' -and $release[-1].Arguments.PackageOnly -and $release.Count -eq 3) 'Release needs verified dependencies and package discovery'
$taskExportFixture = Join-Path (Split-Path (Split-Path $PSScriptRoot)) ('build/_work/check-mods-export/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $taskExportFixture 'scripts') -Force | Out-Null
Copy-Item -LiteralPath $taskCheck,(Join-Path $PSScriptRoot '../mod-build-cache.ps1'),(Join-Path $PSScriptRoot '../components.json') -Destination (Join-Path $taskExportFixture 'scripts')
$taskExportCheck = Join-Path $taskExportFixture 'scripts/check-mods.ps1'
try {
$taskExportPlan = @(& $taskExportCheck -List)
Assert-Plan (@($taskExportPlan | Where-Object Mod -eq 'total-eclipse').Count -eq 0) 'Public default checks must not require a private map module'
$taskMissingMapRejected = $false
try { & $taskExportCheck -Mod total-eclipse -List | Out-Null } catch { $taskMissingMapRejected = $true }
Assert-Plan $taskMissingMapRejected 'An explicit missing map module must fail before any build'
} finally {
    $fixtureRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../build/_work/check-mods-export')) + [IO.Path]::DirectorySeparatorChar
    if (-not ([IO.Path]::GetFullPath($taskExportFixture)).StartsWith($fixtureRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe fixture path' }
    Remove-Item -LiteralPath $taskExportFixture -Recurse -Force
}
$multiplayerLab = @(& $taskCheck -Mod multiplayer-expansion -List)
if (Test-Path -LiteralPath (Join-Path $PSScriptRoot '../../mods/metroidvania/build.ps1')) {
    $metroidvaniaPlan = @(& $taskCheck -Mod metroidvania -Integration -List)
    Assert-Plan (@($metroidvaniaPlan | Where-Object Mod -notin @('jk-runtime','metroidvania')).Count -eq 0) 'Metroidvania must not require More Items or Multiplayer'
    Assert-Plan (@($metroidvaniaPlan | Where-Object { $_.Mod -eq 'metroidvania' -and $_.Arguments.Graphics }).Count -eq 1) 'Metroidvania Integration must render the character UI'
}
Assert-Plan (($multiplayerLab.Mod -join ',') -eq 'jk-runtime,multiplayer-expansion') 'Multiplayer needs the current Runtime SDK before its world implementation'
Assert-Plan (@($allFast | Where-Object Mod -eq 'multiplayer-expansion').Count -eq 0) 'Default builds must not require a third-party Multiplayer installation'
$stereo = @(& $taskCheck -Mod stereo-madness -List)
$editor = @(& $taskCheck -Mod worldsmith-extension -List)
Assert-Plan (($editor.Mod -join ',') -eq 'jk-runtime,mega-mapping-expansion,worldsmith-extension') 'Worldsmith needs its portable Mapping compiler dependency first'
Assert-Plan (@($allFast | Where-Object Mod -eq 'worldsmith-extension').Count -eq 0) 'Editor-specific prerequisites must be explicitly selected'
Assert-Plan (($stereo.Mod -join ',') -eq 'jk-runtime,mega-mapping-expansion,stereo-madness') 'Stereo needs Runtime and Mapping built before its controller'
Assert-Plan (@($allFast | Where-Object Mod -eq 'package-integration').Count -eq 0) 'Global package checks leaked into the default tier'
$integration = @(& $taskCheck -Integration -List)
Assert-Plan (@($integration | Where-Object Mod -eq 'package-integration').Count -gt 0) 'Integration must include package and installer verification'
$focusedIntegration = @(& $taskCheck -Mod powers -Integration -List)
$mappingPlan = @(& $taskCheck -Mod mega-mapping-expansion -Integration -List)
$mappingRelease = @(& $taskCheck -Mod mega-mapping-expansion -Release -List)
foreach ($plan in @($mappingPlan,$mappingRelease)) {
    $dependency = @($plan | Where-Object Mod -eq 'jk-runtime')
    Assert-Plan ($dependency.Count -eq 1 -and $dependency[0].Stage -eq 'jk-runtime/verify-api' -and $dependency[0].Tier -eq 'Fast') 'A consumer must build Runtime without its unrelated compatibility matrix'
    Assert-Plan (@($plan | Where-Object { $_.Mod -eq 'mega-mapping-expansion' -and $_.Tier -eq 'Fast' }).Count -eq 0) 'The requested consumer lost its release checks'
}
$runtimeRelease = @(& $taskCheck -Mod jk-runtime -Release -List)
$strict = @(& $taskCheck -Mod mega-mapping-expansion -Release -Integration -List)
Assert-Plan ($strict.Count -eq $mappingPlan.Count -and !($strict | Where-Object Stage -eq 'mega-mapping-expansion/verify-ending-compatibility').Arguments.Optional) 'Explicit integration releases must still require providers'
$runtimeAudit = @(& $taskCheck -Mod jk-runtime -Integration -List)
Assert-Plan (($runtimeAudit | Where-Object Stage -eq 'jk-runtime/verify-harmony').Arguments.Focused -eq $true) 'Integration should exercise the installed patch engine'
Assert-Plan ($runtimeRelease.Count -eq 1 -and $runtimeRelease[0].Stage -eq 'jk-runtime/verify-api' -and !$runtimeRelease[0].Dependency) 'Runtime release must build the SDK and run the release probes'
Assert-Plan ($mappingRelease[0].Dependency -and $mappingRelease[-1].Arguments.PackageOnly) 'Consumer release should use the dependency path and real package'
$audio = @(& $taskCheck -Mod mega-mapping-expansion -Focus Audio -List)
Assert-Plan ($audio[-1].Arguments.Focus -eq 'Audio') 'Quick focus must reach the MME test host'
Assert-Plan (@($runtimeRelease | Where-Object Stage -eq 'jk-runtime/verify-text-compat').Count -eq 0) 'Historical text-provider fixtures belong to Full'
$dependencyRelease = @(& $taskCheck -Mod @('jk-runtime','mega-mapping-expansion') -Release -List)
Assert-Plan (@($dependencyRelease | Where-Object { $_.Mod -eq 'jk-runtime' -and $_.Tier -ne 'Release' }).Count -eq 0) 'Explicitly releasing a dependency must promote it to Release'
$mappingFull = @(& $taskCheck -Mod mega-mapping-expansion -Full -List)
Assert-Plan (!($mappingFull | Where-Object Stage -eq 'jk-runtime/verify-harmony').Arguments.Focused) 'Full must exercise every Harmony version'
Assert-Plan (@($mappingFull | Where-Object Stage -eq 'jk-runtime/verify-text-compat').Count -eq 1) 'Full must retain the original text compatibility test'
Assert-Plan (@($mappingFull | Where-Object Tier -ne 'Full').Count -eq 0) 'Full must audit dependencies too'
$endingCompatibility = @($mappingPlan | Where-Object { $_.Script -like '*verify-ending-compatibility.ps1' })
Assert-Plan ($endingCompatibility.Count -eq 1 -and $endingCompatibility[0].Arguments.Optional) 'Mapping integration must check the installed ending provider without requiring its subscription'
Assert-Plan (@($allFast | Where-Object { $_.Script -like '*verify-ending-compatibility.ps1' }).Count -eq 0) 'Installed foreign-provider checks belong to integration'
foreach ($id in @('more-items','smooth-camera','god')) {
    $plan = @(& $taskCheck -Mod $id -Integration -List)
    Assert-Plan (($plan.Mod -join ',') -eq "jk-runtime,$id" -and $plan[-1].Arguments.Graphics) "Unexpected graphics plan for $id"
}
foreach ($stage in $mappingPlan) {
    Assert-Plan (Test-Path -LiteralPath (Join-Path (Join-Path $PSScriptRoot '../..') $stage.Script) -PathType Leaf) 'Integration stages must remain separate callable script paths'
}
Assert-Plan (@($focusedIntegration | Where-Object Mod -eq 'package-integration').Count -eq 0) 'Focused checks must not consume stale unrelated packages'
Assert-Plan (($focusedIntegration | Where-Object Mod -eq 'powers').Arguments.Tier -eq 'Integration') 'Integration tier was not forwarded'
$full = @(& $taskCheck -Full -List)
Assert-Plan ($full.Mod -contains 'package-integration' -and $full.Stage -contains 'jk-runtime/verify-text-compat') 'Full must include global package and compatibility checks'
foreach ($invalid in @(@{ Mod='missing-mod' },@{ Mode='Build'; Release=$true },@{ Integration=$true; Full=$true },
    @{ Mod='more-items'; ExcludeMod='jk-runtime' }, @{ Mod='powers'; Full=$true; ExcludeMod='no-walk-off' },
    @{ Mod='stereo-madness'; ExcludeMod='mega-mapping-expansion' }, @{ Mod='powers'; Tooling=$true })) {
    $rejected=$false
    try { & $taskCheck @invalid -List | Out-Null } catch { $rejected=$true }
    Assert-Plan $rejected 'Invalid selection should fail before running anything'
}
$checkAll = Join-Path $PSScriptRoot '..\check-all.ps1'
if (Test-Path -LiteralPath $checkAll) {
$forwarded = [Collections.Generic.List[object]]::new()
$previousExitCode = $global:LASTEXITCODE
$hostResult = @{ ExitCode = 0 }
function Get-Process { [pscustomobject]@{ Path='Invoke-CheckStub' } }
function Invoke-CheckStub { $forwarded.Add(@($args)); $global:LASTEXITCODE=$hostResult.ExitCode }
try {
    foreach ($mode in @(@{ SkipTooling=$true },@{ Integration=$true; SkipTooling=$true },@{ Full=$true; SkipTooling=$true })) {
        $forwarded.Clear()
        & $checkAll @mode *> $null
        $expectedCount = if ($mode.Full) { 3 } else { 2 }
        Assert-Plan ($forwarded.Count -eq $expectedCount) 'Workspace runner must dispatch source, mod, and (for Full) Worldsmith checks'
        foreach ($arguments in $forwarded | Select-Object -First 2) {
            Assert-Plan (($arguments -contains '-Full') -eq [bool]$mode.Full) 'Workspace Full choice was not forwarded'
            Assert-Plan (($arguments -contains '-Integration') -eq [bool]$mode.Integration) 'Workspace Integration choice was not forwarded'
        }
    }
    $forwarded.Clear(); $hostResult.ExitCode=1; $rejected=$false
    try { & $checkAll *> $null } catch { $rejected=$true }
    Assert-Plan ($rejected -and $forwarded.Count -eq 1) 'Failed source checks should stop the workspace runner'
} finally {
    $global:LASTEXITCODE = $previousExitCode
}
}
Write-Host '[OK] Mod check planner: scope, tier forwarding, dependency ordering/deduplication, invalid requests and workspace failure propagation'

$composition = @(& $taskCheck -Mod @('morph-ball','subframe-charge','more-items','smooth-camera','mega-mapping-expansion') -Integration -List)
$overlayOnly = @(& $taskCheck -Mod overlay-plus -Integration -List)
$overlayStep = $overlayOnly | Where-Object Mod -eq 'overlay-plus'
Assert-Plan (-not $overlayStep.Arguments.CameraAssembly -and -not $overlayStep.Arguments.ReplayAssembly) 'Focused overlay checks must not silently load stale peer outputs'
$overlayPeers = @(& $taskCheck -Mod @('overlay-plus','smooth-camera','replays') -Integration -List)
$overlayStep = $overlayPeers | Where-Object Mod -eq 'overlay-plus'
Assert-Plan ($overlayStep.Arguments.CameraAssembly -and $overlayStep.Arguments.ReplayAssembly) 'Overlay compatibility must receive explicitly selected peers'
$overlayOrder = @($overlayPeers.Mod)
Assert-Plan ([Array]::IndexOf($overlayOrder,'replays') -lt [Array]::IndexOf($overlayOrder,'overlay-plus') -and [Array]::IndexOf($overlayOrder,'smooth-camera') -lt [Array]::IndexOf($overlayOrder,'overlay-plus')) 'Overlay peers must build before adapter checks'
$camera = $composition | Where-Object Mod -eq 'smooth-camera'
$charge = $composition | Where-Object Mod -eq 'subframe-charge'
$ball = $composition | Where-Object Mod -eq 'morph-ball'
Assert-Plan ($camera.Arguments.MappingCompatibility -and $charge.Arguments.CameraAssembly -and $ball.Arguments.ChargeAssembly) 'Requested composition must use explicit fresh peer outputs'
$names = @($composition.Mod)
Assert-Plan ([Array]::IndexOf($names,'mega-mapping-expansion') -lt [Array]::IndexOf($names,'smooth-camera') -and [Array]::IndexOf($names,'smooth-camera') -lt [Array]::IndexOf($names,'subframe-charge')) 'Composition inputs must precede consumers'
$excluded = @(& $taskCheck -ExcludeMod overlay-plus -Integration -List)
Assert-Plan (@($excluded | Where-Object { $_.Mod -in @('overlay-plus','package-integration') }).Count -eq 0) 'Explicit exclusions must not trigger global stale-package checks'
Assert-Plan (($ball.Arguments.Tier -eq 'Integration') -and $charge.Arguments.Tier -eq 'Integration') 'Ball and SFC must receive integration coverage explicitly'
$items = $excluded | Where-Object Mod -eq 'more-items'
$gameplay = $excluded | Where-Object Mod -eq 'powers'
Assert-Plan ($items.Arguments.CasualPackage -and $items.Arguments.ChargePackage -and $gameplay.Arguments.BallAssembly -and $gameplay.Arguments.ItemsAssembly) 'Real controller compositions must receive explicit fresh peer packages'

. (Join-Path $PSScriptRoot '../mod-build-cache.ps1')
$batches = @(Get-ModBatches $allFast (Get-ModComponentCatalog))
$level = @{}
for ($i=0; $i -lt $batches.Count; $i++) {
    foreach ($step in $batches[$i]) { $level[$step.Mod] = $i }
}
Assert-Plan ($level['jk-runtime'] -lt $level['mega-mapping-expansion'] -and $level['mega-mapping-expansion'] -lt $level['stereo-madness']) 'Parallel checks must preserve the dependency chain'
Assert-Plan ($level['smooth-camera'] -lt $level['subframe-charge'] -and $level['subframe-charge'] -lt $level['more-items']) 'Selected peer binaries must be produced before use'
