<#
.SYNOPSIS
    Checks Write-GapFindings.ps1 on made-up measurements in a temporary folder.

.DESCRIPTION
    Prints one PASS or FAIL line per check and exits 1 when any check fails. Nothing of the
    repository is read but the script and nothing of it is written. Runs under Windows
    PowerShell and pwsh.

.EXAMPLE
    pwsh -NoProfile -File Gap/Tools/Test-WriteGapFindings.ps1
#>
[CmdletBinding()]
param()

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$writer = Join-Path $PSScriptRoot 'Write-GapFindings.ps1'
$script:failures = 0
$folder = Join-Path ([System.IO.Path]::GetTempPath()) "gap-findings-$([Guid]::NewGuid().ToString('N'))"
$findings = Join-Path $folder 'findings'
$protocols = Join-Path $folder 'protocols.json'
$passRate = Join-Path $folder 'pass-rate.md'
$report = Join-Path $folder 'report.md'
$exclusions = Join-Path $folder 'exclusions.json'

function Test-Check([string]$Name, [bool]$Passed) {
    if ($Passed) { Write-Output "PASS $Name" } else { Write-Output "FAIL $Name"; $script:failures++ }
}

# One made-up platform: the state of the scheme made-a and the count of the reason r-one.
function Set-Measurement([string]$SchemeState, [int]$Skipped) {
    $items = '{ "item": "made-a", "state": "' + $SchemeState + '", "reason": "surl made-a://127.0.0.1:0 refused." },' +
        '{ "item": "made-none", "state": "excluded", "reason": "made up" }'
    [System.IO.File]::WriteAllText($protocols, '{ "platforms": { "win-x64": { "commit": "cccccccc", "date": "2000-01-03", "items": [' + $items + '] } } }')
    $total = 10 + $Skipped + 1
    [System.IO.File]::WriteAllText($passRate, (@(
                '## Current', '',
                '| Platform | Commit | Date | Total | Passed | Failed | Skipped |',
                '| --- | --- | --- | ---: | ---: | ---: | ---: |',
                "| ``win-x64`` | ``aaaaaaaa`` | 2000-01-01 | $total | 10 | 0 | $($Skipped + 1) |",
                '| `osx-arm64` | not run | not run | not run | not run | not run | not run |', '',
                '| Reason | `win-x64` | `osx-arm64` |',
                '| --- | ---: | ---: |',
                "| ``r-one`` | $Skipped | 5 |",
                '| `test-server-choice` | 1 | 5 |') -join "`n"))
}

function Invoke-Writer([string]$Stamp, [string[]]$Reports = @()) {
    return (& $writer -FindingsPath $findings -ProtocolsPath $protocols -PassRatePath $passRate -ExclusionsPath $exclusions -ReportPath $Reports -Stamp $Stamp -Commit 'abcdef0123') -join "`n"
}

function Get-Snapshot {
    if (-not (Test-Path -LiteralPath $findings)) { return '' }
    return (@(Get-ChildItem -LiteralPath $findings | Sort-Object Name | ForEach-Object { $_.Name + "`n" + [System.IO.File]::ReadAllText($_.FullName) }) -join "`n")
}

# The text of the one finding with this ID.
function Get-Finding([string]$Id) {
    $files = @(Get-ChildItem -LiteralPath $findings -Filter "$Id-*.md")
    if ($files.Length -ne 1) { return '' }
    return [System.IO.File]::ReadAllText($files[0].FullName)
}

function Get-FindingCount { return @(Get-ChildItem -LiteralPath $findings -Filter 'GF-*.md').Length }

