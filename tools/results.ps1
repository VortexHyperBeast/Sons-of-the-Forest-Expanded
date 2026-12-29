<#
Makes short result files from a round of the test console: overview.md and one small file per part. No game, no network.
Runs in Windows PowerShell 5.1. console.ps1 calls it at the end of a round; it also works on an unpacked round.zip.

  .\results.ps1 C:\round                 reads round-report.txt, round-parts.txt, save-check.txt and the logs in that folder, writes C:\round\results

The results are made for a public place. Steam IDs, account names, the PC's name, user folders and addresses are taken out,
then the finished text is searched again with wider rules. If anything is found, nothing is written.
Names nobody can guess (a friend's account) go into private-names.txt, one per line. That file is never copied anywhere.
#>
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Folder,
    [string]$Out = (Join-Path $Folder 'results'),
    [string]$Build = '',
    [string]$NamesFile = '',
    [string[]]$Names = @(),
    [string]$Steam = ''
)
$ErrorActionPreference = 'Stop'

# Not Write-Output: inside a function whose answer is kept the words would be lost.
function Stop-With([string]$Text) { Write-Host "FAIL results: $Text"; exit 1 }

# ---------------------------------------------------------------- private details

$Rules = @(
    @{ What = 'Steam ID'; Find = '7656119\d{10}'; Put = '(id)' }
    @{ What = 'Steam ID'; Find = '(?i)\[U:\d:\d+\]|STEAM_\d:\d:\d+'; Put = '(id)' }
    @{ What = 'user folder'; Find = '(?i)([\\/]+(?:Users|home)[\\/]+)[^\\/\r\n"'']+'; Put = '$1<user>' }
    @{ What = 'mail address'; Find = '[\w.+-]+@[\w-]+(\.[\w-]+)+'; Put = '(mail)' }
    @{ What = 'address'; Find = '(?<![\d.])\d{1,3}(\.\d{1,3}){3}(?![\d.])'; Put = '(address)' }
    @{ What = 'address'; Find = '(?i)(?<![\w:])([0-9a-f]{1,4}:){4,7}[0-9a-f]{1,4}(?![\w:])|(?<![\w:])([0-9a-f]{1,4}:)*[0-9a-f]{1,4}::([0-9a-f]{1,4}(:[0-9a-f]{1,4})*)?(?![\w:])'; Put = '(address)' }
    @{ What = 'address'; Find = '(?i)(?<![\w:-])([0-9a-f]{2}[:-]){5}[0-9a-f]{2}(?![\w:-])'; Put = '(address)' }
    @{ What = 'PC name'; Find = '\b(DESKTOP|LAPTOP|WIN)-[A-Z0-9]{5,}\b|\b[A-Z]{2,}-[A-Z]{2,}-\d+\b'; Put = '(pc)' }
)
# Wider than the rules above on purpose: what those miss must be caught here.
$Checks = @(
    @{ What = 'Steam ID'; Find = '7656119|(?<!\d)\d{17}(?!\d)|(?i)STEAM_\d|\[U:\d' }
    @{ What = 'user folder'; Find = '(?i)[\\/](Users|home|Documents and Settings)[\\/]+(?!<user>)' }
    @{ What = 'mail address'; Find = '[^\s@]@[\w-]+\.\w' }
    @{ What = 'address'; Find = '\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}|(?i)([0-9a-f]{1,4}:){5}|([0-9a-f]{2}-){5}[0-9a-f]{2}|\bfe80:' }
    @{ What = 'PC name'; Find = '(?i)\b(DESKTOP|LAPTOP)-\w' }
    @{ What = 'token'; Find = 'gh[pousr]_\w|github_pat_|\beyJ[\w-]{10}|(?i)bearer\s+\w{8}|password\s*[=:]' }
)

