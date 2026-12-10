<#
.SYNOPSIS
    Measures how fast tasks land on the integration branch and how many could run at once:
    integrations per hour, gaps between landings, claim-to-done times, lock hold times and
    the greedy capacity simulation of Documentation/Planning/Project-Split-Plan.md.

.DESCRIPTION
    Everything is read from git, so the figures can be measured again at any later commit.

    Landings and claims come from the commits on -Ref that add a task file directly under
    Tasks/Done (a landing) or Tasks/Doing (a claim). The commit's committer time is the
    time. Archive moves (Tasks/Done/<stamp>/) are not landings. A task's claim-to-done time
    runs from its last claim before the landing to the landing.

    Landings are reported for the whole window and, when -SplitAt is given, separately
    before and after that commit (for example, the commit that brought in short-lock
    integration). For each group: landings, hours from first to last, landings per hour
    over that span, the most landings in any 60 minutes, the gaps between consecutive
    landings that are at most -BusyGapMinutes long (median, p25, p10) and 60 divided by
    the median busy gap (the rate the lock and the lanes sustained while busy), and the
    claim-to-done median, p25 and p75 of the tasks that landed in the group.

    Lock hold times are read from task Log lines of the form
    "lock acquired 19:28:58Z, released 19:29:40Z" (as ADR-0202 lanes write them) in the
    board at -BoardRef, plus any samples given with -LockSeconds. Median and p90 use the
    nearest rank.

    The capacity simulation takes the tasks whose number is at least -SimulateFrom (and at
    most -SimulateTo when given) from the board at -BoardRef, in ID order, and packs them
    into waves the way task-board.ps1's capacity picks tasks: each wave walks the tasks not
    yet placed in ID order and takes every one whose touches overlap no task already in the
    wave, until the wave holds -WaveCap tasks; the next wave starts from what is left. The
    figure is the mean number of tasks per wave. Touches overlap as in task-board.ps1's Test-Overlap: a
    path overlaps itself and any path inside it, and "*" overlaps everything. A task with no
    touches overlaps nothing, as in the plan's section 1.2 simulation (BL-1900 on at
    d55c218d9 gives 93 waves and 6.94); -EmptyTouchesOverlapEverything applies
    task-board.ps1's own rule instead, which reads no touches as "*". The paths that kept a task out of a wave most often are listed.

    Plain PowerShell (Windows PowerShell 5.1 and pwsh); no Python.

.PARAMETER Ref
    The integration branch to read landings and claims from. Default origin/factory/phase-1.

.PARAMETER Since
    The start of the landing window (local time or ISO 8601). Default: 8 days ago.

.PARAMETER SplitAt
    Optional commit: landings after its committer time are reported as "after".

.PARAMETER BusyGapMinutes
    Gaps between landings longer than this are idle time, not busy gaps. Default 30.

.PARAMETER BoardRef
    The commit whose Tasks folder is read for the simulation and the lock Log lines.
    Default: -Ref.

