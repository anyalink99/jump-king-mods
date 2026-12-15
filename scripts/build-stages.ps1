# older callers and release exports use the complete build by default
function Get-ModCheckProfile {
    $session = Get-Variable -Name JKModBuildSession -Scope Global -ErrorAction SilentlyContinue
    if ($session -and $session.Value.Profile) { return $session.Value.Profile }
    return 'Release'
}

function Test-ModReleaseBuild {
    $session = Get-Variable -Name JKModBuildSession -Scope Global -ErrorAction SilentlyContinue
    return ($session -and $session.Value.LeanRelease)
}

# compilation reuse never stands in for a behavior test or a package check
function Enter-ModBuild([string]$Root, [string]$Component) {
    $hash = [Security.Cryptography.SHA256]::Create()
    try { $identity = [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes([IO.Path]::GetFullPath($Root).ToLowerInvariant() + '|' + $Component))) }
    finally { $hash.Dispose() }
    $mutex = [Threading.Mutex]::new($false, ('Local\JKMods.Build.' + $identity))
    try {
        try { $entered = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $entered = $true }
        if (-not $entered) { throw "Another build owns $Component outputs. Wait for it to finish before retrying." }
        $mutex
    } catch { $mutex.Dispose(); throw }
}
function Invoke-ModCompiler {
    param([string]$Compiler, [Parameter(ValueFromRemainingArguments=$true)][object[]]$CompilerArguments)
    $CompilerArguments = @($CompilerArguments | ForEach-Object { $_ } | ForEach-Object { [string]$_ })
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $output = $null
    $documentation = $null
    $symbols = $null
    $debug = $false
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('compiler-cache-v3')
    # the mapping compiler feeds us hundreds of paths per invocation
    $sha = [Security.Cryptography.SHA256]::Create()
    function Get-CompilerInputHash([string]$Path) {
        $stream = [IO.File]::OpenRead($Path)
        try { [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
        finally { $stream.Dispose() }
    }
    try {
        $lines.Add((Get-CompilerInputHash $Compiler))
        $lines.Add([Environment]::OSVersion.VersionString)
        foreach ($argument in $CompilerArguments) {
            if ($argument -match '^/out:(.+)$') { $output = $Matches[1]; $lines.Add('/out:' + [IO.Path]::GetFileName($output)); continue }
            if ($argument -match '^/pdb:(.+)$') { $symbols = $Matches[1]; $lines.Add('/pdb:' + [IO.Path]::GetFileName($symbols)); continue }
            if ($argument -match '^/debug(:(full|pdbonly)|\+)?$') { $debug = $true }
            if ($argument -match '^/doc:(.+)$') { $documentation = $Matches[1]; $lines.Add('/doc:' + [IO.Path]::GetFileName($documentation)); continue }
            if ($argument -match '^/(reference|r|resource):(.+)$') {
                $kind = $Matches[1]; $parts = $Matches[2].Split(',',2); $path = $parts[0]
                if (![IO.Path]::IsPathRooted($path)) { $path = Join-Path $PWD.Path $path }
                if (![IO.File]::Exists($path)) { $path = Join-Path (Split-Path $Compiler) $parts[0] }
                if ([IO.File]::Exists($path)) {
                    $lines.Add($kind + ':' + [IO.Path]::GetFileName($path) + '|' + (Get-CompilerInputHash $path) + '|' + ($parts | Select-Object -Skip 1))
                    continue
                }
            }
            $path = $argument
            if (![IO.Path]::IsPathRooted($path)) { $path = Join-Path $PWD.Path $path }
            if ([IO.File]::Exists($path)) { $lines.Add([IO.Path]::GetFullPath($path) + '|' + (Get-CompilerInputHash $path)) }
            else { $lines.Add($argument) }
        }
        # implicit Framework references and compiler configuration affect emitted code too
        foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll','csc.rsp','csc.exe.config')) {
            $path = Join-Path (Split-Path $Compiler) $name
            if ([IO.File]::Exists($path)) { $lines.Add($name + '|' + (Get-CompilerInputHash $path)) }
        }
        if (-not $output) { throw 'Cached compiler requires an explicit output path' }
        $key = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($lines -join "`n"))).Replace('-','')
    }
    finally { $sha.Dispose() }
    $root = Split-Path -Parent $PSScriptRoot
    $buildBoundary = [IO.Path]::GetFullPath((Join-Path $root 'build')).TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
    $fullOutput = [IO.Path]::GetFullPath($output)
    $owner = if ($fullOutput.StartsWith($buildBoundary,[StringComparison]::OrdinalIgnoreCase)) { $fullOutput.Substring($buildBoundary.Length).Split([IO.Path]::DirectorySeparatorChar)[0] } else { 'tools' }
    $stage = Join-Path $root ('build/_work/cache/compiler/' + $owner + '/' + [IO.Path]::GetFileName($output))
    $compilerLease = Enter-ModBuild $root ('compiler-' + $owner + '-' + [IO.Path]::GetFileName($output))
    try {
    $cache = Join-Path $stage $key
    $receipt = Join-Path $cache 'receipt.json'
    if ($debug -and -not $symbols) { $symbols = [IO.Path]::ChangeExtension($output,'.pdb') }
    $targets = @($output) + @(if ($documentation) { $documentation }) + @(if ($debug) { $symbols })
    $valid = $false
    if ($env:JK_COMPILER_REBUILD -ne '1' -and (Test-Path -LiteralPath $receipt)) {
        try {
            $record = Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
            $valid = $record.Key -eq $key -and $record.Outputs.Count -eq $targets.Count
            foreach ($entry in $record.Outputs) {
                $file = Join-Path $cache $entry.File
                if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or (Get-FileHash -LiteralPath $file).Hash -ne $entry.Hash) { $valid = $false }
            }
            if ($valid) { for ($i=0; $i -lt $targets.Count; $i++) { Copy-ModFile (Join-Path $cache $record.Outputs[$i].File) $targets[$i] $record.Outputs[$i].Hash } }
        } catch { $valid = $false }
    }
    if ($valid) { $global:LASTEXITCODE=0; Write-Host ('[COMPILE REUSE] {0}: {1:F3}s' -f [IO.Path]::GetFileName($output),$clock.Elapsed.TotalSeconds); return }
    # source lists can exceed CreateProcess's limit in an exported checkout
    $responseRoot = Join-Path $root 'build/_work/compiler-arguments'
    New-Item -ItemType Directory -Force -Path $responseRoot | Out-Null
    $response = Join-Path $responseRoot ([Guid]::NewGuid().ToString('N') + '.rsp')
    try {
        $quoted = @($CompilerArguments | ForEach-Object {
            '"' + [regex]::Replace([regex]::Replace($_, '(\\*)"', '$1$1\"'), '(\\+)$', '$1$1') + '"'
        })
        [IO.File]::WriteAllLines($response, $quoted, [Text.UTF8Encoding]::new($true))
        & $Compiler ('@' + $response)
        $compilerExit = $LASTEXITCODE
    } finally { if (Test-Path -LiteralPath $response) { [IO.File]::Delete($response) } }
    if ($compilerExit -ne 0) { throw "Compiler failed ($compilerExit): $output" }
    New-Item -ItemType Directory -Force -Path $cache | Out-Null
    $outputs = @()
    for ($i=0; $i -lt $targets.Count; $i++) {
        $file = "$i.bin"; Copy-Item -LiteralPath $targets[$i] -Destination (Join-Path $cache $file) -Force
        $outputs += @{ File=$file; Hash=(Get-FileHash -LiteralPath $targets[$i]).Hash }
    }
    [IO.File]::WriteAllText($receipt, (@{ Key=$key; Outputs=$outputs } | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    . (Join-Path $root 'mods/jk-runtime/build-support/build-retention.ps1')
    Remove-BuildArtifactHistory -Directory $stage -NamePattern '^[0-9A-F]{64}$' -Keep 2 -MinimumAgeMinutes 0 -Preserve @($cache) | Out-Null
    $global:LASTEXITCODE=0
    Write-Host ('[COMPILE] {0}: {1:F3}s' -f [IO.Path]::GetFileName($output),$clock.Elapsed.TotalSeconds)
    } finally { $compilerLease.ReleaseMutex(); $compilerLease.Dispose() }
}

