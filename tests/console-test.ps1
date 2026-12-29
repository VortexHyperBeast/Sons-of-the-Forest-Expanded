# Runs tools/console.ps1 against a made-up game folder. A background job plays the game's part.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
$game = Join-Path $root 'game'; $package = Join-Path $root 'package'
New-Item -ItemType Directory -Force -Path "$game/Mods", "$game/UserData", "$package/Mods/ExpandedTestConsole" | Out-Null
Copy-Item (Join-Path $PSScriptRoot '../tools/console.ps1') $package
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
            if ($text -eq 'crash') { Set-Content "$data/closed" ''; continue }
            if ($text -eq 'close') { Add-Content "$game/UserData/ExpandedCore/core.log" '2026-01-01 00:00:00 INFO the game closes in the normal way'; Set-Content "$data/closed" ''; continue }
            # A feature that keeps the game from opening a world, as long as it is on.
            if ($text -eq 'host alone' -and (Test-Path "$data/poison") -and -not (@(Get-Content "$game/UserData/ExpandedCore/off.txt" -ErrorAction SilentlyContinue) -match '^all but')) { $text = 'bad world' }
            # A window that stays open: everything fails until "free", or for good.
            $why = ''
            if ($text -like 'host*' -or ($text -eq 'free' -and "$(Get-Content "$data/open" -ErrorAction SilentlyContinue)" -ne 'open for good')) { Remove-Item "$data/open" -ErrorAction SilentlyContinue }
            elseif ((Test-Path "$data/open") -and $text -notlike 'core*' -and $text -ne 'title') { $why = ': the player is not in a world (or in a menu or cutscene)' }
            if ($text -like 'open*') { Set-Content "$data/open" $text }
            $result = if ($text -like 'bad*' -or $why) { 'FAIL' } else { 'PASS' }
            Add-Line "2026-01-01 00:00:00 INFO #$($file.BaseName) start: $text"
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
    # A window that stays open spoils one block, and one that cannot be closed costs a new world.
    Set-Content "$package/batch-round.txt" 'new world', 'six |', 'seven | virginia'
    Set-Content "$package/six.txt" 'open window', '  time day', 'god on', 'open for good'; Set-Content "$package/seven.txt" 'god on'
    Test-Step '(?s)virginia order quiet.*BAD six: 3 of 4 steps, 1 failed, 0 skipped.*STUCK before seven.*virginia order ends.*OK seven' 'round', 'batch', '-NoStart', '-Seconds', '20'
    # A game that was closed is no crash: the features stay on.
    Set-Content "$package/batch-round.txt" 'new world', 'eight | bears', 'five | bears'; Set-Content "$package/eight.txt" 'god on', 'close', 'time day'
    Test-Step '(?s)CLOSED by somebody.*eight.*OK five.*ROUND done: 1 parts OK, 0 with failures, 0 crashes, 0 not run' 'round', 'batch', '-NoStart', '-Seconds', '20'
    # No world with all features: every part runs with its own ones only.
    Set-Content "$game/UserData/ExpandedTestConsole/poison" ''
    Test-Step '(?s)NO WORLD at two.*BAD two.*CRASH.*three.*OK four.*OK five' 'round', 'new', '-NoStart', '-Seconds', '20'
    Test-Step 'PASS god on' 'report'
    New-Item -ItemType Directory -Force "$game/UserData/ExpandedCore" | Out-Null
    Set-Content "$game/UserData/ExpandedCore/core.log" '2026-01-01 00:00:00 PASS loaded', '2026-01-01 00:00:01 FAIL x'
    Test-Step '(?s)PASS god on.*core.log, 1 FAIL.*PASS loaded' 'report'
}
finally {
    Stop-Job $player; Remove-Job $player
}
if ($script:failed) { Write-Output "$script:failed steps failed"; exit 1 }
Write-Output 'all steps passed'