.PARAMETER SimulateFrom
    The lowest task number in the simulation. Default 1900 (the plan's sample).

.PARAMETER SimulateTo
    The highest task number in the simulation; 0 means no upper bound. Default 0.

.PARAMETER WaveCap
    The most tasks in one wave (the subagent cap). Default 9.

.PARAMETER EmptyTouchesOverlapEverything
    Read a task with no touches as "*", as task-board.ps1 does, instead of as overlapping
    nothing.

.PARAMETER LockSeconds
    Extra lock hold samples, as "BL-2543=22" (task and seconds), for integrations whose
    times were reported but not written in a task Log.

.EXAMPLE
    powershell -NoProfile -File Measure-IntegrationThroughput.ps1 -Since 2026-12-02 -SplitAt ebbce3911

.EXAMPLE
    powershell -NoProfile -File Measure-IntegrationThroughput.ps1 -BoardRef d55c218d9 -SimulateTo 2542
#>
[CmdletBinding()]
param(
    [string] $Ref = 'origin/factory/phase-1',
    [string] $Since = '',
    [string] $SplitAt = '',
    [double] $BusyGapMinutes = 30,
    [string] $BoardRef = '',
    [int] $SimulateFrom = 1900,
    [int] $SimulateTo = 0,
    [int] $WaveCap = 9,
    [switch] $EmptyTouchesOverlapEverything,
    [string[]] $LockSeconds = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not $BoardRef) { $BoardRef = $Ref }
if ($Since) { $windowStart = [DateTimeOffset]::Parse($Since) } else { $windowStart = [DateTimeOffset]::Now.AddDays(-8) }

function Get-Percentile([double[]] $Values, [double] $Fraction) {
    if ($Values.Count -eq 0) { return [double]::NaN }
    $sorted = @($Values | Sort-Object)
    $rank = [Math]::Ceiling($Fraction * $sorted.Count)
    if ($rank -lt 1) { $rank = 1 }
    return [double]$sorted[$rank - 1]
}

function Get-Median([double[]] $Values) {
    if ($Values.Count -eq 0) { return [double]::NaN }
    $sorted = @($Values | Sort-Object)
    $middle = [int][Math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) { return [double]$sorted[$middle] }
    return ([double]$sorted[$middle - 1] + [double]$sorted[$middle]) / 2
}

function Format-Number([double] $Value) {
    if ([double]::IsNaN($Value)) { return 'n/a' }
    return $Value.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture)
}

# Task file moves on -Ref: one record per commit that adds a file directly under Tasks/Doing or Tasks/Done.
function Get-TaskMoves {
    $logSince = $windowStart.AddDays(-3).ToString('o')
    $lines = @(git log $Ref "--since=$logSince" --format='@%H %cI' --name-status --no-renames -- Tasks/Doing Tasks/Done)
    if ($LASTEXITCODE -ne 0) { throw "git log $Ref failed" }
    $moves = New-Object System.Collections.Generic.List[object]
    $when = $null
    foreach ($line in $lines) {
        if ($line -match '^@([0-9a-f]+) (\S+)$') { $when = [DateTimeOffset]::Parse($Matches[2]); continue }
        if ($line -match '^A\tTasks/(Doing|Done)/(BL-\d+)-[^/]*\.md$') {
            $moves.Add([pscustomobject]@{ Kind = $Matches[1]; Id = $Matches[2]; Time = $when })
        }
    }
    return , @($moves | Sort-Object Time)
}

function Get-ClaimToDoneMinutes($Landing, [object[]] $Moves) {
    $claims = @($Moves | Where-Object { $_.Kind -eq 'Doing' -and $_.Id -eq $Landing.Id -and $_.Time -le $Landing.Time })
    if ($claims.Count -eq 0) { return $null }
    return ($Landing.Time - $claims[-1].Time).TotalMinutes
}

function Write-LandingGroup([string] $Name, [object[]] $Landings, [object[]] $Moves) {
    Write-Output ''
    Write-Output "## Landings: $Name"
    if ($Landings.Count -eq 0) { Write-Output 'none'; return }
    $first = $Landings[0].Time; $last = $Landings[-1].Time
    $spanHours = ($last - $first).TotalHours
    Write-Output ("landings {0}, from {1} to {2} ({3} h)" -f $Landings.Count, $first.ToString('yyyy-MM-dd HH:mm'), $last.ToString('yyyy-MM-dd HH:mm'), (Format-Number $spanHours))
    if ($spanHours -gt 0) { Write-Output ("landings per hour over the span: {0}" -f (Format-Number (($Landings.Count - 1) / $spanHours))) }

    $peak = 0
    foreach ($landing in $Landings) {
        $inHour = @($Landings | Where-Object { $_.Time -ge $landing.Time -and ($_.Time - $landing.Time).TotalMinutes -lt 60 }).Count
        if ($inHour -gt $peak) { $peak = $inHour }
    }
    Write-Output "most landings in any 60 minutes: $peak"

    $busyGaps = @()
    for ($i = 1; $i -lt $Landings.Count; $i++) {
        $gap = ($Landings[$i].Time - $Landings[$i - 1].Time).TotalMinutes
        if ($gap -le $BusyGapMinutes) { $busyGaps += $gap }
    }
    $medianGap = Get-Median $busyGaps
    Write-Output ("busy gaps (<= {0} min): {1}; median {2} min, p25 {3}, p10 {4}; 60 / median = {5} per hour" -f $BusyGapMinutes, $busyGaps.Count, (Format-Number $medianGap), (Format-Number (Get-Percentile $busyGaps 0.25)), (Format-Number (Get-Percentile $busyGaps 0.10)), (Format-Number (60 / $medianGap)))

    $cycle = @($Landings | ForEach-Object { Get-ClaimToDoneMinutes $_ $Moves } | Where-Object { $null -ne $_ })
    Write-Output ("claim to done: {0} tasks; median {1} min, p25 {2}, p75 {3}" -f $cycle.Count, (Format-Number (Get-Median $cycle)), (Format-Number (Get-Percentile $cycle 0.25)), (Format-Number (Get-Percentile $cycle 0.75)))
    if ($Landings.Count -gt 30) { return }
    Write-Output ('per task: ' + (($Landings | ForEach-Object {
        $minutes = Get-ClaimToDoneMinutes $_ $Moves
        if ($null -eq $minutes) { "$($_.Id) $($_.Time.ToString('HH:mm'))" } else { "$($_.Id) $($_.Time.ToString('HH:mm')) ($(Format-Number $minutes) min)" }
    }) -join ', '))
}

