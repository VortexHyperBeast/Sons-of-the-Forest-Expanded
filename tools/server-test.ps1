# Runs the mod on the game's free dedicated server, for some minutes and with nobody on it: does it start, which features fail,
# does the world's data come back after a restart. Only in GitHub's build ([server] in the commit message). Nothing of the server is kept.
#   server-test.ps1 <folder with ExpandedCore.zip> [minutes]
param([Parameter(Mandatory)][string]$Packages, [int]$Minutes = 6)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$here = Split-Path -Parent $PSScriptRoot
$refs = Get-Content "$here/tools/get-references.sh"
function Pinned($name) { ($refs | Where-Object { $_ -match "^$name=(.+)$" } | ForEach-Object { $Matches[1] })[0..99] -join '' }
$loader = Pinned 'REDLOADER_VERSION'
$sha = Pinned 'REDLOADER_SHA'
$depot = Pinned 'DEPOT_VERSION'
$work = Join-Path ([IO.Path]::GetTempPath()) 'expanded-server'
$server = "$work/server"; $data = "$work/data"
New-Item -ItemType Directory -Force $server, $data | Out-Null

Invoke-WebRequest "https://github.com/ToniMacaroni/RedLoader/releases/download/$loader/RedLoader.zip" -OutFile "$work/redloader.zip"
if ((Get-FileHash "$work/redloader.zip").Hash -ne $sha) { throw 'RedLoader.zip is not the known one' }
Invoke-WebRequest "https://github.com/SteamRE/DepotDownloader/releases/download/DepotDownloader_$depot/DepotDownloader-windows-x64.zip" -OutFile "$work/depot.zip"
Expand-Archive "$work/depot.zip" "$work/depot"
& "$work/depot/DepotDownloader.exe" -app 2465200 -os windows -osarch 64 -dir $server | Select-Object -Last 3
if (-not (Test-Path "$server/SonsOfTheForestDS.exe")) { throw 'the server did not arrive' }
Expand-Archive "$work/redloader.zip" $server -Force
Expand-Archive (Join-Path $Packages 'ExpandedCore.zip') $server -Force

# Only for this machine: not on the internet's list, a password nobody knows, and a new world.
@{
    IpAddress = '0.0.0.0'; GamePort = 8766; QueryPort = 27016; BlobSyncPort = 9700
    ServerName = 'Expanded build test'; MaxPlayers = 1; Password = [guid]::NewGuid().ToString('N'); LanOnly = $true
    SaveSlot = 1; SaveMode = 'Continue'; GameMode = 'Normal'; SaveInterval = 60; IdleDayCycleSpeed = 1.0
    IdleTargetFramerate = 30; ActiveTargetFramerate = 30; LogFilesEnabled = $true; TimestampLogFilenames = $false; TimestampLogEntries = $true
    SkipNetworkAccessibilityTest = $true; GameSettings = @{}; CustomGameModeSettings = @{}
} | ConvertTo-Json | Set-Content "$data/dedicatedserver.cfg" -Encoding ascii

$log = "$server/UserData/ExpandedCore/core.log"
function Lines($file) { if (Test-Path $file) { @(Get-Content $file) } else { @() } }

# What the loader and the game write, wherever they put it.
function Logs {
    @(Get-ChildItem "$server/_RedLoader" -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.log', '.txt' }) +
    @(Get-ChildItem $server -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -eq '.log' }) +
    @(Get-ChildItem $data -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.log', '.txt' }) +
    @(Get-ChildItem "$env:USERPROFILE/AppData/LocalLow/Endnight" -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.log', '.txt' })
}

function Tell-Logs([int]$tail) {
    foreach ($file in Logs) {
        Write-Output "==== $($file.Name), $($file.Length) bytes: errors and the loader's words"
        Lines $file.FullName | Select-String -Pattern 'error|exception|\[Expanded\]' | Select-Object -First 60 | ForEach-Object { $_.Line }
        Write-Output '---- the end'
        Lines $file.FullName | Select-Object -Last $(if ($file.Name -like 'sotf_log*') { 80 } else { $tail })
    }
}

# Starts the server. Ends after the minutes with the world up, or early when nothing moves any more.
function Run([string]$what, [int]$most) {
    Write-Output "==== $what"
    $before = (Lines $log).Count
    Get-ChildItem $data -Recurse -File -Filter 'sotf_log*.txt' | Remove-Item
    $game = Start-Process "$server/SonsOfTheForestDS.exe" "-userdatapath `"$data`"" -WorkingDirectory $server -PassThru
    $end = (Get-Date).AddMinutes($most); $up = $null; $quiet = 0; $size = 0; $used = 0.0; $said = Get-Date; $again = $false
    while ((Get-Date) -lt $end -and -not $game.HasExited) {
        Start-Sleep 5
        $game.Refresh()
        if ($game.HasExited) { break }
        if (-not $up -and (Lines $log | Select-Object -Skip $before | Select-String 'the world is up')) {
            $up = Get-Date
            Write-Output "world up after $([int]($up - $game.StartTime).TotalSeconds) s, memory $([int]($game.WorkingSet64 / 1MB)) MB"
            $end = $up.AddMinutes($Minutes)
        }
        $now = (Logs | Measure-Object Length -Sum).Sum; $cpu = $game.TotalProcessorTime.TotalSeconds
        $quiet = if ($now -eq $size -and $cpu - $used -lt 0.5) { $quiet + 1 } else { 0 }
        ($size, $used) = ($now, $cpu)
        if (((Get-Date) - $said).TotalSeconds -ge 60) {
            $said = Get-Date
            Write-Output "$([int]($said - $game.StartTime).TotalSeconds) s: processor $([int]$cpu) s, memory $([int]($game.WorkingSet64 / 1MB)) MB, logs $now bytes"
        }
        # The game's own start checks write a file at the first start and then only wait to be started again.
        if (-not $up -and (Logs | Where-Object { Lines $_.FullName | Select-String 'Please restart the server' })) {
            Write-Output "$([int]((Get-Date) - $game.StartTime).TotalSeconds) s: the server asks to be started again"
            $again = $true
            break
        }
        if (-not $up -and $quiet -ge 24) { Write-Output 'FAIL nothing has moved for two minutes'; break }
    }
    if ($game.HasExited) { Write-Output "FAIL the server ended by itself, code $($game.ExitCode)" }
    else {
        Write-Output "processor time $([int]$game.TotalProcessorTime.TotalSeconds) s, memory $([int]($game.WorkingSet64 / 1MB)) MB"
        if (-not $up) { Get-Process | Where-Object { $_.MainWindowTitle } | ForEach-Object { "window of $($_.ProcessName): $($_.MainWindowTitle)" } }
        Stop-Process -Id $game.Id; $game.WaitForExit()
    }
    if ($again) { return }
    if (-not $up) { Write-Output 'FAIL the world never came up' }
    Lines $log | Select-Object -Skip $before | Select-Object -First 400
}

Run 'first start, new world' 14
# Its checks make one missing file at each start.
foreach ($i in 1..5) {
    if (-not (Logs | Where-Object { Lines $_.FullName | Select-String 'Please restart the server' })) { break }
    Run "started again ($i), new world" 14
}
$cameUp = [bool](Lines $log | Select-String 'the world is up')
Tell-Logs $(if ($cameUp) { 15 } else { 60 })
if (-not $cameUp) { exit 1 }
Write-Output '==== saved'
Get-ChildItem $data -Recurse -File | Select-Object -First 40 | ForEach-Object { "$($_.FullName.Substring($data.Length)) $($_.Length)" }
Run 'second start, the same world' 12
