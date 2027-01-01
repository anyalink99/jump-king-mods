param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King',
    [switch]$Graphics,
    [switch]$MappingCompatibility,
    [string]$RuntimeAssembly,
    [string]$ExpansionAssembly
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../scripts/build-stages.ps1')
$modStageRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$modStageLease = Enter-ModBuild $modStageRoot 'smooth-camera'
try {
$cameraRepo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$cameraInternal = Join-Path $cameraRepo 'build/smooth-camera/_INTERNAL'
$cameraUpload = Join-Path $cameraRepo 'build/smooth-camera/UPLOAD_TO_WORKSHOP'
$cameraCompiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$cameraRuntime = Join-Path $cameraRepo 'build/jk-runtime/UPLOAD_TO_WORKSHOP/JKRuntime.dll'
if ($RuntimeAssembly) { $cameraRuntime = (Resolve-Path -LiteralPath $RuntimeAssembly).Path }
$cameraHarmony = Join-Path $PSScriptRoot '../jk-runtime/lib/0Harmony.dll'
$cameraDependencies = @("$GameDir/JumpKing.exe", "$GameDir/MonoGame.Framework.dll", "$GameDir/LanguageJK.dll", "$GameDir/Steamworks.NET.dll", $cameraRuntime, $cameraHarmony)
foreach ($cameraFile in @($cameraCompiler) + $cameraDependencies) {
    if (-not (Test-Path -LiteralPath $cameraFile -PathType Leaf)) { throw "Missing build input: $cameraFile. Build JK Runtime first." }
}
New-Item -ItemType Directory -Force -Path $cameraInternal,$cameraUpload | Out-Null
$cameraReferences = @($cameraDependencies | ForEach-Object { "/reference:$_" })
$cameraSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
$cameraAssembly = Join-Path $cameraInternal 'SmoothCamera.Module.dll'
Invoke-ModCompiler $cameraCompiler /nologo /optimize+ /target:library /langversion:5 /nowarn:1685 "/out:$cameraAssembly" $cameraReferences $cameraSources
if ($LASTEXITCODE -ne 0) { throw 'Smooth Camera compilation failed' }
Copy-Item -LiteralPath $cameraDependencies -Destination $cameraInternal -Force
Get-ChildItem -LiteralPath $GameDir -Filter 'SharpDX*.dll' -File | Copy-Item -Destination $cameraInternal -Force
$cameraProfile = Get-ModCheckProfile
if ($cameraProfile -ne 'Build') {
    $cameraTests = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'tests') -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
    $cameraTestExe = Join-Path $cameraInternal 'SmoothCameraTests.exe'
    Invoke-ModCompiler $cameraCompiler /nologo /optimize+ /target:exe /platform:x64 /langversion:5 /nowarn:1685 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.Linq.dll "/out:$cameraTestExe" $cameraReferences $cameraSources $cameraTests
    if ($LASTEXITCODE -ne 0) { throw 'Smooth Camera test compilation failed' }
    $cameraTestArgs = @()
    if ($cameraProfile -eq 'Quick' -or (Test-ModReleaseBuild)) { $cameraTestArgs += '--quick' }
    if ($ExpansionAssembly) { $cameraTestArgs += @('--expansion', (Resolve-Path -LiteralPath $ExpansionAssembly).Path) }
    if ($MappingCompatibility) {
        $cameraMapping = Join-Path $cameraRepo 'build/mega-mapping-expansion/_INTERNAL/MegaMappingExpansion.Module.dll'
        if (-not (Test-Path -LiteralPath $cameraMapping)) { throw 'Build Mega Mapping Expansion before its camera compatibility check' }
        & $cameraTestExe --graphics $GameDir --mapping $cameraMapping @cameraTestArgs
    } elseif ($Graphics) { & $cameraTestExe --graphics $GameDir @cameraTestArgs } else { & $cameraTestExe @cameraTestArgs }
    if ($LASTEXITCODE -ne 0) { throw 'Smooth Camera checks failed' }
}
if ($RuntimeAssembly) {
    # SDK builder embeds API constants at compile time
    # compile against the selected Runtime too or this package gets another SDK's ABI
    $cameraPackageBuilder = Join-Path $cameraInternal 'CameraPackageBuilder.exe'
    Invoke-ModCompiler $cameraCompiler /nologo /target:exe /langversion:5 /nowarn:1685 "/out:$cameraPackageBuilder" $cameraReferences /reference:System.Xml.Linq.dll /reference:Microsoft.CSharp.dll (Join-Path $cameraRepo 'mods/jk-runtime/sdk/PackageBuilder.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Selected Runtime package builder compilation failed' }
    & $cameraPackageBuilder $cameraAssembly (Join-Path $cameraUpload 'SmoothCamera.dll') $GameDir $cameraHarmony
    if ($LASTEXITCODE -ne 0) { throw 'Selected Runtime camera packaging failed' }
} else {
    & (Join-Path $cameraRepo 'mods/jk-runtime/sdk/package.ps1') -Implementation $cameraAssembly -Output (Join-Path $cameraUpload 'SmoothCamera.dll') -GameDir $GameDir -References @($cameraHarmony)
}
Copy-Item -LiteralPath $cameraHarmony,(Join-Path $PSScriptRoot 'README.md'),(Join-Path $PSScriptRoot 'WORKSHOP.md'),(Join-Path $PSScriptRoot 'CHANGELOG.md'),(Join-Path $PSScriptRoot 'THIRD_PARTY_NOTICES.md') -Destination $cameraUpload -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs') -Destination $cameraUpload -Recurse -Force
$cameraLegacyGuide = Join-Path $cameraUpload 'VALIDATION.md'
if (Test-Path -LiteralPath $cameraLegacyGuide -PathType Leaf) { Remove-Item -LiteralPath $cameraLegacyGuide }
$cameraPackageTest = Join-Path $cameraInternal 'PackageTests.exe'
Invoke-ModCompiler $cameraCompiler /nologo /target:exe /langversion:5 "/out:$cameraPackageTest" "/reference:$GameDir/JumpKing.exe" (Join-Path $cameraRepo 'mods/jk-runtime/tests/PackageTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Package test compilation failed' }
& $cameraPackageTest (Join-Path $cameraInternal 'JKRuntime.dll') (Join-Path $cameraUpload 'SmoothCamera.dll')
if ($LASTEXITCODE -ne 0) { throw 'Smooth Camera package discovery failed' }
$cameraDlls = @(Get-ChildItem -LiteralPath $cameraUpload -Filter '*.dll' -File -Recurse)
if ($cameraDlls.Count -ne 2 -or @($cameraDlls | Where-Object Name -notin @('SmoothCamera.dll','0Harmony.dll')).Count -ne 0) { throw 'Unexpected release dependencies' }
Write-Host "[OK] Smooth Camera package: $cameraUpload"
} finally { $modStageLease.ReleaseMutex(); $modStageLease.Dispose() }
