param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King'
)
$ErrorActionPreference = 'Stop'
$RuntimeRoot = $PSScriptRoot
$RepoRoot = (Resolve-Path (Join-Path $RuntimeRoot '..\..')).Path
. (Join-Path $RepoRoot 'scripts/build-stages.ps1')
$Compiler = Get-ModCompiler
$HarmonyPath = Get-SharedHarmonyPath $RepoRoot
$VenvPython = Join-Path $RepoRoot '.venv\Scripts\python.exe'
$Python = if (Test-Path -LiteralPath $VenvPython -PathType Leaf) { $VenvPython } else { 'python' }
$BuildRoot = Join-Path $RepoRoot 'build\jk-runtime'
$UploadDir = Join-Path $BuildRoot 'UPLOAD_TO_WORKSHOP'
$InternalDir = Join-Path $BuildRoot '_INTERNAL'
$PublishedAssembly = Join-Path $UploadDir 'JKRuntime.dll'
$JumpKing = Join-Path $GameDir 'JumpKing.exe'
$MonoGame = Join-Path $GameDir 'MonoGame.Framework.dll'
$Language = Join-Path $GameDir 'LanguageJK.dll'
$Steamworks = Join-Path $GameDir 'Steamworks.NET.dll'
$SessionVariable = Get-Variable -Name JKModBuildSession -Scope Global -ErrorAction SilentlyContinue
$Session = if ($SessionVariable) { $SessionVariable.Value } else { $null }
if ($Session -and $Session.RuntimeReady -eq "$RepoRoot|$GameDir") {
    $global:LASTEXITCODE = 0
    return
}
$runtimeBuildLease = Enter-ModBuild $RepoRoot 'jk-runtime'
. (Join-Path $RuntimeRoot 'build-support/build-retention.ps1')
$ValidationDirectory = $null
$profileName = Get-ModCheckProfile
$deepChecks = $profileName -in @('Release','Full') -and !(Test-ModReleaseBuild)
$dependencyOnly = $Session -and $Session.Dependency
try {
foreach ($required in @($Compiler, $JumpKing, $MonoGame, $Language, $Steamworks)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing build input: $required" }
}
$StableInternal = $InternalDir
$InternalDir = Join-Path $StableInternal ('validation\' + [Guid]::NewGuid().ToString('N'))
$ValidationDirectory = $InternalDir
New-Item -ItemType Directory -Force -Path $InternalDir | Out-Null
$Assembly = Join-Path $InternalDir 'JKRuntime.dll'
$CompatAssembly = Join-Path $InternalDir 'JKRuntime.Compat.dll'
$InspectorAssembly = Join-Path $InternalDir 'JKRuntime.Inspector.dll'
$Sources = @(Get-ChildItem -LiteralPath (Join-Path $RuntimeRoot 'src') -Filter '*.cs' -File -Recurse |
    Sort-Object FullName | ForEach-Object FullName)
$CompatSources = @(Get-ChildItem -LiteralPath (Join-Path $RuntimeRoot 'compat') -Filter '*.cs' -File -Recurse |
    Sort-Object FullName | ForEach-Object FullName)
$InspectorSources = @(Get-ChildItem -LiteralPath (Join-Path $RuntimeRoot 'inspector') -Filter '*.cs' -File -Recurse |
    Sort-Object FullName | ForEach-Object FullName)
$References = @("/reference:$JumpKing", "/reference:$MonoGame", "/reference:$Language", '/reference:System.Web.Extensions.dll', '/reference:System.Xml.Linq.dll', '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll')
$Resources = @("/resource:$(Join-Path $RepoRoot 'docs\modding\block-registry\catalog.json'),JKRuntime.BlockCatalog.json")
& (Join-Path $RuntimeRoot 'build-support/build-pixel-filter.ps1') -Output (Join-Path $InternalDir 'PixelScale.mgfxo')
$Resources += "/resource:$(Join-Path $InternalDir 'PixelScale.mgfxo'),JKRuntime.PixelScale.mgfxo"
$PackedCatalog = Join-Path $InternalDir 'BlockCatalog.bin'
& $Python (Join-Path $RuntimeRoot 'build-support/build_block_catalog.py') (Join-Path $RepoRoot 'docs/modding/block-registry/catalog.json') $PackedCatalog
if ($LASTEXITCODE -ne 0) { throw 'Block catalogue packing failed' }
$Resources += "/resource:$PackedCatalog,JKRuntime.BlockCatalog.bin"
Invoke-ModCompiler $Compiler /nologo /optimize+ /target:library /langversion:5 /nowarn:1591 "/doc:$(Join-Path $InternalDir 'JKRuntime.xml')" "/out:$Assembly" $References $Resources $Sources
if ($LASTEXITCODE -ne 0) { throw 'JK Runtime compilation failed' }
Invoke-ModCompiler $Compiler /nologo /optimize+ /target:library /langversion:5 /nowarn:1591 "/out:$CompatAssembly" $References "/reference:$Assembly" $CompatSources
if ($LASTEXITCODE -ne 0) { throw 'JK Runtime Compat compilation failed' }
Invoke-ModCompiler $Compiler /nologo /optimize+ /target:library /langversion:5 /nowarn:1591 "/out:$InspectorAssembly" $References "/reference:$Assembly" $InspectorSources
if ($LASTEXITCODE -ne 0) { throw 'JK Runtime Inspector compilation failed' }
Copy-JumpKingRuntimeLibs $GameDir $InternalDir
Invoke-ModCompiler $Compiler /nologo /target:exe /langversion:5 "/out:$(Join-Path $InternalDir 'PackageBuilder.exe')" $References "/reference:$Assembly" /reference:Microsoft.CSharp.dll (Join-Path $RuntimeRoot 'sdk\PackageBuilder.cs')
if ($LASTEXITCODE -ne 0) { throw 'Runtime SDK packaging tool failed' }
Invoke-ModCompiler $Compiler /nologo /target:exe /langversion:5 "/out:$(Join-Path $InternalDir 'ApiSurface.exe')" (Join-Path $RuntimeRoot 'build-support\ApiSurface.cs')
if ($LASTEXITCODE -ne 0) { throw 'API surface verifier compilation failed' }
$apiSource = Get-Content -LiteralPath (Join-Path $RuntimeRoot 'src/Runtime/RuntimeApi.cs') -Raw
$apiMajor = [regex]::Match($apiSource, 'ApiMajor\s*=\s*(\d+)').Groups[1].Value
$apiMinor = [regex]::Match($apiSource, 'ApiMinor\s*=\s*(\d+)').Groups[1].Value
$snapshots = @(Get-ChildItem -LiteralPath (Join-Path $RuntimeRoot 'tests') -Filter "api-$apiMajor.*.txt" -File | Sort-Object Name | ForEach-Object FullName)
if (-not ($snapshots | Where-Object { [IO.Path]::GetFileName($_) -match "^api-$apiMajor\.$apiMinor(\.txt|-additions\.txt)$" })) {
    throw "Missing ABI snapshot for API $apiMajor.$apiMinor under mods/jk-runtime/tests/"
}
& (Join-Path $InternalDir 'ApiSurface.exe') $Assembly $GameDir @snapshots
if ($LASTEXITCODE -ne 0) { throw 'Runtime compatibility check failed' }
if ($profileName -ne 'Build') {
    # one host for all probes, including map policies used by the handbook checker
    $quickSuites = @(
        'SettingsFileTests','LifecycleSafetyTests','PreparationTests','RuntimeTests'
        'MapTopologyTests','MapFilesTests'
    )
    $releaseSuites = @(
        'UiTests','DiscoveryTests','OwnedPatchesTests','ReliabilityTests'
        'MapPolicyTests','InteropTests','PlayerUpdatesTests','BindingActivationTests'
        'WorldRuntimeTests','PackageImagesTests','HostLifetimeTests','MotionObservationTests'
    )
    $auditSuites = @(
        'MenuTreeSessionTests','BindingPageTests','TextEntryTests','FoundationTests'
        'BackgroundWorkTests','NativePerformanceTests','RunModifierTests','MouseInputTests'
        'SharedKeyboardTests','PointerTests','SimulationTests','GeometryMechanicTests'
        'ExtensibilityTests','JumpSlotTests','PerformanceDiagnosticsTests','MapMechanicTests'
        'UiPageSessionTests','ManagerMapTests','ParticleTests','VisualGeometryTests'
        'AppearanceTests','ActorVisualTests','DebugJumpPromptTests','CameraTargetTests'
        'ModalInputTests','BlockCatalogTests','IntroPreviewTests'
    )
    $Suites = $quickSuites + $releaseSuites + $auditSuites
    $activeSuites = $quickSuites
    if ($deepChecks) { $activeSuites += $releaseSuites }
    elseif ($profileName -eq 'Release') { $activeSuites += @('DiscoveryTests','OwnedPatchesTests','PackageImagesTests') }
    if ($profileName -eq 'Full') { $activeSuites += $auditSuites }
    $TestSources = @($Suites | ForEach-Object { Join-Path $RuntimeRoot "tests\$_.cs" })
    $TestSources += Join-Path $RuntimeRoot 'tests/MotionPatchTests.cs'
    $TestSources += Join-Path $RuntimeRoot 'tests/HarmonyLogTests.cs'
    $TestSources += Join-Path $RuntimeRoot 'tests/HarmonyLogGuardTests.cs'
    $InteropFixture = Join-Path $InternalDir 'InteropProvider.dll'
    Invoke-ModCompiler $Compiler /nologo /optimize+ /target:library /langversion:5 "/out:$InteropFixture" $References (Join-Path $RuntimeRoot 'tests/InteropProvider.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Independent interop provider compilation failed' }
    foreach ($Variant in @('first', 'second')) {
        $ImageFixtureDirectory = Join-Path $InternalDir "package-image-fixtures/$Variant"
        New-Item -ItemType Directory -Force -Path $ImageFixtureDirectory | Out-Null
        $ImageDefines = if ($Variant -eq 'second') { '/define:ALTERNATE' } else { '/define:ORIGINAL' }
        Invoke-ModCompiler $Compiler /nologo /optimize+ /target:library $ImageDefines "/out:$(Join-Path $ImageFixtureDirectory 'PackageImageFixture.dll')" (Join-Path $RuntimeRoot 'tests/PackageImageFixture.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Package image fixture compilation failed' }
    }
    $TestExecutable = Join-Path $InternalDir 'RuntimeChecks.exe'
    Invoke-ModCompiler $Compiler /nologo /optimize+ /target:exe /langversion:5 /define:JKRUNTIME_INLINE_COMPAT /main:JKRuntime.TestHost "/out:$TestExecutable" "/reference:$InteropFixture" $References $Resources $Sources $CompatSources $TestSources (Join-Path $RuntimeRoot 'tests/TestHost.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Runtime checks compilation failed' }
    foreach ($suite in $activeSuites) {
        $MainType = if ($suite -eq 'UiTests') { 'JKRuntime.UI.UiTests' } else { 'JKRuntime.' + $suite }
        $SuiteClock = [Diagnostics.Stopwatch]::StartNew()
        [string[]]$SuiteArguments = @(if ($suite -in @('PerformanceDiagnosticsTests', 'OwnedPatchesTests', 'NativePerformanceTests', 'MotionObservationTests', 'InteropTests', 'MapMechanicTests', 'AppearanceTests', 'PlayerUpdatesTests', 'DebugJumpPromptTests', 'BindingActivationTests', 'WorldRuntimeTests')) { $HarmonyPath })
        if ($suite -eq 'IntroPreviewTests') { $SuiteArguments = @($HarmonyPath) }
        if ($suite -eq 'MapTopologyTests' -and !$deepChecks) { $SuiteArguments = @('--quick') }
        & $TestExecutable $MainType @SuiteArguments
        if ($LASTEXITCODE -ne 0) { throw "$suite failed" }
        if ($suite -eq 'LifecycleSafetyTests') {
            & $TestExecutable $MainType drain
            if ($LASTEXITCODE -ne 0) { throw 'Command failure/cancellation isolation failed' }
        }
        Write-Host ('[TIME] Runtime/{0}: {1:F3}s' -f $suite, $SuiteClock.Elapsed.TotalSeconds)
    }
}
if ($deepChecks) {
    foreach ($Mode in @('early','late','healthy','capped','custom')) {
        & $TestExecutable 'JKRuntime.HarmonyLogGuardTests' $HarmonyPath $Mode
        if ($LASTEXITCODE -ne 0) { throw "Early Harmony logging guard failed: $Mode" }
    }
    & (Join-Path $RuntimeRoot 'verify-inspector.ps1') -GameDir $GameDir
}
if ($profileName -eq 'Full') {
    & $Python (Join-Path $RuntimeRoot 'tests/test_gimmick_audit.py')
    if ($LASTEXITCODE -ne 0) { throw 'Inspector audit tests failed' }
    Invoke-ModCompiler $Compiler /nologo /target:library /langversion:5 "/out:$(Join-Path $InternalDir 'RuntimeExample.Module.dll')" $References "/reference:$Assembly" (Join-Path $RuntimeRoot 'examples\RuntimeExample.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Runtime SDK example failed' }
    Invoke-ModCompiler $Compiler /nologo /target:library /langversion:5 "/out:$(Join-Path $InternalDir 'UIExample.Module.dll')" $References "/reference:$Assembly" (Join-Path $RuntimeRoot 'examples\ExampleIntegration.cs')
    if ($LASTEXITCODE -ne 0) { throw 'UIApi+ SDK example failed' }
    Invoke-ModCompiler $Compiler /nologo /target:library /langversion:5 "/out:$(Join-Path $InternalDir 'UiPageExample.dll')" $References "/reference:$Assembly" (Join-Path $RuntimeRoot 'examples/ScopedPageExample.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Scoped UI page example failed' }
    foreach ($Example in @('PreparationExample', 'StateExample', 'UiModExample', 'MotionObservationExample', 'InteropExample', 'ParticleExample', 'PresentationExample', 'GraphicsExample', 'CommonEffectsExample', 'WorldExample', 'CameraShotExample', 'JumpPromptExample')) {
        Invoke-ModCompiler $Compiler /nologo /target:library /langversion:5 "/out:$(Join-Path $InternalDir ($Example + '.Module.dll'))" $References "/reference:$Assembly" (Join-Path $RuntimeRoot "examples\$Example.cs")
        if ($LASTEXITCODE -ne 0) { throw "$Example compilation failed" }
    }
    $DocumentationExamples = @((Join-Path $RuntimeRoot 'examples\PreparationExample.cs'), (Join-Path $RuntimeRoot 'examples\StateExample.cs'))
    Invoke-ModCompiler $Compiler /nologo /target:exe /langversion:5 /main:JKRuntime.DocumentationExamplesTests "/out:$(Join-Path $InternalDir 'DocumentationExamplesTests.exe')" $References $Resources $Sources $DocumentationExamples (Join-Path $RuntimeRoot 'tests\DocumentationExamplesTests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Documentation examples tests compilation failed' }
    & (Join-Path $InternalDir 'DocumentationExamplesTests.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Documentation examples tests failed' }
    foreach ($Example in @('RuntimeExample','UIExample','PreparationExample','StateExample','UiModExample')) {
        & (Join-Path $InternalDir 'PackageBuilder.exe') (Join-Path $InternalDir ($Example+'.Module.dll')) (Join-Path $InternalDir ($Example+'.dll')) $GameDir
        if ($LASTEXITCODE -ne 0) { throw "$Example SDK packaging failed" }
    }
}
if (Test-Path -LiteralPath (Join-Path $UploadDir '0Harmony.dll')) { throw 'Unexpected Harmony in runtime payload' }
$SdkDirectory = Join-Path $InternalDir 'SDK'
$reuseSdk = $false
if (!$dependencyOnly) {
    . (Join-Path $RepoRoot 'scripts/mod-build-cache.ps1')
    $sdkRecord = Join-Path $BuildRoot '_INTERNAL/sdk-cache.json'
    $sdkTarget = Join-Path $BuildRoot 'SDK'
    $sdkInputs = @($RuntimeRoot,$Compiler,$JumpKing,$MonoGame,$Language,$Steamworks)
    $sdkKey = (Get-ModContentKey $sdkInputs) + (Get-FileHash -LiteralPath $Assembly).Hash + (Get-FileHash -LiteralPath (Join-Path $InternalDir 'PackageBuilder.exe')).Hash + (Get-FileHash -LiteralPath (Join-Path $InternalDir 'JKRuntime.xml')).Hash
    $reuseSdk = !$deepChecks -and $env:JK_COMPILER_REBUILD -ne '1' -and (Read-ModStageRecord $sdkRecord $sdkKey @($sdkTarget))
}
if (!$dependencyOnly -and !$reuseSdk) {
New-Item -ItemType Directory -Force -Path $SdkDirectory | Out-Null
Copy-Item -LiteralPath $Assembly,(Join-Path $InternalDir 'JKRuntime.xml'),(Join-Path $InternalDir 'PackageBuilder.exe') -Destination $SdkDirectory -Force
Get-ChildItem -LiteralPath (Join-Path $RuntimeRoot 'sdk\template') -File | Copy-Item -Destination $SdkDirectory -Force
$SdkReadmePath = Join-Path $SdkDirectory 'README.md'
# the handbook sits beside the exported template, two folders above its source
$SdkReadme = [IO.File]::ReadAllText($SdkReadmePath).Replace('](../../docs/', '](docs/')
[IO.File]::WriteAllText($SdkReadmePath, $SdkReadme, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $RuntimeRoot 'examples\UiModExample.cs') -Destination (Join-Path $SdkDirectory 'ModEntry.cs')
Copy-Item -LiteralPath (Join-Path $RuntimeRoot 'docs') -Destination $SdkDirectory -Recurse -Force
Copy-Item -LiteralPath (Join-Path $RuntimeRoot 'examples/ScopedPageExample.cs') -Destination $SdkDirectory -Force
Copy-Item -LiteralPath (Join-Path $RuntimeRoot 'examples') -Destination $SdkDirectory -Recurse -Force
Copy-Item -LiteralPath (Join-Path $RuntimeRoot 'CHANGELOG.md') -Destination $SdkDirectory -Force
Invoke-ModCompiler $Compiler /nologo /target:exe /langversion:5 /reference:System.Web.Extensions.dll /reference:System.Xml.Linq.dll "/out:$(Join-Path $InternalDir 'DocumentationIndex.exe')" (Join-Path $RuntimeRoot 'build-support\DocumentationIndex.cs')
if ($LASTEXITCODE -ne 0) { throw 'Documentation index compilation failed' }
$DocumentationIndex = Join-Path $InternalDir 'public-api.json'
& (Join-Path $InternalDir 'DocumentationIndex.exe') $Assembly $GameDir (Join-Path $InternalDir 'JKRuntime.xml') $DocumentationIndex
if ($LASTEXITCODE -ne 0) { throw 'Documentation reflection failed' }
$docOptions = @(if (!$deepChecks) { '--index-only' })
& $Python (Join-Path $RepoRoot 'scripts\lib\check_docs.py') --source $RuntimeRoot --sdk $SdkDirectory --api-index $DocumentationIndex @docOptions
if ($LASTEXITCODE -ne 0) { throw 'Source/SDK documentation validation failed' }
if ($profileName -eq 'Full') {
    & $Python (Join-Path $RuntimeRoot 'tests/test_docs.py')
    if ($LASTEXITCODE -ne 0) { throw 'Documentation verifier tests failed' }
    $MigrationOutput = Join-Path $BuildRoot ('_INTERNAL/example-' + [Guid]::NewGuid().ToString('N'))
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $SdkDirectory 'examples/less-auto-equipping/build.ps1') -SdkDirectory $SdkDirectory -GameDir $GameDir -HarmonyPath $HarmonyPath -OutputDirectory $MigrationOutput
    if ($LASTEXITCODE -ne 0) { throw 'Detached LessAutoEquipping migration example failed' }
    $SdkSmoke = Join-Path $InternalDir 'SDKSmoke'
    New-Item -ItemType Directory -Force -Path $SdkSmoke | Out-Null
    Get-ChildItem -LiteralPath $SdkDirectory -File | Copy-Item -Destination $SdkSmoke -Force
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $SdkSmoke 'build.ps1') -GameDir $GameDir
    if ($LASTEXITCODE -ne 0) { throw 'Standalone SDK example failed' }
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $RuntimeRoot 'tests\PublishBuildTests.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Publication safety checks failed' }
}
}
$Hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $Assembly).Hash.ToLowerInvariant()
# keep diagnostic history and backups, only replace stable outputs with verified tool files
Get-ChildItem -LiteralPath $InternalDir -File | ForEach-Object { Copy-ModFile $_.FullName (Join-Path $StableInternal $_.Name) }
. (Join-Path $RuntimeRoot 'build-support\publish-build.ps1')
Publish-RuntimeBuild -BuildRoot $BuildRoot -CandidateDll $Assembly -CandidateSdk $SdkDirectory -CompanionDlls @($CompatAssembly, $InspectorAssembly) -DllOnly:($dependencyOnly -or $reuseSdk)
if (!$dependencyOnly -and !$reuseSdk) { Write-ModStageRecord $sdkRecord $sdkKey @($sdkTarget) }
if ($reuseSdk) { Write-Host '[REUSE] Verified Runtime SDK' }
Write-Host "[OK] JK Runtime 3.1 (+ Compat + Inspector): $PublishedAssembly"
Write-Host "[OK] SHA-256: $Hash"
if ($profileName -eq 'Full') {
    & (Join-Path $RuntimeRoot 'tests/BuildRetention.Tests.ps1')
    & $Python (Join-Path $RuntimeRoot 'tests/test_history_maintenance.py')
    if ($LASTEXITCODE -ne 0) { throw 'Backup and log history checks failed' }
}
} finally {
    if ($ValidationDirectory -and (Test-Path -LiteralPath $ValidationDirectory -PathType Container)) {
        [IO.File]::WriteAllText((Join-Path $ValidationDirectory '.build-complete'), '')
    }
    if ($ValidationDirectory) { Remove-WorkspaceBuildHistory -Component Runtime -Preserve @($ValidationDirectory) | Out-Null }
    $runtimeBuildLease.ReleaseMutex(); $runtimeBuildLease.Dispose()
}
