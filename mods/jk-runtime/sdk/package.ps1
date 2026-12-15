param([Parameter(Mandatory=$true)][string]$Implementation,
      [Parameter(Mandatory=$true)][string]$Output,
      [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Jump King',
      [string[]]$References = @(),
      [string[]]$SharedReferences = @())
$ErrorActionPreference = 'Stop'
$taskRepository = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$taskBuilder = Join-Path $taskRepository 'build\jk-runtime\_INTERNAL\PackageBuilder.exe'
$sharedArguments = @($SharedReferences | ForEach-Object { '--shared-api=' + $_ })
. (Join-Path $taskRepository 'scripts/build-stages.ps1')
$packageInputs = @($taskBuilder, (Join-Path (Split-Path $taskBuilder) 'JKRuntime.dll'), $Implementation,
    "$GameDir/JumpKing.exe", "$GameDir/MonoGame.Framework.dll", 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe') + $References
$manifest = Join-Path (Split-Path $Implementation) 'module.xml'
Invoke-ModTool ('package-' + [IO.Path]::GetFileName($Output)) $packageInputs $sharedArguments @($Output,$manifest) {
    & $taskBuilder $Implementation $Output $GameDir @References @sharedArguments
}
