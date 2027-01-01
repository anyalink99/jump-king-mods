param([string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King', [string]$PlatformLabRoot)
$ErrorActionPreference = 'Stop'
$constructionRepo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$constructionBuild = Join-Path $constructionRepo 'build/mega-mapping-expansion/_INTERNAL'
$constructionOutput = Join-Path $constructionRepo ('build/_work/mme-construction/graphics/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $constructionOutput | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $constructionOutput 'assets/platforms') | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'assets/platforms/default.png') -Destination (Join-Path $constructionOutput 'assets/platforms/default.png')
$constructionDependencies = @("$GameDir/JumpKing.exe", "$GameDir/MonoGame.Framework.dll", "$GameDir/LanguageJK.dll", "$GameDir/Steamworks.NET.dll", "$constructionRepo/build/jk-runtime/UPLOAD_TO_WORKSHOP/JKRuntime.dll", "$constructionRepo/mods/jk-runtime/lib/0Harmony.dll", "$constructionBuild/MegaMappingApi.dll")
foreach ($constructionDependency in $constructionDependencies) { Copy-Item -LiteralPath $constructionDependency -Destination $constructionOutput -Force }
Get-ChildItem -LiteralPath $GameDir -Filter 'SharpDX*.dll' -File | Copy-Item -Destination $constructionOutput -Force
. (Join-Path $constructionRepo 'scripts/build-stages.ps1')
$module = Join-Path $constructionBuild 'MegaMappingExpansion.Module.dll'
Copy-Item -LiteralPath $module -Destination $constructionOutput
$constructionSources = @()
$constructionSources += Join-Path $PSScriptRoot 'tests/NativeAdapterGraphics.cs'
$constructionSources += Join-Path $PSScriptRoot 'tests/NativeResultGraphics.cs'
$constructionSources += Join-Path $PSScriptRoot 'tests/PlatformGraphics.cs'
$constructionReferences = @($constructionDependencies | ForEach-Object { "/reference:$_" })
$constructionReferences += "/reference:$module"
$constructionReferences += "/reference:$constructionBuild/MegaMappingMediaApi.dll"
Copy-Item -LiteralPath (Join-Path $constructionBuild 'MegaMappingMediaApi.dll') -Destination $constructionOutput -Force
$constructionExe = Join-Path $constructionOutput 'ConstructionGraphics.exe'
Invoke-ModCompiler 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe' /nologo /optimize+ /target:exe /platform:x64 /langversion:5 /main:MegaMappingExpansion.ConstructionGraphics /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.Linq.dll "/out:$constructionExe" $constructionReferences $constructionSources (Join-Path $PSScriptRoot 'tests/ConstructionGraphics.cs')
if ($LASTEXITCODE -ne 0) { throw 'Construction graphics compilation failed' }
& $constructionExe $constructionOutput $GameDir (Join-Path $PSScriptRoot 'examples/minimal') $PlatformLabRoot
if ($LASTEXITCODE -ne 0) { throw 'Construction graphics checks failed' }
Write-Host "[OK] Construction graphics: $constructionOutput"
[IO.File]::WriteAllText((Join-Path $constructionOutput '.build-complete'), '')