function Get-PrivateNames {
    $found = @($Names)
    if ($NamesFile -and (Test-Path -LiteralPath $NamesFile)) { $found += @(Get-Content -LiteralPath $NamesFile -Encoding UTF8) }
    $found += @($env:USERNAME, $env:COMPUTERNAME)
    if ($env:USERPROFILE) { $found += Split-Path $env:USERPROFILE -Leaf }
    $folder = $Steam
    if (-not $folder -and $env:OS -eq 'Windows_NT') { $folder = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath }
    $logins = if ($folder) { Join-Path $folder 'config/loginusers.vdf' }
    $accounts = @(if ($logins -and (Test-Path -LiteralPath $logins)) {
        [regex]::Matches([IO.File]::ReadAllText($logins), '"(?:AccountName|PersonaName)"\s+"((?:[^"\\]|\\.)+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\(.)', '$1' }
    })
    # Without them the search below could not notice an account name.
    if ($accounts.Count -eq 0 -and @($Names).Count -eq 0 -and -not ($NamesFile -and (Test-Path -LiteralPath $NamesFile))) {
        Stop-With "Steam's account names were not found on this PC, so they cannot be taken out. Write them into private-names.txt, one per line. Nothing was written"
    }
    @($found + $accounts | Where-Object { $_ } | ForEach-Object { $_.Trim() } | Where-Object { $_ } | Sort-Object -Unique | Sort-Object Length -Descending)
}

# A short name only as a word of its own: "Bo" is in too many other words.
function Get-NamePattern([string]$Name) {
    $plain = [regex]::Escape($Name)
    if ($Name.Length -ge 5) { "(?i)$plain" } else { "(?i)(?<![A-Za-z0-9])$plain(?![A-Za-z0-9])" }
}

function Hide-Private([string]$Text) {
    foreach ($rule in $Rules) { $Text = [regex]::Replace($Text, $rule.Find, $rule.Put) }
    foreach ($name in $script:Private) { $Text = [regex]::Replace($Text, (Get-NamePattern $name), '(name)') }
    $Text
}

# Says what kind and where, never the thing itself.
function Find-Private([string]$File, [string]$Text) {
    $number = 0
    foreach ($line in @($File) + @($Text -split "`n")) {
        foreach ($check in $Checks) { if ([regex]::IsMatch($line, $check.Find)) { "$($check.What) in $(if ($number) { "$File line $number" } else { 'a file name' })" } }
        foreach ($name in $script:Private) { if ([regex]::IsMatch($line, (Get-NamePattern $name))) { "a private name in $(if ($number) { "$File line $number" } else { 'a file name' })" } }
        $number++
    }
}

# ---------------------------------------------------------------- reading

function Read-Lines([string]$Name) {
    $file = Join-Path $Folder $Name
    if (-not (Test-Path -LiteralPath $file)) { return @() }
    $stream = [IO.File]::Open($file, 'Open', 'Read', 'ReadWrite')
    try { (New-Object IO.StreamReader($stream)).ReadToEnd() -split "`r?`n" } finally { $stream.Dispose() }
}

function Get-Short([string]$Text, [int]$Most = 300) { if ($Text.Length -le $Most) { $Text } else { $Text.Substring(0, $Most) + ' ...' } }

# The log cut into parts by the clock. Lines without a time belong to the line above them.
function Split-Log([string[]]$Lines, $Times) {
    $pieces = @{}
    foreach ($time in $Times) { $pieces[$time.part] = New-Object Collections.Generic.List[string] }
    $at = 0; $now = ''
    foreach ($line in $Lines) {
        if ($line -match '^\uFEFF?(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d) ') { $now = $Matches[1] }
        if (-not $now -or -not $line) { continue }
        while ($at -lt $Times.Count -and [string]::CompareOrdinal($now, $Times[$at].end) -gt 0) { $at++ }
        if ($at -ge $Times.Count) { break }
        if ([string]::CompareOrdinal($now, $Times[$at].start) -ge 0) { $pieces[$Times[$at].part].Add($line) }
    }
    $pieces
}

function Get-Number([string]$Text) { [double]::Parse($Text, [Globalization.CultureInfo]::InvariantCulture) }
function Get-Text([double]$Number, [string]$Form) { $Number.ToString($Form, [Globalization.CultureInfo]::InvariantCulture) }

$report = @(Read-Lines 'round-report.txt' | ForEach-Object { $_.TrimStart([char]0xFEFF) } | Where-Object { $_ })
if ($report.Count -eq 0) { Stop-With "no round-report.txt in $Folder" }
Remove-Item -LiteralPath $Out -Recurse -Force -ErrorAction SilentlyContinue
$script:Private = @(Get-PrivateNames)

# A part that was cut off and run again is there twice, the last one counts.
$byName = @{}
foreach ($line in Read-Lines 'round-parts.txt') { if ($line.Trim()) { $time = $line.TrimStart([char]0xFEFF) | ConvertFrom-Json; $byName[$time.part] = $time } }
$times = @($byName.Values | Sort-Object start)

