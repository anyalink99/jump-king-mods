function Publish-RuntimeBuild {
    param(
        [string]$BuildRoot,
        [string]$CandidateDll,
        [string]$CandidateSdk,
        [switch]$DllOnly,
        [string[]]$CompanionDlls = @()
    )
    $root = [IO.Path]::GetFullPath($BuildRoot).TrimEnd('\') + '\'
    $uploadDir = Join-Path $BuildRoot 'UPLOAD_TO_WORKSHOP'
    $targetDll = Join-Path $uploadDir 'JKRuntime.dll'
    $targetSdk = Join-Path $BuildRoot 'SDK'
    $backupRoot = Join-Path (Split-Path $CandidateDll -Parent) ('previous-' + [Guid]::NewGuid().ToString('N'))
    $allPaths = @($CandidateDll, $CandidateSdk, $targetDll, $targetSdk, $backupRoot) + $CompanionDlls
    foreach ($path in $allPaths) {
        if (-not [IO.Path]::GetFullPath($path).StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Publication path escapes build root: $path"
        }
    }
    if (-not (Test-Path -LiteralPath $CandidateDll -PathType Leaf) -or (!$DllOnly -and -not (Test-Path -LiteralPath $CandidateSdk -PathType Container))) {
        throw 'Verified DLL and SDK candidates are required.'
    }
    foreach ($companion in $CompanionDlls) {
        if (-not (Test-Path -LiteralPath $companion -PathType Leaf)) {
            throw "Missing verified companion DLL: $companion"
        }
    }
    New-Item -ItemType Directory -Path $backupRoot | Out-Null
    New-Item -ItemType Directory -Force -Path $uploadDir | Out-Null
    $savedSdk = Join-Path $backupRoot 'SDK'
    $movedOldSdk = $false
    $movedNewSdk = $false
    $replaced = @()
    try {
        if (!$DllOnly) {
            if (Test-Path -LiteralPath $targetSdk) {
                Move-Item -LiteralPath $targetSdk -Destination $savedSdk
                $movedOldSdk = $true
            }
            Move-Item -LiteralPath $CandidateSdk -Destination $targetSdk
            $movedNewSdk = $true
        }
        $payloads = @(@{ Candidate = $CandidateDll; Target = $targetDll; Name = 'JKRuntime.dll' })
        foreach ($companion in $CompanionDlls) {
            $name = Split-Path $companion -Leaf
            $payloads += @{ Candidate = $companion; Target = (Join-Path $uploadDir $name); Name = $name }
        }
        foreach ($item in $payloads) {
            $existed = Test-Path -LiteralPath $item.Target -PathType Leaf
            $backup = Join-Path $backupRoot $item.Name
            if ($existed) {
                [IO.File]::Replace($item.Candidate, $item.Target, $backup)
            } else {
                [IO.File]::Move($item.Candidate, $item.Target)
            }
            $replaced += @{ Candidate = $item.Candidate; Target = $item.Target; Backup = $backup; Existed = $existed }
        }
    } catch {
        $failure = $_
        for ($i = $replaced.Count - 1; $i -ge 0; $i--) {
            $item = $replaced[$i]
            try {
                if ($item.Existed) { [IO.File]::Replace($item.Backup, $item.Target, $item.Candidate) }
                elseif (Test-Path -LiteralPath $item.Target) { [IO.File]::Move($item.Target, $item.Candidate) }
            } catch {}
        }
        if ($movedNewSdk) { Move-Item -LiteralPath $targetSdk -Destination $CandidateSdk }
        if ($movedOldSdk) { Move-Item -LiteralPath $savedSdk -Destination $targetSdk }
        throw $failure
    }
}
