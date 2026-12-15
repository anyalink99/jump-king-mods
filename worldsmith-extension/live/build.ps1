param([Parameter(Mandatory=$true)][string]$Output, [Parameter(Mandatory=$true)][string]$GameDir, [switch]$Test, [string]$Scratch)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
. (Join-Path $root 'scripts/build-stages.ps1')
$csc = Get-ModCompiler
$runtime = "$root/build/jk-runtime/UPLOAD_TO_WORKSHOP/JKRuntime.dll"
$harmony = Get-SharedHarmonyPath $root
if (-not $Scratch) { $Scratch = "$root/build/_work/studio-live" }
New-Item -ItemType Directory -Force -Path $Scratch, "$Output/mapping" | Out-Null
$files = @('JumpKing.exe','MonoGame.Framework.dll','LanguageJK.dll','Steamworks.NET.dll','SharpDX.dll','SharpDX.Direct3D11.dll','SharpDX.DXGI.dll') | ForEach-Object { "$GameDir/$_" }
$files += @($runtime, $harmony)
$refs = @($files | ForEach-Object { "/reference:$_" }) + @('/reference:System.Runtime.dll','/reference:System.IO.Compression.dll','/reference:System.Xml.Linq.dll')
# use the same terrain transaction and surface staging as God, without loading its editor
$sources = @('BlockTemplate','LayerSurface','Materials','SlopePlatforms','Storage','Terrain','World') | ForEach-Object { "$root/mods/god/src/$_.cs" }
$sources += @("$PSScriptRoot/../studio/Live/LiveChannel.cs", "$PSScriptRoot/LiveAssemblyInfo.cs", "$PSScriptRoot/Adapter.cs", "$PSScriptRoot/LiveTerrain.cs", "$PSScriptRoot/LiveArtwork.cs")
$sources += "$PSScriptRoot/LiveKeyboard.cs"
$sources += @("$PSScriptRoot/Presentation.cs", "$PSScriptRoot/DockedWindow.cs", "$PSScriptRoot/LivePointer.cs", "$PSScriptRoot/Readback.cs", "$PSScriptRoot/StockAmbience.cs")
$sources += @("$PSScriptRoot/JumpTrace.cs", "$PSScriptRoot/../jump/NativeWorld.cs")
$sources = $sources | ForEach-Object { (Resolve-Path -LiteralPath $_).Path }
$implementation = "$Scratch/StudioLive.Module.dll"
Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /langversion:5 /target:library /optimize+ /nowarn:1685 "/out:$implementation" $refs $sources
if ($LASTEXITCODE) { throw 'Studio test adapter compilation failed' }
$package = "$Scratch/StudioLive.dll"
& "$root/mods/jk-runtime/sdk/package.ps1" -Implementation $implementation -Output $package -GameDir $GameDir -References @($harmony)
if (-not $?) { throw 'Studio test adapter packaging failed' }
Copy-Item -LiteralPath $package -Destination "$Output/mapping/StudioLive.jkmod" -Force
if ($Test) {
    $probe = "$Scratch/StudioLiveChecks.exe"
    $checks = @('StudioLiveChecks','LiveTextureChecks','PointerChecks','FocusChecks','WindowChecks','KeyboardChecks') | ForEach-Object { (Resolve-Path -LiteralPath "$PSScriptRoot/../tests/studio/$_.cs").Path }
    Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /langversion:5 /target:exe /optimize+ /nowarn:1685 "/out:$probe" $refs "/reference:$implementation" /reference:System.Windows.Forms.dll $checks
    if ($LASTEXITCODE) { throw 'Studio test adapter fixture compilation failed' }
    Copy-JumpKingRuntimeLibs $GameDir $Scratch
    Copy-ModFile $runtime "$Scratch/JKRuntime.dll"
    Copy-ModFile $harmony "$Scratch/0Harmony.dll"
    & $probe $Scratch $GameDir
    if ($LASTEXITCODE) { throw 'Studio test adapter checks failed' }
}