function Copy-ModFile([string]$Source, [string]$Destination, [string]$Hash) {
    if ([IO.File]::Exists($Destination)) {
        if (!$Hash) { $Hash = (Get-FileHash -LiteralPath $Source).Hash }
        if ($Hash -eq (Get-FileHash -LiteralPath $Destination).Hash) { return }
    }
    [IO.File]::Copy($Source,$Destination,$true)
}

# staging paths are random. the package manifest and shader compiler use file names and bytes
function Invoke-ModTool([string]$Name, [string[]]$Sources, [string[]]$Options, [string[]]$Targets, [scriptblock]$Run) {
    if ($Name -notmatch '^[\w.-]+$' -or $Name -in @('.','..')) { throw "Invalid tool name: $Name" }
    $toolRoot = Split-Path -Parent $PSScriptRoot
    $slot = Join-Path $toolRoot "build/_work/cache/tools/$Name"
    $lock = Enter-ModBuild $toolRoot "tool-$Name"
    try {
        $parts = @('tool-v1', [Environment]::Version.ToString(), [Environment]::OSVersion.VersionString) + $Options
        foreach ($source in $Sources) {
            $parts += [IO.Path]::GetFileName($source) + '|' + (Get-FileHash -LiteralPath $source -ErrorAction Stop).Hash
        }
        foreach ($target in $Targets) { $parts += [IO.Path]::GetFileName($target) }
        $identity = ConvertTo-Json -InputObject $parts -Compress
        $stamp = Join-Path $slot 'receipt.json'
        $bins = @(for ($i=0; $i -lt $Targets.Count; $i++) { Join-Path $slot "$i.bin" })
        if ($env:JK_COMPILER_REBUILD -ne '1' -and [IO.File]::Exists($stamp)) {
            try {
                $saved = [IO.File]::ReadAllText($stamp) | ConvertFrom-Json
                $hit = $saved.Input -ceq $identity -and $saved.Hashes.Count -eq $Targets.Count
                for ($i=0; $hit -and $i -lt $bins.Count; $i++) {
                    $hit = [IO.File]::Exists($bins[$i]) -and (Get-FileHash -LiteralPath $bins[$i]).Hash -eq $saved.Hashes[$i]
                }
            } catch { $hit = $false }
            if ($hit) {
                for ($i=0; $i -lt $bins.Count; $i++) { Copy-ModFile $bins[$i] $Targets[$i] $saved.Hashes[$i] }
                Write-Host "[TOOL REUSE] $Name"
                $global:LASTEXITCODE = 0
                return
            }
        }
        $global:LASTEXITCODE = 0
        & $Run
        if ($LASTEXITCODE -ne 0) { throw "$Name failed ($LASTEXITCODE)" }
        [void][IO.Directory]::CreateDirectory($slot)
        [IO.File]::Delete($stamp)
        $hashes = @(for ($i=0; $i -lt $bins.Count; $i++) {
            [IO.File]::Copy($Targets[$i],$bins[$i],$true)
            (Get-FileHash -LiteralPath $bins[$i]).Hash
        })
        [IO.File]::WriteAllText($stamp, (@{ Input=$identity; Hashes=$hashes } | ConvertTo-Json))
    } finally { $lock.ReleaseMutex(); $lock.Dispose() }
}

