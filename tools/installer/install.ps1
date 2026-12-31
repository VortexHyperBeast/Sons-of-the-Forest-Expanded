<#
Installs, updates or removes Sons of the Forest Expanded. Start it with Install.cmd (double-click).
Runs in Windows PowerShell 5.1.

It writes only its own files in the game's Mods folder. It does not touch save games, settings (UserData) or other mods,
does not ask for administrator rights and does not download anything.

For tests: -Game <folder>, -SteamRoot <folder>, -Action install|remove, -Yes (asks nothing).
#>
param(
    [ValidateSet('', 'install', 'remove')]
    [string]$Action = '',
    [string]$Game = '',
    [string]$SteamRoot = '',
    [switch]$Yes
)
$ErrorActionPreference = 'Stop'

$AppId = '1326470'
$RedLoaderVersion = '0.8.6'
$RedLoaderPage = "https://github.com/ToniMacaroni/RedLoader/releases/tag/$RedLoaderVersion"
# Everything this mod puts into the game folder. "remove" takes away these files and nothing else.
$Ours = @(
    'Mods/ExpandedCore.dll', 'Mods/ExpandedCore.pdb', 'Mods/ExpandedCore/manifest.json',
    'Mods/ExpandedMenus.dll', 'Mods/ExpandedMenus.pdb', 'Mods/ExpandedMenus/manifest.json', 'Mods/ExpandedMenus/THIRD-PARTY.md'
)
$OurFolders = 'Mods/ExpandedCore', 'Mods/ExpandedMenus'

function Stop-With([string]$Text) { Write-Host ''; Write-Host "STOPPED: $Text"; exit 1 }

# No answer at all (the input ended) is never a yes.
function Read-Answer([string]$Question) {
    $answer = Read-Host $Question
    if ($null -eq $answer) { Stop-With 'no answer, nothing was changed' }
    return $answer.Trim()
}

function Test-GameFolder([string]$Folder) {
    return [bool]$Folder -and (Test-Path -LiteralPath (Join-Path $Folder 'SonsOfTheForest.exe') -PathType Leaf)
}

