<#
.SYNOPSIS
    Checks Export-GapDashboardData.ps1, and how ../RunGapAnalysis.ps1 records a run, against
    the fixtures in Gap/Tools/Fixtures. No surl is started.

.DESCRIPTION
    Prints one PASS or FAIL line per check and exits 1 when any check fails. The fixture
    numbers are made up. Runs under Windows PowerShell and pwsh.

.EXAMPLE
    pwsh -NoProfile -File Gap/Tools/Test-ExportGapDashboardData.ps1
#>
[CmdletBinding()]
param()

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$exporter = Join-Path $PSScriptRoot 'Export-GapDashboardData.ps1'
$fixtures = Join-Path $PSScriptRoot 'Fixtures'
$buildsFixture = Join-Path $fixtures 'upstream-curl-builds.json'
$passRateFixture = Join-Path $fixtures 'pass-rate.md'
$protocolsFixture = Join-Path $fixtures 'protocols.json'
$historyFixture = Join-Path $fixtures 'history.json'
$findingsFixture = Join-Path $fixtures 'findings'
$runner = Join-Path (Split-Path -Parent $PSScriptRoot) 'RunGapAnalysis.ps1'
$script:failures = 0
$script:temporaryFiles = New-Object System.Collections.Generic.List[string]

function Test-Check([string]$Name, [bool]$Passed) {
    if ($Passed) { Write-Output "PASS $Name" } else { Write-Output "FAIL $Name"; $script:failures++ }
}

function New-TemporaryPath([string]$Name) {
    $path = Join-Path ([System.IO.Path]::GetTempPath()) ("gap-dashboard-$([Guid]::NewGuid().ToString('N'))-$Name")
    $script:temporaryFiles.Add($path)
    return $path
}

function Read-Normalized([string]$Path) {
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8).Replace("`r`n", "`n")
    return [regex]::Replace($text, '"generated": "[^"]*"', '"generated": ""')
}

# Exports a pass-rate file and returns the text written, or the failure's message.
function Invoke-Export([string]$PassRatePath, [string]$ProtocolsPath = $protocolsFixture) {
    $output = New-TemporaryPath 'data.json'
    try {
        [void](& $exporter -OutputPath $output -PassRatePath $PassRatePath -BuildsPath $buildsFixture -ProtocolsPath $ProtocolsPath -HistoryPath $historyFixture -FindingsPath $findingsFixture)
        return [pscustomobject]@{ Json = Read-Normalized $output; Error = $null; Path = $output }
    }
    catch {
        return [pscustomobject]@{ Json = $null; Error = $_.Exception.Message; Path = $output }
    }
}

# Exports the fixture table with one piece of its text replaced.
function Invoke-ExportOfChanged([string]$Old, [string]$New) {
    $text = [System.IO.File]::ReadAllText($passRateFixture)
    if (-not $text.Contains($Old)) { throw "The fixture table has no '$Old'." }
    $path = New-TemporaryPath 'pass-rate.md'
    [System.IO.File]::WriteAllText($path, $text.Replace($Old, $New))
    return Invoke-Export $path
}