function Invoke-ModShader([string]$Tool, [string]$Shader, [string]$Destination) {
    $libs = @(Get-ChildItem -LiteralPath (Split-Path $Tool) -File -Filter '*.dll' | Sort-Object Name | ForEach-Object FullName)
    Invoke-ModTool ('shader-' + [IO.Path]::GetFileName($Shader)) (@($Tool,$Shader) + $libs) @('/Profile:DirectX_11') @($Destination) {
        & $Tool $Shader $Destination /Profile:DirectX_11
    }
}

# shared build environment helpers so mods don't hardcode csc/GameDir/Harmony/SharpDX copies
function Get-ModCompiler {
    if ($env:JK_CSHARP_COMPILER -and (Test-Path -LiteralPath $env:JK_CSHARP_COMPILER)) { return $env:JK_CSHARP_COMPILER }
    return 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
}

function Get-DefaultGameDir {
    if ($env:JK_GAME_DIR -and (Test-Path -LiteralPath $env:JK_GAME_DIR)) { return $env:JK_GAME_DIR }
    return 'C:\Program Files (x86)\Steam\steamapps\common\Jump King'
}

function Get-SharedHarmonyPath([string]$RepoRoot) {
    return (Join-Path $RepoRoot 'mods\jk-runtime\lib\0Harmony.dll')
}

function Copy-JumpKingRuntimeLibs([string]$GameDir, [string]$Destination) {
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    foreach ($name in @('JumpKing.exe','MonoGame.Framework.dll','LanguageJK.dll','Steamworks.NET.dll')) {
        $src = Join-Path $GameDir $name
        if (Test-Path -LiteralPath $src) { Copy-ModFile $src (Join-Path $Destination $name) }
    }
    foreach ($dll in @(Get-ChildItem -LiteralPath $GameDir -Filter 'SharpDX*.dll' -File)) {
        Copy-ModFile $dll.FullName (Join-Path $Destination $dll.Name)
    }
}
