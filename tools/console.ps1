<#
Starts a private test game by itself and runs test commands in it. Test PCs only.
Runs in Windows PowerShell 5.1 and needs Expanded Proof to be installed (ally.ps1), because of its save lock.

  .\console.ps1 install                 add or update the mods next to this script (game closed)
  .\console.ps1 partner 7656119...      the other test account: the host invites only this one, the guest follows only this one
  .\console.ps1 host [normal|peaceful]  start the game if needed, open a private new world, invite the partner, start at 2 of 2
  .\console.ps1 host alone              the same without a partner, nobody is invited
  .\console.ps1 guest                   start the game if needed, accept the partner's invite
  .\console.ps1 do "spawn cannibal 2"   one command in the running game (docs/TEST-CONSOLE.md lists them)
  .\console.ps1 run steps.txt           one command per line, goes on after a FAIL
  .\console.ps1 cancel                  stop the running command (stopping the script with Ctrl+C does it too)
  .\console.ps1 report                  PASS and FAIL lines so far, and the log of Expanded Core
#>
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('install', 'partner', 'host', 'guest', 'do', 'run', 'cancel', 'report')]
    [string]$Action,
    [Parameter(Position = 1)]
    [string]$Value = '',
    [string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Sons Of The Forest',
    [int]$Seconds = 0,
    [switch]$NoStart
)
$ErrorActionPreference = 'Stop'

$Proof = Join-Path $Game 'UserData/ExpandedProof'
$Data = Join-Path $Game 'UserData/ExpandedTestConsole'
$Commands = Join-Path $Data 'commands'
$Log = Join-Path $Data 'console.log'

function Stop-With([string]$Text) { Write-Output "FAIL $Text"; exit 1 }

function Test-GameRunning { [bool](Get-Process -Name 'SonsOfTheForest*' -ErrorAction SilentlyContinue) }

function Get-LogLines([string]$File = $Log) {
    # The game may be writing at the same moment.
    if (-not (Test-Path -LiteralPath $File)) { return @() }
    for ($try = 1; ; $try++) {
        try { $stream = [IO.File]::Open($File, 'Open', 'Read', 'ReadWrite'); break }
        catch [IO.IOException] { if ($try -ge 20) { throw }; Start-Sleep -Milliseconds 50 }
    }
    try { (New-Object IO.StreamReader($stream)).ReadToEnd() -split "`r?`n" } finally { $stream.Dispose() }
}

# Sends one command, shows its log lines as they come and returns $true for PASS.
function Send-GameCommand([string]$Text, [int]$Limit) {
    New-Item -ItemType Directory -Force -Path $Commands | Out-Null
    $id = [DateTime]::UtcNow.Ticks
    $draft = Join-Path $Commands "$id.tmp"
    $command = Join-Path $Commands "$id.cmd"
    # The game cancels the command when this file is gone or no longer renewed.
    $alive = Join-Path $Commands "$id.alive"
    Set-Content -LiteralPath $alive -Value ''
    Set-Content -LiteralPath $draft -Value $Text -Encoding UTF8
    Move-Item -LiteralPath $draft -Destination $command
    $shown = 0
    $end = (Get-Date).AddSeconds($Limit)
    try {
        while ((Get-Date) -lt $end) {
            $lines = @(Get-LogLines | Where-Object { $_ -match " #$id " })
            for (; $shown -lt $lines.Count; $shown++) {
                $line = $lines[$shown] -replace " #$id", ''
                Write-Host $line
                if ($line -match '^\S+ \S+ PASS ') { return $true }
                if ($line -match '^\S+ \S+ FAIL ') { return $false }
            }
            if (-not (Test-Path -LiteralPath $alive)) {
                Write-Host "FAIL ${Text}: cancelled"
                return $false
            }
            (Get-Item -LiteralPath $alive).LastWriteTimeUtc = [DateTime]::UtcNow
            Start-Sleep -Milliseconds 300
        }
        Write-Host "FAIL ${Text}: no result within $Limit s"
        return $false
    }
    finally {
        # Also after Ctrl+C: a command nobody waits for must not run later by surprise.
        Remove-Item -LiteralPath $command, $alive -ErrorAction SilentlyContinue
    }
}

# "wait 300" takes longer than other commands.
function Get-Limit([string]$Text) {
    if ($Text -match '^wait (\d+)') { return [int]$Matches[1] + 60 }
    if ($Text -match '^until (\d+) ') { return [int]$Matches[1] + 60 }
    if ($Text -match '^(rescued|stuck|follow|shoot) ') { return [Math]::Max($Seconds, 240) }
    return $Seconds
}

function Assert-Installed {
    if (-not (Test-Path -LiteralPath (Join-Path $Game 'Mods/ExpandedTestConsole.dll'))) { Stop-With 'run "install" first' }
}

