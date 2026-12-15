param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King',
    [string[]]$Mod,
    [string]$WorldsmithDir,
    [ValidateSet('Build','Quick','Release','Full')][string]$Mode,
    [switch]$Integration,
    [switch]$Full,
    [switch]$List,
    [string[]]$ExcludeMod,
    [string]$ChangedSince,
    [ValidateRange(1,32)][int]$Jobs = 4,
    [ValidateSet('Audio','Lighting','Physics')][string]$Focus,
    [switch]$NoCache,
    [switch]$Release,
    [switch]$Tooling
)

$ErrorActionPreference = 'Stop'
$Total = [Diagnostics.Stopwatch]::StartNew()
$RepoRoot = Split-Path -Parent $PSScriptRoot
$VenvPython = Join-Path $RepoRoot '.venv\Scripts\python.exe'
$PythonExe = if (Test-Path -LiteralPath $VenvPython) { $VenvPython } else { 'python' }
. (Join-Path $PSScriptRoot 'mod-build-cache.ps1')
function Invoke-CheckToolTests {
    & $PythonExe (Join-Path $PSScriptRoot 'tests/test_mod_docs.py')
    if ($LASTEXITCODE -ne 0) { throw 'Mod documentation checker regression failed' }
    $publishTests = Join-Path $RepoRoot 'publishing/mods/tests/test_publish.py'
    if (Test-Path -LiteralPath $publishTests) {
        & $PythonExe -m unittest discover -s (Split-Path -Parent $publishTests) -v
        if ($LASTEXITCODE -ne 0) { throw 'Repository publisher tests failed' }
    }
    foreach ($test in @('check-mods.Tests.ps1','mod-build-cache.Tests.ps1','private-component-inputs.Tests.ps1','build-stages.Tests.ps1','release-candidate.Tests.ps1','organize-build.Tests.ps1')) {
        $path = Join-Path $PSScriptRoot "tests/$test"
        if (-not (Test-Path -LiteralPath $path)) { continue }
        & $path
        if (-not $?) { throw "Check tooling regression failed: $test" }
    }
    $workshopRelease = Join-Path $PSScriptRoot 'workshop-release.ps1'
    if (Test-Path -LiteralPath $workshopRelease) {
        & $workshopRelease -BuildOnly
        if ($LASTEXITCODE -ne 0) { throw 'Workshop release submission tests failed' }
    }
}
if ($Mode) {
    if ($Integration -or $Full -or $Release -or $Tooling) { throw 'Choose Mode or a legacy tier switch.' }
    $Release = $Mode -eq 'Release'
    $Full = $Mode -eq 'Full'
}
if ($Tooling) {
    if ($Focus -or $Mod -or $Integration -or $Full -or $List -or $Release -or $ChangedSince -or $ExcludeMod -or $NoCache -or $WorldsmithDir) { throw 'Run -Tooling separately from mod checks.' }
    Invoke-CheckToolTests
    return
}
$leanRelease = $Release -and !$Full -and !$Integration
if ($Integration -and $Full) { throw 'Choose either -Integration or -Full.' }
$Tier = if ($Full) { 'Full' } elseif ($leanRelease) { 'Release' } elseif ($Integration) { 'Integration' } else { 'Fast' }
$Profile = if ($Full) { 'Full' } elseif ($Integration -or $leanRelease) { 'Release' } elseif ($Mode -eq 'Build') { 'Build' } else { 'Quick' }
$label = if ($Integration) { 'Integration' } else { $Profile }
$Catalog = Get-ModComponentCatalog
$Modules = [ordered]@{}
foreach ($component in $Catalog) {
    if ($component.status -in @('map-owned','legacy-map-owned') -and -not (Test-Path -LiteralPath (Join-Path $RepoRoot $component.checks[0]))) { continue }
    $Modules[$component.id] = @($component.checks)
}
foreach ($requestedMod in $Mod) {
    if (-not $Modules.Contains($requestedMod)) { throw "Unknown or unavailable mod component: $requestedMod" }
}
$HasEclipse = $Modules.Contains('total-eclipse')
$HasMetroidvania = Test-Path -LiteralPath (Join-Path $RepoRoot 'mods/metroidvania/build.ps1') -PathType Leaf
if ($Mod -contains 'metroidvania' -and -not $HasMetroidvania) { throw 'Metroidvania is available only in its development workspace.' }
$Requested = if ($Mod) { @($Mod) } else { @($Modules.Keys | Where-Object { $_ -notin @('worldsmith-extension','multiplayer-expansion','palace-clock','main-babe-animated') -and ($_ -ne 'total-eclipse' -or $HasEclipse) -and ($_ -ne 'metroidvania' -or $HasMetroidvania) }) }
foreach ($excluded in $ExcludeMod) { if (-not $Modules.Contains($excluded)) { throw "Unknown excluded mod: $excluded" } }
if ($ChangedSince) {
    $ref = @(& git -C $RepoRoot rev-parse --verify ($ChangedSince + '^{commit}'))
    if ($LASTEXITCODE -ne 0) { throw "Unknown change baseline: $ChangedSince" }
    $changed = @(& git -C $RepoRoot -c core.quotepath=false diff --no-renames --name-only $ref[0] --)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect changed tracked files' }
    $changed += @(& git -C $RepoRoot -c core.quotepath=false ls-files --others --exclude-standard)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect untracked inputs' }
    $impact = @(Get-ModImpact $changed @($Modules.Keys))
    if ($Mod) { $Requested = @($Requested | Where-Object { $impact -contains $_ }) }
    else { $Requested = @($impact | Where-Object { ($_ -ne 'total-eclipse' -or $HasEclipse) -and ($_ -ne 'metroidvania' -or $HasMetroidvania) }) }
}
$Requested = @($Requested | Where-Object { $ExcludeMod -notcontains $_ })
if ($Requested.Count -eq 0) {
    if (-not $List) { Write-Host '[OK] No mod inputs changed in the selected scope.' }
    return
}
if ($ChangedSince -and $Profile -eq 'Quick' -and $Requested -notcontains 'worldsmith-extension') {
    $code = @($changed | Where-Object { $_ -notmatch '\.md$' })
    if (-not @(Get-ModImpact $code $Requested).Count) {
        $docs = @($Requested | ForEach-Object { '--mod'; $_ })
        if ($List) {
            [pscustomobject]@{ Mod=$Requested; Stage='documentation'; Script='scripts/check-mod-docs.py'; Tier=$Tier; Profile=$Profile; Arguments=$docs }
        } else {
            & $PythonExe (Join-Path $PSScriptRoot 'check-mod-docs.py') @docs
            if ($LASTEXITCODE -ne 0) { throw 'Mod documentation validation failed' }
        }
        return
    }
}
$Selected = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($id in $Requested) { [void]$Selected.Add($id) }
# use the same dependency edges for impact, inputs and execution order
$expanded = $true
while ($expanded) {
    $expanded = $false
    foreach ($component in $Catalog) {
        if (-not $Selected.Contains($component.id)) { continue }
        foreach ($dependency in $component.dependencies) { if ($Selected.Add($dependency)) { $expanded = $true } }
    }
}
foreach ($excluded in $ExcludeMod) {
    if ($Selected.Contains($excluded)) { throw "Excluded mod is required by the selected checks: $excluded. Narrow the selected consumers instead." }
}
if ($Focus -and ($Profile -ne 'Quick' -or $Requested -notcontains 'mega-mapping-expansion')) {
    throw 'Focus requires a Quick check of mega-mapping-expansion.'
}
$mappingFocus = $Focus
if (!$Focus -and $ChangedSince -and $Profile -eq 'Quick' -and $Requested -contains 'mega-mapping-expansion') {
    $areas = @(foreach ($path in $changed) {
        if ($path -notmatch '^mods/mega-mapping-expansion/(src|tests)/.*\.cs$') { continue }
        if ($path -match 'Audio|Sound') { 'Audio' }
        if ($path -match 'Light|Render|Atmosphere|Visual|Shadow') { 'Lighting' }
        if ($path -match 'Physics|Collision') { 'Physics' }
    })
    $mappingFocus = (@($areas | Sort-Object -Unique) -join ',')
}
$Checks = @(
    foreach ($id in $Modules.Keys) {
        if (-not $Selected.Contains($id)) { continue }
        # dependencies supply checked build artifacts, not an unrelated compatibility audit
        $stageTier = if ($Full -or $Requested -contains $id) { $Tier } else { 'Fast' }
        $stageProfile = if ($stageTier -eq 'Fast' -and $Profile -eq 'Release') { 'Quick' } else { $Profile }
        $audit = !$leanRelease -and $stageTier -ne 'Fast'
        $scripts = @(if (($id -eq 'jk-runtime' -and $stageTier -ne 'Full') -or ($id -eq 'total-eclipse' -and !$audit)) { $Modules[$id][0] } else { $Modules[$id] })
        if ($id -eq 'jk-runtime' -and $audit -and $stageTier -eq 'Integration') { $scripts += @('mods\jk-runtime\verify-harmony.ps1') }
        if ($id -eq 'run-verifier' -and $audit) { $scripts += @('mods\run-verifier\verify-graphics.ps1') }
        if ($id -eq 'jk-runtime' -and $audit) { $scripts += @('mods\jk-runtime\verify-binding-modes.ps1') }
        if ($id -eq 'mega-mapping-expansion' -and $audit) { $scripts += @('mods\mega-mapping-expansion\verify-scene-api.ps1', 'mods\mega-mapping-expansion\verify-construction-graphics.ps1', 'mods\mega-mapping-expansion\verify-ending-compatibility.ps1', 'mods\mega-mapping-expansion\verify-warp-shapes.ps1', 'mods\mega-mapping-expansion\verify-material-compatibility.ps1') }
        if ($id -eq 'more-items' -and $stageProfile -eq 'Build') { $scripts = @('mods\more-items\build.ps1') }
        if ($leanRelease -and $id -eq 'mega-mapping-expansion') { $scripts += 'mods\mega-mapping-expansion\verify-scene-api.ps1' }
        foreach ($script in $scripts) {
            $arguments = @{ GameDir = $GameDir }
            if ($leanRelease -and $script -like '*verify-scene-api.ps1') { $arguments.PackageOnly = $true }
            if ($mappingFocus -and $script -eq 'mods\mega-mapping-expansion\build.ps1') { $arguments.Focus = $mappingFocus }
            if ($stageProfile -eq 'Build' -and $id -in @('casual-jumping','morph-ball','more-items','stereo-madness','subframe-charge')) { $arguments.SkipTests = $true }
            if ($script -eq 'mods\jk-runtime\verify-harmony.ps1' -and !$Full) { $arguments.Focused = $true }
            if ($id -eq 'metroidvania' -and $audit) { $arguments.Graphics = $true }
            if ($id -eq 'worldsmith-extension' -and $WorldsmithDir) { $arguments.WorldsmithDir = $WorldsmithDir }
            if ($script -eq 'mods\mega-mapping-expansion\verify-ending-compatibility.ps1') { $arguments.Optional = -not $Release }
            if ($script -eq 'mods\mega-mapping-expansion\verify-warp-shapes.ps1') { $arguments.Optional = -not $Release }
            if ($script -eq 'mods\mega-mapping-expansion\verify-material-compatibility.ps1') { $arguments.Optional = -not $Release }
            if ($id -in @('no-walk-off','powers','subframe-charge','morph-ball')) { $arguments.Tier = if ($leanRelease) { 'Fast' } else { $stageTier } }
            if ($id -eq 'subframe-charge' -and $Selected.Contains('smooth-camera')) { $arguments.CameraAssembly = Join-Path $RepoRoot 'build/smooth-camera/_INTERNAL/SmoothCamera.Module.dll' }
            if ($id -eq 'morph-ball' -and $Selected.Contains('subframe-charge')) { $arguments.ChargeAssembly = Join-Path $RepoRoot 'build/subframe-charge/_INTERNAL/SubframeCharge.Module.dll' }
            if ($id -eq 'powers' -and $audit -and $Selected.Contains('morph-ball') -and $Selected.Contains('more-items')) {
                $arguments.BallAssembly = Join-Path $RepoRoot 'build/morph-ball/_INTERNAL/MorphBall.Module.dll'
                $arguments.ItemsAssembly = Join-Path $RepoRoot 'build/more-items/_INTERNAL/MoreItems.Module.dll'
            }
            if ($id -eq 'wardrobe-plus' -and $audit) {
                $arguments.Graphics = $true
                if ($Selected.Contains('morph-ball') -and $Selected.Contains('replays') -and $Selected.Contains('mega-mapping-expansion')) { $arguments.Compatibility = $true }
            }
            if ($id -eq 'more-items' -and $audit) { $arguments.Graphics = $true }
            if ($id -eq 'more-items' -and $Selected.Contains('subframe-charge')) {
                $arguments.ChargePackage = Join-Path $RepoRoot 'build/subframe-charge/UPLOAD_TO_WORKSHOP/SubframeCharge.dll'
                if ($Selected.Contains('casual-jumping')) { $arguments.CasualPackage = Join-Path $RepoRoot 'build/casual-jumping/UPLOAD_TO_WORKSHOP/CasualJumping.dll' }
            }
            if ($id -eq 'smooth-camera' -and $audit) {
                $arguments.Graphics = $true
                if ($Selected.Contains('mega-mapping-expansion')) { $arguments.MappingCompatibility = $true }
            }
            if ($id -eq 'overlay-plus' -and $audit) { $arguments.Graphics = $true }
            if ($id -eq 'prism' -and $audit) { $arguments.Graphics = $true }
            if ($id -eq 'god' -and $audit) { $arguments.Graphics = $true }
            if ($id -eq 'free-scaling' -and $audit) { $arguments.Graphics = $true }
            if ($id -eq 'overlay-plus' -and $Selected.Contains('smooth-camera')) { $arguments.CameraAssembly = Join-Path $RepoRoot 'build/smooth-camera/_INTERNAL/SmoothCamera.Module.dll' }
            if ($id -eq 'overlay-plus' -and $Selected.Contains('replays')) { $arguments.ReplayAssembly = Join-Path $RepoRoot 'build/replays/_INTERNAL/Replays.Module.dll' }
            [pscustomobject]@{ Mod = $id; Dependency = (!$Full -and $Requested -notcontains $id); Stage = ($id + '/' + [IO.Path]::GetFileNameWithoutExtension($script)); Script = $script; Tier = $stageTier; Profile = $stageProfile; Arguments = $arguments }
        }
    }
    if (-not $Mod -and -not $ChangedSince -and -not $ExcludeMod -and !$leanRelease -and ($Integration -or $Full)) {
        foreach ($script in @('mods\jk-runtime\verify-packages.ps1','mods\jk-runtime\tests\InstallerTests.ps1')) {
            [pscustomobject]@{ Mod = 'package-integration'; Stage = ('package-integration/' + [IO.Path]::GetFileNameWithoutExtension($script)); Script = $script; Tier = $Tier; Profile = $Profile; Arguments = @{ GameDir = $GameDir } }
        }
    }
)
# Listing is read-only: no builds, fixture extraction, directories or installs
if ($List) { $Checks; return }

