$ModCatalogPath = Join-Path $PSScriptRoot 'components.json'
function Get-ModComponentCatalog {
    $catalog = Get-Content -LiteralPath $ModCatalogPath -Raw | ConvertFrom-Json
    if ($catalog.schema -ne 1) { throw 'Unsupported component catalog schema' }
    $byId = @{}
    foreach ($component in $catalog.components) {
        if ($component.id -notmatch '^[a-z0-9]+(?:-[a-z0-9]+)*$' -or $byId.ContainsKey($component.id)) { throw 'Invalid or duplicate component identity' }
        $byId[$component.id] = $component
    }
    foreach ($component in $catalog.components) {
        foreach ($dependency in $component.dependencies) { if (-not $byId.ContainsKey($dependency)) { throw "Missing component dependency: $dependency" } }
    }
    $ordered = [Collections.Generic.List[object]]::new()
    $done = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    while ($ordered.Count -lt $byId.Count) {
        $progress = $false
        foreach ($component in $catalog.components) {
            if ($done.Contains($component.id) -or @($component.dependencies | Where-Object { -not $done.Contains($_) }).Count) { continue }
            $ordered.Add($component); [void]$done.Add($component.id); $progress = $true
        }
        if (-not $progress) { throw 'Component dependency cycle' }
    }
    $ordered.ToArray()
}
function Get-ModStageKey([string]$Stage, [string[]]$Inputs, [string]$Environment, $Arguments, [string]$ContentKey) {
    if ([string]::IsNullOrWhiteSpace($Stage)) { throw 'A stable stage identity is required' }
    if (!$ContentKey) { $ContentKey = Get-ModContentKey $Inputs }
    'stage-v3|' + $Stage + '|' + $ContentKey + '|' + $Environment + '|' + (Get-ModArgumentsKey $Arguments)
}
# only share inside an explicit check session, direct builds still validate from source
# reuse needs identical input bytes and intact dependency artifacts
function Get-ModContentKey([string[]]$Paths, $KnownHashes) {
    # hash actual bytes every time. avoid starting a cmdlet per file or scanning overlapping trees twice
    $files = foreach ($path in @($Paths | Sort-Object -Unique)) {
        $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)
        if ([IO.Directory]::Exists($full)) {
            foreach ($file in (Get-ChildItem -LiteralPath $full -File -Recurse)) {
                if ($file.FullName -notmatch '[\\/](__pycache__|\.pytest_cache|\.ruff_cache)[\\/]') { $file.FullName }
            }
        } elseif ([IO.File]::Exists($full)) { $full }
        else { throw "Missing fingerprint input: $path" }
    }
    $text = [Text.StringBuilder]::new()
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        foreach ($file in ($files | Sort-Object -Unique)) {
            if ($KnownHashes -and $KnownHashes.ContainsKey($file)) { $hash = $KnownHashes[$file] }
            else {
                $inputFile = [IO.File]::OpenRead($file)
                try { $hash = [BitConverter]::ToString($sha.ComputeHash($inputFile)).Replace('-','') }
                finally { $inputFile.Dispose() }
            }
            [void]$text.Append($file).Append('|').Append($hash).Append([char]10)
        }
        return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text.ToString())))
    } finally { $sha.Dispose() }
}