switch ($Action) {
    'install' {
        if (Test-GameRunning) { Stop-With 'the game is running, close it first' }
        if (-not (Test-Path -LiteralPath (Join-Path $Game 'Mods/ExpandedProof.dll'))) { Stop-With 'Expanded Proof is not installed (ally.ps1), its save lock is needed' }
        $mod = Join-Path $PSScriptRoot 'Mods'
        if (-not (Test-Path -LiteralPath (Join-Path $mod 'ExpandedTestConsole.dll'))) { Stop-With 'Mods\ExpandedTestConsole.dll is not next to this script' }
        Copy-Item -Path (Join-Path $mod '*') -Destination (Join-Path $Game 'Mods') -Recurse -Force
        New-Item -ItemType Directory -Force -Path $Commands | Out-Null
        Write-Output 'PASS install: the mods of this package are in the game folder'
    }
    'partner' {
        if (-not (Test-Path -LiteralPath $Proof)) { Stop-With 'Expanded Proof is not installed (ally.ps1)' }
        if ($Value -notmatch '^7656119\d{10}$') { Stop-With 'give the 17-digit Steam ID of the other test account' }
        Set-Content -LiteralPath (Join-Path $Proof 'allow.txt') -Value $Value -Encoding ASCII
        Write-Output 'PASS partner: noted, nobody else is invited or followed'
    }
    { $_ -in 'host', 'guest' } {
        Assert-Installed
        if ($_ -eq 'host' -and $Value -notmatch '^((normal|peaceful|hard|hardsurvival)( alone)?|alone)?$') { Stop-With 'host normal, peaceful, hard or hardsurvival, or host alone' }
        if ($_ -eq 'guest' -and $Value) { Stop-With 'guest takes no more words' }
        if (-not $NoStart -and -not (Test-GameRunning)) {
            Write-Output 'starting the game'
            Start-Process 'steam://rungameid/1326470'
        }
        if (-not $Seconds) { $Seconds = 2400 }
        if (-not (Send-GameCommand ("$_ $Value".Trim()) $Seconds)) { exit 1 }
    }
    'do' {
        Assert-Installed
        if (-not $Value.Trim()) { Stop-With 'give a command, such as "god on"' }
        if (-not $NoStart -and -not (Test-GameRunning)) { Stop-With 'the game is not running' }
        if (-not $Seconds) { $Seconds = 120 }
        if (-not (Send-GameCommand $Value (Get-Limit $Value))) { exit 1 }
    }
    'run' {
        Assert-Installed
        if (-not (Test-Path -LiteralPath $Value)) { Stop-With "no file $Value" }
        if (-not $NoStart -and -not (Test-GameRunning)) { Stop-With 'the game is not running' }
        if (-not $Seconds) { $Seconds = 120 }
        # Indented lines belong to the line above them: after a failure the rest of such a block is left out.
        $steps = @(Get-Content -LiteralPath $Value | ForEach-Object { $_.TrimEnd() } | Where-Object { $_ -and -not $_.TrimStart().StartsWith('#') })
        $bad = @(); $skipped = 0; $broken = $false
        foreach ($line in $steps) {
            $step = $line.Trim()
            if ($line -eq $step) { $broken = $false }
            if ($broken) { Write-Output "SKIP $step"; $skipped++; continue }
            if (-not (Send-GameCommand $step (Get-Limit $step))) { $bad += $step; $broken = $true }
        }
        if ($bad.Count -gt 0) { Stop-With "run: $($bad.Count) of $($steps.Count) steps failed, $skipped skipped: $($bad -join ', ')" }
        Write-Output "PASS run: all $($steps.Count) steps passed"
    }
    'cancel' {
        $waiting = @(Get-ChildItem -Path (Join-Path $Commands '*') -Include '*.cmd', '*.alive' -ErrorAction SilentlyContinue)
        $waiting | Remove-Item -ErrorAction SilentlyContinue
        Write-Output "PASS cancel: $(@($waiting | Where-Object { $_.Extension -eq '.alive' }).Count) command(s) stopped"
    }
    'report' {
        $lines = @(Get-LogLines | Where-Object { $_ -match '^\S+ \S+ (PASS|FAIL) ' })
        if ($lines.Count -eq 0) { Stop-With 'report: no results, the test console did not load' }
        $lines | Select-Object -Last 60 | ForEach-Object { $_ -replace ' #\d+', '' }
        Get-ChildItem -Path (Join-Path $Data 'track') -Filter '*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 3 | ForEach-Object { "tracking: $($_.Name), $([math]::Ceiling($_.Length / 1KB)) KB" }
        $core = @(Get-LogLines (Join-Path $Game 'UserData/ExpandedCore/core.log') | Where-Object { $_ })
        if ($core.Count -gt 0) { Write-Output "--- core.log, $(@($core | Where-Object { $_ -match '^\S+ \S+ FAIL ' }).Count) FAIL"; $core | Select-Object -Last 120 }
    }
}
