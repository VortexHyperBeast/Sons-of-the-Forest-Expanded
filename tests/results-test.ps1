# Runs tools/results.ps1 on a made-up round full of made-up private details.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
New-Item -ItemType Directory -Force -Path "$root/steam/config", "$root/package" | Out-Null
Copy-Item (Join-Path $PSScriptRoot '../tools/results.ps1'), (Join-Path $PSScriptRoot '../docs/steps/result-lines.txt') "$root/package"
$shell = (Get-Process -Id $PID).Path
$script:failed = 0
function Assert-True([string]$What, [bool]$Good) { if (-not $Good) { $script:failed++ }; Write-Output "$(if ($Good) { 'ok  ' } else { 'BAD ' }) $What" }
function Invoke-Results([string[]]$More) { (& $shell -NoProfile -ExecutionPolicy Bypass -File "$root/package/results.ps1" $root @More 2>&1 | Out-String).Trim() }
function Read-Result([string]$Name) { [IO.File]::ReadAllText("$root/results/$Name.md") }

$cost = 'core cost: 0.312 ms per frame of its own (limit 0.2), 0.331 with stalls, longest of its own 40.10 ms (limit 3), longest with the game''s and Windows'' stalls 54.60 ms; map: 0.1 ms per frame, 100 frames, 2 errors; bears: 0.1 ms per frame, 100 frames, 0 errors'
Set-Content "$root/steam/config/loginusers.vdf" '"users" { "76561190000000001" { "AccountName"  "secretlogin"  "PersonaName"  "Big \"Secret\" Bear" } }' -Encoding UTF8
Set-Content "$root/private-names.txt" 'Bo'
Set-Content "$root/build.txt" 'test-run7, commit abc'
Set-Content "$root/save-check.txt" 'PASS check: all 6 old save files are unchanged, 1 new files' -Encoding UTF8
Set-Content "$root/round-parts.txt" -Encoding UTF8 -Value @(
    '{"part":"kelvin-solo","start":"2026-01-01 10:00:00","end":"2026-01-01 10:01:00","skipped":["left out step"]}'
    '{"part":"map-solo","start":"2026-01-01 10:02:00","end":"2026-01-01 10:03:00","skipped":[]}'
    '{"part":"torch-solo","start":"2026-01-01 10:04:00","end":"2026-01-01 10:05:00","skipped":[]}')
Set-Content "$root/round-report.txt" -Encoding UTF8 -Value @(
    'BAD kelvin-solo: 3 of 6 steps, 2 failed, 1 skipped, 1 min', '  kelvin up: he is not up', '  bad: passed, but it had to fail'
    'BAD map-solo: 1 of 2 steps, 1 failed, 0 skipped, 1 min', "  $cost", 'STUCK before torch-solo: free. It gets a new world'
    'CRASH (crashed) torch-solo: 1 of 2 steps, 1 failed, 0 skipped, 1 min', '  wait 9: the game is gone', 'ROUND done: 0 parts OK, 2 with failures, 1 crashes, 0 not run')
Set-Content "$root/console.log" -Encoding UTF8 -Value @(
    '2025-12-31 10:00:30 INFO #1 from an older round'
    '2026-01-01 10:00:10 INFO #2 start: kelvin up'
    '2026-01-01 10:00:11 INFO #2 seen by 76561190000000001 of SECRETLOGIN at 192.168.1.20, told to Big "Secret" Bear and Bo, not to Bob'
    '2026-01-01 10:00:12 INFO #2 C:\Users\someone\AppData\x and C:/Users/someone else/y, fe80::1:2, 00:1A:2B:3C:4D:5E, me@example.com, DESKTOP-ABC1234 at 12:59:30'
    '2026-01-01 10:00:13 FAIL #2 kelvin up: he is not up'
    '2026-01-01 10:02:10 INFO #3 start: core cost', "2026-01-01 10:02:11 FAIL #3 $cost", '2026-01-01 10:02:12 INFO #4 start: picture map-big', '2026-01-01 10:02:13 PASS #4 picture map-big'
    '2026-01-01 10:04:10 INFO #5 start: wait 9')
