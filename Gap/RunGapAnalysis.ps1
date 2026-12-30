<#
.SYNOPSIS
    Runs a gap analysis: measures this platform, writes a dated scorecard and appends the
    dashboard's trend history (ADR-0243).

.DESCRIPTION
    1. Builds surl and measures which of pinned upstream curl's URL schemes it listens for
       (Tools/Measure-SchemeGap.ps1), into Gap/Measurements/protocols.json.
    2. Has Tools/Export-GapDashboardData.ps1 count every area and platform: the upstream
       test cases as the pass-rate file states them, and the schemes.
    3. Appends to Gap/Scorecards/history.json one entry per measured platform and stamp; an
       entry already there is kept and not added again.
    4. Writes Gap/Scorecards/<stamp>.md.

    It commits and pushes nothing, runs no curl and starts surl on 127.0.0.1 only.

.PARAMETER SurlPath
    A built surl to measure. Default: Application/Surl.Console is built into a folder under
    the temporary folder.

.PARAMETER SkipMeasurement
    Build and measure nothing; score the measurements already in ProtocolsPath.

.PARAMETER DryRun
    Measure, print the scorecard and leave every file of the repository as it was.

.PARAMETER Stamp
    The run's name, yyyy-MM-dd_HHmm. Default: now, UTC.

.PARAMETER Commit
    The commit the run is made at. Default: HEAD of this checkout.

.PARAMETER ScorecardsFolder
    Default: Gap/Scorecards.

.PARAMETER ProtocolsPath
    The scheme measurements. Default: Gap/Measurements/protocols.json.

.PARAMETER PassRatePath
    Default: the exporter's.

.PARAMETER BuildsPath
    Default: UpstreamCurlBuilds.json at the repository root.

.EXAMPLE
    pwsh -NoProfile -File Gap/RunGapAnalysis.ps1