# Front matter of every task file at -BoardRef, read with one git grep.
function Get-BoardTasks {
    $lines = @(git grep -n -E '^(id|touches):' $BoardRef -- 'Tasks/*.md')
    if ($LASTEXITCODE -gt 1) { throw "git grep at $BoardRef failed" }
    $byPath = [ordered]@{}
    foreach ($line in $lines) {
        if ($line -notmatch '^[^:]*:(Tasks/[^:]+\.md):(\d+):(id|touches):\s*(.*)$') { continue }
        $path = $Matches[1]; $lineNumber = [int]$Matches[2]; $field = $Matches[3]; $value = $Matches[4].Trim()
        if ($lineNumber -gt 20 -or ($path -notmatch '/BL-\d+[^/]*\.md$')) { continue }
        if (-not $byPath.Contains($path)) { $byPath[$path] = @{ id = ''; touches = $null } }
        $entry = $byPath[$path]
        if ($field -eq 'id' -and -not $entry.id) { $entry.id = $value }
        if ($field -eq 'touches' -and $null -eq $entry.touches) { $entry.touches = $value }
    }
    $tasks = foreach ($path in $byPath.Keys) {
        $entry = $byPath[$path]
        $taskId = $entry.id
        if ($taskId -notmatch '^BL-\d+$') { $taskId = [regex]::Match(($path -split '/')[-1], '^BL-\d+').Value }
        $touched = @()
        if ($entry.touches) {
            $touched = @(($entry.touches.Trim('[', ']', ' ') -split ',') |
                ForEach-Object { $_.Trim().Trim('"', "'").Replace([string][char]92, '/').TrimEnd('/') } | Where-Object { $_ })
        }
        if ($touched.Count -eq 0) { if ($EmptyTouchesOverlapEverything) { $touched = @('*') } else { $touched = @() } }
        [pscustomobject]@{ Id = $taskId; Number = [int]($taskId -replace '\D', ''); Touches = $touched; Path = $path }
    }
    return , @($tasks | Sort-Object Number, Path)
}

# The path of $A that overlaps $B, or $null; the same rule as task-board.ps1's Test-Overlap.
function Get-OverlapPath([string[]] $A, [string[]] $B) {
    if ($A -contains '*') { return '*' }
    if ($B -contains '*') { return '*' }
    foreach ($x in $A) {
        foreach ($y in $B) {
            if ($x -ieq $y) { return $x }
            if ($x.StartsWith("$y/", [StringComparison]::OrdinalIgnoreCase)) { return $y }
            if ($y.StartsWith("$x/", [StringComparison]::OrdinalIgnoreCase)) { return $x }
        }
    }
    return $null
}

