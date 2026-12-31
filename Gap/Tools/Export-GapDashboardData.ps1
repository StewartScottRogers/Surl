<#
.SYNOPSIS
    Writes the Gaps dashboard's data.json (schema 1, ADR-0243) from Surl's stated upstream
    test-case results and measured URL schemes.

.DESCRIPTION
    Reads the "## Current" table of the pass-rate file, the scheme measurements
    (Measure-SchemeGap.ps1 writes them) and the release from UpstreamCurlBuilds.json. It
    builds nothing and runs no curl.

    Two areas are exported. protocols counts the items of each measured platform by their
    state; match there says surl listens for the scheme, not that it behaves. A platform of
    either file with no scheme measurement is written as null (not measured).

    behaviour, for each platform of the table: match is Passed, gap is
    Failed, excluded is test-server-choice plus the platform's counts of the skip reasons the
    behaviour exclusions file names (from the table whose first column is Reason), and
    unmeasured is Skipped less excluded.
    A platform whose Passed cell says "not run" is written as null (not measured). A row whose
    Passed, Failed and Skipped do not add to its Total, or whose excluded count exceeds its
    Skipped, fails the script and nothing is written.

    lowest is the measured platform with the smallest match / (match + gap + unmeasured); a
    tie takes the first in the table's order. It is null when no platform is measured.
    history is the entries of the history file (Gap/RunGapAnalysis.ps1 appends them), oldest
    first, those of one stamp in the pass-rate table's platform order; it is empty when there
    is no such file. open is the findings of the findings folder whose status is open, in
    file name order (Write-GapFindings.ps1 writes them).

    The output is written by this script's own JSON writer, so Windows PowerShell and pwsh
    write the same bytes: UTF-8 without a byte order mark, LF line endings, two-space indents.

.PARAMETER OutputPath
    The data.json to write. Its folder is created when missing.

.PARAMETER PassRatePath
    The pass-rate file. Default: Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md.

.PARAMETER ExclusionsPath
    The excluded skip reasons. Default: Gap/Baselines/behaviour-exclusions.json.

.PARAMETER ProtocolsPath
    The scheme measurements. Default: Gap/Measurements/protocols.json.

.PARAMETER BuildsPath
    The pinned builds file. Default: UpstreamCurlBuilds.json at the repository root.

.PARAMETER HistoryPath
    The trend history. Default: Gap/Scorecards/history.json.

.PARAMETER FindingsPath
    The gap findings folder. Default: Gap/Findings.

.EXAMPLE
    pwsh -NoProfile -File Gap/Tools/Export-GapDashboardData.ps1 -OutputPath site/gaps/data.json
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath,
    [string]$PassRatePath,
    [string]$ExclusionsPath,
    [string]$BuildsPath,
    [string]$ProtocolsPath,
    [string]$HistoryPath,
    [string]$FindingsPath
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $PassRatePath) { $PassRatePath = Join-Path $repositoryRoot 'Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md' }
if (-not $BuildsPath) { $BuildsPath = Join-Path $repositoryRoot 'UpstreamCurlBuilds.json' }

if (-not $ExclusionsPath) { $ExclusionsPath = Join-Path $repositoryRoot 'Gap/Baselines/behaviour-exclusions.json' }

if (-not $ProtocolsPath) { $ProtocolsPath = Join-Path $repositoryRoot 'Gap/Measurements/protocols.json' }

if (-not $HistoryPath) { $HistoryPath = Join-Path $repositoryRoot 'Gap/Scorecards/history.json' }

if (-not $FindingsPath) { $FindingsPath = Join-Path $repositoryRoot 'Gap/Findings' }

$CountNames = @('match', 'gap', 'unmeasured', 'excluded')

