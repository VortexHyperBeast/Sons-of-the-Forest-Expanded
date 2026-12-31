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
  .\console.ps1 round [new]              the combined round (solo-round.txt): starts the game and new worlds by itself, goes on after a
                                        crash without the feature that was tested, and where it stopped when started again; "new" begins again
  .\console.ps1 round short             the same with only the parts that matter most (short-round.txt), about an hour, from the beginning
  .\console.ps1 round rest              after "round short": all other parts of the combined round, nothing twice
  .\console.ps1 round batch             the same with the newest features only (batch-round.txt), from the beginning; "round" goes on with it
  .\console.ps1 pause                   stop the running round: its files are written, the game is closed, "round" goes on later with the same part.
                                        pause-round.cmd and resume-round.cmd do it with a double-click. Closing the game by hand pauses too
  .\console.ps1 results                 write the short result files of the last round again (results.ps1), also in the middle of a round
  .\console.ps1 cancel                  stop the running command (stopping the script with Ctrl+C does it too)
  .\console.ps1 report                  PASS and FAIL lines so far, and the log of Expanded Core
#>
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('install', 'partner', 'host', 'guest', 'do', 'run', 'round', 'pause', 'results', 'cancel', 'report')]
    [string]$Action,
    [Parameter(Position = 1)]
    [string]$Value = '',
    [string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Sons Of The Forest',
    [int]$Seconds = 0,
    # Seconds the game gets after a command that changed something, before the next one. Commands that only look need none.
    [double]$Settle = 1.2,
    [switch]$NoStart
)
$ErrorActionPreference = 'Stop'

$Proof = Join-Path $Game 'UserData/ExpandedProof'
$Data = Join-Path $Game 'UserData/ExpandedTestConsole'
$Commands = Join-Path $Data 'commands'
$Log = Join-Path $Data 'console.log'

$PauseFile = Join-Path $Data 'round-pause.txt'
$RunningFile = Join-Path $Data 'round-running.txt'

function Stop-With([string]$Text) { Write-Output "FAIL $Text"; exit 1 }

# With -NoStart nobody starts or closes the game; for the tests of this script a file "closed" plays a game that is gone.
function Test-GameGone { if ($NoStart) { Test-Path -LiteralPath (Join-Path $Data 'closed') } else { -not (Test-GameRunning) } }

function Test-GameRunning { [bool](Get-Process -Name 'SonsOfTheForest*' -ErrorAction SilentlyContinue) }

function Test-Paused { Test-Path -LiteralPath $PauseFile }

# Is another window busy with a round?
function Test-RoundRunning {
    if (-not (Test-Path -LiteralPath $RunningFile)) { return $false }
    $id = "$(Get-Content -LiteralPath $RunningFile -TotalCount 1)" -as [int]
    if (-not $id -or $id -eq $PID) { return $false }
    # After a crash of the PC the number may belong to something else.
    return "$((Get-Process -Id $id -ErrorAction SilentlyContinue).ProcessName)" -match '^(powershell|pwsh)'
}

function Get-LogLines([string]$File = $Log) {
    # The game may be writing at the same moment.
    if (-not (Test-Path -LiteralPath $File)) { return @() }
    for ($try = 1; ; $try++) {
        try { $stream = [IO.File]::Open($File, 'Open', 'Read', 'ReadWrite'); break }
        catch [IO.IOException] { if ($try -ge 20) { throw }; Start-Sleep -Milliseconds 50 }
    }
    try { (New-Object IO.StreamReader($stream)).ReadToEnd() -split "`r?`n" } finally { $stream.Dispose() }
}

# Only the whole lines written since the last look: at the end of a round the log is some megabytes long.
function Get-NewLogLines([ref]$From) {
    if (-not (Test-Path -LiteralPath $Log)) { return @() }
    for ($try = 1; ; $try++) {
        try { $stream = [IO.File]::Open($Log, 'Open', 'Read', 'ReadWrite'); break }
        catch [IO.IOException] { if ($try -ge 20) { throw }; Start-Sleep -Milliseconds 50 }
    }
    try {
        # Shorter than before: somebody deleted it, and it began anew.
        if ($stream.Length -lt $From.Value) { $From.Value = [long]0 }
        $length = [int]($stream.Length - $From.Value)
        if ($length -eq 0) { return @() }
        $null = $stream.Seek($From.Value, 'Begin')
        $bytes = New-Object byte[] $length
        $got = 0
        while ($got -lt $length) { $n = $stream.Read($bytes, $got, $length - $got); if ($n -eq 0) { break }; $got += $n }
    }
    finally { $stream.Dispose() }
    # The game may be in the middle of its last line.
    $end = $got - 1
    while ($end -ge 0 -and $bytes[$end] -ne 10) { $end-- }
    if ($end -lt 0) { return @() }
    $From.Value += [long]($end + 1)
    return @([Text.Encoding]::UTF8.GetString($bytes, 0, $end) -split "`r?`n")
}