function Get-SteamRoots {
    if ($SteamRoot) { return @($SteamRoot) }
    $roots = @()
    foreach ($entry in @(@('HKCU:\Software\Valve\Steam', 'SteamPath'), @('HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'InstallPath'), @('HKLM:\SOFTWARE\Valve\Steam', 'InstallPath'))) {
        $value = (Get-ItemProperty -Path $entry[0] -Name $entry[1] -ErrorAction SilentlyContinue).($entry[1])
        if ($value) { $roots += $value }
    }
    if (${env:ProgramFiles(x86)}) { $roots += Join-Path ${env:ProgramFiles(x86)} 'Steam' }
    return $roots
}

# Steam can keep games on several drives; libraryfolders.vdf lists them.
function Find-Game {
    $libraries = @()
    foreach ($root in Get-SteamRoots) {
        $libraries += $root
        $list = Join-Path $root 'steamapps/libraryfolders.vdf'
        if (Test-Path -LiteralPath $list) {
            foreach ($line in Get-Content -LiteralPath $list -Encoding UTF8) {
                if ($line -match '^\s*"(path|\d+)"\s+"(.*[\\/].*)"\s*$') { $libraries += $Matches[2].Replace('\\', '\') }
            }
        }
    }
    foreach ($library in $libraries) {
        # A drive that is gone (USB disk) must not stop the search.
        try {
            $apps = Join-Path $library 'steamapps'
            $name = 'Sons Of The Forest'
            $manifest = Join-Path $apps "appmanifest_$AppId.acf"
            if (Test-Path -LiteralPath $manifest) {
                $found = Select-String -LiteralPath $manifest -Pattern '"installdir"\s+"([^"]+)"' | Select-Object -First 1
                if ($found) { $name = $found.Matches[0].Groups[1].Value }
            }
            $folder = Join-Path $apps "common/$name"
            if (Test-GameFolder $folder) { return $folder }
        }
        catch { }
    }
    return ''
}

function Get-ModVersion([string]$Root) {
    $manifest = Join-Path $Root 'Mods/ExpandedCore/manifest.json'
    if (-not (Test-Path -LiteralPath $manifest)) { return '' }
    try { return "$((Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).version)" } catch { return 'unknown' }
}

function Assert-GameClosed {
    if (Get-Process -Name 'SonsOfTheForest*' -ErrorAction SilentlyContinue) { Stop-With 'the game is running. Close it, then start Install.cmd again.' }
}

function Assert-RedLoader {
    $missing = @('version.dll', 'doorstop_config.ini', '_Redloader/net6/RedLoader.dll' | Where-Object { -not (Test-Path -LiteralPath (Join-Path $Game $_)) })
    if ($missing.Count -gt 0) {
        Write-Host ''
        Write-Host "RedLoader, the mod loader, is not installed yet. Get version $RedLoaderVersion from its official page:"
        Write-Host "  $RedLoaderPage"
        Write-Host "Download RedLoader.zip there and unzip its contents into the game folder:"
        Write-Host "  $Game"
        Write-Host 'Then start Install.cmd again.'
        if (-not $Yes -and (Read-Answer 'Open the page in your browser now? (y/n)') -eq 'y') { Start-Process $RedLoaderPage }
        Stop-With 'RedLoader is missing, nothing was changed'
    }
    $have = ''
    try { $have = "$((Get-Content -LiteralPath (Join-Path $Game '_Redloader/info.json') -Raw | ConvertFrom-Json).version)" } catch { }
    if ($have -ne $RedLoaderVersion) {
        if (-not $have) { $have = 'of an unknown version' }
        Write-Host "Note: your RedLoader is $have, the mod was made for $RedLoaderVersion. If the mod does not load, install $RedLoaderVersion from $RedLoaderPage"
    }
}

$new = Get-ModVersion $PSScriptRoot
Write-Host "Sons of the Forest Expanded $new - installer"
Write-Host ''

if ($Game) {
    if (-not (Test-GameFolder $Game)) { Stop-With "there is no SonsOfTheForest.exe in $Game" }
}
else {
    $Game = Find-Game
    if (-not $Game) {
        Write-Host 'The game was not found in Steam''s folders.'
        if ($Yes) { Stop-With 'the game was not found' }
        Write-Host 'In Steam: right-click Sons Of The Forest, Manage, Browse local files. Drag that folder into this window.'
        $Game = (Read-Answer 'Game folder').Trim('"', "'", ' ')
        if (-not (Test-GameFolder $Game)) { Stop-With 'there is no SonsOfTheForest.exe in that folder, nothing was changed' }
    }
}
Write-Host "Game folder: $Game"

$old = Get-ModVersion $Game
$present = @($Ours | Where-Object { Test-Path -LiteralPath (Join-Path $Game $_) })
if ($present.Count -gt 0) { Write-Host "Installed now: version $(if ($old) { $old } else { 'unknown (incomplete)' })" } else { Write-Host 'Installed now: not installed' }

if (-not $Action) {
    if ($Yes) { $Action = 'install' }
    elseif ($present.Count -gt 0) {
        $answer = Read-Answer 'Type U to update or repair, R to remove the mod, Q to quit'
        if ($answer -eq 'u') { $Action = 'install' } elseif ($answer -eq 'r') { $Action = 'remove' } else { Write-Host 'Nothing was changed.'; exit 0 }
    }
    else {
        if ((Read-Answer 'Install the mod there? (y/n)') -ne 'y') { Write-Host 'Nothing was changed.'; exit 0 }
        $Action = 'install'
    }
}

Assert-GameClosed

try {
    if ($Action -eq 'remove') {
        if ($present.Count -eq 0) { Stop-With 'the mod is not installed, nothing was changed' }
        foreach ($file in $present) { Remove-Item -LiteralPath (Join-Path $Game $file) -Force }
        # A folder goes only when nothing else is in it.
        foreach ($folder in $OurFolders) {
            $path = Join-Path $Game $folder
            if ((Test-Path -LiteralPath $path) -and -not @(Get-ChildItem -LiteralPath $path -Force)) { Remove-Item -LiteralPath $path }
        }
        Write-Host ''
        Write-Host 'DONE: the mod is removed. Your save games, your settings and backups (UserData) and RedLoader are still there.'
        exit 0
    }

    $missing = @($Ours | Where-Object { -not (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_)) })
    if ($missing.Count -gt 0) { Stop-With "this download is not complete ($($missing[0]) is missing). Unzip the whole zip file again." }
    if ((Resolve-Path -LiteralPath $PSScriptRoot).ProviderPath.TrimEnd('\') -eq (Resolve-Path -LiteralPath $Game).ProviderPath.TrimEnd('\')) {
        Stop-With 'the download was unzipped into the game folder itself. The mod files are already in place; Install.cmd is not needed there.'
    }
    Assert-RedLoader
    if ($old -and $old -ne 'unknown' -and $new -and ($old -as [version]) -gt ($new -as [version])) {
        Write-Host "The installed version $old is NEWER than this download ($new)."
        if ($Yes -or (Read-Answer 'Put the older one in anyway? (y/n)') -ne 'y') { Stop-With 'the newer version stays' }
    }
    foreach ($file in $Ours) {
        $target = Join-Path $Game $file
        New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $target -Force
    }
    Write-Host ''
    Write-Host "DONE: version $new is installed. Everyone you play with needs the same version."
    Write-Host 'The first start of the game with RedLoader takes a few minutes.'
}
catch {
    Stop-With "something went wrong: $($_.Exception.Message) Check that the game is closed, then start Install.cmd again."
}