function Resolve-FullPath([string]$Path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

function Read-CurrentTableRow([string]$Path) {
    $lines = [System.IO.File]::ReadAllLines((Resolve-FullPath $Path), [System.Text.Encoding]::UTF8)
    $table = New-Object System.Collections.Generic.List[object]
    $inSection = $false
    foreach ($line in $lines) {
        if ($line.Trim() -eq '## Current') { $inSection = $true; continue }
        if (-not $inSection) { continue }
        if ($line.TrimStart().StartsWith('|')) {
            $cells = [string[]]@($line.Trim().Trim('|').Split('|') | ForEach-Object { $_.Trim().Trim('`') })
            $table.Add($cells)
        }
        elseif ($table.Count -gt 0 -or $line.StartsWith('## ')) { break }
    }
    if ($table.Count -lt 3) { throw "$Path has no '## Current' table with rows." }

    $header = $table[0]
    foreach ($name in 'Platform', 'Commit', 'Date', 'Total', 'Passed', 'Failed', 'Skipped', 'test-server-choice') {
        if ($header -notcontains $name) { throw "The '## Current' table of $Path has no '$name' column." }
    }
    for ($i = 2; $i -lt $table.Count; $i++) {
        $cells = $table[$i]
        if ($cells.Length -ne $header.Length) { throw "A row of the '## Current' table has $($cells.Length) cells, not $($header.Length)." }
        $row = @{}
        for ($column = 0; $column -lt $header.Length; $column++) { $row[$header[$column]] = $cells[$column] }
        $row
    }
}

function ConvertTo-Count($Row, [string]$Column) {
    $number = 0
    if (-not [int]::TryParse($Row[$Column], [System.Globalization.NumberStyles]::AllowThousands, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$number)) {
        throw "$($Row['Platform']): the $Column cell '$($Row[$Column])' is not a number."
    }
    return $number
}

# The rows of the table whose first column is Reason, as hashtables; none when there is no such table.
function Read-SkipReasonRow([string]$Path) {
    $header = $null
    foreach ($line in [System.IO.File]::ReadAllLines((Resolve-FullPath $Path), [System.Text.Encoding]::UTF8)) {
        if (-not $line.StartsWith('|')) {
            if ($null -ne $header) { return }
            continue
        }
        $cells = [string[]]@($line.Trim().Trim('|').Split('|') | ForEach-Object { $_.Trim().Trim('`') })
        if ($null -eq $header) {
            if ($cells[0] -ceq 'Reason') { $header = $cells }
            continue
        }
        if ($cells[0] -match '^:?-+:?$') { continue }
        if ($cells.Length -ne $header.Length) { throw "A row of the 'Reason' table of $Path has $($cells.Length) cells, not $($header.Length)." }
        $row = @{}
        for ($column = 0; $column -lt $header.Length; $column++) { $row[$header[$column]] = $cells[$column] }
        $row
    }
}

# The platform's skips of the reasons the exclusions file names, other than test-server-choice.
function Get-ExcludedReasonCount([string]$Platform, $ReasonRows, $Exclusions) {
    $excluded = 0
    foreach ($row in $ReasonRows) {
        if (-not $row.ContainsKey($Platform) -or $row['Reason'] -ceq 'test-server-choice') { continue }
        $count = [int]::Parse($row[$Platform], [System.Globalization.NumberStyles]::AllowThousands, [System.Globalization.CultureInfo]::InvariantCulture)
        foreach ($entry in $Exclusions) {
            if ($entry.reason -cne $row['Reason'] -or @($entry.platforms) -cnotcontains $Platform) { continue }
            if ($entry.PSObject.Properties['atMost'] -and $count -gt $entry.atMost) { continue }
            $excluded += $count
            break
        }
    }
    return $excluded
}

# The platform's four counts with the commit and date measured, or $null when not run.
function ConvertTo-BehaviourMeasurement($Row, $ReasonRows, $Exclusions) {
    if ($Row['Passed'] -eq 'not run') { return $null }
    $total = ConvertTo-Count $Row 'Total'
    $passed = ConvertTo-Count $Row 'Passed'
    $failed = ConvertTo-Count $Row 'Failed'
    $skipped = ConvertTo-Count $Row 'Skipped'
    $choice = ConvertTo-Count $Row 'test-server-choice'
    $excluded = $choice + (Get-ExcludedReasonCount $Row['Platform'] $ReasonRows $Exclusions)
    if ($excluded -gt $skipped) { throw "$($Row['Platform']): the excluded count $excluded exceeds Skipped $skipped." }
    if ($passed + $failed + $skipped -ne $total) {
        throw "$($Row['Platform']): Passed $passed, Failed $failed and Skipped $skipped do not add to Total $total."
    }
    return [ordered]@{
        match      = $passed
        gap        = $failed
        unmeasured = $skipped - $excluded
        excluded   = $excluded
        commit     = $Row['Commit']
        date       = $Row['Date']
    }
}

# The four counts of a platform's schemes, with the commit and date measured.
function ConvertTo-ProtocolsMeasurement([string]$Platform, $Measurement) {
    $counts = [ordered]@{ match = 0; gap = 0; unmeasured = 0; excluded = 0 }
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::Ordinal)
    foreach ($item in $Measurement.items) {
        if (-not $seen.Add($item.item)) { throw "$Platform measures the scheme $($item.item) twice." }
        if ($CountNames -cnotcontains $item.state) { throw "${Platform}: the scheme $($item.item) has the unknown state '$($item.state)'." }
        $counts[$item.state]++
    }
    $counts['commit'] = [string]$Measurement.commit
    # pwsh reads a yyyy-MM-dd string of JSON as a date.
    $counts['date'] = if ($Measurement.date -is [DateTime]) { $Measurement.date.ToString('yyyy-MM-dd', [System.Globalization.CultureInfo]::InvariantCulture) } else { [string]$Measurement.date }
    return $counts
}