Push-Location $RepoRoot
$PreviousBuildSession = Get-Variable -Name JKModBuildSession -Scope Global -ErrorAction SilentlyContinue
$SavedBuildSession = if ($PreviousBuildSession) { $PreviousBuildSession.Value } else { $null }
$global:JKModBuildSession = @{ Profile=$Profile; LeanRelease=$leanRelease }
$StageResults = [Collections.Generic.List[object]]::new()
$ReceiptPath = Join-Path $RepoRoot 'build/_work/check-receipts/latest.json'
$Succeeded = $false
. (Join-Path $RepoRoot 'mods/jk-runtime/build-support/build-retention.ps1')
try {
    $documentationArguments = @($Selected | Where-Object { $_ -ne 'worldsmith-extension' } | Sort-Object | ForEach-Object { '--mod'; $_ })
    if ($Full -and $documentationArguments.Count) {
        & python (Join-Path $PSScriptRoot 'check-mod-docs.py') @documentationArguments
        if ($LASTEXITCODE -ne 0) { throw 'Mod documentation validation failed' }
    }
    if ($Full) { Invoke-CheckToolTests }
    $nativeInputs = @('C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe') + @(Get-ChildItem -LiteralPath $GameDir -File | Where-Object { $_.Extension -in @('.dll','.exe') } | ForEach-Object FullName)
    $providerRoots = @((Join-Path $GameDir 'Content/JKMods'), (Join-Path (Split-Path (Split-Path $GameDir)) 'workshop/content/1061090'))
    $providerFiles = @(if ($Tier -ne 'Fast' -or $Selected.Contains('multiplayer-expansion')) { $providerRoots | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { Get-ChildItem -LiteralPath $_ -File -Recurse -Filter '*.dll' } | Sort-Object FullName -Unique })
    $providerInputs = @($providerFiles | ForEach-Object FullName)
    $pythonCommand = Get-Command python -ErrorAction Stop
    if ($pythonCommand.Source) { $nativeInputs += $pythonCommand.Source }
    $sharedHashes = @{}
    foreach ($path in ($nativeInputs + $providerInputs)) { $sharedHashes[[IO.Path]::GetFullPath($path)] = (Get-FileHash -LiteralPath $path).Hash }
    $providerEvidence = @(if ($Release) { $providerFiles | ForEach-Object { @{ Path=$_.FullName; SHA256=$sharedHashes[$_.FullName]; FileVersion=$_.VersionInfo.FileVersion } } })
    $environmentKey = $PSVersionTable.PSVersion.ToString() + '|' + [Environment]::OSVersion.VersionString + '|' + [IntPtr]::Size + '|' + (& python --version) + '|' + (@(Get-ChildItem Env: | Where-Object Name -Match '^(JK_|JKRUNTIME|SUBFRAME)' | Sort-Object Name | ForEach-Object { $_.Name+'='+$_.Value }) -join '|')
    $runStage = {
        param($Check,$context,$session)
        $ErrorActionPreference = 'Stop'
        $RepoRoot = $context.RepoRoot
        $global:JKModBuildSession = $session
        $global:JKModBuildSession.Dependency = [bool]$Check.Dependency
        $nativeInputs = $context.Native
        if ($Check.Tier -ne 'Fast' -or $Check.Mod -eq 'multiplayer-expansion') { $nativeInputs += $context.Providers }
        $Release = $context.Release
        $NoCache = $context.NoCache
        $environmentKey = $context.Environment
        $label = $context.Label
        $global:JKModBuildSession.Profile = $Check.Profile
        $stageLabel = if ($Check.Tier -eq 'Fast') { $Check.Profile } else { $label }
        Write-Host "[MOD $stageLabel] $($Check.Mod): $($Check.Script)"
        $Elapsed = [Diagnostics.Stopwatch]::StartNew()
        $Arguments = $Check.Arguments
        $cacheable = $env:JK_COMPILER_REBUILD -ne '1' -and $Check.Tier -eq 'Fast' -and -not $NoCache -and $Check.Mod -notin @('worldsmith-extension','multiplayer-expansion')
        if ($Check.Mod -eq 'overlay-plus' -and $Check.Profile -ne 'Build') { $cacheable = $false }
        $cacheGroup = $Check.Profile
        if ($Check.Dependency -and $Check.Mod -eq 'jk-runtime') { $cacheGroup += '-dependency' }
        $cachePath = Join-Path $RepoRoot ("build/_work/cache/mod-checks/$cacheGroup/" + $Check.Stage.Replace('/','--') + '.json')
        $inputPaths = @(Get-ModStageInputs $RepoRoot $Check $nativeInputs)
        if ($Check.Mod -eq 'package-integration') { $inputPaths = @((Join-Path $RepoRoot 'mods/jk-runtime'),(Join-Path $RepoRoot 'scripts')) + $nativeInputs }
        $sourceKey = Get-ModContentKey $inputPaths $context.Hashes
        $inputKey = Get-ModStageKey "$cacheGroup/$($Check.Stage)" $inputPaths $environmentKey $Arguments -ContentKey $sourceKey
        $stageResult = [ordered]@{ Stage=$Check.Stage; Component=$Check.Mod; Script=$Check.Script; Tier=$Check.Tier; Profile=$Check.Profile; Arguments=$Arguments; Status='Fail'; Reused=$false; Inputs=$inputPaths; InputKey=$sourceKey; Seconds=0 }
        $context.Results[$Check.Stage] = $stageResult
        if ($cacheable) {
            $outputs = @(Get-ModStageArtifacts $RepoRoot $Check.Mod $Check.Profile $Check.Dependency)
            $record = Read-ModStageRecord $cachePath $inputKey $outputs
            if ($record) {
                Write-Host ('[REUSE] {0}: successful {2} check matches all inputs and artifacts ({1:F2}s verification).' -f $Check.Mod, $Elapsed.Elapsed.TotalSeconds, $Check.Profile)
                $stageResult.Status='Pass'; $stageResult.Reused=$true; $stageResult.Seconds=$Elapsed.Elapsed.TotalSeconds
                return
            }
        }
        if ($cacheable -and (Test-Path -LiteralPath $cachePath -PathType Leaf)) { [IO.File]::Delete($cachePath) }
        $skipped = $false
        & (Join-Path $RepoRoot $Check.Script) @Arguments 6>&1 | ForEach-Object {
            if ("$_" -match '^\[SKIP\]') { $skipped = $true }
            Write-Host $_
        }
        if (-not $?) {
            throw "$($Check.Mod) verification failed: $($Check.Script)"
        }
        $stageResult.Status = if ($skipped) { 'Skipped' } else { 'Pass' }
        $stageResult.Seconds = $Elapsed.Elapsed.TotalSeconds
        if ($Release -and $skipped) { throw "Required release fixture was skipped: $($Check.Stage)" }
        $verifiedKey = Get-ModContentKey $inputPaths $context.Hashes
        if ($sourceKey -ne $verifiedKey) { $stageResult.Status='InputsChanged'; throw "Inputs changed during $($Check.Stage); rerun validation" }
        if ($cacheable -and -not $skipped) {
            $outputs = @(Get-ModStageArtifacts $RepoRoot $Check.Mod $Check.Profile $Check.Dependency)
            $context.Pending.Enqueue(@{ Path=$cachePath; InputKey=$inputKey; Outputs=$outputs; OutputKey=(Get-ModContentKey $outputs) })
        }
        $stageResult.Seconds = $Elapsed.Elapsed.TotalSeconds
        Write-Host ('[TIME] {0}: {1:F2}s' -f $Check.Script, $Elapsed.Elapsed.TotalSeconds)
    }
    $context = @{
        RepoRoot=$RepoRoot; Native=$nativeInputs; Providers=$providerInputs; Hashes=$sharedHashes; Environment=$environmentKey
        Pending=[Collections.Concurrent.ConcurrentQueue[object]]::new()
        NoCache=$NoCache; Release=$Release; Label=$label; Results=[hashtable]::Synchronized(@{})
    }
    $workers = $Jobs -gt 1 -and $PSVersionTable.PSVersion.Major -ge 7 -and $Tier -eq 'Fast'
    $batches = @(if ($workers) { Get-ModBatches $Checks $Catalog } else { foreach ($check in $Checks) { ,@($check) } })
    $workerText = $runStage.ToString()
    foreach ($batch in $batches) {
        $session = $global:JKModBuildSession
        if ($workers -and $batch.Count -gt 1) {
            $failures = @($batch | ForEach-Object -Parallel {
                $ErrorActionPreference = 'Stop'
                $state = $using:session
                $ctx = $using:context
                try {
                    . (Join-Path $ctx.RepoRoot 'scripts/mod-build-cache.ps1')
                    & ([scriptblock]::Create($using:workerText)) $_ $ctx $state.Clone()
                } catch { "$($_.Exception.Message) $($_.ScriptStackTrace)" }
            } -ThrottleLimit $Jobs)
            if ($failures.Count) { throw ($failures -join [Environment]::NewLine) }
        } else {
            foreach ($check in $batch) { & $runStage $check $context $session }
        }
        if ($batch.Mod -contains 'jk-runtime') { $session.RuntimeReady = "$RepoRoot|$GameDir" }
    }
    if ($context.Results.Count -ne $Checks.Count) { throw 'Some planned stages did not return a result' }
    foreach ($path in $sharedHashes.Keys) {
        if ((Get-FileHash -LiteralPath $path).Hash -ne $sharedHashes[$path]) { throw "Shared dependency changed during checks: $path" }
    }
    # don't publish a cache hit until the shared dependency hashes have been checked again
    foreach ($pending in $context.Pending) { Write-ModStageRecord @pending }
    $Succeeded = $true
}
finally {
    try {
        foreach ($check in $Checks) {
            if ($context -and $context.Results.ContainsKey($check.Stage)) { $StageResults.Add($context.Results[$check.Stage]) }
        }
        $maintenanceStamp = Join-Path $RepoRoot 'build/_work/cache/maintenance.completed'
        if (-not (Test-Path -LiteralPath $maintenanceStamp) -or [IO.File]::GetLastWriteTimeUtc($maintenanceStamp) -lt [DateTime]::UtcNow.AddHours(-24)) {
            Remove-WorkspaceBuildHistory | Out-Null
            Invoke-WorkspaceMaintenance -Logs | Out-Null
            New-Item -ItemType Directory -Force -Path (Split-Path $maintenanceStamp) | Out-Null
            [IO.File]::WriteAllText($maintenanceStamp,[DateTime]::UtcNow.ToString('o'))
        }
        $componentResults = @(if ($Release) { foreach ($id in @($Selected)) {
            $artifacts = @(Get-ModStageArtifacts $RepoRoot $id)
            if ($artifacts.Count -gt 0) { @{ Id=$id; Artifacts=$artifacts; ArtifactKey=(Get-ModContentKey $artifacts) } }
        } })
        $receipt = @{ Schema=1; Actor='Niotid'; Profile=$Profile; FinishedUtc=[DateTime]::UtcNow.ToString('o'); Success=[bool]$Succeeded; Release=[bool]$Release; Tier=$Tier; Stages=@($StageResults.ToArray()); ProviderRoots=$providerRoots; Providers=$providerEvidence; Environment=$environmentKey; Components=$componentResults; Seconds=$Total.Elapsed.TotalSeconds }
        New-Item -ItemType Directory -Force -Path (Split-Path $ReceiptPath) | Out-Null
        if (Test-Path -LiteralPath $ReceiptPath) { Copy-Item -LiteralPath $ReceiptPath -Destination (Join-Path (Split-Path $ReceiptPath) 'previous.json') -Force }
        [IO.File]::WriteAllText($ReceiptPath,($receipt | ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
    } finally {
        if ($PreviousBuildSession) { $global:JKModBuildSession = $SavedBuildSession }
        else { Remove-Variable -Name JKModBuildSession -Scope Global -ErrorAction SilentlyContinue }
        Pop-Location
        foreach ($row in @($StageResults | Sort-Object { [double]$_.Seconds } -Descending | Select-Object -First 5)) {
            $state = if ($row.Reused) { 'cached' } else { $row.Status }
            Write-Host ('[COST] {0,7:F2}s  {1,-8} {2}' -f $row.Seconds,$state,$row.Stage)
        }
        Write-Host ('[TIME] Complete {0} command including maintenance: {1:F2}s; {2} stages; success={3}' -f $label, $Total.Elapsed.TotalSeconds, $Checks.Count, [bool]$Succeeded)
    }
}
