param([string]$Output = "$PSScriptRoot/../../build/_work/studio-dev", [switch]$Test,
    [string]$MeasurePlay, [string]$Worker, [ValidateRange(1,100)][int]$Samples = 20,
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King',
    [string]$CoreDll = '')
$ErrorActionPreference = 'Stop'
if ($MeasurePlay) { $Test = $true }
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$framework = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
. (Join-Path $root 'scripts/build-stages.ps1')
$csc = Get-ModCompiler
New-Item -ItemType Directory -Force -Path $Output | Out-Null
$Output = (Resolve-Path $Output).Path

# standalone dev invocation compiles Core.dll on the fly if not supplied by build.ps1
if (-not $CoreDll) {
    $CoreDll = Join-Path $Output 'WorldsmithExtension.Core.dll'
    if (-not (Test-Path -LiteralPath $CoreDll)) {
        $ws = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King Workshop'
        $coreSrc = @(
            'Authoring/LegacyCollision','Bootstrap/CoreAssemblyInfo','Bootstrap/InterfaceLanguage','Bootstrap/ReleaseInfo',
            'Building/BuildLedger','Building/BuildPlan','Building/BuildReceipt','Building/Collision','Building/CollisionPreview',
            'Building/Layout','Building/ModPackage','Building/NativeObjects','Building/PlacementCatalog','Building/PlatformAuthoring',
            'Building/PlayCompression','Building/PlayLayout','Building/PlayPng','Building/RoomEditing','Building/SceneLogic',
            'Building/ScenePlacements','Building/TransitionAuthoring','Infrastructure/ErrorDetails','Infrastructure/Files',
            'Infrastructure/GeneratedHistory','Infrastructure/Operations','Infrastructure/SteamInstallations',
            'Infrastructure/WorkerProcess','Infrastructure/XmlSafety','Native/NativeMembers','News/NewsFeed',
            'Project/ModInstallation','Project/PackedAssets','Project/ProjectFormat','Project/TestBuild',
            'Updates/PackageManifest','Updates/Updates','Workshop/Publisher','Workshop/PublishSession','Workshop/WorkshopLibrary'
        ) | ForEach-Object { "$PSScriptRoot/../src/$_.cs" }
        $coreSrc += "$root/mods/jk-runtime/sdk/BoundedTextLog.cs"
        $coreSrc += @('Authoring/MapLayout','Authoring/MappingFiles','Authoring/CollisionXnb','Authoring/PaintedAreas','Authoring/MovingPlatformPlan','Authoring/PlatformImageScan','Authoring/TransitionPlan','Authoring/TransitionSelection','Physics/PhysicsSettings','Simulation/PlatformMotion','Simulation/ScenicMath','Authoring/PlacementPresets') | ForEach-Object { "$root/mods/mega-mapping-expansion/src/$_.cs" }
        $coreRefs = @('/r:System.Drawing.dll','/r:System.Xml.Linq.dll','/r:System.ServiceModel.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll',"/r:$ws/Steamworks.NET.dll")
        Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /target:library /platform:x64 /langversion:5 /optimize+ "/out:$CoreDll" $coreRefs $coreSrc
        if ($LASTEXITCODE) { throw 'Core library compilation failed' }
    }
}

$source = @(Get-ChildItem -LiteralPath $PSScriptRoot -Recurse -File -Filter '*.cs' | Sort-Object FullName | ForEach-Object FullName)
$source += (Resolve-Path "$PSScriptRoot/../src/Bootstrap/ReleaseInfo.cs").Path
$refs = @('System.Drawing','System.Xml.Linq','System.Windows.Forms','System.Web.Extensions','System.IO.Compression','System.IO.Compression.FileSystem','System.Xaml','Microsoft.CSharp') | ForEach-Object { "/r:$_.dll" }
$refs += @('PresentationCore','PresentationFramework','WindowsBase') | ForEach-Object { "/r:$framework/WPF/$_.dll" }
$refs += "/r:$CoreDll"
$refs += "/resource:$root/docs/modding/block-registry/catalog.json,Studio.Registry"
$refs += @(Get-ChildItem -LiteralPath "$root/mods/mega-mapping-expansion/recipes" -Filter '*.xml' -File | ForEach-Object { "/resource:$($_.FullName),Studio.Recipe.$($_.Name)" })

& "$PSScriptRoot/../live/build.ps1" -Output $Output -GameDir $GameDir -Test:$Test
& "$PSScriptRoot/../jump/build.ps1" -Output $Output -GameDir $GameDir -Test:$Test

$studioExe = "$Output/WorldsmithStudio.exe"
Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /langversion:5 /target:winexe /platform:x64 /optimize+ "/out:$studioExe" $refs $source
if ($LASTEXITCODE) { throw 'Studio compilation failed' }

if ($Test) {
    $work = "$root/build/_work/studio-dev"
    New-Item -ItemType Directory -Force -Path "$work/mapping" | Out-Null
    Copy-ModFile $CoreDll "$work/WorldsmithExtension.Core.dll"
    Copy-ModFile $studioExe "$work/WorldsmithStudio.exe"
    if ($Output -ne $work.Replace('/','\')) {
        foreach ($item in @('StudioLive.jkmod','StudioJump.exe','JKRuntime.dll')) {
            Copy-ModFile "$Output/mapping/$item" "$work/mapping/$item"
        }
    }
    $checks = @(Get-ChildItem -LiteralPath "$root/worldsmith-extension/tests/studio" -File -Filter '*.cs' | Where-Object { $_.Name -notin @('StudioLiveChecks.cs','LiveTextureChecks.cs','PointerChecks.cs','FocusChecks.cs','WindowChecks.cs','KeyboardChecks.cs') } | Sort-Object FullName | ForEach-Object FullName)
    # 6 studio test files still extend partial Shell/Viewport/LiveLink; compile with studio sources against Core.dll (cached via Invoke-ModCompiler)
    Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /utf8output /langversion:5 /target:exe /platform:x64 /optimize+ /main:WorldsmithExtension.Studio.Checks "/out:$work/StudioChecks.exe" $refs $source $checks
    if ($LASTEXITCODE) { throw 'Studio test compilation failed' }
    $options = @()
    if ($MeasurePlay) {
        if (!$Worker) { $Worker = Join-Path $Output 'WorldsmithExtension.Worker.exe' }
        $options = @((Resolve-Path -LiteralPath $MeasurePlay).Path,(Resolve-Path -LiteralPath $Worker).Path,$Samples)
    }
    & "$work/StudioChecks.exe" $work $root @options
    if ($LASTEXITCODE) { throw 'Studio checks failed' }
}
