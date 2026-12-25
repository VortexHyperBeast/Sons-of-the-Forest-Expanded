<#
Prepares a test PC for the proof mod, checks the saves and undoes everything.
Runs in Windows PowerShell 5.1. Nothing is ever deleted: "remove" moves files into the test folder.

  .\ally.ps1 backup                    copy all saves, note a checksum of every file
  .\ally.ps1 install                   RedLoader and the mod (needs a backup first)
  .\ally.ps1 allow 7656119...          host: only this Steam account may join ("allow none" = nobody)
  .\ally.ps1 command save              host: save the running world ("command title" = back to the menu)
  .\ally.ps1 check                     compare every old save file with the backup's checksums
  .\ally.ps1 report                    PASS / FAIL lines and loader errors
  .\ally.ps1 remove                    take RedLoader and the mod out again
#>
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('backup', 'install', 'allow', 'command', 'check', 'report', 'remove')]
    [string]$Action,
    [Parameter(Position = 1)]
    [string]$Value = '',
    [string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Sons Of The Forest',
    [string]$Saves = (Join-Path $env:USERPROFILE 'AppData\LocalLow\Endnight\SonsOfTheForest\Saves'),
    [string]$Work = (Join-Path $env:USERPROFILE 'ExpandedProofTest'),
    [string]$RedLoaderZip = ''
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$RedLoaderUrl = 'https://github.com/ToniMacaroni/RedLoader/releases/download/0.8.6/RedLoader.zip'
$RedLoaderSha = '1429BEE2FE6A5B1B82BB06A447762B09E9FAF077138966FBFE65C687123FD4EB'
# Everything RedLoader brings or makes in the game folder. "install" refuses if one is already there.
$Added = 'version.dll', 'doorstop_config.ini', '_Redloader', 'Mods', 'UserData', 'Libs'
$Baseline = Join-Path $Work 'saves-before.csv'
$Data = Join-Path $Game 'UserData/ExpandedProof'

function Stop-With([string]$Text) { Write-Output "FAIL $Text"; exit 1 }

function Assert-GameClosed {
    if (Get-Process -Name 'SonsOfTheForest*' -ErrorAction SilentlyContinue) { Stop-With 'the game is running, close it first' }
}

function Get-SaveHashes([string]$Root) {
    $full = (Resolve-Path -LiteralPath $Root).ProviderPath.TrimEnd('\', '/')
    Get-ChildItem -LiteralPath $full -Recurse -File -Force | ForEach-Object {
        [pscustomobject]@{
            Path = $_.FullName.Substring($full.Length + 1)
            Hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
        }
    }
}

New-Item -ItemType Directory -Force -Path $Work | Out-Null

switch ($Action) {
    'backup' {
        Assert-GameClosed
        if (Test-Path -LiteralPath $Baseline) { Stop-With "there is already a backup in $Work, it stays the reference" }
        $before = @()
        if (Test-Path -LiteralPath $Saves) {
            $copy = Join-Path $Work 'saves-backup'
            Copy-Item -LiteralPath $Saves -Destination $copy -Recurse -Force
            $before = @(Get-SaveHashes $Saves)
            $copied = @(Get-SaveHashes $copy)
            if ($before.Count -ne $copied.Count) { Stop-With 'the copy has a different number of files' }
            if ($before.Count -gt 0 -and (Compare-Object $before $copied -Property Path, Hash)) { Stop-With 'the copy differs from the saves' }
        }
        # A header keeps the file readable when there are no saves at all.
        @('"Path","Hash"') + @($before | ConvertTo-Csv -NoTypeInformation | Select-Object -Skip 1) | Set-Content -LiteralPath $Baseline -Encoding UTF8
        Write-Output "PASS backup: $($before.Count) save files copied and verified"
    }
    'install' {
        Assert-GameClosed
        if (-not (Test-Path -LiteralPath $Baseline)) { Stop-With 'run "backup" first' }
        if (-not (Test-Path -LiteralPath (Join-Path $Game 'GameAssembly.dll'))) { Stop-With "the game is not in $Game (use -Game)" }
        foreach ($name in $Added) {
            if (Test-Path -LiteralPath (Join-Path $Game $name)) { Stop-With "$name is already in the game folder, other mods may be installed" }
        }
        $mod = Join-Path $PSScriptRoot 'Mods'
        if (-not (Test-Path -LiteralPath (Join-Path $mod 'ExpandedProof.dll'))) { Stop-With 'Mods\ExpandedProof.dll is not next to this script' }
        if (-not $RedLoaderZip) {
            $RedLoaderZip = Join-Path $Work 'RedLoader.zip'
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -Uri $RedLoaderUrl -OutFile $RedLoaderZip -UseBasicParsing
        }
        if ((Get-FileHash -LiteralPath $RedLoaderZip -Algorithm SHA256).Hash -ne $RedLoaderSha) { Stop-With 'RedLoader.zip is not the expected file' }
        Expand-Archive -LiteralPath $RedLoaderZip -DestinationPath $Game
        Copy-Item -Path (Join-Path $mod '*') -Destination (Join-Path $Game 'Mods') -Recurse -Force
        New-Item -ItemType Directory -Force -Path $Data | Out-Null
        Write-Output 'PASS install: RedLoader 0.8.6 and Expanded Proof are in the game folder, nobody may join yet'
    }
    'allow' {
        if (-not (Test-Path -LiteralPath $Data)) { Stop-With 'run "install" first' }
        if ($Value -ne 'none' -and $Value -notmatch '^7656119\d{10}$') { Stop-With 'give a 17-digit Steam ID or "none"' }
        $text = if ($Value -eq 'none') { '# nobody' } else { $Value }
        Set-Content -LiteralPath (Join-Path $Data 'allow.txt') -Value $text -Encoding ASCII
        Write-Output 'PASS allow: list written, the game reads it at once'
    }
    'command' {
        if (-not (Test-Path -LiteralPath $Data)) { Stop-With 'run "install" first' }
        if ($Value -notin 'save', 'title') { Stop-With 'give "save" or "title"' }
        Set-Content -LiteralPath (Join-Path $Data 'command.txt') -Value $Value -Encoding ASCII
        Write-Output "PASS command: $Value sent"
    }
    'check' {
        if (-not (Test-Path -LiteralPath $Baseline)) { Stop-With 'there is no backup to compare with' }
        $now = @{}
        if (Test-Path -LiteralPath $Saves) { Get-SaveHashes $Saves | ForEach-Object { $now[$_.Path] = $_.Hash } }
        $old = @(Import-Csv -LiteralPath $Baseline)
        $changed = @($old | Where-Object { $now[$_.Path] -ne $_.Hash })
        $changed | ForEach-Object { Write-Output "CHANGED OR MISSING $($_.Path)" }
        if ($changed.Count -gt 0) { Stop-With "check: $($changed.Count) of $($old.Count) old save files changed. STOP TESTING" }
        Write-Output "PASS check: all $($old.Count) old save files are unchanged, $($now.Count - $old.Count) new files"
    }
    'report' {
        $log = Join-Path $Data 'proof.log'
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 80 } else { Write-Output 'FAIL report: no proof.log, the mod did not load' }
        $loader = Join-Path $Game '_Redloader/Latest.log'
        if (Test-Path -LiteralPath $loader) {
            Write-Output '--- errors in RedLoader''s log'
            Select-String -LiteralPath $loader -Pattern 'error|exception' | Select-Object -First 15 | ForEach-Object { $_.Line }
        }
    }
    'remove' {
        Assert-GameClosed
        $target = Join-Path $Work ('removed-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
        $moved = 0
        # Only what "install" put there: without its data folder these files are not ours.
        if (-not (Test-Path -LiteralPath $Data)) { Stop-With 'the proof mod is not installed here, nothing was touched' }
        New-Item -ItemType Directory -Path $target | Out-Null
        foreach ($name in $Added) {
            $path = Join-Path $Game $name
            if (Test-Path -LiteralPath $path) { Move-Item -LiteralPath $path -Destination $target; $moved++ }
        }
        Write-Output "PASS remove: $moved items moved to $target, the game is unmodded again"
    }
}