Set-Content "$root/core.log" -Encoding UTF8 -Value @(
    '2026-01-01 09:59:00 PASS loaded: Sons of the Forest Expanded 9.9.9'
    '2026-01-01 10:00:20 INFO kelvin: order 1', '2026-01-01 10:00:21 INFO kelvin: order 2', '2026-01-01 10:00:22 FAIL System.NullReferenceException: x', '   at Some.Where()'
    '2026-01-01 10:02:30 INFO long frame, map: drawing 45.0 ms: own 40.1, waiting 4.9', '2026-01-01 10:02:31 INFO long frame, map: 2.0 ms: own 2.0'
    '2026-01-01 10:04:20 INFO the last words')

$steam = '-Steam', "$root/steam", '-NamesFile', "$root/private-names.txt"
$said = Invoke-Results $steam
Assert-True "written: $said" ($said -match '^PASS results: 4 files')
$all = (Get-ChildItem "$root/results" | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
foreach ($secret in '7656119', 'secretlogin', 'Secret', '192.168', 'someone', 'fe80', '1A:2B', 'example', 'ABC1234', 'AppData.x and C:/Users/s') { Assert-True "gone: $secret" ($all -notmatch $secret) }
$kelvin = Read-Result 'kelvin-solo'; $map = Read-Result 'map-solo'; $torch = Read-Result 'torch-solo'; $overview = Read-Result 'overview'
Assert-True 'a short name goes, a longer word with it stays' ($kelvin -match 'and \(name\), not to Bob')
Assert-True 'a time of day stays' ($kelvin -match '12:59:30')
Assert-True 'failed step with its lines' ($kelvin -match '(?s)- kelvin up: he is not up.*seen by \(id\)')
Assert-True 'step that had to fail' ($kelvin -match '- bad: passed, but it had to fail')
Assert-True 'step that was left out' ($kelvin -match 'left out step')
Assert-True 'error of the core' ($kelvin -match 'NullReference')
Assert-True 'wanted lines, told once' ($kelvin -match 'order 1 \(and 1 like it\)')
Assert-True 'nothing of an older round' ($all -notmatch 'older round')
Assert-True 'slow is a note' ($map -match '^# map-solo: OK' -and $map -match '\| 0\.312 \| 0\.331 \| 40\.10 \| 54\.60 \| average over 0\.2, longest over 3 \|')
Assert-True 'errors while measuring' ($map -match 'measuring: map 2')
Assert-True 'stutter in both' ($map -match 'own 40\.1' -and $overview -match 'map-solo 10:02:30 map: drawing')
Assert-True 'picture named' ($map -match 'map-big')
Assert-True 'crash with the last lines' ($torch -match '(?s)CRASH.*start: wait 9.*the last words')
Assert-True 'overview' ($overview -match 'test-run7' -and $overview -match 'all 6 old save files are unchanged' -and $overview -match '1 parts OK, 1 with failed steps, 1 crashes' -and $overview -match 'STUCK before torch' -and $overview -match '9\.9\.9')

Set-Content "$root/save-check.txt" 'FAIL check: 1 of 6 old save files changed. STOP TESTING'
$null = Invoke-Results $steam
Assert-True 'changed saves stand out' ((Read-Result 'overview') -match 'CHECK THIS FIRST')

# What the first pass does not know must be caught by the second, and then there are no files at all, not even old ones.
foreach ($secret in 'name 12345678901234567', 'ghp_0123456789', 'version 1.2.3.4.5', '/home') {
    Add-Content "$root/round-report.txt" "STUCK before x: $secret/"
    $said = Invoke-Results $steam
    Assert-True "refused: $secret" ($said -match '^FAIL results: private details are left' -and -not (Test-Path "$root/results") -and -not $said.Contains($secret))
    $lines = @(Get-Content "$root/round-report.txt"); Set-Content "$root/round-report.txt" @($lines | Select-Object -First ($lines.Count - 1))
}
$said = Invoke-Results @('-Steam', "$root/nothing")
Assert-True "no account names known: $said" ($said -match "^FAIL results: Steam's account names" -and -not (Test-Path "$root/results"))
Remove-Item $root -Recurse -Force
if ($script:failed) { Write-Output "$script:failed failed"; exit 1 }
Write-Output 'all passed'
# The last call above had to fail, its exit code must not become ours.
exit 0