# reuse successful Fast stages only
# Integration and Full stages always run; a dependency's Fast stage may still be reused
function Read-ModStageRecord([string]$Path, [string]$InputKey, [string[]]$Outputs) {
    try {
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf) -or $Outputs.Count -eq 0) { return $null }
        $record = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
        if ($record.Schema -ne 2 -or $record.Status -ne 'Pass' -or $record.Input -ne $InputKey) { return $null }
        if ($record.Output -ne (Get-ModContentKey $Outputs)) { return $null }
        return $record
    } catch { return $null }
}
function Write-ModStageRecord([string]$Path, [string]$InputKey, [string[]]$Outputs, [string]$OutputKey) {
    if ($Outputs.Count -eq 0) { throw 'Cannot record a stage without package artifacts' }
    if (!$OutputKey) { $OutputKey = Get-ModContentKey $Outputs }
    $record = @{ Schema=2; Status='Pass'; Input=$InputKey; Output=$OutputKey }
    $directory = Split-Path -Parent $Path
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    $temporary = Join-Path $directory ([Guid]::NewGuid().ToString('N') + '.tmp')
    [IO.File]::WriteAllText($temporary, ($record | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $temporary -Destination $Path -Force
}
function Get-ModStageArtifacts([string]$Root, [string]$Id, [string]$FastProfile, [bool]$Dependency = $false) {
    if ($Id -eq 'stereo-madness') { $Id = 'stereo-madness-mod' }
    if ($Id -eq 'total-eclipse') { $Id = 'total-eclipse-mod' }
    $directory = Join-Path $Root "build/$Id"
    foreach ($name in @('UPLOAD_TO_WORKSHOP','SDK','AUTHORING_KIT')) {
        if ($Dependency -and $Id -eq 'jk-runtime' -and $name -eq 'SDK') { continue }
        if ($FastProfile -and $Id -eq 'mega-mapping-expansion' -and $name -eq 'AUTHORING_KIT') { continue }
        $path = Join-Path $directory $name
        if (Test-Path -LiteralPath $path -PathType Container) { $path }
    }
    $internal = Join-Path $directory '_INTERNAL'
    if (Test-Path -LiteralPath $internal) {
        # compatibility probes leave their own binaries here. they don't belong to a cached build
        foreach ($file in (Get-ChildItem -LiteralPath $internal -File)) {
            if ($file.Extension -notin @('.dll','.exe')) { continue }
            if ($FastProfile -and $Id -eq 'jk-runtime' -and $file.Name -match 'Example\.|^ForeignModifier|^HarmonyFixture|CompatibilityTests\.exe$') { continue }
            if ($FastProfile -and $Id -eq 'mega-mapping-expansion' -and $file.Name -eq 'PlatformLab.exe') { continue }
            $file.FullName
        }
    }
    if ($Id -eq 'more-items' -and $FastProfile -ne 'Build' -and (Test-Path -LiteralPath (Join-Path $directory 'API_TEST'))) { Join-Path $directory 'API_TEST' }
}
$ModSharedScripts = @('build-stages.ps1','check-mods.ps1','components.json','mod-build-cache.ps1','check-mod-docs.py','block_registry.py','BlockRegistryAudit.cs','audit-block-registry.ps1')
function Get-ModStageInputs([string]$Root, $Check, [string[]]$NativeInputs) {
    $component = Get-ModComponentCatalog | Where-Object id -eq $Check.Mod
    if ($Check.Mod -eq 'mega-mapping-expansion' -and $Check.Profile -in @('Build','Quick')) {
        # the portable handbook and examples aren't outputs of either fast path
        $mapping = Join-Path $Root 'mods/mega-mapping-expansion'
        foreach ($part in @('src','assets','api','recipes','build.ps1','build-support/ToolAccess.cs','sdk/SceneCacheCompiler.cs','THIRD_PARTY_NOTICES.md')) {
            Join-Path $mapping $part
        }
        if ($Check.Profile -eq 'Quick') {
            Join-Path $mapping 'tests'
            Join-Path $mapping 'examples/minimal'
        }
    }
    elseif ($Check.Mod -eq 'jk-runtime' -and $Check.Dependency) {
        foreach ($part in @('src','compat','inspector','assets','build-support','tests','sdk/PackageBuilder.cs','build.ps1','verify-api.ps1')) { Join-Path $Root "mods/jk-runtime/$part" }
    }
    elseif ($component) { foreach ($inputPath in $component.inputs) { Join-Path $Root $inputPath } }
    else { Join-Path $Root "mods/$($Check.Mod)" }
    foreach ($dependency in $component.dependencies) {
        if ($dependency -eq 'jk-runtime' -and $Check.Profile -in @('Build','Quick')) {
            foreach ($part in @('sdk','build-support','tests/PackageTests.cs','build.ps1')) { Join-Path $Root "mods/jk-runtime/$part" }
            Join-Path $Root 'build/jk-runtime/_INTERNAL/PackageBuilder.exe'
            Join-Path $Root 'build/jk-runtime/_INTERNAL/JKRuntime.dll'
            continue
        }
        $owner = Get-ModComponentCatalog | Where-Object id -eq $dependency
        foreach ($inputPath in $owner.inputs) { Join-Path $Root $inputPath }
    }
    if ($Check.Mod -ne 'jk-runtime' -and $component.dependencies -notcontains 'jk-runtime') { Join-Path $Root 'mods/jk-runtime' }
    foreach ($script in $ModSharedScripts) {
        $path = Join-Path $Root "scripts/$script"
        if (Test-Path -LiteralPath $path) { $path }
    }
    Join-Path $Root 'docs/modding/block-registry/catalog.json'
    Join-Path $Root 'mods/jk-runtime/lib/0Harmony.dll'
    if ($Check.Mod -eq 'wardrobe-plus') {
        $compiler = Join-Path $Root 'build/wardrobe-plus/_INTERNAL/effect-tools/sdk/$PROGRAMFILES/MSBuild/MonoGame/v3.0/Tools'
        if (Test-Path -LiteralPath $compiler) { $compiler }
    }
    if ($component.dependencies -contains 'jk-runtime') { Join-Path $Root 'build/jk-runtime/UPLOAD_TO_WORKSHOP/JKRuntime.dll' }
    if ($Check.Mod -eq 'stereo-madness') { Join-Path $Root 'build/mega-mapping-expansion/UPLOAD_TO_WORKSHOP/MegaMappingApi.dll' }
    $extraInputs = Join-Path $Root "mods/$($Check.Mod)/build-support/check-inputs.ps1"
    if (Test-Path -LiteralPath $extraInputs -PathType Leaf) { & $extraInputs -RepoRoot $Root }
    foreach ($name in @('ChargeAssembly','ChargePackage','CameraAssembly','CasualPackage','BallAssembly','ItemsAssembly','ReplayAssembly')) {
        if ($Check.Arguments[$name]) { $Check.Arguments[$name] }
    }
    $NativeInputs
}
function Get-ModImpact([string[]]$Paths, [string[]]$Maintained) {
    $local = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $affected = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $catalog = @(Get-ModComponentCatalog)
    foreach ($path in $Paths) {
        $normal = $path.Replace('\','/')
        if (($normal.StartsWith('scripts/') -and $ModSharedScripts -contains $normal.Substring(8)) -or $normal -match '^docs/modding/block-registry/' -or $normal -eq 'mods/jk-runtime/lib/0Harmony.dll') {
            foreach ($mod in $Maintained) { [void]$affected.Add($mod) }
        }
        foreach ($component in $catalog) {
            foreach ($inputPath in $component.inputs) {
                if ($normal -eq $inputPath -or $normal.StartsWith($inputPath.TrimEnd('/') + '/', [StringComparison]::OrdinalIgnoreCase)) {
                    if ($normal -match '\.md$' -or ($normal -match '^mods/[^/]+/tests/' -and $normal -ne 'mods/jk-runtime/tests/PackageTests.cs')) {
                        [void]$local.Add($component.id)
                    } else { [void]$affected.Add($component.id) }
                }
            }
        }
    }
    $expanded = $true
    while ($expanded) {
        $expanded = $false
        foreach ($component in $catalog) {
            if (@($component.dependencies | Where-Object { $affected.Contains($_) }).Count -and $affected.Add($component.id)) { $expanded = $true }
        }
    }
    @($Maintained | Where-Object { $affected.Contains($_) -or $local.Contains($_) })
}
function Get-ModArgumentsKey($Arguments) {
    $ordered = [ordered]@{}
    foreach ($name in @($Arguments.Keys | Sort-Object)) { $ordered[$name] = $Arguments[$name] }
    $ordered | ConvertTo-Json -Compress
}

# the catalog covers hard dependencies. selected peer assemblies also have to be ready
function Get-ModBatches($Checks, $Catalog) {
    $levels = @{}
    $groups = [ordered]@{}
    foreach ($check in $Checks) {
        $level = 0
        $parents = @(($Catalog | Where-Object id -eq $check.Mod).dependencies)
        foreach ($name in $check.Arguments.Keys) {
            if ($name -notmatch '(Assembly|Package)$') { continue }
            if ($check.Arguments[$name] -match '^.*[\\/]build[\\/]([^\\/]+)[\\/]') { $parents += $Matches[1] }
        }
        if ($levels.ContainsKey($check.Mod)) { $parents += $check.Mod }
        foreach ($parent in $parents) {
            if ($levels.ContainsKey($parent)) { $level = [Math]::Max($level, $levels[$parent] + 1) }
        }
        $levels[$check.Mod] = $level
        $groups["$level"] += @($check)
    }
    foreach ($key in $groups.Keys | Sort-Object { [int]$_ }) { ,$groups[$key] }
}
