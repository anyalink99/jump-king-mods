param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King',
    [string]$WorldsmithDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King Workshop',
    [switch]$DownloadedPackageChecks,
    [switch]$SkipPortablePromotion,
    [switch]$SideBySide
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$framework = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
. (Join-Path $repo 'mods/jk-runtime/build-support/build-retention.ps1')
. (Join-Path $repo 'scripts/build-stages.ps1')
$csc = Get-ModCompiler
$buildRoot = Join-Path $repo 'build/_work/worldsmith-extension'
$outputRoot = Join-Path $repo 'build/worldsmith-extension'
$package = Join-Path $buildRoot ('package-' + [Guid]::NewGuid().ToString('N'))
$settingsSource = Join-Path $outputRoot 'PORTABLE'
$portable = if ($SideBySide) { Join-Path $outputRoot 'PORTABLE-NEXT' } else { $settingsSource }
$harmony = Get-SharedHarmonyPath $repo
$mapping = Join-Path $repo 'build/mega-mapping-expansion/_INTERNAL'
$editorProfile = Get-ModCheckProfile
$editorDeep = $editorProfile -in @('Release','Full') -or $DownloadedPackageChecks
Remove-WorkspaceBuildHistory -Component Worldsmith | Out-Null
try {
foreach ($file in @($csc,$harmony,"$WorldsmithDir/JKWorldsmith.exe","$WorldsmithDir/Steamworks.NET.dll","$mapping/SceneCacheCompiler.exe")) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Missing build input: $file. Build mega-mapping-expansion first and provide -WorldsmithDir for the editor." }
}
New-Item -ItemType Directory -Force -Path $package,"$package/mapping" | Out-Null

$updateRefs = @('/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
$wpfRefs = @('PresentationFramework','PresentationCore','WindowsBase') | ForEach-Object { "/r:$framework/WPF/$_.dll" }

# 1. WorldsmithExtension.Core.dll — shared engine-free domain, build, layout, MME schema & packaging library
$coreRel = @(
    'Authoring/LegacyCollision.cs',
    'Bootstrap/CoreAssemblyInfo.cs',
    'Bootstrap/InterfaceLanguage.cs',
    'Bootstrap/ReleaseInfo.cs',
    'Building/BuildLedger.cs',
    'Building/BuildPlan.cs',
    'Building/BuildReceipt.cs',
    'Building/Collision.cs',
    'Building/CollisionPreview.cs',
    'Building/Layout.cs',
    'Building/ModPackage.cs',
    'Building/NativeObjects.cs',
    'Building/PlacementCatalog.cs',
    'Building/PlatformAuthoring.cs',
    'Building/PlayCompression.cs',
    'Building/PlayLayout.cs',
    'Building/PlayPng.cs',
    'Building/RoomEditing.cs',
    'Building/SceneLogic.cs',
    'Building/ScenePlacements.cs',
    'Building/TransitionAuthoring.cs',
    'Infrastructure/ErrorDetails.cs',
    'Infrastructure/Files.cs',
    'Infrastructure/GeneratedHistory.cs',
    'Infrastructure/Operations.cs',
    'Infrastructure/SteamInstallations.cs',
    'Infrastructure/WorkerProcess.cs',
    'Infrastructure/XmlSafety.cs',
    'Native/NativeMembers.cs',
    'News/NewsFeed.cs',
    'Project/ModInstallation.cs',
    'Project/PackedAssets.cs',
    'Project/ProjectFormat.cs',
    'Project/TestBuild.cs',
    'Updates/PackageManifest.cs',
    'Updates/Updates.cs',
    'Workshop/Publisher.cs',
    'Workshop/PublishSession.cs',
    'Workshop/WorkshopLibrary.cs'
)
$coreSources = @($coreRel | ForEach-Object { Join-Path "$PSScriptRoot/src" $_ })
$coreSources += Join-Path $repo 'mods/jk-runtime/sdk/BoundedTextLog.cs'
$mmeShared = @(
    'Authoring/MapLayout','Authoring/MappingFiles','Authoring/CollisionXnb','Authoring/PaintedAreas',
    'Authoring/MovingPlatformPlan','Authoring/PlatformImageScan','Authoring/TransitionPlan','Authoring/TransitionSelection',
    'Physics/PhysicsSettings','Simulation/PlatformMotion','Simulation/ScenicMath','Authoring/PlacementPresets'
) | ForEach-Object { Join-Path $repo "mods/mega-mapping-expansion/src/$_.cs" }
$coreSources += $mmeShared
$coreRefs = @('/r:System.Drawing.dll','/r:System.Xml.Linq.dll','/r:System.ServiceModel.dll','/r:System.Windows.Forms.dll',"/r:$WorldsmithDir/Steamworks.NET.dll") + $updateRefs
$coreDll = "$package/WorldsmithExtension.Core.dll"
Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /target:library /platform:x64 /langversion:5 /optimize+ "/out:$coreDll" $coreRefs $coreSources
if ($LASTEXITCODE -ne 0) { throw 'Core library compilation failed' }

# 2. WorldsmithExtension.Classic.dll — isolated Classic Worldsmith patches, UI windows & host engine
$coreSet = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($p in $coreSources) { [void]$coreSet.Add((Resolve-Path -LiteralPath $p).Path) }
[void]$coreSet.Add((Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'src/Bootstrap/Launcher.cs')).Path)
$classicSources = @(Get-ChildItem "$PSScriptRoot/src" -Recurse -File -Filter '*.cs' | Where-Object { -not $coreSet.Contains($_.FullName) } | Sort-Object FullName | ForEach-Object FullName)
$classicSources += Join-Path $PSScriptRoot 'src/Bootstrap/ReleaseInfo.cs'
$classicRefs = @('/r:System.Drawing.dll','/r:System.Xml.Linq.dll','/r:System.ServiceModel.dll','/r:System.Xaml.dll','/r:System.Windows.Forms.dll',"/r:$WorldsmithDir/Steamworks.NET.dll","/r:$harmony","/r:$coreDll") + $wpfRefs + $updateRefs
$classicDll = "$package/WorldsmithExtension.Classic.dll"
Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /target:library /platform:x64 /langversion:5 /optimize+ "/out:$classicDll" $classicRefs $classicSources
if ($LASTEXITCODE -ne 0) { throw 'Classic library compilation failed' }