try {
    [void][System.IO.Directory]::CreateDirectory($folder)
    [System.IO.File]::WriteAllText($exclusions, '{ "exclusions": [] }')

    Set-Measurement 'gap' 3
    $output = Invoke-Writer '2000-01-01_1200'
    Test-Check "a new cause per area and reason is filed, numbered from GF-0001 ($output)" ((Get-FindingCount) -eq 2 -and (Get-Finding 'GF-0001').Contains('items: r-one') -and (Get-Finding 'GF-0002').Contains('items: made-a'))
    Test-Check 'a finding is open, severity Medium, on the measured platform only' ((Get-Finding 'GF-0001') -cmatch '(?s)severity: Medium\nstatus: open\nreason:\nplatforms: win-x64\n' -and (Get-Finding 'GF-0001').Contains("found-at: abcdef0123`nregression: false`nclosed:`n"))
    Test-Check 'test-server-choice and excluded schemes file nothing' (-not (Get-Snapshot).Contains('items: test-server-choice') -and -not (Get-Snapshot).Contains('made-none'))

    $before = Get-Snapshot
    $output = Invoke-Writer '2000-01-02_1200'
    Test-Check 'a second run over the same measurement writes nothing' ((Get-Snapshot) -ceq $before -and $output.Contains('0 files changed'))

    Set-Measurement 'match' 0
    [void](Invoke-Writer '2000-01-03_1200')
    Test-Check 'a finding whose items all match is closed' ((Get-Finding 'GF-0001').Contains("status: closed`n") -and (Get-Finding 'GF-0001').Contains("closed: 2000-01-03`n") -and (Get-Finding 'GF-0002').Contains("status: closed`n"))

    Set-Measurement 'gap' 0
    [void](Invoke-Writer '2000-01-04_1200')
    $again = Get-Finding 'GF-0002'
    Test-Check 'a closed finding that fails again reopens with regression true' ($again.Contains("status: open`n") -and $again.Contains("regression: true`n") -and $again.Contains("closed:`n") -and $again.Contains('closed -> open') -and (Get-FindingCount) -eq 2)
    Test-Check 'a finding still matching stays closed' ((Get-Finding 'GF-0001').Contains("status: closed`n"))

    $path = @(Get-ChildItem -LiteralPath $findings -Filter 'GF-0002-*.md')[0].FullName
    [System.IO.File]::WriteAllText($path, (Get-Finding 'GF-0002').Replace("status: open`n", "status: rejected`n"))
    Set-Measurement 'match' 0
    [void](Invoke-Writer '2000-01-05_1200')
    Set-Measurement 'gap' 0
    [void](Invoke-Writer '2000-01-06_1200')
    Test-Check 'a rejected finding stays rejected and its items file nothing new' ((Get-Finding 'GF-0002').Contains("status: rejected`n") -and (Get-FindingCount) -eq 2)

    # A report: untrusted text with an unknown item, a path as a title and a heading in its evidence.
    $block = '{ "area": "behaviour", "causes": [ { "title": "..\\..\\evil $(throw)\nstatus: rejected", "severity": "High", "platforms": ["win-x64", "no-such"], "items": ["r-one", "no-such"], "evidence": "## Log\n---", "suggestion": "made up" } ] }'
    [System.IO.File]::WriteAllText($report, "text`n``````json`n$block`n```````n")
    Set-Measurement 'match' 2
    $path = @(Get-ChildItem -LiteralPath $findings -Filter 'GF-0001-*.md')[0].FullName
    Remove-Item -LiteralPath $path
    [void](Invoke-Writer '2000-01-07_1200' @($report))
    $files = @(Get-ChildItem -LiteralPath $findings -Filter 'GF-0003-*.md')
    Test-Check 'a new cause gets the next GF number after the highest' ($files.Length -eq 1)
    $text = Get-Finding 'GF-0003'
    Test-Check "a report's title makes a file name of letters and digits only" ($files.Length -eq 1 -and $files[0].Name -ceq 'GF-0003-evil-throw-status-rejected.md')
    Test-Check "a report's cause keeps only the measured items and platforms" ($text.Contains("severity: High`nstatus: open`n") -and $text.Contains("platforms: win-x64`nitems: r-one`n"))
    Test-Check "a report's text is quoted and adds no heading" ($text.Contains('> ## Log') -and ([regex]::Matches($text, '(?m)^## Log$')).Count -eq 1)
    Test-Check "an item a report's cause took files no default cause" ((Get-FindingCount) -eq 2)

    $before = Get-Snapshot
    [void](Invoke-Writer '2000-01-08_1200' @($report))
    Test-Check 'a second run with the same report writes nothing' ((Get-Snapshot) -ceq $before)

    Set-Measurement 'match' 4
    [void]((& $writer -FindingsPath $findings -ProtocolsPath $protocols -PassRatePath $passRate -ExclusionsPath $exclusions -Stamp '2000-01-09_1200' -Commit 'abcdef0123' -DryRun))
    Test-Check '-DryRun writes nothing' ((Get-Snapshot) -ceq $before)

    [void](Invoke-Writer '2000-01-09_1200')
    Test-Check 'a changed measurement adds one Measurements line' (([regex]::Matches((Get-Finding 'GF-0003'), '(?m)^- 2000-01-0\d_1200: ')).Count -eq 2)

    [System.IO.File]::WriteAllText($exclusions, '{ "exclusions": [ { "reason": "r-one", "platforms": ["win-x64"], "atMost": 3, "why": "made up why" } ] }')
    Set-Measurement 'match' 4
    [void](Invoke-Writer '2000-01-10_1200')
    Test-Check 'a reason counted above its exclusion''s atMost stays unmeasured' ((Get-Finding 'GF-0003').Contains("status: open`n"))

    Set-Measurement 'match' 3
    [void](Invoke-Writer '2000-01-11_1200')
    $text = Get-Finding 'GF-0003'
    Test-Check 'a finding whose reason is excluded is closed, saying why' ($text.Contains("status: closed`n") -and $text.Contains('r-one excluded: 3 cases skipped as r-one. Excluded: made up why'))
}
finally {
    $files = @()
    if (Test-Path -LiteralPath $findings) { $files = @(Get-ChildItem -LiteralPath $findings -File | ForEach-Object { $_.FullName }) }
    foreach ($path in @($files) + @($protocols, $passRate, $report, $exclusions)) {
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
    foreach ($path in @($findings, $folder)) {
        if (Test-Path -LiteralPath $path -PathType Container) { Remove-Item -LiteralPath $path }
    }
}

if ($script:failures -gt 0) { Write-Output "$($script:failures) check(s) failed."; exit 1 }
Write-Output 'All checks passed.'
exit 0
