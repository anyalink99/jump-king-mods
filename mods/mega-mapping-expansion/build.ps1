param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King', [switch]$Handbook, [switch]$SceneSmoke, [string]$SceneRoot, [string]$Focus)
$ErrorActionPreference = 'Stop'
$modRoot = $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $modRoot '..\..')).Path
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$buildRoot = Join-Path $repoRoot 'build\mega-mapping-expansion'
$internal = Join-Path $buildRoot '_INTERNAL'
$uploadFinal = Join-Path $buildRoot 'UPLOAD_TO_WORKSHOP'
$upload = Join-Path $internal ('package-' + [Guid]::NewGuid().ToString('N'))
$runtime = Join-Path $repoRoot 'build\jk-runtime\UPLOAD_TO_WORKSHOP\JKRuntime.dll'
$harmony = Join-Path $repoRoot 'mods\jk-runtime\lib\0Harmony.dll'
$sample = Join-Path $modRoot 'examples\minimal'
. (Join-Path $repoRoot 'scripts/build-stages.ps1')
$mappingBuildLease = Enter-ModBuild $repoRoot 'mega-mapping-expansion'
. (Join-Path $repoRoot 'mods/jk-runtime/build-support/build-retention.ps1')
$mappingProfile = Get-ModCheckProfile
$mappingDeep = $mappingProfile -in @('Release','Full') -or $Handbook
$mappingAudit = $mappingDeep -and !(Test-ModReleaseBuild)
$testWork = $null
$kit = $null
try {
& (Join-Path $repoRoot 'mods\jk-runtime\build.ps1') -GameDir $GameDir
if ($LASTEXITCODE -ne 0) { throw 'JK Runtime dependency build failed' }
foreach ($required in @($compiler,"$GameDir\JumpKing.exe","$GameDir\MonoGame.Framework.dll","$GameDir\LanguageJK.dll",$runtime,$harmony)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Required build input is missing: $required" }
}
New-Item -ItemType Directory -Force -Path $internal,$upload | Out-Null
$platformDefault = Join-Path $modRoot 'assets/platforms/default.png'
foreach ($assetRoot in @($internal,$upload)) {
    $assetTarget = Join-Path $assetRoot 'assets/platforms'
    New-Item -ItemType Directory -Force -Path $assetTarget | Out-Null
    Copy-Item -LiteralPath $platformDefault -Destination $assetTarget
}
$api = Join-Path $internal 'MegaMappingApi.dll'
$mediaApi = Join-Path $internal 'MegaMappingMediaApi.dll'
Invoke-ModCompiler $compiler /nologo /target:library /langversion:5 "/out:$mediaApi" (Join-Path $modRoot 'api/MediaApi.cs')
if ($LASTEXITCODE -ne 0) { throw 'Mapping media API contract compilation failed' }
Invoke-ModCompiler $compiler /nologo /target:library /langversion:5 /nowarn:1591 "/out:$api" "/doc:$(Join-Path $internal 'MegaMappingApi.xml')" (Join-Path $modRoot 'api/MappingApi.cs') (Join-Path $modRoot 'api/SceneValues.cs') (Join-Path $modRoot 'api/SceneApi.cs')
if ($LASTEXITCODE -ne 0) { throw 'Mapping API contract compilation failed' }
if ($mappingProfile -ne 'Build') {
    $consumer = Join-Path $internal 'SceneExample.dll'
    Invoke-ModCompiler $compiler /nologo /target:library /langversion:5 "/out:$consumer" "/reference:$api" (Join-Path $modRoot 'api/SceneExample.cs')
    if ($LASTEXITCODE -ne 0) { throw 'External Mapping API consumer compilation failed' }
}
$sources = @(Get-ChildItem -LiteralPath (Join-Path $modRoot 'src') -Recurse -Filter '*.cs' -File | Sort-Object FullName | ForEach-Object FullName)
$sources += Join-Path $repoRoot 'mods/jk-runtime/sdk/BoundedTextLog.cs'
$identityFile = Join-Path $internal 'compiler-identity.txt'
# the source compiler and runtime embed the same semantic compiler identity
$identityInputs = @($sources) + @(Get-ChildItem -LiteralPath (Join-Path $modRoot 'api'),(Join-Path $modRoot 'recipes') -File -Recurse | ForEach-Object FullName)
$identityHasher = [Security.Cryptography.SHA256]::Create()
try {
    # checkout line endings mustn't make matching runtime/compiler caches disagree
    $identity = (@($identityInputs | Sort-Object | ForEach-Object {
        $text = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($_)).Replace("`r`n", "`n")
        [BitConverter]::ToString($identityHasher.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '')
    }) -join '')
}
finally { $identityHasher.Dispose() }
[IO.File]::WriteAllText($identityFile,$identity)
$resources = @("/resource:$identityFile,MegaMapping.CompilerIdentity")
Get-ChildItem -LiteralPath (Join-Path $modRoot 'recipes') -Filter '*.xml' -File | Sort-Object Name | ForEach-Object {
    $resources += "/resource:$($_.FullName),MegaMapping.Recipes.$($_.Name)"
}
$implementation = Join-Path $internal 'MegaMappingExpansion.Module.dll'
$refs = @("/reference:$GameDir\JumpKing.exe","/reference:$GameDir\MonoGame.Framework.dll","/reference:$GameDir\LanguageJK.dll","/reference:System.Drawing.dll","/reference:System.Windows.Forms.dll","/reference:System.Xml.Linq.dll","/reference:$runtime","/reference:$harmony","/reference:$api","/reference:$mediaApi")
Invoke-ModCompiler $compiler /nologo /optimize+ /target:library /langversion:5 "/out:$implementation" $refs $resources $sources (Join-Path $modRoot 'build-support/ToolAccess.cs')
if ($LASTEXITCODE -ne 0) { throw 'Mega Mapping Expansion compilation failed' }
$dependencies = @("$GameDir\JumpKing.exe","$GameDir\MonoGame.Framework.dll","$GameDir\LanguageJK.dll","$GameDir\Steamworks.NET.dll",$runtime,$harmony)
$dependencies += @(Get-ChildItem -LiteralPath $GameDir -Filter 'SharpDX*.dll' -File | ForEach-Object FullName)
foreach ($dependency in $dependencies) { Copy-ModFile $dependency (Join-Path $internal ([IO.Path]::GetFileName($dependency))) }
if ($mappingProfile -ne 'Build') {
    $tests = Join-Path $internal 'MegaMappingExpansionTests.exe'
    $testSources = @(Get-ChildItem (Join-Path $modRoot 'tests') -Filter '*.cs' -Recurse | ForEach-Object FullName)
    Invoke-ModCompiler $compiler /nologo /optimize+ /target:exe /langversion:5 /main:MegaMappingExpansion.Tests "/out:$tests" "/reference:$consumer" $refs "/reference:$implementation" $testSources
    if ($LASTEXITCODE -ne 0) { throw 'Mega Mapping tests compilation failed' }
    $testWork = Join-Path $repoRoot ('build/_work/mme-tests/' + [Guid]::NewGuid().ToString('N').Substring(0,12))
    New-Item -ItemType Directory -Force -Path $testWork | Out-Null
    if ($mappingAudit) { & $tests $testWork $sample }
    elseif ($Focus) { & $tests $testWork $sample quick $Focus }
    else { & $tests $testWork $sample quick }
    [IO.File]::WriteAllText((Join-Path $testWork '.build-complete'), '')
    if ($LASTEXITCODE -ne 0) { throw 'Mega Mapping focused checks failed' }
    if ($mappingAudit) {
        $endingFixtureRoot = Join-Path $internal 'ending-provider-fixture'
        New-Item -ItemType Directory -Force -Path $endingFixtureRoot | Out-Null
        $endingFixture = Join-Path $endingFixtureRoot 'MoreEndingOptions.dll'
        $missingFixtureRoot = Join-Path $internal 'ending-missing-dependency'
        New-Item -ItemType Directory -Force -Path $missingFixtureRoot | Out-Null
        $missingFixture = Join-Path $missingFixtureRoot 'EndingFixtureDependency.dll'
        Invoke-ModCompiler $compiler /nologo /target:library "/out:$missingFixture" (Join-Path $modRoot 'build-support/fixtures/MissingDependency.cs')
        Invoke-ModCompiler $compiler /nologo /target:library /langversion:5 "/out:$endingFixture" "/reference:$missingFixture" $refs (Join-Path $modRoot 'build-support/fixtures/EndingProvider.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Synthetic ending provider failed to compile' }
        & $tests $testWork $sample ending-late $endingFixture
        if ($LASTEXITCODE -ne 0) { throw 'Late ending provider contracts failed' }
    }
}
$sceneCompiler = Join-Path $internal 'SceneCacheCompiler.exe'
Invoke-ModCompiler $compiler /nologo /optimize+ /target:exe /langversion:5 /main:MegaMappingExpansion.SceneCacheCompiler "/out:$sceneCompiler" $refs /define:EMBED_MAPPING "/reference:$implementation" "/resource:$implementation,MegaMapping.Core" (Join-Path $modRoot 'sdk\SceneCacheCompiler.cs')
if ($LASTEXITCODE -ne 0) { throw 'Scene compiler compilation failed' }
if ($mappingDeep) {
    $platformLab = Join-Path $internal 'PlatformLab.exe'
    Invoke-ModCompiler $compiler /nologo /target:exe /langversion:5 /reference:System.Drawing.dll /reference:System.Xml.Linq.dll "/out:$platformLab" (Join-Path $modRoot 'sdk/PlatformLab.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Platform lab tool compilation failed' }
    $reference = Join-Path $internal 'reference'
    . (Join-Path $repoRoot 'scripts/mod-build-cache.ps1')
    $referenceRecord = Join-Path $internal 'reference-cache.json'
    $referenceKey = Get-ModContentKey (@($sceneCompiler,$api,$mediaApi) + $dependencies)
    if ($env:JK_COMPILER_REBUILD -eq '1' -or !(Read-ModStageRecord $referenceRecord $referenceKey @($reference))) {
        & $sceneCompiler --reference $reference
        if ($LASTEXITCODE -ne 0) { throw 'Scene reference generation failed' }
        & $sceneCompiler --schema (Join-Path $reference 'scene-expanded.xsd')
        if ($LASTEXITCODE -ne 0) { throw 'Scene reference schema generation failed' }
        Write-ModStageRecord $referenceRecord $referenceKey @($reference)
    }
    # verify checked-in docs without rewriting source line endings during a build
    foreach ($document in Get-ChildItem -LiteralPath $reference -File) {
        $checkedIn = Join-Path (Join-Path $modRoot 'reference') $document.Name
        if (-not (Test-Path -LiteralPath $checkedIn) -or
            [IO.File]::ReadAllText($checkedIn).Replace("`r`n","`n") -cne [IO.File]::ReadAllText($document.FullName).Replace("`r`n","`n")) {
            throw "Scene reference is stale: $checkedIn. Refresh it with SceneCompiler --reference / --schema."
        }
    }
}
& (Join-Path $repoRoot 'mods\jk-runtime\sdk\package.ps1') -Implementation $implementation -Output (Join-Path $upload 'MegaMappingExpansion.dll') -GameDir $GameDir -References @($harmony,$api,$mediaApi) -SharedReferences @('MegaMappingApi','MegaMappingMediaApi')
if ($LASTEXITCODE -ne 0) { throw 'Mega Mapping package failed' }
Copy-Item -LiteralPath $harmony,$api,$mediaApi,(Join-Path $modRoot 'THIRD_PARTY_NOTICES.md') -Destination $upload -Force
if ($SceneSmoke) {
    if (-not $SceneRoot) { throw 'SceneSmoke requires an explicit SceneRoot in the construction format' }
    & $sceneCompiler --validate $SceneRoot
    if ($LASTEXITCODE -ne 0) { throw 'Construction scene validation failed' }
}
if ($mappingDeep) {
    $kitFinal = Join-Path $buildRoot 'AUTHORING_KIT\minimal'
    $kit = Join-Path $internal ('kit-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $kit | Out-Null
    Get-ChildItem -LiteralPath $sample -Force | Copy-Item -Destination $kit -Recurse -Force
    $kitDocs = Join-Path $kit 'docs'
    Copy-Item -LiteralPath (Join-Path $modRoot 'docs') -Destination $kitDocs -Recurse
    Copy-Item -LiteralPath (Join-Path $modRoot 'THIRD_PARTY_NOTICES.md') -Destination $kit
    # the source entry is in sdk/, the exported entry sits at the kit root
    $kitReadme = (Get-Content -LiteralPath (Join-Path $modRoot 'sdk/README.md') -Raw).Replace('](../', '](')
    [IO.File]::WriteAllText((Join-Path $kit 'README.md'), $kitReadme, [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $reference -Destination $kit -Recurse
    Copy-Item -LiteralPath (Join-Path $modRoot 'api') -Destination $kit -Recurse
    $kitExamples = Join-Path $kit 'examples'
    New-Item -ItemType Directory -Path $kitExamples | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $modRoot 'examples') -Force | Copy-Item -Destination $kitExamples -Recurse
    Copy-Item -LiteralPath (Join-Path $modRoot 'recipes') -Destination $kit -Recurse
    $kitSdk = Join-Path $kit 'sdk'
    New-Item -ItemType Directory -Path $kitSdk | Out-Null
    Copy-Item -LiteralPath $api,$mediaApi,(Join-Path $internal 'MegaMappingApi.xml'),(Join-Path $modRoot 'api/SceneExample.cs'),(Join-Path $modRoot 'api/ModuleExample.cs') -Destination $kitSdk
    Copy-Item -LiteralPath $platformLab,(Join-Path $modRoot 'sdk/PlatformLab.cs') -Destination $kitSdk
    Copy-Item -LiteralPath (Join-Path $reference 'scene-expanded.xsd') -Destination $kit
    & $sceneCompiler --validate $kit
    if ($LASTEXITCODE -ne 0) { throw 'Minimal kit validation failed' }
    if ($Handbook -or $mappingProfile -eq 'Full') {
        & (Join-Path $modRoot 'check-docs.ps1') -DocumentationRoot $kit
        if ($LASTEXITCODE -ne 0) { throw 'Authoring handbook and examples failed validation' }
    }
}
# publish complete outputs only, keep the previous versions recoverable locally
$moved = @()
try {
    $pairs = ,@($upload,$uploadFinal)
    if ($mappingDeep) { $pairs += ,@($kit,$kitFinal) }
    foreach ($pair in $pairs) {
        $source = [IO.Path]::GetFullPath($pair[0]); $destination = [IO.Path]::GetFullPath($pair[1])
        foreach ($path in @($source,$destination)) {
            if (-not $path.StartsWith($buildRoot + '\',[StringComparison]::OrdinalIgnoreCase)) { throw "Unsafe package path: $path" }
        }
        $previous = $null
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
        if (Test-Path -LiteralPath $destination) {
            $previous = Join-Path $internal ('previous-output-' + [Guid]::NewGuid().ToString('N'))
            Move-Item -LiteralPath $destination -Destination $previous
        }
        $moved += [pscustomobject]@{ Source=$source; Destination=$destination; Previous=$previous }
        Move-Item -LiteralPath $source -Destination $destination
    }
}
catch {
    [array]::Reverse($moved)
    foreach ($item in $moved) {
        if (Test-Path -LiteralPath $item.Destination) { Move-Item -LiteralPath $item.Destination -Destination $item.Source }
        if ($item.Previous) { Move-Item -LiteralPath $item.Previous -Destination $item.Destination }
    }
    throw
}
Write-Host "[OK] MME $mappingProfile package and scene compiler. Authoring kit refreshed: $mappingDeep"
} finally {
    $preserveHistory = @($upload,$kit,$testWork | Where-Object { $_ })
    Remove-WorkspaceBuildHistory -Component Mapping -Preserve $preserveHistory | Out-Null
    $mappingBuildLease.ReleaseMutex(); $mappingBuildLease.Dispose()
}