#>
[CmdletBinding()]
param(
    [string]$SurlPath,
    [switch]$SkipMeasurement,
    [switch]$DryRun,
    [ValidatePattern('^\d{4}-\d{2}-\d{2}_\d{4}$')]
    [string]$Stamp,
    [string]$Commit,
    [string]$ScorecardsFolder,
    [string]$ProtocolsPath,
    [string]$PassRatePath,
    [string]$BuildsPath
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$invariant = [System.Globalization.CultureInfo]::InvariantCulture
if (-not $Stamp) { $Stamp = [DateTime]::UtcNow.ToString('yyyy-MM-dd_HHmm', $invariant) }
if (-not $ScorecardsFolder) { $ScorecardsFolder = Join-Path $PSScriptRoot 'Scorecards' }
if (-not $ProtocolsPath) { $ProtocolsPath = Join-Path $PSScriptRoot 'Measurements/protocols.json' }
if (-not $Commit) {
    $Commit = [string](git -C $repositoryRoot rev-parse HEAD)
    if ($LASTEXITCODE -ne 0) { throw 'git rev-parse HEAD failed; give -Commit.' }
}

function Resolve-FullPath([string]$Path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

function Write-Utf8File([string]$Path, [string]$Text) {
    [void][System.IO.Directory]::CreateDirectory((Split-Path -Parent $Path))
    [System.IO.File]::WriteAllText($Path, $Text.Replace("`r`n", "`n"), (New-Object System.Text.UTF8Encoding($false)))
}

function Build-Surl {
    $folder = Join-Path ([System.IO.Path]::GetTempPath()) 'surl-gap-analysis'
    dotnet build (Join-Path $repositoryRoot 'Application/Surl.Console') -o $folder --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'surl did not build.' }
    $name = if ([System.IO.Path]::DirectorySeparatorChar -eq '\') { 'surl.exe' } else { 'surl' }
    return Join-Path $folder $name
}

function Format-Score($Counts) {
    $scored = $Counts.match + $Counts.gap + $Counts.unmeasured
    if ($scored -eq 0) { return 'none' }
    # Rounded down, so that only a full score reads 100.0%.
    return ([Math]::Floor([decimal]1000 * $Counts.match / $scored) / 10).ToString('0.0', $invariant) + '%'
}

# The entries the history file holds, each as parsed.
function Read-HistoryEntry([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return }
    $parsed = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    @($parsed) | Where-Object { $null -ne $_ }
}

# One history entry per platform with a measured area.
function New-HistoryEntry($Data) {
    $platforms = New-Object System.Collections.Generic.List[string]
    foreach ($area in $Data.areas.PSObject.Properties) {
        foreach ($platform in $area.Value.platforms.PSObject.Properties) {
            if (-not $platforms.Contains($platform.Name)) { $platforms.Add($platform.Name) }
        }
    }
    foreach ($platform in $platforms) {
        $areas = [ordered]@{}
        foreach ($area in $Data.areas.PSObject.Properties) {
            $property = $area.Value.platforms.PSObject.Properties[$platform]
            if ($null -eq $property -or $null -eq $property.Value) { continue }
            $counts = $property.Value
            $areas[$area.Name] = [ordered]@{ match = $counts.match; gap = $counts.gap; unmeasured = $counts.unmeasured; excluded = $counts.excluded }
        }
        if ($areas.Count -gt 0) { [ordered]@{ stamp = $Stamp; platform = $platform; commit = $Commit; areas = $areas } }
    }
}

function New-Scorecard($Data) {
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("# Gap scorecard $Stamp")
    $lines.Add('')
    $lines.Add("Run at commit ``$Commit`` against upstream curl $($Data.release) (ADR-0243).")
    $lines.Add('')
    if ($null -eq $Data.lowest) { $lines.Add('Lowest score: nothing is measured.') }
    else { $lines.Add("Lowest score: $(Format-Score $Data.lowest) on $($Data.lowest.platform), over $(@($Data.lowest.areas) -join ' and ').") }
    $lines.Add('')
    $lines.Add('| Area | Platform | Match | Gap | Unmeasured | Excluded | Score | Commit measured | Date |')
    $lines.Add('| --- | --- | ---: | ---: | ---: | ---: | ---: | --- | --- |')
    foreach ($area in $Data.areas.PSObject.Properties) {
        foreach ($platform in $area.Value.platforms.PSObject.Properties) {
            $counts = $platform.Value
            if ($null -eq $counts) { $lines.Add("| $($area.Name) | $($platform.Name) | not measured | | | | | | |"); continue }
            # pwsh reads a yyyy-MM-dd string of JSON as a date.
            $date = if ($counts.date -is [DateTime]) { $counts.date.ToString('yyyy-MM-dd', $invariant) } else { [string]$counts.date }
            $lines.Add("| $($area.Name) | $($platform.Name) | $($counts.match) | $($counts.gap) | $($counts.unmeasured) | $($counts.excluded) | $(Format-Score $counts) | ``$($counts.commit)`` | $date |")
        }
    }
    $lines.Add('')
    $lines.Add('A score is match out of match, gap and unmeasured. A `protocols` match says `surl` listens for the')
    $lines.Add('scheme, not that it behaves.')
    return ($lines -join "`n") + "`n"
}

$folder = Resolve-FullPath $ScorecardsFolder
$historyPath = Join-Path $folder 'history.json'
$measurements = Resolve-FullPath $ProtocolsPath
$temporary = New-Object System.Collections.Generic.List[string]

function New-TemporaryFile([string]$Name) {
    $path = Join-Path ([System.IO.Path]::GetTempPath()) "gap-analysis-$([Guid]::NewGuid().ToString('N'))-$Name"
    $temporary.Add($path)
    return $path
}

try {
    if (-not $SkipMeasurement) {
        if ($DryRun) {
            $copy = New-TemporaryFile 'protocols.json'
            if (Test-Path -LiteralPath $measurements -PathType Leaf) { Copy-Item -LiteralPath $measurements -Destination $copy }
            $measurements = $copy
        }
        if (-not $SurlPath) { $SurlPath = Build-Surl }
        $measure = @{ SurlPath = $SurlPath; Commit = $Commit; OutputPath = $measurements }
        if ($BuildsPath) { $measure['BuildsPath'] = $BuildsPath }
        & (Join-Path $PSScriptRoot 'Tools/Measure-SchemeGap.ps1') @measure | Out-Host
    }

    $dataPath = New-TemporaryFile 'data.json'
    $export = @{ OutputPath = $dataPath; ProtocolsPath = $measurements; HistoryPath = $historyPath }
    if ($PassRatePath) { $export['PassRatePath'] = $PassRatePath }
    if ($BuildsPath) { $export['BuildsPath'] = $BuildsPath }
    [void](& (Join-Path $PSScriptRoot 'Tools/Export-GapDashboardData.ps1') @export)
    $data = [System.IO.File]::ReadAllText($dataPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json

    $scorecard = New-Scorecard $data
    $history = @(Read-HistoryEntry $historyPath)
    $known = @($history | ForEach-Object { "$($_.stamp)|$($_.platform)" })
    $added = @(New-HistoryEntry $data | Where-Object { $known -cnotcontains "$($_['stamp'])|$($_['platform'])" })

    if ($DryRun) {
        Write-Output $scorecard
        Write-Output "Dry run: nothing written; $($added.Length) history entries would be added."
        return
    }
    if ($added.Length -gt 0) {
        Write-Utf8File $historyPath ((ConvertTo-Json -InputObject @($history + $added) -Depth 6) + "`n")
    }
    $scorecardPath = Join-Path $folder "$Stamp.md"
    Write-Utf8File $scorecardPath $scorecard
    Write-Output "Wrote $scorecardPath; $($added.Length) history entries added."
}
finally {
    foreach ($path in $temporary) {
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
}