# 3. Thin Launcher (GUI) & Worker (Console) referencing Core.dll directly
$launcherSources = @((Join-Path $PSScriptRoot 'src/Bootstrap/Launcher.cs'), (Join-Path $PSScriptRoot 'src/Bootstrap/ReleaseInfo.cs'))
$launcherRefs = @('/r:System.Windows.Forms.dll',"/r:$coreDll")
Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /target:winexe /platform:x64 /langversion:5 /optimize+ "/out:$package/WorldsmithExtension.exe" $launcherRefs $launcherSources
if ($LASTEXITCODE -ne 0) { throw 'Launcher compilation failed' }
Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /target:exe /platform:x64 /langversion:5 /optimize+ "/out:$package/WorldsmithExtension.Worker.exe" $launcherRefs $launcherSources
if ($LASTEXITCODE -ne 0) { throw 'Worker compilation failed' }

Copy-Item -LiteralPath $harmony -Destination $package
Copy-Item -LiteralPath "$PSScriptRoot/WorldsmithExtension.exe.config" -Destination $package
Copy-Item -LiteralPath "$PSScriptRoot/WorldsmithExtension.exe.config" -Destination "$package/WorldsmithExtension.Worker.exe.config"
Copy-Item -LiteralPath "$PSScriptRoot/WorldsmithExtension.exe.config" -Destination "$package/WorldsmithStudio.exe.config"
Copy-Item -LiteralPath "$PSScriptRoot/WorldsmithExtension.exe.config" -Destination "$package/mapping/StudioJump.exe.config"
Copy-Item -LiteralPath "$mapping/SceneCacheCompiler.exe","$mapping/MegaMappingApi.dll","$mapping/JKRuntime.dll" -Destination "$package/mapping"
New-Item -ItemType Directory -Force -Path "$package/assets/platforms" | Out-Null
Copy-Item -LiteralPath "$repo/mods/mega-mapping-expansion/assets/platforms/default.png" -Destination "$package/assets/platforms/default.png"
Copy-Item -LiteralPath "$PSScriptRoot/README.md" -Destination $package
Copy-Item -LiteralPath "$PSScriptRoot/CHANGELOG.md" -Destination $package
if (Test-Path "$PSScriptRoot/docs") { Copy-Item -LiteralPath "$PSScriptRoot/docs" -Destination $package -Recurse }
Copy-Item -LiteralPath "$repo/mods/mega-mapping-expansion/THIRD_PARTY_NOTICES.md" -Destination "$package/mapping"
if (Test-Path "$PSScriptRoot/THIRD_PARTY_NOTICES.md") { Copy-Item -LiteralPath "$PSScriptRoot/THIRD_PARTY_NOTICES.md" -Destination $package }

& "$PSScriptRoot/studio/build.ps1" -Output $package -GameDir $GameDir -CoreDll $coreDll -Test:($editorProfile -ne 'Build')