$console = Split-Log (Read-Lines 'console.log') $times
$coreLines = @(Read-Lines 'core.log')
$core = Split-Log $coreLines $times
if (-not $Build) { $Build = "$(@(Read-Lines 'build.txt')[0])".Trim() }
if (-not $Build) { $Build = 'unknown build' }
$version = ''
foreach ($line in $coreLines) { if ($line -match 'loaded: Sons of the Forest Expanded (\S+)') { $version = $Matches[1] } }
$saves = "$(@(Read-Lines 'save-check.txt' | Where-Object { $_ -match '(PASS|FAIL) ' })[-1])".Trim([char]0xFEFF, ' ')

# What a feature's thread wants to see even when nothing failed: part | core or console | pattern
$wishes = @(foreach ($line in @(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'result-lines.txt')) { Get-Content -LiteralPath (Join-Path $PSScriptRoot 'result-lines.txt') })) {
    if ($line.Trim() -and -not $line.StartsWith('#')) { $a, $b, $c = $line -split '\s*\|\s*', 3; @{ Part = $a.Trim(); Log = $b; Find = $c.Trim() } }
})

$parts = @(); $others = @(); $part = $null; $finished = $false
foreach ($line in $report) {
    if ($line -match '^(OK|BAD|CRASH)( \([a-z]+\))? (\S+): (\d+) of (\d+) steps, \d+ failed, (\d+) skipped, ([\d.]+) min') {
        $part = @{ Word = $Matches[1]; How = $Matches[2]; Name = $Matches[3]; Total = [int]$Matches[5]; Skipped = [int]$Matches[6]; Minutes = $Matches[7]; Why = @(); Notes = @(); Core = @() }
        $parts += $part
    }
    elseif ($line -match '^ROUND done') { $finished = $true; $part = $null }
    elseif ($line -notmatch '^  ') { $others += $line; $part = $null }
    elseif ($part -and $line -match '^  (NOTE )?(core cost: [\d.]+ ms per frame.*)' -and ($Matches[1] -or $part.Name -ne 'basics-solo')) { $part.Notes += $Matches[2] }
    elseif ($part -and $line -match '^  core\.log: \S+ \S+ (.*)') { $part.Core += $Matches[1] }
    elseif ($part -and $line -match '^  (\S.*)') { $part.Why += $Matches[1] }
}
# Slow in a busy part is something to look at, not something that failed.
foreach ($part in $parts) { if ($part.Word -eq 'BAD' -and $part.Why.Count -eq 0) { $part.Word = 'OK' } }

# ---------------------------------------------------------------- writing