function Write-CapacitySimulation {
    $all = Get-BoardTasks
    $sample = @($all | Where-Object { $_.Number -ge $SimulateFrom -and ($SimulateTo -le 0 -or $_.Number -le $SimulateTo) })
    Write-Output ''
    Write-Output "## Capacity simulation (board at $BoardRef, BL-$SimulateFrom to $(if ($SimulateTo -gt 0) { "BL-$SimulateTo" } else { 'the newest' }), cap $WaveCap)"
    if ($sample.Count -eq 0) { Write-Output 'no tasks'; return }
    $waves = 0; $blame = @{}
    $remaining = New-Object System.Collections.Generic.List[object]
    foreach ($task in $sample) { $remaining.Add($task) }
    while ($remaining.Count -gt 0) {
        $wave = New-Object System.Collections.Generic.List[object]
        $left = New-Object System.Collections.Generic.List[object]
        foreach ($task in $remaining) {
            if ($wave.Count -ge $WaveCap) { $left.Add($task); continue }
            $collision = $null
            foreach ($member in $wave) {
                $collision = Get-OverlapPath $task.Touches $member.Touches
                if ($collision) { break }
            }
            if ($collision) {
                $blame[$collision] = 1 + [int]$blame[$collision]
                $left.Add($task)
            } else {
                $wave.Add($task)
            }
        }
        $waves++
        $remaining = $left
    }
    Write-Output ("tasks {0}, waves {1}, tasks per wave {2}" -f $sample.Count, $waves, ($sample.Count / $waves).ToString('0.00', [Globalization.CultureInfo]::InvariantCulture))
    Write-Output 'paths that kept a task out of a wave most often (one count per task per wave):'
    $blame.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 8 | ForEach-Object { Write-Output ("  {0,4}  {1}" -f $_.Value, $_.Key) }
}

function Write-LockHoldTimes {
    $samples = [ordered]@{}
    $logLines = @(git grep -n -E 'lock acquired [0-9:]+Z, released [0-9:]+Z' $BoardRef -- 'Tasks/*.md')
    foreach ($line in $logLines) {
        if ($line -notmatch '/(BL-\d+)[^/:]*\.md:\d+:.*lock acquired (\d\d:\d\d:\d\d)Z, released (\d\d:\d\d:\d\d)Z') { continue }
        $held = ([TimeSpan]::Parse($Matches[3]) - [TimeSpan]::Parse($Matches[2])).TotalSeconds
        if ($held -lt 0) { $held += 86400 }
        $samples[$Matches[1]] = $held
    }
    foreach ($item in @($LockSeconds | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
        if ($item -notmatch '^(BL-\d+)=(\d+(\.\d+)?)$') { throw "-LockSeconds item '$item' is not BL-<n>=<seconds>" }
        $samples[$Matches[1]] = [double]::Parse($Matches[2], [Globalization.CultureInfo]::InvariantCulture)
    }
    Write-Output ''
    Write-Output '## Lock hold times'
    if ($samples.Count -eq 0) { Write-Output 'no samples'; return }
    $values = @($samples.Values | ForEach-Object { [double]$_ })
    Write-Output ("samples {0}; median {1} s, p90 {2} s, max {3} s" -f $values.Count, (Format-Number (Get-Median $values)), (Format-Number (Get-Percentile $values 0.90)), (Format-Number (($values | Measure-Object -Maximum).Maximum)))
    Write-Output ('per task: ' + (($samples.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value) s" }) -join ', '))
}

Write-Output "# Integration throughput on $Ref since $($windowStart.ToString('yyyy-MM-dd HH:mm zzz'))"
$moves = Get-TaskMoves
$landings = @($moves | Where-Object { $_.Kind -eq 'Done' -and $_.Time -ge $windowStart })
Write-LandingGroup 'whole window' $landings $moves
if ($SplitAt) {
    $splitTime = [DateTimeOffset]::Parse((git show -s --format=%cI $SplitAt))
    Write-LandingGroup "before $SplitAt ($($splitTime.ToString('yyyy-MM-dd HH:mm')))" @($landings | Where-Object { $_.Time -le $splitTime }) $moves
    Write-LandingGroup "after $SplitAt" @($landings | Where-Object { $_.Time -gt $splitTime }) $moves
}
Write-LockHoldTimes
Write-CapacitySimulation
