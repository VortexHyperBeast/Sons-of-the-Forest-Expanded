# Runs tools/console.ps1 against a made-up game folder. A background job plays the game's part.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
$game = Join-Path $root 'game'; $package = Join-Path $root 'package'
New-Item -ItemType Directory -Force -Path "$game/Mods", "$game/UserData", "$package/Mods/ExpandedTestConsole" | Out-Null
Copy-Item (Join-Path $PSScriptRoot '../tools/console.ps1'), (Join-Path $PSScriptRoot '../tools/results.ps1') $package
Set-Content "$package/Mods/ExpandedTestConsole.dll" 'dll'; Set-Content "$package/Mods/ExpandedTestConsole/manifest.json" '{}'
$shell = (Get-Process -Id $PID).Path
$script:failed = 0

function Test-Step([string]$Expect, [string[]]$Arguments) {
    $out = (& $shell -NoProfile -ExecutionPolicy Bypass -File "$package/console.ps1" @Arguments -Game $game 2>&1 | Out-String).Trim()
    $ok = $out -match $Expect
    if (-not $ok) { $script:failed++ }
    Write-Output "$(if ($ok) { 'ok  ' } else { 'BAD ' }) $Arguments -> $out"
}

Test-Step '^FAIL Expanded Proof' 'install'
Test-Step '^FAIL run "install"' 'host'
Set-Content "$game/Mods/ExpandedProof.dll" 'dll'; New-Item -ItemType Directory "$game/UserData/ExpandedProof" | Out-Null
Test-Step '^PASS install' 'install'
Test-Step '^FAIL give the 17' 'partner', '12'
Test-Step '^PASS partner' 'partner', '76561190000000001'
Test-Step '^FAIL host normal' 'host', 'creative'
Test-Step '^FAIL host normal' 'host', 'alone peaceful'
Test-Step '^FAIL the game is not running' 'do', 'god on'
Test-Step '^FAIL report' 'report'
Test-Step 'no result within 2 s' 'do', 'god on', '-NoStart', '-Seconds', '2'
if (Get-ChildItem "$game/UserData/ExpandedTestConsole/commands") { $script:failed++; Write-Output 'BAD  a command nobody took was left behind' }

# "cancel" ends a script that is still waiting.
$waiting = Start-Process $shell -PassThru -WindowStyle Hidden -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$package/console.ps1`" guest -NoStart -Seconds 60 -Game `"$game`""
$until = (Get-Date).AddSeconds(20)
while (-not (Get-ChildItem "$game/UserData/ExpandedTestConsole/commands/*.cmd") -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 200 }
Test-Step '^PASS cancel: 1 ' 'cancel'
if (-not $waiting.WaitForExit(10000)) { $script:failed++; Write-Output 'BAD  the cancelled script is still waiting'; Stop-Process $waiting }
if (Get-ChildItem "$game/UserData/ExpandedTestConsole/commands") { $script:failed++; Write-Output 'BAD  the cancelled command was left behind' }