$files = [ordered]@{}
$stutters = @()
$table = @()
foreach ($part in $parts) {
    $time = $byName[$part.Name]
    $said = @(if ($time) { $console[$part.Name] }); $wrote = @(if ($time) { $core[$part.Name] })
    $text = @("# $($part.Name): $($part.Word)$($part.How)", '',
        "$Build, core $version, $(if ($time) { "$($time.start) to $($time.end.Substring(11))" } else { 'time not known' }). $($part.Total) steps, $($part.Why.Count) failed, $($part.Skipped) skipped, $($part.Minutes) min.")

    # Which lines belong to which command, and how it ended
    $commands = @{}; $order = @()
    foreach ($line in $said) {
        if ($line -match '^\S+ (\S+) (INFO|PASS|FAIL) #(\d+) (.*)') {
            $id = $Matches[3]
            if (-not $commands[$id]) { $commands[$id] = @{ Start = ''; Info = @(); End = ''; Fail = ''; Used = $false; Clock = $Matches[1] }; $order += $id }
            $command = $commands[$id]
            if ($Matches[2] -ne 'INFO') { $command.End = $Matches[2]; if ($Matches[2] -eq 'FAIL') { $command.Fail = $Matches[4] } }
            elseif (-not $command.Start -and $Matches[4] -match '^start: (.*)') { $command.Start = $Matches[1] }
            else { $command.Info += $Matches[4] }
        }
    }

    if ($part.Why.Count) { $text += '', '## Failed steps' }
    foreach ($why in $part.Why) {
        $text += "- $(Get-Short $why 400)"
        # The report has the whole line of the log or its first 400 characters. Without one: by the step's own words.
        $command = $null
        foreach ($id in $order) { $c = $commands[$id]; if (-not $c.Used -and $c.Fail -and $c.Fail.StartsWith($why, 'Ordinal')) { $command = $c; break } }
        if (-not $command -and $why -match '^(.*?): (the game is gone|cancelled|no result within|passed, but it had to fail)') {
            foreach ($id in $order) { if ($commands[$id].Start -eq $Matches[1] -and -not $commands[$id].Used) { $command = $commands[$id] } }
        }
        if ($command) {
            $command.Used = $true
            $more = @($command.Info | Where-Object { -not $why.Contains($_) } | Select-Object -Last 5 | ForEach-Object { "  $(Get-Short $_)" })
            if ($more.Count) { $text += @("  ``````", "  $($command.Clock) $($command.Start)") + $more + @("  ``````") }
        }
    }
    if ($time -and @($time.skipped).Count) { $text += '', "Not tried because of a failure above: $((@($time.skipped)) -join '; ')" }

    $errors = @($part.Core) + @($wrote | Where-Object { $_ -match '^\S+ \S+ (FAIL .*|.*Exception.*)' -and $_ -notmatch 'time per frame' } | ForEach-Object { $_ -replace '^\S+ \S+ (?=FAIL|INFO)', '' })
    $errors = @($errors | Where-Object { $_ -notmatch '^\s+at ' } | ForEach-Object { Get-Short $_ } | Select-Object -Unique -First 8)
    if ($errors.Count) { $text += @('', '## Errors in core.log', '```') + $errors + '```' }

    if ($part.Word -eq 'CRASH') {
        # What the steps left out after it are does not matter here, only the end.
        foreach ($log in @{ Name = 'console.log'; Lines = $said }, @{ Name = 'core.log'; Lines = $wrote }) {
            $last = @($log.Lines | Select-Object -Last 10 | ForEach-Object { Get-Short ($_ -replace ' #\d+', '' -replace '^\S+ ', '') })
            if ($last.Count) { $text += @('', "## Last lines of $($log.Name)", '```') + $last + '```' }
        }
    }

    # Numbers: every "core cost" of the part, then the longest single frames
    $costs = @($said | Where-Object { $_ -match 'ms per frame of its own' })
    if (-not $costs.Count) { $costs = @($part.Notes) }
    $rows = @(); $first = $null; $worst = 0.0; $bad = @()
    foreach ($cost in $costs) {
        if ($cost -notmatch '([\d.]+) ms per frame of its own \(limit ([\d.]+)\), ([\d.]+) with stalls, longest of its own ([\d.]+) ms \(limit ([\d.]+)\), longest with .*? stalls ([\d.]+) ms') { continue }
        $m = $Matches
        $over = @($(if ((Get-Number $m[1]) -ge (Get-Number $m[2])) { "average over $($m[2])" }), $(if ((Get-Number $m[4]) -ge (Get-Number $m[5])) { "longest over $($m[5])" }) | Where-Object { $_ })
        $rows += "| $($m[1]) | $($m[3]) | $($m[4]) | $($m[6]) | $($over -join ', ') |"
        if (-not $first -or (Get-Number $m[1]) -gt (Get-Number $first[0])) { $first = @($m[1], $m[3]) }
        $worst = [Math]::Max($worst, (Get-Number $m[4]))
        $bad += [regex]::Matches($cost, '; ([^:;]+): [^;]*?, ([1-9]\d*) errors') | ForEach-Object { "$($_.Groups[1].Value) $($_.Groups[2].Value)" }
    }
    if ($rows.Count) {
        $text += @('', '## Time per frame, ms (over the limit is a note, not a failure)', '| Own average | With stalls | Longest own | Longest with stalls | Over its limit |', '|---|---|---|---|---|') + $rows
        if ($bad.Count) { $text += "Errors counted while measuring: $(@($bad | Select-Object -Unique) -join ', ')" }
    }
    $long = @(foreach ($line in $wrote) {
        if ($line -match '^\S+ (\S+) INFO long frame, (.*)') {
            $clock = $Matches[1]; $what = $Matches[2]
            if ($what -match '\bown ([\d.]+)' -and (Get-Number $Matches[1]) -ge 3) { [pscustomobject]@{ Own = Get-Number $Matches[1]; Clock = $clock; What = $what; Part = $part.Name } }
        }
    })
    $long = @($long | Sort-Object Own -Descending)
    if ($long.Count) {
        $text += @('', "## Stutters of our own of 3 ms or more: $($long.Count)$(if ($long.Count -gt 5) { ', the longest 5' })") + @($long | Select-Object -First 5 | ForEach-Object { "- $($_.Clock) $(Get-Short $_.What)" })
        $stutters += $long
    }

    foreach ($wish in $wishes) {
        if ($wish.Part -ne '*' -and $wish.Part -ne $part.Name) { continue }
        $lines = @(if ($wish.Log -eq 'core') { $wrote } else { $said })
        # Lines that differ only in their numbers are told once.
        $seen = [ordered]@{}
        foreach ($line in $lines) {
            if ($line -notmatch $wish.Find -or $line -match ' (long frame|time per frame|start:)|ms per frame') { continue }
            $clean = $line -replace '^\S+ ', '' -replace ' #\d+', ''
            $key = $clean -replace '-?\d+(\.\d+)?', '#'
            if ($seen.Contains($key)) { $seen[$key].Count++ } else { $seen[$key] = @{ Text = $clean; Count = 1 } }
        }
        if ($seen.Count) {
            $text += @('', "## $($wish.Log).log: $($wish.Find)", '```') + @($seen.Values | Select-Object -First 20 | ForEach-Object { "$(Get-Short $_.Text)$(if ($_.Count -gt 1) { " (and $($_.Count - 1) like it)" })" })
            if ($seen.Count -gt 20) { $text += "... and $($seen.Count - 20) other lines" }
            $text += '```'
        }
    }
    $pictures = @($commands.Values | Where-Object { $_.End -eq 'PASS' -and $_.Start -match '^picture (\S+)' } | Sort-Object Clock | ForEach-Object { $_.Start -replace '^picture ', '' })
    if ($pictures.Count) { $text += '', "Pictures (in round.zip only): $($pictures -join ', ')" }

    $files["$($part.Name).md"] = $text
    $table += "| [$($part.Name)]($($part.Name).md) | $($part.Word)$($part.How) | $($part.Why.Count) | $($part.Skipped) | $($part.Minutes) | $(if ($first) { $first[0] }) | $(if ($first) { $first[1] }) | $(if ($rows.Count) { Get-Text $worst '0.0' }) |"
}