# These only look, or wait by themselves.
$OnlyLooks = '^(wait|frames|picture|film|track|report|core (cost|costreset|ready|status|parts|logcheck|note|expect)\b|core \w+ (status|count|list|watch|unwatch|last|limits|fps)\b)'
$script:Changed = [DateTime]::MinValue

# Sends one command, shows its log lines as they come and returns $true for PASS.
function Send-GameCommand([string]$Text, [int]$Limit) {
    New-Item -ItemType Directory -Force -Path $Commands | Out-Null
    $rest = ($script:Changed.AddSeconds($Settle) - [DateTime]::UtcNow).TotalMilliseconds
    if ($rest -gt 0) { Start-Sleep -Milliseconds ([int]$rest) }
    $from = [long]$(if (Test-Path -LiteralPath $Log) { (Get-Item -LiteralPath $Log).Length } else { 0 })
    $id = [DateTime]::UtcNow.Ticks
    $draft = Join-Path $Commands "$id.tmp"
    $command = Join-Path $Commands "$id.cmd"
    # The game cancels the command when this file is gone or no longer renewed.
    $alive = Join-Path $Commands "$id.alive"
    Set-Content -LiteralPath $alive -Value ''
    Set-Content -LiteralPath $draft -Value $Text -Encoding UTF8
    Move-Item -LiteralPath $draft -Destination $command
    $end = (Get-Date).AddSeconds($Limit); $look = Get-Date
    try {
        while ((Get-Date) -lt $end) {
            if (Test-Paused) { $script:LastFail = "${Text}: paused"; return $false }
            foreach ($line in @(Get-NewLogLines ([ref]$from))) {
                if ($line -notmatch " #$id ") { continue }
                $line = $line -replace " #$id", ''
                Write-Host $line
                if ($line -match '^\S+ \S+ PASS ') { return $true }
                if ($line -match '^\S+ \S+ FAIL ') { $script:LastFail = $line -replace '^\S+ \S+ FAIL ', ''; return $false }
            }
            Start-Sleep -Milliseconds 100
            # Asking for the game's process is slow, once a second is enough.
            if ((Get-Date) -lt $look) { continue }
            $look = (Get-Date).AddSeconds(1)
            # "host" waits for a game that is only starting, but not in a round: there the menu is open already.
            if (($Text -notmatch '^(host|guest)' -or $script:InRound) -and (Test-GameGone)) {
                $script:LastFail = "${Text}: the game is gone"
                Write-Host "FAIL $script:LastFail"
                return $false
            }
            if (-not (Test-Path -LiteralPath $alive)) {
                $script:LastFail = "${Text}: cancelled"
                Write-Host "FAIL $script:LastFail"
                return $false
            }
            (Get-Item -LiteralPath $alive).LastWriteTimeUtc = [DateTime]::UtcNow
        }
        $script:LastFail = "${Text}: no result within $Limit s"
        Write-Host "FAIL $script:LastFail"
        return $false
    }
    finally {
        if ($Text -notmatch $OnlyLooks) { $script:Changed = [DateTime]::UtcNow }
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

# Runs a step file. Indented lines belong to the line above them: after a failure the rest of such a block is left out.
# "! command" has to fail. With $CostIsNote a part that is only slow ("core cost" over its limit) has not failed.
function Invoke-Steps([string]$File, [bool]$CostIsNote = $false) {
    $steps = @(Get-Content -LiteralPath $File | ForEach-Object { $_.TrimEnd() } | Where-Object { $_ -and -not $_.TrimStart().StartsWith('#') })
    $result = @{ Total = $steps.Count; Bad = @(); Why = @(); Notes = @(); Skipped = 0; Left = @(); Dead = '' }
    $broken = $false; $silent = 0; $stuck = $false; $hopeless = $false
    foreach ($line in $steps) {
        $step = $line.Trim()
        if ($line -eq $step) {
            $broken = $false
            # A window or scene that stayed open spoils no more than its own block. What "free" cannot end is not tried again and again.
            if ($stuck -and -not $hopeless) { $hopeless = -not (Send-GameCommand 'free' 200) }
            $stuck = $false
        }
        if ($broken) { Write-Host "SKIP $step"; $result.Skipped++; $result.Left += $step; continue }
        $wanted = -not $step.StartsWith('!')
        $step = $step.TrimStart('!', ' ')
        $script:LastFail = ''
        $good = Send-GameCommand $step (Get-Limit $step)
        if (Test-Paused) { $result.Dead = 'paused'; break }
        if (Test-GameGone) { $result.Dead = 'crashed' }
        # A game that hangs answers nothing at all.
        if ($script:LastFail -match 'no result within') { $silent++ } else { $silent = 0 }
        if ($silent -ge 2) { $result.Dead = 'hangs' }
        if ($CostIsNote -and $wanted -and -not $good -and -not $result.Dead -and $script:LastFail -match '^core cost: [\d.]+ ms per frame') {
            $result.Notes += $script:LastFail
            continue
        }
        if ($good -ne $wanted -or $result.Dead) {
            $result.Bad += $step; $broken = $true
            if ($script:LastFail -match 'not in a world|no world|, in a world') { $stuck = $true }
            $result.Why += $(if ($good) { "${step}: passed, but it had to fail" } else { $script:LastFail })
        }
        if ($result.Dead) { break }
    }
    return $result
}

function Get-CoreLines { @(Get-LogLines (Join-Path $Game 'UserData/ExpandedCore/core.log') | Where-Object { $_ }) }

# A game that is gone leaves its last words only in its own logs, and the next start overwrites them. Accounts and user names are taken out.
function Save-Evidence([string]$Part) {
    $folder = Join-Path $Data 'lost'
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $files = @{ loader = (Join-Path $Game '_Redloader/Latest.log') }
    if ($env:USERPROFILE) { $files.game = Join-Path $env:USERPROFILE 'AppData/LocalLow/Endnight/SonsOfTheForest/Player.log' }
    foreach ($name in $files.Keys) {
        if (-not (Test-Path -LiteralPath $files[$name])) { continue }
        try { $lines = @(Get-LogLines $files[$name] | Select-Object -Last 400 | ForEach-Object { $_ -replace '7656119\d{10}', '(id)' -replace '([\\/]Users[\\/]+)[^\\/]+', '$1(user)' })
        if ($env:USERNAME) { $lines = @($lines | ForEach-Object { $_ -replace [regex]::Escape($env:USERNAME), '(user)' }) }
        Set-Content -LiteralPath (Join-Path $folder "lost-$Part-$name.log") -Value $lines -Encoding UTF8 }
        catch { Write-Host "the $name log was not kept: $_" }
    }
}

function Stop-Game {
    if ($NoStart) { return }
    Get-Process -Name 'SonsOfTheForest*' -ErrorAction SilentlyContinue | Stop-Process -Force
    for ($i = 0; $i -lt 60 -and (Test-GameRunning); $i++) { Start-Sleep -Seconds 1 }
    Start-Sleep -Seconds 5
}

# Back to the main menu, with the game started if needed.
function Open-Menu {
    if ($NoStart) { Remove-Item -LiteralPath (Join-Path $Data 'closed') -ErrorAction SilentlyContinue }
    elseif (-not (Test-GameRunning)) {
        Write-Host 'starting the game'
        Start-Process 'steam://rungameid/1326470'
        # Slow at the first start after an update.
        for ($i = 0; $i -lt 300 -and -not (Test-GameRunning) -and -not (Test-Paused); $i++) { Start-Sleep -Seconds 1 }
        Start-Sleep -Seconds 20
    }
    # Asked again: right after the start nobody listens yet.
    for ($try = 1; $try -le 3; $try++) {
        if (Send-GameCommand 'title' 400) { return $true }
        if ((Test-GameGone) -or (Test-Paused)) { return $false }
    }
    return $false
}

# Always a new world, alone, private. An old save is never opened.
function Open-World {
    if (-not (Open-Menu)) { return $false }
    return (Send-GameCommand 'host alone' 1200) -and -not (Test-GameGone)
}

# Why the round has to stop here, or nothing. The core mod writes a line when the game is closed in the normal way; a crash leaves none.
function Get-StopReason([DateTime]$Since) {
    if (Test-Paused) { return 'paused' }
    if (-not (Test-GameGone)) { return '' }
    $from = $Since.ToString('yyyy-MM-dd HH:mm:ss')
    for ($try = 1; $try -le 6; $try++) {
        $quit = @(Get-CoreLines | Select-Object -Last 40 | Where-Object { $_ -match "INFO $QuitLine" -and [string]::CompareOrdinal($_.TrimStart([char]0xFEFF).Substring(0, 19), $from) -ge 0 })
        if ($quit.Count) { return 'the game was closed by hand' }
        Start-Sleep -Milliseconds 500
    }
    return ''
}
$QuitLine = 'the game was closed in an orderly way'

function Invoke-Round([bool]$Again) {
    $script:InRound = $true
    $done = Join-Path $Data 'round-done.txt'; $report = Join-Path $Data 'round-report.txt'; $partTimes = Join-Path $Data 'round-parts.txt'
    $core = Join-Path $Game 'UserData/ExpandedCore'; $off = Join-Path $core 'off.txt'; $apart = Join-Path $Data 'round-apart.txt'
    $menus = Join-Path $Game 'Mods/ExpandedMenus.dll'
    # Which round it is: "round" alone goes on with the one that was begun.
    $chosen = Join-Path $Data 'round-list.txt'
    $list = if (Test-Path -LiteralPath $chosen) { "$(Get-Content -LiteralPath $chosen -TotalCount 1)".Trim() } else { 'solo-round.txt' }
    New-Item -ItemType Directory -Force -Path $Data, $core | Out-Null
    if ($Again) {
        Remove-Item -LiteralPath $done, $report, $partTimes, $off, $apart, (Join-Path $Data 'pictures'), (Join-Path $Data 'lost') -Recurse -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath "$menus.off") { Move-Item -LiteralPath "$menus.off" -Destination $menus -Force }
    }

    function Add-Report([string[]]$Lines) { $Lines | ForEach-Object { Write-Host $_ }; Add-Content -LiteralPath $report -Value $Lines -Encoding UTF8 }
    function Set-Off([string[]]$Names) {
        foreach ($name in $Names) {
            if ($name -eq 'menus') { if (Test-Path -LiteralPath $menus) { Move-Item -LiteralPath $menus -Destination "$menus.off" -Force } }
            else { Add-Content -LiteralPath $off -Value $name -Encoding ASCII }
        }
    }

    # The part is not noted as done, so "round" begins it again, in a new world and with all its features.
    function Suspend-Round([string]$Part, [string]$Why) {
        if (Test-GameGone) { Save-Lost $Part }
        Stop-Game
        Add-Report "PAUSED in ${Part}: $Why. `"round`" goes on with this part"
        $checked = Test-OldSaves
        Write-Output $checked
        Save-Round $report
        Remove-Item -LiteralPath $PauseFile -ErrorAction SilentlyContinue
        if ($checked -match '^FAIL') { Stop-With 'round: look at the old saves before anything else' }
        Write-Output "PASS round paused in $Part, the game is closed. Go on with resume-round.cmd or `"console.ps1 round`""
    }

    $place = 'unknown'; $wantNew = $true; $where = 'world'
    foreach ($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot $list)) {
        $line = $line.Trim()
        if (-not $line -or $line.StartsWith('#')) { continue }
        if ($line -eq 'title') { $where = 'menu'; continue }
        if ($line -eq 'new world') { $where = 'world'; $wantNew = $true; continue }
        $part, $names = $line -split '\s*\|\s*', 2
        $features = @("$names" -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        if ((Test-Path -LiteralPath $done) -and @(Get-Content -LiteralPath $done) -contains $part) { continue }

        # One by one: every part starts the game with nothing but its own features.
        $alone = Test-Path -LiteralPath $apart
        if ($alone) {
            Stop-Game; $place = 'unknown'
            Set-Content -LiteralPath $off -Value "all but $($features -join ', ')" -Encoding ASCII
            # The menus are a mod of their own.
            if ($features -notcontains 'menus') { Set-Off 'menus' }
            elseif (Test-Path -LiteralPath "$menus.off") { Move-Item -LiteralPath "$menus.off" -Destination $menus -Force }
        }
        else {
            $out = @(if (Test-Path -LiteralPath $off) { Get-Content -LiteralPath $off })
            if (Test-Path -LiteralPath "$menus.off") { $out += 'menus' }
            $left = @($features | Where-Object { $out -contains $_ })
            if ($left.Count -gt 0) {
                Add-Report "LEFT OUT $part, because of an earlier crash: $($left -join ', ')"
                Add-Content -LiteralPath $done -Value $part -Encoding ASCII
                continue
            }
        }

        $ready = $true; $since = Get-Date; $stop = ''
        if ($where -eq 'menu') { if ($place -ne 'menu') { $ready = Open-Menu; $place = 'menu' } }
        elseif ($place -ne 'world' -or $wantNew) {
            $ready = Open-World
            if (-not $ready) { $stop = Get-StopReason $since }
            if (-not $ready -and -not $stop) { Write-Host 'once more, with the game started again'; Save-Lost $part; Stop-Game; $since = Get-Date; $ready = Open-World }
            $place = 'world'; $wantNew = $false
        }
        # What the last part left open must not spoil this one: a window, a scene, the player on the ground.
        elseif (-not (Send-GameCommand 'free' 200)) {
            $why = $script:LastFail; $ready = $false; $stop = Get-StopReason $since
            if (-not $stop) {
                Add-Report "STUCK before ${part}: $why. It gets a new world"
                Save-Lost $part; Stop-Game; $since = Get-Date; $ready = Open-World
            }
        }
        if (-not $ready) {
            if (-not $stop) { $stop = Get-StopReason $since }
            if ($stop) { Suspend-Round $part $stop; return }
            Save-Lost $part
            $last = @(Get-CoreLines | Select-Object -Last 8 | ForEach-Object { "    $_" })
            Stop-Game; $place = 'unknown'
            if ($alone) {
                Add-Report (@("NO WORLD for ${part}: the game does not get that far, also with nothing but its own features") + $last)
                Add-Content -LiteralPath $done -Value $part -Encoding ASCII
                continue
            }
            Set-Content -LiteralPath $apart -Value 'one by one' -Encoding ASCII
            Add-Report (@("NO WORLD at ${part}: $script:LastFail. From here on every part runs with nothing but its own features") + $last)
            Invoke-Round $false
            return
        }

        # Virginia keeps her gun from part to part and would shoot the cannibals of the others. No matter if she is not there.
        if ($where -eq 'world') { $null = Send-GameCommand "core virginia order $(if ($features -contains 'virginia') { 'ends' } else { 'quiet' })" 60 }

        Write-Host "=== $part"
        $before = (Get-CoreLines).Count
        $clock = [Diagnostics.Stopwatch]::StartNew(); $began = Get-Date
        # The idle world of basics-solo is the real test of the speed.
        $result = Invoke-Steps (Join-Path $PSScriptRoot "$part.txt") ($part -ne 'basics-solo')
        if ($result.Dead -in 'paused', 'crashed') {
            $stop = Get-StopReason $since
            if ($stop) { Suspend-Round $part $stop; return }
        }
        # The logs have no marks for the parts, results.ps1 cuts them by the clock.
        $times = [ordered]@{ part = $part; start = $began.ToString('yyyy-MM-dd HH:mm:ss'); end = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'); skipped = @($result.Left) }
        Add-Content -LiteralPath $partTimes -Value (ConvertTo-Json $times -Compress) -Encoding UTF8
        $lines = Get-CoreLines
        $new = @(if ($lines.Count -ge $before) { $lines | Select-Object -Skip $before } else { $lines })
        $word = if ($result.Dead) { "CRASH ($($result.Dead))" } elseif ($result.Bad.Count) { 'BAD' } else { 'OK' }
        $text = @("$word ${part}: $($result.Total - $result.Bad.Count - $result.Skipped) of $($result.Total) steps, $($result.Bad.Count) failed, $($result.Skipped) skipped, $([math]::Round($clock.Elapsed.TotalMinutes, 1)) min")
        $text += @($result.Why | ForEach-Object { "  $($_.Substring(0, [Math]::Min(400, $_.Length)))" })
        $text += @($result.Notes | ForEach-Object { "  NOTE $($_.Substring(0, [Math]::Min(400, $_.Length)))" })
        $text += @($new | Where-Object { $_ -match '^\S+ \S+ FAIL ' } | Select-Object -First 8 | ForEach-Object { "  core.log: $($_.Substring(0, [Math]::Min(400, $_.Length)))" })
        if ($result.Dead) { $text += @($new | Select-Object -Last 8 | ForEach-Object { "    $($_.Substring(0, [Math]::Min(300, $_.Length)))" }) }
        Add-Report $text
        Add-Content -LiteralPath $done -Value $part -Encoding ASCII
        if ($result.Dead) {
            Save-Lost $part
            Stop-Game; $place = 'unknown'
            if (-not $alone) { Set-Off $features }
        }
    }

    $all = @(Get-Content -LiteralPath $report)
    $sum = "ROUND done: $(@($all -match '^OK ').Count) parts OK, $(@($all -match '^BAD ').Count) with failures, $(@($all -match '^CRASH ').Count) crashes, $(@($all -match '^(LEFT OUT|NO WORLD)').Count) not run"
    Add-Report $sum
    # Everything is written, and the check of the saves needs the game closed.
    Stop-Game
    $checked = Test-OldSaves
    Write-Output $checked
    Save-Round $report
    if ($checked -match '^FAIL') { Stop-With 'round: look at the old saves before anything else' }
    Write-Output "PASS $sum. Send UserData/ExpandedTestConsole/round.zip"
}

# Keeps the ends of the game's own logs before it is started again and overwrites them (Save-Evidence).
function Save-Lost([string]$Part) {
    if (Get-Command Save-Evidence -CommandType Function -ErrorAction SilentlyContinue) { try { Save-Evidence $Part } catch { Write-Host "the game's logs were not kept: $_" } }
}

# Compares the old saves with the backup (ally.ps1) and keeps the answer for the results.
function Test-OldSaves {
    $file = Join-Path $Data 'save-check.txt'; $ally = Join-Path $PSScriptRoot 'ally.ps1'
    Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue
    if (-not (Test-Path -LiteralPath $ally)) { return 'NOTE the old saves were not checked, ally.ps1 is not here' }
    try { $said = @(& (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File $ally check -Game $Game | ForEach-Object { "$_" }) } catch { $said = @("FAIL check: $_") }
    $last = "$(@($said | Where-Object { $_ -match '^(PASS|FAIL) ' })[-1])"
    if (-not $last) { $last = 'FAIL check: no answer' }
    Set-Content -LiteralPath $file -Value $last -Encoding UTF8
    return $last
}

# Short result files without private details, for GitHub. What goes wrong here must not cost the round.
function Write-Results([string]$Folder) {
    $script = Join-Path $PSScriptRoot 'results.ps1'
    if (-not (Test-Path -LiteralPath $script)) { Write-Output 'NOTE no results.ps1 here, no short results'; return }
    try { & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File $script $Folder -NamesFile (Join-Path $Data 'private-names.txt') | ForEach-Object { "$_" } }
    catch { Write-Output "FAIL results: $_" }
}

# A function of its own: outside Windows even preparing to run this ends the script.
function Save-Pictures([string]$Folder) {
    try {
        Add-Type -AssemblyName System.Drawing
        foreach ($file in Get-ChildItem -Path (Join-Path $Data 'pictures') -Filter '*.png' -ErrorAction SilentlyContinue) {
            $big = [Drawing.Image]::FromFile($file.FullName)
            $small = New-Object Drawing.Bitmap $big, 960, ([int](960 * $big.Height / $big.Width))
            $small.Save((Join-Path $Folder "$($file.BaseName).jpg"), [Drawing.Imaging.ImageFormat]::Jpeg)
            $small.Dispose(); $big.Dispose()
        }
    }
    catch { Write-Host "the pictures were not made smaller: $_" }
}

# Everything for the report in one file, pictures small.
function Save-Round([string]$Report) {
    $folder = Join-Path $Data 'round'
    Remove-Item -LiteralPath $folder, "$folder.zip" -Recurse -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    foreach ($file in $Report, $Log, (Join-Path $Data 'round-parts.txt'), (Join-Path $Data 'save-check.txt'), (Join-Path $PSScriptRoot 'build.txt'), (Join-Path $Game 'UserData/ExpandedCore/core.log'), (Join-Path $Game 'UserData/ExpandedMenus/menus.log')) {
        if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination $folder }
    }
    Get-ChildItem -Path (Join-Path $Data 'lost') -Filter 'lost-*.log' -ErrorAction SilentlyContinue | Copy-Item -Destination $folder
    if ($env:OS -eq 'Windows_NT') { Save-Pictures $folder }
    else { Copy-Item -Path (Join-Path $Data 'pictures/*.png') -Destination $folder -ErrorAction SilentlyContinue }
    Write-Results $folder
    Compress-Archive -Path (Join-Path $folder '*') -DestinationPath "$folder.zip"
}

switch ($Action) {
    'install' {
        if (Test-GameRunning) { Stop-With 'the game is running, close it first' }
        if (-not (Test-Path -LiteralPath (Join-Path $Game 'Mods/ExpandedProof.dll'))) { Stop-With 'Expanded Proof is not installed (ally.ps1), its save lock is needed' }
        $mod = Join-Path $PSScriptRoot 'Mods'
        if (-not (Test-Path -LiteralPath (Join-Path $mod 'ExpandedTestConsole.dll'))) { Stop-With 'Mods\ExpandedTestConsole.dll is not next to this script' }
        Copy-Item -Path (Join-Path $mod '*') -Destination (Join-Path $Game 'Mods') -Recurse -Force
        New-Item -ItemType Directory -Force -Path $Commands | Out-Null
        # For somebody at the PC: a double-click is enough to get it back.
        if ($env:OS -eq 'Windows_NT') { try {
            $shell = New-Object -ComObject WScript.Shell
            foreach ($link in @{ Name = 'Pause the test round'; File = 'pause-round.cmd' }, @{ Name = 'Go on with the test round'; File = 'resume-round.cmd' }) {
                $file = Join-Path $PSScriptRoot $link.File
                if (-not (Test-Path -LiteralPath $file)) { continue }
                $shortcut = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) "$($link.Name).lnk"))
                $shortcut.TargetPath = $file; $shortcut.WorkingDirectory = $PSScriptRoot; $shortcut.Save()
            }
        }
        catch { Write-Output "NOTE no shortcuts on the desktop: $_" } }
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
        $result = Invoke-Steps $Value
        if ($result.Bad.Count -gt 0) { Stop-With "run: $($result.Bad.Count) of $($result.Total) steps failed, $($result.Skipped) skipped: $($result.Bad -join ', ')" }
        Write-Output "PASS run: all $($result.Total) steps passed"
    }
    'round' {
        Assert-Installed
        if ($Value -notin '', 'new', 'short', 'rest', 'batch') { Stop-With 'round to go on, round new for everything, round short for what matters most, round rest for the others after it, round batch for the newest features only' }
        if (Test-RoundRunning) { Stop-With 'round: one is running already in another window' }
        if (-not $Seconds) { $Seconds = 120 }
        New-Item -ItemType Directory -Force -Path $Data | Out-Null
        Remove-Item -LiteralPath $PauseFile -ErrorAction SilentlyContinue
        if ($Value) {
            Set-Content -LiteralPath (Join-Path $Data 'round-list.txt') -Value $(switch ($Value) { 'batch' { 'batch-round.txt' } 'short' { 'short-round.txt' } default { 'solo-round.txt' } }) -Encoding ASCII
        }
        Set-Content -LiteralPath $RunningFile -Value $PID -Encoding ASCII
        try { Invoke-Round ($Value -in 'new', 'short', 'batch') } finally { Remove-Item -LiteralPath $RunningFile -ErrorAction SilentlyContinue }
    }
    'pause' {
        if (-not (Test-RoundRunning)) { Stop-With 'pause: no round is running' }
        Set-Content -LiteralPath $PauseFile -Value 'paused by hand' -Encoding ASCII
        Write-Output 'The round stops now, writes its files and closes the game. This takes up to a few minutes.'
        for ($i = 0; $i -lt 300 -and (Test-RoundRunning); $i++) { Start-Sleep -Seconds 1 }
        if (Test-RoundRunning) { Stop-With 'pause: the round has not answered for 5 minutes. Close its window and the game' }
        Write-Output 'PASS pause: the round has stopped and the game is closed. resume-round.cmd goes on with it'
    }
    'results' {
        $report = Join-Path $Data 'round-report.txt'
        if (-not (Test-Path -LiteralPath $report)) { Stop-With 'results: there was no round yet' }
        Save-Round $report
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