$player = Start-Job -ArgumentList $game -ScriptBlock {
    param($game)
    $data = "$game/UserData/ExpandedTestConsole"
    # Add-Content sometimes loses a line while the script reads the log, the mod does not.
    function Add-Line([string]$Line) {
        for ($try = 1; ; $try++) {
            try { $stream = [IO.File]::Open("$data/console.log", 'Append', 'Write', 'ReadWrite'); break }
            catch { if ($try -ge 50) { throw }; Start-Sleep -Milliseconds 20 }
        }
        $writer = New-Object IO.StreamWriter($stream)
        try { $writer.WriteLine($Line) } finally { $writer.Dispose() }
    }
    while ($true) {
        foreach ($file in Get-ChildItem "$data/commands/*.cmd") {
            $text = (Get-Content -LiteralPath $file.FullName -Raw).Trim()
            Remove-Item -LiteralPath $file.FullName
            if ($text -eq 'wait 60' -and (Test-Path "$data/slow")) { continue }
            if ($text -eq 'quit') { [IO.File]::AppendAllText("$game/UserData/ExpandedCore/core.log", "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') INFO the game was closed in an orderly way`n"); Set-Content "$data/closed" ''; continue }
            if ($text -eq 'crash') { Set-Content "$data/closed" ''; continue }
            # A feature that keeps the game from opening a world, as long as it is on.
            if ($text -eq 'host alone' -and (Test-Path "$data/poison") -and -not (@(Get-Content "$game/UserData/ExpandedCore/off.txt" -ErrorAction SilentlyContinue) -match '^all but')) { $text = 'bad world' }
            # A window that stays open: everything fails until "free", or for good.
            $why = ''
            if ($text -like 'host*' -or ($text -eq 'free' -and "$(Get-Content "$data/open" -ErrorAction SilentlyContinue)" -ne 'open for good')) { Remove-Item "$data/open" -ErrorAction SilentlyContinue }
            elseif ((Test-Path "$data/open") -and $text -notlike 'core*' -and $text -ne 'title') { $why = ': the player is not in a world (or in a menu or cutscene)' }
            if ($text -like 'open*') { Set-Content "$data/open" $text }
            $result = if ($text -like 'bad*' -or $why) { 'FAIL' } else { 'PASS' }
            Add-Line "2026-01-01 00:00:00 INFO #$($file.BaseName) start: $text"
            if ($text -eq 'core cost') { $result = 'FAIL'; $why = ': 0.312 ms per frame of its own (limit 0.2), 0.331 with stalls, longest of its own 3.12 ms (limit 3), longest with the game''s and Windows'' stalls 54.60 ms; map: 0 errors' }
            Add-Line "2026-01-01 00:00:00 $result #$($file.BaseName) $text$why"
        }
        Start-Sleep -Milliseconds 100
    }
}
try {
    Test-Step 'PASS host peaceful$' 'host', 'peaceful', '-NoStart', '-Seconds', '20'
    Test-Step 'PASS guest$' 'guest', '-NoStart', '-Seconds', '20'
    Test-Step 'PASS spawn cannibal 2$' 'do', 'spawn cannibal 2', '-NoStart', '-Seconds', '20'
    Test-Step 'FAIL bad$' 'do', 'bad', '-NoStart', '-Seconds', '20'
    Set-Content "$root/good.txt" '# comment', 'god on', '', 'time night'
    Test-Step 'PASS run: all 2 ' 'run', "$root/good.txt", '-NoStart', '-Seconds', '20'
    Set-Content "$root/mixed.txt" 'god on', 'bad', 'time day'
    Test-Step '(?s)PASS time day.*FAIL run: 1 of 3 steps failed, 0 skipped: bad' 'run', "$root/mixed.txt", '-NoStart', '-Seconds', '20'
    Set-Content "$root/blocks.txt" 'bad', '  god on', '  time night', 'time day', '  time 12:00'
    Test-Step '(?s)SKIP god on.*SKIP time night.*PASS time day.*PASS time 12:00.*FAIL run: 1 of 5 steps failed, 2 skipped: bad' 'run', "$root/blocks.txt", '-NoStart', '-Seconds', '20'
    Set-Content "$root/wanted.txt" '! bad', '! god on'
    Test-Step 'FAIL run: 1 of 2 steps failed, 0 skipped: god on' 'run', "$root/wanted.txt", '-NoStart', '-Seconds', '20'
    # The game gets a moment after a change, and none after a command that only looks.
    Set-Content "$root/changes.txt" 'time day', 'time day', 'time day', 'time day'; Set-Content "$root/looks.txt" 'core status', 'core status', 'core status', 'core status'
    $took = @(foreach ($name in 'changes', 'looks') { (Measure-Command { & $shell -NoProfile -ExecutionPolicy Bypass -File "$package/console.ps1" run "$root/$name.txt" -NoStart -Seconds 20 -Settle 2 -Game $game }).TotalSeconds })
    $ok = $took[0] -gt 6 -and $took[1] -lt $took[0] - 3
    if (-not $ok) { $script:failed++ }
    Write-Output "$(if ($ok) { 'ok  ' } else { 'BAD ' }) time after a change: $($took -join ' s, ') s"
    Set-Content "$package/solo-round.txt" '# note', 'title', 'one | menus', 'new world', 'two |', 'three | carts, logs', 'four | logs', 'new world', 'five | bears'
    Set-Content "$package/one.txt" 'menus status'; Set-Content "$package/two.txt" 'god on', 'bad', '  time day'
    Set-Content "$package/three.txt" 'god on', 'crash', 'time day'; Set-Content "$package/four.txt" 'god on'; Set-Content "$package/five.txt" 'god on'
    Test-Step '(?s)OK one: 1 of 1.*BAD two: 1 of 3 steps, 1 failed, 1 skipped.*CRASH \(crashed\) three.*LEFT OUT four.*logs.*OK five.*ROUND done: 2 parts OK, 1 with failures, 1 crashes, 1 not run' 'round', '-NoStart', '-Seconds', '20'
    if ((Get-Content "$game/UserData/ExpandedCore/off.txt") -join ',' -ne 'carts,logs') { $script:failed++; Write-Output 'BAD  off.txt does not name the crashed features' }
    if (-not (Test-Path "$game/UserData/ExpandedTestConsole/round.zip")) { $script:failed++; Write-Output 'BAD  no round.zip' }
    # Started again it repeats nothing.
    Test-Step '^(?!.*=== )(?s).*ROUND done: 2 parts OK' 'round', '-NoStart', '-Seconds', '20'
    # The short round has its own list, and "round" alone goes on with it.
    Set-Content "$package/batch-round.txt" 'new world', 'five | bears'
    Test-Step '^(?!.*=== two)(?s).*OK five.*ROUND done: 1 parts OK, 0 with failures' 'round', 'batch', '-NoStart', '-Seconds', '20'
    Test-Step '^(?!.*=== )(?s).*ROUND done: 1 parts OK' 'round', '-NoStart', '-Seconds', '20'
    # What matters most first, then the rest without doing anything twice.
    Set-Content "$package/short-round.txt" 'new world', 'five | bears'
    Test-Step '^(?!.*=== two)(?s).*OK five.*ROUND done: 1 parts OK, 0 with failures' 'round', 'short', '-NoStart', '-Seconds', '20'
    Test-Step '^(?!.*=== five)(?s)(?!.*=== five).*=== one.*BAD two.*ROUND done: 2 parts OK, 1 with failures' 'round', 'rest', '-NoStart', '-Seconds', '20'
    Test-Step '^FAIL round to go on' 'round', 'all', '-NoStart'
    # A window that stays open spoils one block, and one that cannot be closed costs a new world.
    Set-Content "$package/batch-round.txt" 'new world', 'six |', 'seven | virginia'
    Set-Content "$package/six.txt" 'open window', '  time day', 'god on', 'open for good'; Set-Content "$package/seven.txt" 'god on'
    Test-Step '(?s)virginia order quiet.*BAD six: 3 of 4 steps, 1 failed, 0 skipped.*STUCK before seven.*virginia order ends.*OK seven' 'round', 'batch', '-NoStart', '-Seconds', '20'
    # No world with all features: every part runs with its own ones only.
    Set-Content "$game/UserData/ExpandedTestConsole/poison" ''
    Test-Step '(?s)NO WORLD at two.*BAD two.*CRASH.*three.*OK four.*OK five' 'round', 'new', '-NoStart', '-Seconds', '20'
    Remove-Item "$game/UserData/ExpandedTestConsole/poison"
    # Slow is a note, but not in the idle world of basics-solo. The results come with the round.
    Set-Content "$game/UserData/ExpandedTestConsole/private-names.txt" 'Somebody Private'
    Set-Content "$package/ally.ps1" 'Write-Output "PASS check: all 6 old save files are unchanged, 1 new files"'
    Set-Content "$package/batch-round.txt" 'new world', 'basics-solo |', 'eight | logs'
    Set-Content "$package/basics-solo.txt" 'core cost'; Set-Content "$package/eight.txt" 'core cost', '  god on'
    Test-Step '(?s)BAD basics-solo: 0 of 1.*OK eight: 2 of 2 steps, 0 failed.*NOTE core cost: 0.312.*1 parts OK, 1 with failures.*PASS check: all 6.*PASS results: 3 files' 'round', 'batch', '-NoStart', '-Seconds', '20'
    if ((Get-Content "$game/UserData/ExpandedTestConsole/round/results/overview.md" -Raw) -notmatch 'Old saves: all 6 old') { $script:failed++; Write-Output 'BAD  the overview does not have the check of the saves' }
    # Closed by hand: a pause and no crash, nothing is switched off, and the same part comes again.
    Set-Content "$package/batch-round.txt" 'new world', 'nine | carts', 'ten | logs'
    Set-Content "$package/nine.txt" 'god on', 'quit', 'time day'; Set-Content "$package/ten.txt" 'wait 60', 'god on'
    Test-Step '^(?!.*CRASH)(?s)(?!.*OK ten).*PAUSED in nine: the game was closed by hand.*PASS round paused in nine' 'round', 'batch', '-NoStart', '-Seconds', '20'
    if (Test-Path "$game/UserData/ExpandedCore/off.txt") { $script:failed++; Write-Output 'BAD  a feature was switched off although the game was closed by hand' }
    if (-not (Test-Path "$game/UserData/ExpandedTestConsole/round.zip")) { $script:failed++; Write-Output 'BAD  no round.zip after the pause' }
    # Paused from another window
    Set-Content "$package/nine.txt" 'god on'; Set-Content "$game/UserData/ExpandedTestConsole/slow" ''
    Test-Step '^FAIL pause: no round' 'pause'
    $waiting = Start-Process $shell -PassThru -WindowStyle Hidden -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$package/console.ps1`" round -NoStart -Seconds 60 -Game `"$game`""
    $until = (Get-Date).AddSeconds(30)
    while ("$(Get-Content "$game/UserData/ExpandedTestConsole/round-report.txt" -ErrorAction SilentlyContinue)" -notmatch 'OK nine' -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 200 }
    Test-Step '^FAIL round: one is running' 'round', '-NoStart'
    Test-Step 'PASS pause: the round has stopped' 'pause'
    Remove-Item "$game/UserData/ExpandedTestConsole/slow"
    Test-Step '^(?!.*=== nine)(?s).*OK ten: 2 of 2.*ROUND done: 2 parts OK, 0 with failures, 0 crashes' 'round', '-NoStart', '-Seconds', '20'
    if ((Get-Content "$game/UserData/ExpandedTestConsole/round-report.txt" -Raw) -notmatch 'PAUSED in ten: paused') { $script:failed++; Write-Output 'BAD  the pause is not in the report' }
    Test-Step 'PASS god on' 'report'
    New-Item -ItemType Directory -Force "$game/UserData/ExpandedCore" | Out-Null
    Set-Content "$game/UserData/ExpandedCore/core.log" '2026-01-01 00:00:00 PASS loaded', '2026-01-01 00:00:01 FAIL x'
    Test-Step '(?s)PASS god on.*core.log, 1 FAIL.*PASS loaded' 'report'
}
finally {
    Stop-Job $player; Remove-Job $player
}
# "round rest" leaves out what "round short" did, so the short list has to be the beginning of the long one.
$lists = @(foreach ($name in 'short', 'solo') { , @(Get-Content (Join-Path $PSScriptRoot "../docs/steps/$name-round.txt") | Where-Object { $_ -and -not $_.StartsWith('#') }) })
$gone = @($lists[1] -match '\|' | ForEach-Object { ($_ -split '\|')[0].Trim() } | Where-Object { -not (Test-Path (Join-Path $PSScriptRoot "../docs/steps/$_.txt")) })
if ($gone.Count -or ($lists[0] -join "`n") -ne ($lists[1][0..($lists[0].Count - 1)] -join "`n")) { $script:failed++; Write-Output "BAD  short-round.txt is not the beginning of solo-round.txt, or parts have no file: $gone" }
if ($script:failed) { Write-Output "$script:failed steps failed"; exit 1 }
Write-Output 'all steps passed'