function Get-Count([string]$Word) { @($parts | Where-Object { $_.Word -eq $Word }).Count }
$overview = @("# Round of $Build", '')
$overview += "- Old saves: $(if ($saves -match '^PASS') { $saves -replace '^PASS check: ', '' } elseif ($saves) { "**CHECK THIS FIRST** $saves" } else { '**not checked**' })"
$overview += "- $(Get-Count 'OK') parts OK, $(Get-Count 'BAD') with failed steps, $(Get-Count 'CRASH') crashes, $(@($others -match '^(LEFT OUT|NO WORLD)').Count) not run$(if (-not $finished) { if ($report[-1] -match '^PAUSED') { '. **Paused, not finished**' } else { '. **The round did not get to its end**' } })"
$overview += "- Core $version$(if ($times.Count) { ", $($times[0].start) to $($times[-1].end)" })"
$overview += '- `core cost` over its limit is a note, only `basics-solo` (idle) fails for it'
if ($others.Count) { $overview += @('', '## Between the parts', '```') + @($others | ForEach-Object { Get-Short $_ }) + '```' }
$overview += @('', '## Parts', 'Times in ms per frame, the highest measured in that part.', '', '| Part | Result | Failed | Skipped | Min | Own average | With stalls | Longest own |', '|---|---|---|---|---|---|---|---|') + $table
if ($stutters.Count) { $overview += @('', "## The longest stutters of our own ($($stutters.Count) of 3 ms or more)") + @($stutters | Sort-Object Own -Descending | Select-Object -First 12 | ForEach-Object { "- $($_.Part) $($_.Clock) $(Get-Short $_.What 200)" }) }
$overview += '', 'Searched for private details before writing: nothing found.'
$files['overview.md'] = $overview

$clean = [ordered]@{}
foreach ($name in $files.Keys) { $clean[$name] = (Hide-Private (($files[$name] -join "`n") + "`n")) }
$leaks = @(foreach ($name in $clean.Keys) { Find-Private $name $clean[$name] })
if ($leaks.Count) { Stop-With "private details are left, nothing was written: $(@($leaks | Select-Object -Unique -First 10) -join '; ')" }

New-Item -ItemType Directory -Force -Path $Out | Out-Null
foreach ($name in $clean.Keys) { [IO.File]::WriteAllText((Join-Path (Resolve-Path -LiteralPath $Out).ProviderPath $name), $clean[$name], (New-Object Text.UTF8Encoding $false)) }
Write-Output "PASS results: $($clean.Count) files, no private details found"