if ($editorProfile -ne 'Build') {
    $tests = Join-Path $buildRoot 'WorldsmithExtensionTests.exe'
    $testSources = @(Get-ChildItem "$PSScriptRoot/tests" -Filter '*.cs' | Where-Object Name -ne 'NativeContracts.cs' | ForEach-Object FullName) + @((Join-Path $PSScriptRoot 'src/Bootstrap/ReleaseInfo.cs'))
    $testRefs = @('/r:System.Drawing.dll','/r:System.Xml.Linq.dll','/r:System.ServiceModel.dll',"/r:$WorldsmithDir/Steamworks.NET.dll","/r:$coreDll","/r:$classicDll") + $updateRefs
    Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /target:exe /platform:x64 /langversion:5 "/out:$tests" $testRefs $testSources
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
    Copy-ModFile "$WorldsmithDir/Steamworks.NET.dll" "$buildRoot/Steamworks.NET.dll"
    Copy-ModFile $coreDll "$buildRoot/WorldsmithExtension.Core.dll"
    Copy-ModFile $classicDll "$buildRoot/WorldsmithExtension.Classic.dll"
    if ($editorDeep) { & $tests } else { & $tests --quick }
    if ($LASTEXITCODE -ne 0) { throw 'Focused checks failed' }
}
if ($editorDeep) {
    & "$package/WorldsmithExtension.Worker.exe" --worldsmith $WorldsmithDir --check
    if ($LASTEXITCODE -ne 0) { throw 'Worldsmith patch contracts failed' }
    $nativeTests = Join-Path $buildRoot 'NativeContracts.exe'
    Copy-ModFile $harmony "$buildRoot/0Harmony.dll"
    $nativeTestSources = @((Join-Path $PSScriptRoot 'tests/NativeContracts.cs')) + @(Get-ChildItem "$PSScriptRoot/tests/native" -File -Filter '*.cs' | ForEach-Object FullName)
    Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /target:exe /platform:x64 /langversion:5 "/out:$nativeTests" /r:System.Drawing.dll /r:System.Xml.Linq.dll /r:System.ServiceModel.dll /r:System.Xaml.dll $wpfRefs "/r:$harmony" $nativeTestSources
    if ($LASTEXITCODE -ne 0) { throw 'Native test compilation failed' }
    & $nativeTests $WorldsmithDir $package $GameDir
    if ($LASTEXITCODE -ne 0) { throw 'Installed editor behavior checks failed' }
    if ($DownloadedPackageChecks) {
        & "$PSScriptRoot/tests/DownloadedPackage.Tests.ps1" -Package $package -WorldsmithDir $WorldsmithDir
        if (-not $?) { throw 'Downloaded package launch checks failed' }
    }
}
$version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo("$package/WorldsmithExtension.exe").ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+(?:-[a-z0-9.]+)?$') { throw 'Invalid release version' }
& python "$PSScriptRoot/verify-package.py" --write-manifest $package --version $version
if ($LASTEXITCODE -ne 0) { throw 'Package manifest generation failed' }
if (!$editorDeep) {
    Write-Host "[OK] Editor $editorProfile candidate: $package"
    return
}
$release = Join-Path $buildRoot ('release-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $release | Out-Null
$zip = Join-Path $release ("WorldsmithExtension-$version-win-x64.zip")
Invoke-ModTool 'worldsmith-archive' @("$package/package-manifest.xml") @('posix-zip-v1') @($zip) {
    & python "$PSScriptRoot/verify-package.py" --pack $package $zip
    if ($LASTEXITCODE -ne 0) { throw 'Portable archive creation failed' }
}
& python "$PSScriptRoot/verify-package.py" $zip
if ($LASTEXITCODE -ne 0) { throw 'Portable package validation failed' }
$checksum = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + (Split-Path $zip -Leaf)
[System.IO.File]::WriteAllText("$zip.sha256", $checksum + "`n", [System.Text.Encoding]::ASCII)
if ($SkipPortablePromotion) {
    Write-Host "[OK] Validated candidate: $package"
    Write-Host "[OK] Archive: $zip"
    return
}
$busyFiles = @('WorldsmithExtension.exe','WorldsmithStudio.exe','WorldsmithExtension.Worker.exe','mapping/StudioJump.exe') | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $portable $_)) }
if (Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -in $busyFiles }) {
    throw "Close the running portable editor or build with -SideBySide while PORTABLE is in use. Validated candidate: $package; release: $zip"
}
New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
foreach ($name in @('worldsmith-path.txt','game-path.txt')) {
    $setting = Join-Path $portable $name
    if (!(Test-Path -LiteralPath $setting)) { $setting = Join-Path $settingsSource $name }
    if (Test-Path -LiteralPath $setting) { Copy-Item -LiteralPath $setting -Destination (Join-Path $package $name) }
}
if (Test-Path -LiteralPath $portable) { Move-Item -LiteralPath $portable -Destination (Join-Path $buildRoot ('previous-' + [Guid]::NewGuid().ToString('N'))) }
Move-Item -LiteralPath $package -Destination $portable
[IO.File]::WriteAllText((Join-Path $outputRoot 'editor-folder.txt'), (Split-Path $portable -Leaf), [Text.Encoding]::ASCII)
$latestRelease = Join-Path $outputRoot 'RELEASE'
if (Test-Path -LiteralPath $latestRelease) { Move-Item -LiteralPath $latestRelease -Destination (Join-Path $buildRoot ('previous-release-' + [Guid]::NewGuid().ToString('N'))) }
New-Item -ItemType Directory -Path $latestRelease | Out-Null
Copy-Item -LiteralPath $zip,"$zip.sha256" -Destination $latestRelease
Write-Host "[OK] Portable extension: $portable"
Write-Host "[OK] Latest archive: $latestRelease"
Write-Host "[OK] Archive: $zip"
} finally {
    Remove-WorkspaceBuildHistory -Component Worldsmith -Preserve @($package) | Out-Null
}
