param([Parameter(Mandatory=$true)][string]$Output, [Parameter(Mandatory=$true)][string]$GameDir, [switch]$Test, [string]$Scratch)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
. (Join-Path $root 'scripts/build-stages.ps1')
$csc = Get-ModCompiler
$runtime = "$root/build/jk-runtime/UPLOAD_TO_WORKSHOP/JKRuntime.dll"
New-Item -ItemType Directory -Force -Path "$Output/mapping" | Out-Null
if (!(Test-Path "$Output/mapping/JKRuntime.dll")) { Copy-Item -LiteralPath $runtime -Destination "$Output/mapping" }
$refs = @('JumpKing.exe','MonoGame.Framework.dll','LanguageJK.dll') | ForEach-Object { "/r:$GameDir/$_" }
$refs += "/r:$runtime"
$sources = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs' | Sort-Object FullName | ForEach-Object FullName)
$sources += "$PSScriptRoot/../studio/Jump/JumpData.cs"
$sources = $sources | ForEach-Object { (Resolve-Path -LiteralPath $_).Path }
$program = "$Output/mapping/StudioJump.exe"
Invoke-ModCompiler $csc /nologo /preferreduilang:en-US /target:exe /langversion:5 /optimize+ /platform:x64 "/out:$program" $refs $sources
if ($LASTEXITCODE) { throw 'Studio jump worker compilation failed' }
if ($Test) {
    & $program $GameDir --check
    if ($LASTEXITCODE) { throw 'Studio jump worker tests failed' }
}
