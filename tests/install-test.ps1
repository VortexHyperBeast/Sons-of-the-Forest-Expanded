# Runs tools/installer against a made-up Steam folder and a made-up game.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
# Names that break careless scripts.
$package = Join-Path $root 'Down loads/Expanded Core (1) & [new]'
$steam = Join-Path $root 'Steam'; $library = Join-Path $root 'Other drive/SteamLibrary'
$game = Join-Path $library 'steamapps/common/Sons Of The Forest'
$saves = Join-Path $root 'saves'
New-Item -ItemType Directory -Force -Path $package, "$steam/steamapps", $game, $saves | Out-Null
Copy-Item (Join-Path $PSScriptRoot '../tools/installer/*') $package
$files = 'Mods/ExpandedCore.dll', 'Mods/ExpandedCore.pdb', 'Mods/ExpandedCore/manifest.json', 'Mods/ExpandedMenus.dll', 'Mods/ExpandedMenus.pdb', 'Mods/ExpandedMenus/manifest.json', 'Mods/ExpandedMenus/THIRD-PARTY.md'
function Set-Package([string]$Version) {
    New-Item -ItemType Directory -Force -Path "$package/Mods/ExpandedCore", "$package/Mods/ExpandedMenus" | Out-Null
    foreach ($file in $files) { [IO.File]::WriteAllText("$package/$file", "$file $Version") }
    [IO.File]::WriteAllText("$package/Mods/ExpandedCore/manifest.json", "{ `"version`": `"$Version`" }")
}
Set-Package '0.2.0'
$escaped = $library.Replace('/', '\').Replace('\', '\\')
Set-Content "$steam/steamapps/libraryfolders.vdf" "`"libraryfolders`"`n{`n`t`"0`"`n`t{`n`t`t`"path`"`t`t`"Q:\\gone`"`n`t}`n`t`"1`"`n`t{`n`t`t`"path`"`t`t`"$escaped`"`n`t}`n}"
Set-Content "$library/steamapps/appmanifest_1326470.acf" "`"AppState`"`n{`n`t`"installdir`"`t`t`"Sons Of The Forest`"`n}"
Set-Content "$game/SonsOfTheForest.exe" 'game'
Set-Content "$saves/save.zip" 'save'
$script:failed = 0
$shell = Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'

