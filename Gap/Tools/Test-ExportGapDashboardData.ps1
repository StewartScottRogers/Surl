<#
.SYNOPSIS
    Checks Export-GapDashboardData.ps1 against the fixtures in Gap/Tools/Fixtures.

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
        [void](& $exporter -OutputPath $output -PassRatePath $PassRatePath -BuildsPath $buildsFixture -ProtocolsPath $ProtocolsPath)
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
        Test-Check 'history and open are empty arrays' ($result.Json.Contains('"history": []') -and $result.Json.Contains('"open": []'))
        $bytes = [System.IO.File]::ReadAllBytes($result.Path)
        Test-Check 'the written file has no byte order mark and no carriage return' ($bytes[0] -eq 0x7B -and -not ($bytes -contains 13))
    }

    $short = Invoke-ExportOfChanged '| 100 | 60 | 60 | 0 | 40 |' '| 101 | 60 | 60 | 0 | 40 |'
    Test-Check 'a row whose counts do not add to its Total fails and writes nothing' ($short.Error -like '*do not add to Total*' -and -not (Test-Path -LiteralPath $short.Path))
    $negative = Invoke-ExportOfChanged '| 40 | 5 |' '| 40 | 41 |'
    Test-Check 'more test-server-choice than Skipped fails' ($negative.Error -like '*exceeds Skipped*')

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
}
finally {
    foreach ($path in $script:temporaryFiles) {
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
}

if ($script:failures -gt 0) { Write-Output "$($script:failures) check(s) failed."; exit 1 }
Write-Output 'All checks passed.'
exit 0
