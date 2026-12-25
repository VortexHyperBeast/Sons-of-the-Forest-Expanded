# Runs tools/ally.ps1 against a made-up game folder and made-up saves.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
$game = Join-Path $root 'game'; $saves = Join-Path $root 'saves'; $work = Join-Path $root 'work'; $package = Join-Path $root 'package'
New-Item -ItemType Directory -Force -Path $game, "$saves/1/Multiplayer/5", "$package/Mods/ExpandedProof" | Out-Null
Copy-Item (Join-Path $PSScriptRoot '../tools/ally.ps1') $package
Set-Content "$package/Mods/ExpandedProof.dll" 'dll'; Set-Content "$package/Mods/ExpandedProof/manifest.json" '{}'
Set-Content "$game/GameAssembly.dll" 'game'; Set-Content "$saves/1/Multiplayer/5/SaveData.zip" 'real'
$shell = (Get-Process -Id $PID).Path
$script:failed = 0

function Test-Step([string]$Expect, [string[]]$Arguments, [string]$SavesFolder = $saves, [string]$WorkFolder = $work) {
    $out = (& $shell -NoProfile -ExecutionPolicy Bypass -File "$package/ally.ps1" @Arguments -Game $game -Saves $SavesFolder -Work $WorkFolder 2>&1 | Out-String).Trim()
    $ok = $out -match $Expect
    if (-not $ok) { $script:failed++ }
    Write-Output "$(if ($ok) { 'ok  ' } else { 'FAIL' }) $Arguments -> $out"
}

Test-Step '^FAIL run "backup"' 'install'
Test-Step '^PASS backup: 1 ' 'backup'
Test-Step '^FAIL there is already' 'backup'
Test-Step '^PASS install' 'install'
Test-Step '^FAIL version.dll is already' 'install'
Test-Step '^FAIL give a 17' 'allow', '12'
Test-Step '^PASS allow' 'allow', '76561190000000001'
Test-Step '^PASS allow' 'allow', 'none'
Test-Step '^PASS command' 'command', 'save'
New-Item -ItemType Directory "$saves/1/Multiplayer/6" | Out-Null; Set-Content "$saves/1/Multiplayer/6/SaveData.zip" 'new'
Test-Step '^PASS check: all 1 old .* 1 new' 'check'
Set-Content "$saves/1/Multiplayer/5/SaveData.zip" 'changed'
Test-Step 'STOP TESTING' 'check'
Test-Step '^PASS remove' 'remove'
Test-Step '^FAIL the proof mod is not installed' 'remove'
$left = (Get-ChildItem $game).Name
if ($left -ne 'GameAssembly.dll') { $script:failed++; Write-Output "FAIL left in the game folder: $left" }
Test-Step '^PASS backup: 0 ' 'backup' "$root/none" "$root/work2"
Test-Step '^PASS check: all 0 ' 'check' "$root/none" "$root/work2"
if ($script:failed) { Write-Output "$script:failed steps failed"; exit 1 }
Write-Output 'all steps passed'