# The history file's entries, oldest first; those of one stamp in the given platform order.
function Read-History([string]$Path, [string[]]$PlatformOrder) {
    $fullPath = Resolve-FullPath $Path
    if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) { return }
    $parsed = [System.IO.File]::ReadAllText($fullPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    $entries = @($parsed) | Where-Object { $null -ne $_ } |
        Sort-Object -Property stamp, @{ Expression = { [Array]::IndexOf($PlatformOrder, [string]$_.platform) } }
    foreach ($entry in $entries) {
        $areas = [ordered]@{}
        foreach ($area in $entry.areas.PSObject.Properties) {
            $counts = [ordered]@{}
            foreach ($count in $CountNames) { $counts[$count] = [int]$area.Value.$count }
            $areas[$area.Name] = $counts
        }
        [ordered]@{ stamp = [string]$entry.stamp; platform = [string]$entry.platform; commit = [string]$entry.commit; areas = $areas }
    }
}

# The open findings, each as ADR-0243's entry of open.
function Read-OpenFinding([string]$Path) {
    $folder = Resolve-FullPath $Path
    if (-not (Test-Path -LiteralPath $folder -PathType Container)) { return }
    foreach ($file in @(Get-ChildItem -LiteralPath $folder -Filter 'GF-*.md' | Sort-Object Name)) {
        $front = @{}
        $lines = [System.IO.File]::ReadAllLines($file.FullName, [System.Text.Encoding]::UTF8)
        for ($i = 1; $i -lt $lines.Length -and $lines[$i] -cne '---'; $i++) {
            if ($lines[$i] -match '^([a-z-]+):(.*)$') { $front[$Matches[1]] = $Matches[2].Trim() }
        }
        foreach ($key in 'id', 'title', 'area', 'severity', 'status', 'platforms', 'items', 'task', 'regression') {
            if (-not $front.ContainsKey($key)) { throw "$($file.Name) has no '$key' in its front matter." }
        }
        if ($front['status'] -cne 'open') { continue }
        [ordered]@{
            id         = $front['id']
            title      = $front['title']
            area       = $front['area']
            severity   = $front['severity']
            platforms  = [string[]]@($front['platforms'].Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
            items      = [string[]]@($front['items'].Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
            task       = if ($front['task'] -cmatch '^BL-\d+$') { $front['task'] } else { $null }
            regression = $front['regression'] -ceq 'true'
        }
    }
}

# The platform with the smallest score over its measured areas, or $null when none has one.
function Select-LowestPlatform($Areas) {
    $platforms = New-Object System.Collections.Generic.List[string]
    foreach ($area in $Areas.Keys) {
        foreach ($platform in $Areas[$area]['platforms'].Keys) {
            if (-not $platforms.Contains($platform)) { $platforms.Add($platform) }
        }
    }
    $lowest = $null
    $lowestScored = 0
    foreach ($platform in $platforms) {
        $sum = [ordered]@{ platform = $platform; match = 0; gap = 0; unmeasured = 0; excluded = 0 }
        $measured = New-Object System.Collections.Generic.List[string]
        foreach ($area in $Areas.Keys) {
            $measurement = $Areas[$area]['platforms'][$platform]
            if ($null -eq $measurement) { continue }
            foreach ($count in $CountNames) { $sum[$count] += $measurement[$count] }
            $measured.Add($area)
        }
        $scored = $sum['match'] + $sum['gap'] + $sum['unmeasured']
        if ($scored -eq 0) { continue }
        # Cross-multiplied, so that no rounding decides which platform is lower.
        if ($null -eq $lowest -or [long]$sum['match'] * $lowestScored -lt [long]$lowest['match'] * $scored) {
            $sum['areas'] = $measured.ToArray()
            $lowest = $sum
            $lowestScored = $scored
        }
    }
    return $lowest
}

function ConvertTo-JsonText([string]$Text) {
    $builder = New-Object System.Text.StringBuilder
    [void]$builder.Append('"')
    foreach ($character in $Text.ToCharArray()) {
        $code = [int]$character
        if ($code -eq 34 -or $code -eq 92) { [void]$builder.Append('\').Append($character) }
        elseif ($code -lt 32 -or $code -gt 126) { [void]$builder.Append(('\u{0:x4}' -f $code)) }
        else { [void]$builder.Append($character) }
    }
    [void]$builder.Append('"')
    return $builder.ToString()
}

function ConvertTo-StableJson($Value, [string]$Indent) {
    if ($null -eq $Value) { return 'null' }
    if ($Value -is [string]) { return ConvertTo-JsonText $Value }
    if ($Value -is [bool]) { return $Value.ToString().ToLowerInvariant() }
    if ($Value -is [int] -or $Value -is [long]) { return $Value.ToString([System.Globalization.CultureInfo]::InvariantCulture) }
    $inner = $Indent + '  '
    if ($Value -is [System.Collections.IDictionary]) {
        $parts = @(foreach ($key in $Value.Keys) { $inner + (ConvertTo-JsonText $key) + ': ' + (ConvertTo-StableJson $Value[$key] $inner) })
        if ($parts.Length -eq 0) { return '{}' }
        return "{`n" + ($parts -join ",`n") + "`n$Indent}"
    }
    if ($Value -is [System.Array]) {
        $parts = @(foreach ($element in $Value) { $inner + (ConvertTo-StableJson $element $inner) })
        if ($parts.Length -eq 0) { return '[]' }
        return "[`n" + ($parts -join ",`n") + "`n$Indent]"
    }
    throw "Cannot write a value of type $($Value.GetType().FullName) as JSON."
}

$builds = [System.IO.File]::ReadAllText((Resolve-FullPath $BuildsPath), [System.Text.Encoding]::UTF8) | ConvertFrom-Json

$reasonRows = @(Read-SkipReasonRow $PassRatePath)
$exclusions = @(([System.IO.File]::ReadAllText((Resolve-FullPath $ExclusionsPath), [System.Text.Encoding]::UTF8) | ConvertFrom-Json).exclusions)
$behaviour = [ordered]@{}
foreach ($row in @(Read-CurrentTableRow $PassRatePath)) {
    if ($behaviour.Contains($row['Platform'])) { throw "The '## Current' table names $($row['Platform']) twice." }
    $behaviour[$row['Platform']] = ConvertTo-BehaviourMeasurement $row $reasonRows $exclusions
}

$measured = ([System.IO.File]::ReadAllText((Resolve-FullPath $ProtocolsPath), [System.Text.Encoding]::UTF8) | ConvertFrom-Json).platforms
$protocols = [ordered]@{}
foreach ($platform in $behaviour.Keys) { $protocols[$platform] = $null }
foreach ($property in $measured.PSObject.Properties) { $protocols[$property.Name] = ConvertTo-ProtocolsMeasurement $property.Name $property.Value }

$areas = [ordered]@{
    behaviour = [ordered]@{ platforms = $behaviour }
    protocols = [ordered]@{ platforms = $protocols }
}

$data = [ordered]@{
    schema    = 1
    generated = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ', [System.Globalization.CultureInfo]::InvariantCulture)
    release   = [string]$builds.release
    lowest    = Select-LowestPlatform $areas
    areas     = $areas
    history   = @(Read-History $HistoryPath ([string[]]@($protocols.Keys)))
    open      = @(Read-OpenFinding $FindingsPath)
}

$fullOutputPath = Resolve-FullPath $OutputPath
[void][System.IO.Directory]::CreateDirectory((Split-Path -Parent $fullOutputPath))
[System.IO.File]::WriteAllText($fullOutputPath, (ConvertTo-StableJson $data '') + "`n", (New-Object System.Text.UTF8Encoding($false)))
Write-Output "Wrote $fullOutputPath"