try {
    $result = Invoke-Export $passRateFixture
    Test-Check "the fixture table is exported ($($result.Error))" ($null -eq $result.Error)
    if ($null -ne $result.Json) {
        Test-Check 'the output equals Fixtures/expected-data.json, ignoring generated' ($result.Json -ceq (Read-Normalized (Join-Path $fixtures 'expected-data.json')))
        $data = $result.Json | ConvertFrom-Json
        Test-Check 'lowest is the platform with the smallest share matched, not the first or the fewest matches' ($data.lowest.platform -eq 'linux-x64' -and $data.lowest.match -eq 1000)
        $notRun = $data.areas.behaviour.platforms.PSObject.Properties['osx-arm64']
        Test-Check 'a not-run platform is listed as null, never as zero' ($null -ne $notRun -and $null -eq $notRun.Value)
        $schemes = $data.areas.protocols.platforms.'win-x64'
        Test-Check 'a match, a gap, an unmeasured and an excluded scheme are each counted' ($schemes.match -eq 1 -and $schemes.gap -eq 1 -and $schemes.unmeasured -eq 1 -and $schemes.excluded -eq 1)
        $noSchemes = $data.areas.protocols.platforms.PSObject.Properties['linux-x64']
        Test-Check 'a platform with no protocols measurement is listed as null, never as zero' ($null -ne $noSchemes -and $null -eq $noSchemes.Value)
        $order = @($data.history | ForEach-Object { "$($_.stamp) $($_.platform)" }) -join ','
        Test-Check "history is filled oldest first, in the table's platform order ($order)" ($order -eq '2000-01-01_1200 win-x64,2000-01-02_1200 win-x64,2000-01-02_1200 linux-x64')
        $open = @($data.open)
        Test-Check 'open holds the open findings only, with their platforms and items' ($open.Length -eq 1 -and $open[0].id -eq 'GF-0001' -and @($open[0].platforms).Length -eq 2 -and @($open[0].items)[0] -eq 'made-up-reason')
        Test-Check 'an open finding with no task has a null task and a false or true regression' ($null -eq $open[0].task -and $open[0].regression -eq $true)
        $bytes = [System.IO.File]::ReadAllBytes($result.Path)
        Test-Check 'the written file has no byte order mark and no carriage return' ($bytes[0] -eq 0x7B -and -not ($bytes -contains 13))
    }

    $short = Invoke-ExportOfChanged '| 100 | 60 | 60 | 0 | 40 |' '| 101 | 60 | 60 | 0 | 40 |'
    Test-Check 'a row whose counts do not add to its Total fails and writes nothing' ($short.Error -like '*do not add to Total*' -and -not (Test-Path -LiteralPath $short.Path))
    $negative = Invoke-ExportOfChanged '| 40 | 5 |' '| 40 | 41 |'
    Test-Check 'more test-server-choice than Skipped fails' ($negative.Error -like '*exceeds Skipped*')

    # The fixture table with a skip reason table after it, exported with a made-up exclusions file.
    $reasonTable = New-TemporaryPath 'reasons.md'
    [System.IO.File]::WriteAllText($reasonTable, [System.IO.File]::ReadAllText($passRateFixture) + "`n`n| Reason | ``win-x64`` | ``linux-x64`` |`n| --- | ---: | ---: |`n| ``made-up-reason`` | 7 | 3 |`n")
    $exclusions = New-TemporaryPath 'exclusions.json'
    [System.IO.File]::WriteAllText($exclusions, '{ "exclusions": [ { "reason": "made-up-reason", "platforms": ["win-x64"], "why": "made up" }, { "reason": "made-up-reason", "platforms": ["linux-x64"], "atMost": 2, "why": "made up" } ] }')
    $plain = (Invoke-Export $passRateFixture).Json | ConvertFrom-Json
    $output = New-TemporaryPath 'data.json'
    [void](& $exporter -OutputPath $output -PassRatePath $reasonTable -ExclusionsPath $exclusions -BuildsPath $buildsFixture -ProtocolsPath $protocolsFixture -HistoryPath $historyFixture -FindingsPath $findingsFixture)
    $counted = (Read-Normalized $output) | ConvertFrom-Json
    $before = $plain.areas.behaviour.platforms.'win-x64'
    $after = $counted.areas.behaviour.platforms.'win-x64'
    Test-Check 'an excluded reason moves its count from unmeasured to excluded' ($after.excluded -eq $before.excluded + 7 -and $after.unmeasured -eq $before.unmeasured - 7)
    Test-Check 'a count above an exclusion''s atMost stays unmeasured' ($counted.areas.behaviour.platforms.'linux-x64'.excluded -eq $plain.areas.behaviour.platforms.'linux-x64'.excluded)

    $unknownState = New-TemporaryPath 'protocols.json'
    [System.IO.File]::WriteAllText($unknownState, [System.IO.File]::ReadAllText($protocolsFixture).Replace('"excluded"', '"skipped"'))
    $unknown = Invoke-Export $passRateFixture $unknownState
    Test-Check 'a scheme in an unknown state fails and writes nothing' ($unknown.Error -like '*unknown state*' -and -not (Test-Path -LiteralPath $unknown.Path))

    $noProtocols = New-TemporaryPath 'no-protocols.json'
    [System.IO.File]::WriteAllText($noProtocols, '{ "platforms": {} }')

    $unmeasured = New-TemporaryPath 'none.md'
    [System.IO.File]::WriteAllText($unmeasured, (@(
                '## Current', '',
                '| Platform | Commit | Date | Total | Passed | Failed | Skipped | test-server-choice |',
                '| --- | --- | --- | ---: | ---: | ---: | ---: | ---: |',
                '| `win-x64` | not run | not run | not run | not run | not run | not run | not run |') -join "`n"))
    $none = Invoke-Export $unmeasured $noProtocols
    Test-Check "with no platform measured, lowest is null ($($none.Error))" ($null -ne $none.Json -and $none.Json.Contains('"lowest": null'))

    # RunGapAnalysis.ps1, on copies in a temporary folder.
    $folder = New-TemporaryPath 'Scorecards'
    $history = Join-Path $folder 'history.json'
    $first = Join-Path $folder '2000-01-04_1200.md'
    $second = Join-Path $folder '2000-01-05_1200.md'
    $script:temporaryFiles.Add($history); $script:temporaryFiles.Add($first); $script:temporaryFiles.Add($second)
    $arguments = @{
        SkipMeasurement  = $true
        Commit           = 'dddddddd'
        ScorecardsFolder = $folder
        PassRatePath     = $passRateFixture
        BuildsPath       = $buildsFixture
        ProtocolsPath    = $protocolsFixture
    }
    function Read-HistoryCount { $parsed = [System.IO.File]::ReadAllText($history) | ConvertFrom-Json; return @($parsed).Length }

    $dry = (& $runner @arguments -Stamp '2000-01-04_1200' -DryRun) -join "`n"
    Test-Check '-DryRun prints the scorecard and changes no file' ($dry.Contains('# Gap scorecard 2000-01-04_1200') -and -not (Test-Path -LiteralPath $folder))

    [void](& $runner @arguments -Stamp '2000-01-04_1200')
    $scorecard = [System.IO.File]::ReadAllText($first)
    Test-Check 'the scorecard states each area and platform with its four counts and score' ($scorecard.Contains('| behaviour | linux-x64 | 1000 | 100 | 850 | 50 | 51.2% |') -and $scorecard.Contains('| protocols | win-x64 | 1 | 1 | 1 | 1 | 33.3% |') -and $scorecard.Contains('| behaviour | osx-arm64 | not measured |'))
    Test-Check 'the scorecard states the lowest score' ($scorecard.Contains('Lowest score: 51.2% on linux-x64, over behaviour.'))
    Test-Check 'history gains one entry per measured platform' ((Read-HistoryCount) -eq 2)

    $written = [System.IO.File]::ReadAllText($history)
    [void](& $runner @arguments -Stamp '2000-01-04_1200')
    Test-Check 'a second run with the same stamp adds no entry' ([System.IO.File]::ReadAllText($history) -ceq $written)

    [void](& $runner @arguments -Stamp '2000-01-05_1200')
    Test-Check 'a run with a later stamp appends its entries' ((Read-HistoryCount) -eq 4)
}
finally {
    foreach ($path in $script:temporaryFiles) {
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
    # The temporary scorecard folder, empty now.
    foreach ($path in $script:temporaryFiles) {
        if (Test-Path -LiteralPath $path -PathType Container) { Remove-Item -LiteralPath $path }
    }
}

if ($script:failures -gt 0) { Write-Output "$($script:failures) check(s) failed."; exit 1 }
Write-Output 'All checks passed.'
exit 0
