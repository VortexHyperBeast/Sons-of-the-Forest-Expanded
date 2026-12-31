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
function Run([string]$what, [int]$most) {
    Write-Output "==== $what"
    $before = (Lines $log).Count
    $game = Start-Process "$server/SonsOfTheForestDS.exe" "-userdatapath `"$data`"" -WorkingDirectory $server -PassThru
    $end = (Get-Date).AddMinutes($most); $up = $null
    while ((Get-Date) -lt $end -and -not $game.HasExited) {
        Start-Sleep 5
        if (-not $up -and (Lines $log | Select-Object -Skip $before | Select-String 'the world is up')) {
            $up = Get-Date
            Write-Output "world up after $([int]($up - $game.StartTime).TotalSeconds) s, memory $([int]($game.WorkingSet64 / 1MB)) MB"
            $end = $up.AddMinutes($Minutes)
        }
        $game.Refresh()
    }
    if ($game.HasExited) { Write-Output "FAIL the server ended by itself, code $($game.ExitCode)" }
    else { Write-Output "processor time $([int]$game.TotalProcessorTime.TotalSeconds) s, memory $([int]($game.WorkingSet64 / 1MB)) MB"; Stop-Process -Id $game.Id; $game.WaitForExit() }
    if (-not $up) { Write-Output 'FAIL the world never came up' }
    Lines $log | Select-Object -Skip $before | Select-Object -First 400
}

Run 'first start, new world' 20
$loaderLogs = Get-ChildItem $server -Recurse -Include 'Latest.log', 'Player.log', 'sotf_log*.txt' -ErrorAction SilentlyContinue
$loaderLogs += Get-ChildItem $data -Recurse -Include '*.txt', '*.log' -ErrorAction SilentlyContinue
foreach ($file in $loaderLogs) {
    Write-Output "==== $($file.Name), $($file.Length) bytes: errors and the loader's words"
    Lines $file.FullName | Select-String -Pattern 'error|exception|\[Expanded\]|===|\|\|\||mod ' | Select-Object -First 80 | ForEach-Object { $_.Line }
    Write-Output "---- the end"
    Lines $file.FullName | Select-Object -Last 15
}
Write-Output '==== saved'
Get-ChildItem $data -Recurse -File | Select-Object -First 40 | ForEach-Object { "$($_.FullName.Substring($data.Length)) $($_.Length)" }
Run 'second start, the same world' 12