function Check([bool]$Good, [string]$What) {
    if (-not $Good) { $script:failed++ }
    Write-Output "$(if ($Good) { 'ok  ' } else { 'FAIL' }) $What"
}
function Test-Step([string]$Expect, [string[]]$Arguments, [string]$What) {
    $out = (& $shell -NoProfile -ExecutionPolicy Bypass -File "$package/install.ps1" @Arguments 2>&1 | Out-String).Trim()
    Check ($out -match $Expect) "$What -> $($out -replace '\s+', ' ')"
}
# Windows PowerShell mangles quotes on their way to cmd, so the whole line goes over as it is.
function Invoke-Cmd([string]$Line) {
    $info = New-Object Diagnostics.ProcessStartInfo 'cmd.exe', "/s /c `"$Line 2>&1`""
    $info.UseShellExecute = $false; $info.RedirectStandardOutput = $true
    $process = [Diagnostics.Process]::Start($info)
    $text = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    return $text.Trim()
}
# The real double-click way: cmd starts Install.cmd, the answers come from a file.
function Test-Cmd([string]$Expect, [string[]]$Answers, [string]$What) {
    $input_ = Join-Path $root 'answers.txt'; Set-Content $input_ $Answers -Encoding ASCII
    $out = Invoke-Cmd "`"$package\Install.cmd`" -SteamRoot `"$steam`" < `"$input_`""
    Check ($out -match $Expect) "$What -> $($out -replace '\s+', ' ')"
}
function Get-Installed { @($files | Where-Object { Test-Path -LiteralPath "$game/$_" }).Count }

$auto = '-SteamRoot', $steam, '-Yes'
Test-Step 'RedLoader is missing' $auto 'without RedLoader'
Check ((Get-Installed) -eq 0 -and -not (Test-Path "$game/Mods")) 'nothing written without RedLoader'
New-Item -ItemType Directory -Force "$game/_Redloader/net6", "$game/Mods/OtherMod", "$game/UserData/ExpandedCore" | Out-Null
Set-Content "$game/version.dll" 'x'; Set-Content "$game/doorstop_config.ini" 'x'; Set-Content "$game/_Redloader/net6/RedLoader.dll" 'x'
Set-Content "$game/_Redloader/info.json" '{"version":"0.8.6"}'
Set-Content "$game/Mods/OtherMod.dll" 'other'; Set-Content "$game/UserData/ExpandedCore.cfg" 'mine'; Set-Content "$game/UserData/ExpandedCore/off.txt" 'mine'
Test-Cmd 'Nothing was changed' 'n' 'answering no'
Check ((Get-Installed) -eq 0) 'answering no installs nothing'
Test-Cmd 'DONE: version 0\.2\.0 is installed' 'y' 'first install, game found on the second drive'
Check ((Get-Installed) -eq $files.Count) 'all files are there'
Set-Package '0.3.0'
Test-Cmd 'Installed now: version 0\.2\.0[\s\S]*version 0\.3\.0 is installed' 'u' 'update'
Check ((Get-Content "$game/Mods/ExpandedCore.dll" -Raw) -match '0\.3\.0') 'the new file replaced the old one'
Set-Package '0.2.0'
Test-Step 'the newer version stays' $auto 'an older download does not replace a newer one by itself'
Set-Package '0.3.0'
Set-Content "$game/_Redloader/info.json" '{"version":"0.9.0"}'
Test-Step 'your RedLoader is 0\.9\.0' $auto 'another RedLoader version is named'
Remove-Item -LiteralPath "$package/Mods/ExpandedMenus.dll"
Test-Step 'not complete' $auto 'an incomplete download'
Set-Package '0.3.0'
Copy-Item "$env:SystemRoot/System32/PING.EXE" "$root/SonsOfTheForest.exe"
$running = Start-Process "$root/SonsOfTheForest.exe" -ArgumentList '-n', '120', '127.0.0.1' -PassThru -WindowStyle Hidden
try {
    Start-Sleep -Seconds 1
    Test-Step 'the game is running' $auto 'not while the game runs'
    Test-Step 'the game is running' ($auto + '-Action', 'remove') 'no removal while the game runs'
}
finally { Stop-Process -Id $running.Id -Force }
Set-Content "$game/Mods/ExpandedCore/mine.txt" 'a player''s own file'
Test-Cmd 'DONE: the mod is removed' 'r' 'remove'
Check ((Get-Installed) -eq 0 -and -not (Test-Path "$game/Mods/ExpandedMenus")) 'our files and our empty folder are gone'
$kept = 'Mods/OtherMod.dll', 'Mods/ExpandedCore/mine.txt', 'UserData/ExpandedCore.cfg', 'UserData/ExpandedCore/off.txt', 'version.dll', '_Redloader/net6/RedLoader.dll'
Check (@($kept | Where-Object { -not (Test-Path "$game/$_") }).Count -eq 0) 'other mods, settings and RedLoader stay'
Check ((Get-Content "$saves/save.zip") -eq 'save') 'the made-up save is untouched'
Test-Step 'not installed, nothing was changed' ($auto + '-Action', 'remove') 'removing twice'
Test-Step 'there is no SonsOfTheForest\.exe' '-Game', $saves, '-Yes' 'a wrong folder'
Test-Step 'the game was not found' '-SteamRoot', "$root/none", '-Yes' 'no game'
Test-Cmd 'DONE: version' $(, 'y') 'install again after removal'
$out = Invoke-Cmd "`"$package\Install.cmd`" -SteamRoot `"$root\none`" < `"$root\answers.txt`""
Check ($out -match 'Drag that folder' -and $out -match 'no SonsOfTheForest\.exe in that folder') "asks for the folder when the game is not found -> $($out -replace '\s+', ' ')"
# As a friend's PC has it: Steam's place in the registry. Only where there is no Steam at all (the build machine).
$key = 'HKCU:\Software\Valve\Steam'
if (-not (Test-Path $key)) {
    New-Item -Path $key -Force | Out-Null
    try {
        New-ItemProperty -Path $key -Name SteamPath -Value $steam.Replace('\', '/') | Out-Null
        Test-Step 'DONE: version' '-Yes' 'game found through the registry'
    }
    finally { Remove-Item $key -Recurse }
}
# Unzipped only Install.cmd (started from inside the zip).
New-Item -ItemType Directory "$root/alone" | Out-Null; Copy-Item -LiteralPath "$package/Install.cmd" -Destination "$root/alone"
$out = Invoke-Cmd "`"$root\alone\Install.cmd`" < `"$root\answers.txt`""
Check ($out -match 'Unzip the whole download first') "Install.cmd alone says to unzip -> $($out -replace '\s+', ' ')"
if ($script:failed) { Write-Output "$script:failed steps failed"; exit 1 }
Write-Output 'all steps passed'
