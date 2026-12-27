<#
.SYNOPSIS
    Operates the Surl task board: the Tasks shared project, where each task is one
    Markdown file and the folder it sits in is its status.

.DESCRIPTION
    Every agent numbers, moves and archives tasks through this script so those
    steps are identical no matter who performs them. Transitions are validated,
    the Log line and completion date are written, and task IDs are never counted
    by hand.

    Commands:
      status   The whole board, with each Backlog task marked ready, waiting on
               its dependencies, or needing Stewart.
      next     The task /task-run should take next, or "No task is ready.". A ready
               task whose touches overlap a task in Doing is not offered, so lanes
               of the dark factory never work on the same files at once.
      capacity How many tasks the board could have running at once right now: the
               tasks in Doing, plus the ready tasks that could start beside them,
               picked in 'next' order so no two overlap in touches. One line,
               parseable with '^Capacity (\d+):'. The dark factory's -Lanes Auto
               caps its lane count with it.
               Tasks/Freeze.md: 'next' and 'capacity' also skip a ready task whose touches overlap a
               frozen path, unless the task is named there as allowed. No frozen path, no effect.
      next-id  The next free task ID.
      next-adr The next ADR number (ADR-NNNN) not used by a file in Documentation\Planning\Decisions
               or by any live task's touches, so a task can name its ADR file exactly.
      new      Create a task in Backlog from TASK-TEMPLATE.md. Warns (and still creates it) when\n               touches names a whole hot project or the Decisions or Conformance folder.
      move     Move a task to another state, appending a Log line.
      close-split  Move a Deferred parent straight to Done once every part that
               finished its work (read from its last "Split into" Log line, or
               given with -Parts) is Done; refuses otherwise.
      archive  Move finished tasks into Done\<yyyy-MM-dd_HHmm>\. With -WhenDoneIsLong,
               move all of them, but only once Done holds more than 20.
      dedupe   Renumber tasks that share an ID with another. A task that is live at
               -Since (a git ref; the shared branch before this lane's work), even if
               it has since changed state folder, keeps its ID; the others get the
               next free IDs (when none is at -Since, the first keeps the ID). The old
               ID is rewritten throughout each renumbered task's own file and in the
               Markdown files changed since -Since, except in archived tasks, in the
               other files that shared the ID, and on "Renumbered from" Log lines.
               When an archived task holds the ID, it keeps it and is never edited:
               every live task with that ID is renumbered; in its own file only the
               id field and the heading change, and a "Renumbered from" Log line names
               the old ID. If such a task is at -Since, no other file's mentions are
               rewritten, only open tasks' depends-on entries. A task ID range (e.g.
               "BL-001 to BL-004") with a rewritten end is not corrected: a WARNING
               line names its file and line, to be checked by hand. Dark factory lanes
               run it after rebasing, before they push.

    Keep this file ASCII only: Windows PowerShell 5.1 reads a script without a
    byte-order mark in the system code page, so a non-ASCII literal would be
    corrupted when it runs.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .claude/skills/task-board/task-board.ps1 status

.EXAMPLE
    ... task-board.ps1 new -Title "Parse --max-time" -Pipeline feature -DependsOn BL-012,BL-013 -Touches Application/Surl.Cli.UnitLibrary,Application/Surl.Cli.UnitTests

.EXAMPLE
    ... task-board.ps1 move -Id BL-014 -To Blocked -Reason "Needs Stewart to approve an ADR on X."

.EXAMPLE
    ... task-board.ps1 archive -OlderThanDays 0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('status', 'next', 'capacity', 'next-id', 'next-adr', 'new', 'move', 'close-split', 'archive', 'dedupe')]
    [string] $Command,

    [string] $Id,

    [ValidateSet('Backlog', 'Doing', 'Blocked', 'Deferred', 'Done')]
    [string] $To,

    [string] $Reason,

    [string] $Title,

    [ValidateSet('High', 'Normal', 'Low')]
    [string] $Priority = 'Normal',

    [ValidateSet('Claude', 'Stewart')]
    [string] $Assignee = 'Claude',

    [ValidateSet('feature', 'protocol', 'docs', 'direct')]
    [string] $Pipeline = 'feature',

    [string[]] $DependsOn = @(),

    # Projects, folders or files the task will change; '*' or nothing means it may
    # change anything, so it never runs beside another task.
    [string[]] $Touches = @(),

    # Task IDs 'next' must not offer, e.g. ones a lane already tried this shift.
    [string[]] $Skip = @(),

    # For 'close-split': the tasks that finished a Deferred parent, when its Log has no
    # "Split into" line to read them from.
    [string[]] $Parts = @(),

    # For 'dedupe': the git ref whose task files keep their IDs.
    [string] $Since = '',

    [string] $Requirement = 'none',

    [ValidateRange(0, 3650)]
    [int] $OlderThanDays = 7,

    # For 'archive': archive all of Done, whatever its age, but only once Done holds
    # more than $DoneListLimit tasks; otherwise do nothing.
    [switch] $WhenDoneIsLong
)

$ErrorActionPreference = 'Stop'

$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
if ($env:CLAUDE_PROJECT_DIR) { $RepoRoot = $env:CLAUDE_PROJECT_DIR }
else { $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path }
$Board = [IO.Path]::GetFullPath((Join-Path $RepoRoot 'Tasks'))
$DoneFolder = Join-Path $Board 'Done'
# The most finished tasks Done may hold before 'archive -WhenDoneIsLong' clears it:
# few enough that Stewart can read Done in 'status' at a glance.
$DoneListLimit = 20
$Template = Join-Path $PSScriptRoot 'TASK-TEMPLATE.md'
$States = @('Backlog', 'Doing', 'Blocked', 'Deferred', 'Done')
$Today = (Get-Date).ToString('yyyy-MM-dd')
$PriorityRank = @{ 'High' = 0; 'Normal' = 1; 'Low' = 2 }
$RenumberedLogLine = '^- \d{4}-\d{2}-\d{2}: Renumbered from BL-'
# Two task IDs written as a range, 'first' and 'last', each bare, in backticks, bold or a
# Markdown link. They are joined by "to", "through", "thru", dots or an ellipsis (U+2026),
# which may wrap onto the next line, or by a hyphen or any other dash (\p{Pd}) that starts on
# the first end's line (so two list items are not read as a range). The last end is looked
# ahead at, so it can also start the next range.
$TaskIdRange = '\b(?<first>BL-\d+)\b(?=(?:[`*]|\]\([^)\s]*\))*' +
    '(?:[\s>]+(?:to|through|thru)[\s>]+|\s*(?:\.{2,3}|' + [char]0x2026 + ')\s*|[ \t]*\p{Pd}\s*)' +
    '[`*\[]*(?<last>BL-\d+)\b)'
$AllowedMoves = @{
    'Backlog'  = @('Doing', 'Blocked', 'Deferred')
    'Doing'    = @('Done', 'Blocked', 'Deferred', 'Backlog')
    'Blocked'  = @('Backlog', 'Doing', 'Deferred')
    'Deferred' = @('Backlog')
    'Done'     = @()
}

if (-not (Test-Path -LiteralPath $Board)) { throw "Task board not found at $Board." }

function Read-Text([string] $Path) { return [IO.File]::ReadAllText($Path, $Utf8NoBom) }

function Write-Text([string] $Path, [string] $Text) { [IO.File]::WriteAllText($Path, $Text, $Utf8NoBom) }

function ConvertTo-Task([IO.FileInfo] $File) {
    $text = Read-Text $File.FullName
    $fields = @{}
    $header = [regex]::Match($text, '(?s)\A\s*---\r?\n(.*?)\r?\n---')
    if ($header.Success) {
        foreach ($line in ($header.Groups[1].Value -split '\r?\n')) {
            $pair = [regex]::Match($line, '^([A-Za-z][A-Za-z-]*):\s*(.*)$')
            if ($pair.Success) { $fields[$pair.Groups[1].Value] = $pair.Groups[2].Value.Trim() }
        }
    }

    $relative = $File.FullName.Substring($Board.Length).TrimStart('\', '/')
    $state = ($relative -split '[\\/]')[0]

    $taskId = [string]$fields['id']
    if (-not $taskId) { $taskId = [regex]::Match($File.Name, '^BL-\d+').Value }

    $dependencies = @()
    if ($fields['depends-on']) {
        $dependencies = @([regex]::Matches($fields['depends-on'], 'BL-\d+') | ForEach-Object { $_.Value })
    }

    $touched = @()
    if ($fields['touches']) {
        $touched = @(($fields['touches'].Trim('[', ']', ' ') -split ',') |
            ForEach-Object { ConvertTo-TouchPath $_ } | Where-Object { $_ })
    }
    if ($touched.Count -eq 0) { $touched = @('*') }

    $taskPriority = [string]$fields['priority']
    if (-not $PriorityRank.ContainsKey($taskPriority)) { $taskPriority = 'Normal' }

    return [pscustomobject]@{
        Id        = $taskId
        Number    = [int]($taskId -replace '\D', '')
        Title     = [string]$fields['title']
        Priority  = $taskPriority
        Assignee  = [string]$fields['assignee']
        Pipeline  = [string]$fields['pipeline']
        DependsOn = $dependencies
        Touches   = $touched
        Completed = [string]$fields['completed']
        State     = $state
        Archived  = ($state -eq 'Done') -and ($File.DirectoryName -ne $DoneFolder)
        Path      = $File.FullName
        Relative  = 'Tasks' + [IO.Path]::DirectorySeparatorChar + $relative
    }
}

function ConvertTo-TouchPath([string] $Item) {
    return $Item.Trim().Trim('"', "'").Replace([string][char]92, '/').TrimEnd('/')
}

# Two tasks overlap when either may touch anything, or one names a path equal to or
# inside a path the other names. Foundation/Surl.Core.UnitLibrary overlaps
# Foundation/Surl.Core.UnitLibrary/Transfer.cs; it does not overlap Foundation/Surl.Core.UnitTests.
function Test-Overlap([string[]] $A, [string[]] $B) {
    if ($A -contains '*' -or $B -contains '*') { return $true }
    foreach ($x in $A) {
        foreach ($y in $B) {
            if ($x -ieq $y) { return $true }
            if ($x.StartsWith("$y/", [StringComparison]::OrdinalIgnoreCase)) { return $true }
            if ($y.StartsWith("$x/", [StringComparison]::OrdinalIgnoreCase)) { return $true }
        }
    }
    return $false
}

function Get-Tasks {
    $files = @(Get-ChildItem -Path $Board -Recurse -File -Filter 'BL-*.md')
    $tasks = @($files | ForEach-Object { ConvertTo-Task $_ } | Where-Object { $States -contains $_.State })
    foreach ($duplicate in @($tasks | Group-Object Id | Where-Object { $_.Count -gt 1 })) {
        $where = ($duplicate.Group | ForEach-Object { $_.Relative }) -join ', '
        Write-Warning "Duplicate task ID $($duplicate.Name): $where"
    }
    return , $tasks
}

function Find-Task([object[]] $Tasks, [string] $TaskId) {
    if (-not $TaskId) { throw 'Name the task with -Id, for example -Id BL-007.' }
    $wanted = $TaskId.Trim().ToUpperInvariant()
    $live = @($Tasks | Where-Object { $_.Id -eq $wanted -and -not $_.Archived })
    if ($live.Count -gt 1) {
        # Acting on the first match would move the wrong task. Parallel lanes can file the
        # same ID; 'dedupe' renumbers the later ones.
        $where = ($live | ForEach-Object { $_.Relative }) -join ', '
        throw "$wanted names $($live.Count) tasks ($where). Renumber the duplicates with the 'dedupe' command first."
    }
    if ($live.Count -gt 0) { return $live[0] }
    if (@($Tasks | Where-Object { $_.Id -eq $wanted }).Count -gt 0) {
        throw "$wanted is archived. Archived tasks are never changed; file a new task instead."
    }
    throw "There is no task $wanted on the board."
}

function Get-DoneIds([object[]] $Tasks) {
    return @($Tasks | Where-Object { $_.State -eq 'Done' } | ForEach-Object { $_.Id })
}

function Get-MissingDependencies($Task, [object[]] $DoneIds) {
    return @($Task.DependsOn | Where-Object { $DoneIds -notcontains $_ })
}

# How many unfinished tasks wait on this one, directly or through others. Ready tasks
# with more waiting on them go first, so the work that unlocks the most parallel work
# lands first.
function Get-WaitingCounts([object[]] $Tasks) {
    $open = @($Tasks | Where-Object { $_.State -ne 'Done' })
    $dependents = @{}
    foreach ($task in $open) {
        foreach ($dependency in $task.DependsOn) {
            if (-not $dependents.ContainsKey($dependency)) { $dependents[$dependency] = @() }
            $dependents[$dependency] += $task.Id
        }
    }
    $counts = @{}
    foreach ($task in $open) {
        $seen = @{}
        $queue = New-Object System.Collections.Queue
        $queue.Enqueue($task.Id)
        while ($queue.Count -gt 0) {
            $current = $queue.Dequeue()
            foreach ($waiter in @($dependents[$current])) {
                if ($waiter -and -not $seen.ContainsKey($waiter)) { $seen[$waiter] = $true; $queue.Enqueue($waiter) }
            }
        }
        $counts[$task.Id] = $seen.Count
    }
    return $counts
}

function Get-ReadyTasks([object[]] $Tasks) {
    $doneIds = Get-DoneIds $Tasks
    $waiting = Get-WaitingCounts $Tasks
    $ready = @($Tasks | Where-Object {
            $_.State -eq 'Backlog' -and
            $_.Assignee -eq 'Claude' -and
            @(Get-MissingDependencies $_ $doneIds).Count -eq 0
        })
    return , @($ready | Sort-Object -Property @{ Expression = { $PriorityRank[$_.Priority] } },
        @{ Expression = { $waiting[$_.Id] }; Descending = $true }, Number)
}

# The Doing task a ready task would collide with, or $null if it can start now.
function Get-Collision($Task, [object[]] $Tasks) {
    foreach ($busy in @($Tasks | Where-Object { $_.State -eq 'Doing' })) {
        if (Test-Overlap $Task.Touches $busy.Touches) { return $busy }
    }
    return $null
}

# Tasks/Freeze.md names paths no new task may touch, and the task IDs allowed through. Two
# sections, each a Markdown list: "## Frozen paths" (one path per item) and "## Allowed
# tasks" (one task ID per item). Absent, empty, or without items, nothing is frozen.
function Get-Freeze {
    $path = Join-Path $Board 'Freeze.md'
    $freeze = [pscustomobject]@{ Paths = @(); Allowed = @() }
    if (-not (Test-Path -LiteralPath $path)) { return $freeze }
    $section = ''
    foreach ($line in ((Read-Text $path) -split '\r?\n')) {
        $heading = [regex]::Match($line, '^##\s+(.*?)\s*$')
        if ($heading.Success) { $section = $heading.Groups[1].Value.ToLowerInvariant(); continue }
        $item = [regex]::Match($line, '^\s*[-*]\s+`?([^`\s]+)`?')
        if (-not $item.Success) { continue }
        if ($section -eq 'frozen paths') {
            $frozenPath = ConvertTo-TouchPath $item.Groups[1].Value
            if ($frozenPath) { $freeze.Paths += $frozenPath }
        }
        elseif ($section -eq 'allowed tasks') { $freeze.Allowed += $item.Groups[1].Value.ToUpperInvariant() }
    }
    return $freeze
}

# The frozen path a task overlaps, or $null when it may start (nothing frozen, or the task is allowed).
function Get-FrozenPath($Task, $Freeze) {
    if ($Freeze.Paths.Count -eq 0 -or $Freeze.Allowed -contains $Task.Id) { return $null }
    foreach ($frozen in $Freeze.Paths) {
        if (Test-Overlap $Task.Touches @($frozen)) { return $frozen }
    }
    return $null
}

# Warnings for touches that name a whole hot project, or a folder that should name files.
function Get-HotTouchWarnings([string[]] $TouchList) {
    $warnings = @()
    foreach ($item in $TouchList) {
        $leaf = ($item -split '/')[-1]
        if ($leaf -match '^Surl\.(Composition|Cli)\.' -or $leaf -ieq 'Surl.Conformance.UnitTests') {
            $warnings += "touches names the whole hot project '$item'; name the files the task changes (and their <Class>Tests.cs) so other tasks can run beside it."
        }
        elseif ($item -ieq 'Documentation/Planning/Decisions') {
            $warnings += "touches names the Decisions folder; run 'next-adr' and name Documentation/Planning/Decisions/ADR-NNNN-<slug>.md."
        }
        elseif ($item -ieq 'Conformance') {
            $warnings += "touches names the Conformance folder; name the files the task changes."
        }
    }
    return $warnings
}

# The next ADR number: one above the highest used by a file in the Decisions folder or named
# in a live task's touches.
function Get-NextAdr([object[]] $Tasks) {
    $highest = 0
    $decisions = Join-Path $RepoRoot 'Documentation\Planning\Decisions'
    if (Test-Path -LiteralPath $decisions) {
        foreach ($file in @(Get-ChildItem -LiteralPath $decisions -File -Filter 'ADR-*.md')) {
            $m = [regex]::Match($file.Name, '^ADR-(\d+)')
            if ($m.Success -and [int]$m.Groups[1].Value -gt $highest) { $highest = [int]$m.Groups[1].Value }
        }
    }
    foreach ($task in @($Tasks | Where-Object { $_.State -ne 'Done' })) {
        foreach ($item in $task.Touches) {
            $m = [regex]::Match($item, '(?i)\bADR-(\d+)')
            if ($m.Success -and [int]$m.Groups[1].Value -gt $highest) { $highest = [int]$m.Groups[1].Value }
        }
    }
    return 'ADR-{0:D4}' -f ($highest + 1)
}
function Get-NextId([object[]] $Tasks) {
    $highest = -1
    foreach ($task in $Tasks) { if ($task.Number -gt $highest) { $highest = $task.Number } }
    return 'BL-{0:D3}' -f ($highest + 1)
}

function Set-FrontMatterField([string] $Text, [string] $Name, [string] $Value) {
    $pattern = [regex]::new("(?m)^$([regex]::Escape($Name)):[^\r\n]*")
    if ($pattern.IsMatch($Text)) { return $pattern.Replace($Text, "${Name}: $Value", 1) }
    $closing = [regex]::new('(?s)\A(\s*---\r?\n.*?)(\r?\n---)')
    return $closing.Replace($Text, "`$1`n${Name}: $Value`$2", 1)
}

function Add-LogLine([string] $Text, [string] $Line) {
    if ($Text.Contains("`r`n")) { $newline = "`r`n" } else { $newline = "`n" }
    $body = $Text.TrimEnd()
    if (-not [regex]::IsMatch($body, '(?m)^## Log\s*$')) { $body += "$newline$newline## Log$newline" }
    return "$body$newline$Line$newline"
}

# Replaces every mention of one task ID with another, except on a "Renumbered from" Log
# line, which records what the task was called and so keeps its IDs.
function Rename-TaskIdMentions([string] $Text, [string] $Old, [string] $New) {
    $lines = $Text -split '(?<=\n)' | ForEach-Object {
        if ($_ -match $RenumberedLogLine) { $_ }
        else { [regex]::Replace($_, "\b$Old\b", $New) }
    }
    return $lines -join ''
}

# One warning for each task ID range that Rename-TaskIdMentions changes an end of, given the
# text before the rename: a renumbered end can leave the range backwards or taking in other
# tasks, and only a reader can tell which tasks it meant. Each warning is one line holding
# "<old> -> <new>", because the dark factory passes on only the 'dedupe' lines with "->".
function Get-RenamedRangeWarnings([string] $Before, [string] $Old, [string] $New, [string] $Path) {
    $relative = $Path.Substring($RepoRoot.Length).TrimStart('\', '/').Replace([string][char]92, '/')
    $searched = [regex]::Replace($Before, "(?m)$RenumberedLogLine[^\r\n]*", '')
    foreach ($range in [regex]::Matches($searched, $TaskIdRange)) {
        $first = $range.Groups['first']
        $last = $range.Groups['last']
        if ($first.Value -eq $Old) { $renamedEnd = $first }
        elseif ($last.Value -eq $Old) { $renamedEnd = $last }
        else { continue }
        $line = $searched.Substring(0, $renamedEnd.Index).Split("`n").Count
        $written = $searched.Substring($first.Index, $last.Index + $last.Length - $first.Index) -replace '\s+', ' '
        $now = [regex]::Replace($written, "\b$Old\b", $New)
        "WARNING: $Old -> $New changed an end of a task ID range at ${relative}:$line, which now reads '$now'. Check that it names the tasks it meant."
    }
}

# Whether a task file is live at a git ref, given the paths of the ref's live tasks: at
# this path, or at one under the same file name that is gone here because the task has
# since changed state folder.
function Test-LiveAtRef([string] $Path, [string[]] $RefPaths) {
    $relative = $Path.Substring($RepoRoot.Length).TrimStart('\', '/').Replace([string][char]92, '/')
    if ($RefPaths -contains $relative) { return $true }
    $leaf = Split-Path $Path -Leaf
    $movedHere = @($RefPaths | Where-Object {
            ($_ -split '/')[-1] -eq $leaf -and -not (Test-Path -LiteralPath (Join-Path $RepoRoot $_))
        })
    return $movedHere.Count -gt 0
}

switch ($Command) {

    'status' {
        $tasks = Get-Tasks
        $doneIds = Get-DoneIds $tasks
        $readyIds = @((Get-ReadyTasks $tasks) | ForEach-Object { $_.Id })
        $freeze = Get-Freeze

        foreach ($state in $States) {
            $inState = @($tasks | Where-Object { $_.State -eq $state -and -not $_.Archived } | Sort-Object Number)
            Write-Output ('{0} ({1})' -f $state, $inState.Count)
            foreach ($task in $inState) {
                $flag = ''
                if ($state -eq 'Backlog') {
                    $missing = @(Get-MissingDependencies $task $doneIds)
                    if ($task.Assignee -ne 'Claude') { $flag = "needs $($task.Assignee)" }
                    elseif ($missing.Count -gt 0) { $flag = 'waiting on ' + ($missing -join ', ') }
                    else {
                        $flag = 'ready, #' + ([array]::IndexOf($readyIds, $task.Id) + 1) + ' in queue'
                        $collision = Get-Collision $task $tasks
                        if ($collision) { $flag += ", overlaps $($collision.Id) in Doing" }
                        $frozenPath = Get-FrozenPath $task $freeze
                        if ($frozenPath) { $flag += ", frozen by $frozenPath" }
                    }
                }
                elseif ($state -eq 'Done' -and $task.Completed) { $flag = "completed $($task.Completed)" }

                $line = '  {0,-7} {1,-6} {2,-7} {3}' -f $task.Id, $task.Priority, $task.Assignee, $task.Title
                if ($flag) { $line += "  [$flag]" }
                Write-Output $line
            }
        }

        $archived = @($tasks | Where-Object { $_.Archived })
        $folders = @($archived | ForEach-Object { Split-Path (Split-Path $_.Path -Parent) -Leaf } | Sort-Object -Unique)
        Write-Output ('Done archive: {0} task(s) in {1} folder(s)' -f $archived.Count, $folders.Count)
        Write-Output ('Next free ID: {0}' -f (Get-NextId $tasks))
    }

    'next' {
        $tasks = Get-Tasks
        $skipIds = @($Skip | ForEach-Object { $_ -split '[,\s]+' } | Where-Object { $_ } | ForEach-Object { $_.ToUpperInvariant() })
        $freeze = Get-Freeze
        $ready = @((Get-ReadyTasks $tasks) | Where-Object { $skipIds -notcontains $_.Id -and -not (Get-FrozenPath $_ $freeze) })
        if ($ready.Count -eq 0) { Write-Output 'No task is ready.'; break }
        $free = @($ready | Where-Object { -not (Get-Collision $_ $tasks) })
        if ($free.Count -eq 0) {
            $first = $ready[0]
            Write-Output ('No task can start yet: every ready task overlaps one in Doing, e.g. {0} with {1}.' -f $first.Id, (Get-Collision $first $tasks).Id)
            break
        }
        $task = $free[0]
        Write-Output ('{0}  pipeline: {1}  {2}' -f $task.Id, $task.Pipeline, $task.Relative)
    }

    'capacity' {
        # Greedy in 'next' order: a ready task is picked when its touches overlap
        # neither a Doing task nor a task picked before it.
        $tasks = Get-Tasks
        $doing = @($tasks | Where-Object { $_.State -eq 'Doing' })
        $claimed = @($doing | ForEach-Object { , $_.Touches })
        $picked = @()
        $freeze = Get-Freeze
        foreach ($task in (Get-ReadyTasks $tasks)) {
            if (Get-FrozenPath $task $freeze) { continue }
            $overlaps = $false
            foreach ($touches in $claimed) {
                if (Test-Overlap $task.Touches $touches) { $overlaps = $true; break }
            }
            if ($overlaps) { continue }
            $picked += $task.Id
            $claimed += , $task.Touches
        }
        if ($picked.Count -eq 0) { $more = 'none more can start' }
        else { $more = '{0} more can start ({1})' -f $picked.Count, ($picked -join ', ') }
        Write-Output ('Capacity {0}: {1} in Doing, {2}.' -f ($doing.Count + $picked.Count), $doing.Count, $more)
    }
    'next-id' {
        Write-Output (Get-NextId (Get-Tasks))
    }

    'next-adr' {
        Write-Output (Get-NextAdr (Get-Tasks))
    }

    'new' {
        if (-not $Title) { throw 'Give the task a title with -Title.' }
        $tasks = Get-Tasks
        $newId = Get-NextId $tasks

        # powershell -File passes "BL-001,BL-002" as one string, so split it here.
        $dependencies = @($DependsOn | ForEach-Object { $_ -split '[,\s]+' } | Where-Object { $_ } |
            ForEach-Object { $_.ToUpperInvariant() })
        foreach ($dependency in $dependencies) {
            if ($dependency -notmatch '^BL-\d+$') { throw "'$dependency' is not a task ID." }
            if (@($tasks | Where-Object { $_.Id -eq $dependency }).Count -eq 0) {
                throw "Dependency $dependency is not on the board."
            }
        }

        $touchList = @($Touches | ForEach-Object { $_ -split ',' } | ForEach-Object { ConvertTo-TouchPath $_ } | Where-Object { $_ })

        foreach ($warning in (Get-HotTouchWarnings $touchList)) { Write-Warning $warning }

        $slug = ($Title.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
        if ($slug.Length -gt 60) { $slug = $slug.Substring(0, 60).TrimEnd('-') }
        $fileName = "$newId-$slug.md"
        $path = Join-Path (Join-Path $Board 'Backlog') $fileName
        if (Test-Path -LiteralPath $path) { throw "$path already exists." }

        $text = (Read-Text $Template).
            Replace('{{ID}}', $newId).
            Replace('{{TITLE}}', $Title.Trim()).
            Replace('{{PRIORITY}}', $Priority).
            Replace('{{ASSIGNEE}}', $Assignee).
            Replace('{{PIPELINE}}', $Pipeline).
            Replace('{{DEPENDS}}', ($dependencies -join ', ')).
            Replace('{{TOUCHES}}', ($touchList -join ', ')).
            Replace('{{REQUIREMENT}}', $Requirement).
            Replace('{{DATE}}', $Today)
        Write-Text $path $text
        Write-Output "$newId  $(Join-Path (Join-Path 'Tasks' 'Backlog') $fileName)"
    }

    'move' {
        if (-not $To) { throw 'Give the destination state with -To.' }
        $tasks = Get-Tasks
        $task = Find-Task $tasks $Id
        $from = $task.State

        if ($from -eq $To) { throw "$($task.Id) is already in $To." }
        # Stewart's tasks are never claimed, so they skip Doing: once he has answered, the
        # task goes straight to Done from wherever it waits, and -Reason records his answer.
        $stewartAnswered = $task.Assignee -eq 'Stewart' -and $To -eq 'Done' -and @('Backlog', 'Blocked') -contains $from
        if (-not $stewartAnswered -and $AllowedMoves[$from] -notcontains $To) {
            $allowed = $AllowedMoves[$from] -join ', '
            if (-not $allowed) { $allowed = 'nothing; Done is final' }
            $hint = ''
            if ($from -eq 'Deferred' -and $To -eq 'Done') { $hint = ' To close a split parent, use close-split.' }
            throw "$($task.Id) cannot move from $from to $To. From $from it may move to: $allowed.$hint"
        }
        if ($To -ne 'Doing' -and -not $Reason) {
            throw "Moving to $To needs -Reason: a completion note for Done, the blocker and who can clear it for Blocked, why and when to revisit for Deferred."
        }
        if ($To -eq 'Doing') {
            if ($task.Assignee -ne 'Claude') { throw "$($task.Id) is assigned to $($task.Assignee); Claude does not claim it." }
            $missing = @(Get-MissingDependencies $task (Get-DoneIds $tasks))
            if ($missing.Count -gt 0) { throw "$($task.Id) is waiting on $($missing -join ', ')." }
        }

        $text = Read-Text $task.Path
        if ($To -eq 'Done') {
            if ([regex]::IsMatch($text, '(?m)^\s*[-*] \[ \]')) {
                throw "$($task.Id) still has unticked acceptance criteria. Tick them, or move it to Blocked and say why."
            }
            $text = Set-FrontMatterField $text 'completed' $Today
        }

        $line = "- ${Today}: $from -> $To."
        if ($Reason) { $line += ' ' + $Reason.Trim() }
        $text = Add-LogLine $text $line

        $fileName = Split-Path $task.Path -Leaf
        $destination = Join-Path (Join-Path $Board $To) $fileName
        if (Test-Path -LiteralPath $destination) { throw "$destination already exists." }

        Write-Text $task.Path $text
        Move-Item -LiteralPath $task.Path -Destination $destination
        Write-Output "$($task.Id)  $from -> $To  $(Join-Path (Join-Path 'Tasks' $To) $fileName)"
    }

    'close-split' {
        $tasks = Get-Tasks
        $task = Find-Task $tasks $Id
        if ($task.State -ne 'Deferred') {
            throw "$($task.Id) is in $($task.State); close-split closes only a Deferred task."
        }
        $text = Read-Text $task.Path

        $partIds = @($Parts | ForEach-Object { $_ -split '[,\s]+' } | Where-Object { $_ } | ForEach-Object { $_.ToUpperInvariant() })
        if ($partIds.Count -eq 0) {
            $splitLines = @(($text -split '\r?\n') | Where-Object { $_ -match 'Split into' })
            if ($splitLines.Count -gt 0) {
                $partIds = @([regex]::Matches($splitLines[$splitLines.Count - 1], 'BL-\d+') | ForEach-Object { $_.Value } | Select-Object -Unique)
            }
        }
        if ($partIds.Count -eq 0) {
            throw "$($task.Id) has no 'Split into' Log line and no -Parts were given, so there are no parts to check."
        }
        foreach ($partId in $partIds) {
            if ($partId -notmatch '^BL-\d+$') { throw "'$partId' is not a task ID." }
            if ($partId -eq $task.Id) { throw "$($task.Id) cannot be a part of itself." }
        }
        $unknown = @($partIds | Where-Object { $p = $_; @($tasks | Where-Object { $_.Id -eq $p }).Count -eq 0 })
        if ($unknown.Count -gt 0) { throw "Not on the board: $($unknown -join ', ')." }
        $doneIds = Get-DoneIds $tasks
        $open = @($partIds | Where-Object { $doneIds -notcontains $_ })
        if ($open.Count -gt 0) {
            $detail = @($open | ForEach-Object { $p = $_; $t = @($tasks | Where-Object { $_.Id -eq $p })[0]; "$p ($($t.State))" })
            throw "$($task.Id) cannot close: not yet Done: $($detail -join ', ')."
        }

        $text = [regex]::Replace($text, '(?m)^(\s*[-*] )\[ \]', '$1[x]')
        $text = Set-FrontMatterField $text 'completed' $Today
        $text = Add-LogLine $text "- ${Today}: Deferred -> Done. Closed by its parts, all Done: $($partIds -join ', ')"

        $fileName = Split-Path $task.Path -Leaf
        $destination = Join-Path $DoneFolder $fileName
        if (Test-Path -LiteralPath $destination) { throw "$destination already exists." }
        Write-Text $task.Path $text
        Move-Item -LiteralPath $task.Path -Destination $destination
        Write-Output "$($task.Id)  Deferred -> Done  $(Join-Path (Join-Path 'Tasks' 'Done') $fileName)"
    }

    'dedupe' {
        if (-not $Since) { throw 'Name the shared ref with -Since, for example -Since origin/work/dark-factory.' }
        # git reports "not in <ref>" on stderr, which is the answer here, not a failure;
        # under 'Stop' Windows PowerShell would turn it into a terminating error.
        $ErrorActionPreference = 'Continue'
        $tasks = Get-Tasks
        $changed = @(& git -C $RepoRoot diff --name-only "$Since" -- '*.md' 2>$null | Where-Object { $_ } |
            ForEach-Object { Join-Path $RepoRoot $_ } | Where-Object { Test-Path -LiteralPath $_ })
        $refPaths = @(& git -C $RepoRoot ls-tree -r --name-only "$Since" -- Tasks 2>$null |
            Where-Object { $_ -and $_ -notmatch '^Tasks/Done/[^/]+/' })
        $renamed = 0
        foreach ($group in @($tasks | Group-Object Id | Where-Object { $_.Count -gt 1 })) {
            $live = @($group.Group | Where-Object { -not $_.Archived })
            $archivedHoldsId = $live.Count -lt $group.Count
            # Judged before any rename, which would make a shared path look moved away.
            $atRef = @{}
            foreach ($task in $live) { $atRef[$task.Path] = Test-LiveAtRef $task.Path $refPaths }
            # A duplicate's mentions of the ID mean itself, so the pass over the other
            # changed files leaves every file of this group alone.
            $groupPaths = @($group.Group | ForEach-Object { $_.Path })
            if ($archivedHoldsId) {
                # An archived task is never edited, so it keeps the ID and every live one
                # moves; those not at the ref go first, taking this lane's references.
                $renumber = @($live | Sort-Object { $atRef[$_.Path] })
            }
            else {
                $renumber = @($live | Where-Object { -not $atRef[$_.Path] })
                # With nothing shared (both new), the first keeps the ID.
                if ($renumber.Count -eq $live.Count) { $renumber = @($renumber | Select-Object -Skip 1) }
            }
            foreach ($task in $renumber) {
                $old = $task.Id
                $new = Get-NextId (Get-Tasks)
                $leaf = Split-Path $task.Path -Leaf
                $text = Read-Text $task.Path
                $target = Join-Path (Split-Path $task.Path -Parent) ($leaf -replace "^$old", $new)
                $rangeWarnings = @()
                if ($archivedHoldsId) {
                    # The task's other mentions of the ID may mean the archived task.
                    $text = [regex]::Replace($text, "(?m)^id: $old\b", "id: $new")
                    $text = [regex]::Replace($text, "(?m)^# $old\b", "# $new")
                    $text = Add-LogLine $text "- ${Today}: Renumbered from $old to $new; an archived task holds $old."
                }
                else {
                    $rangeWarnings = @(Get-RenamedRangeWarnings $text $old $new $target)
                    $text = Rename-TaskIdMentions $text $old $new
                }
                Write-Text $task.Path $text
                Move-Item -LiteralPath $task.Path -Destination $target
                $groupPaths += $target
                Write-Output "$old -> $new  $($task.Title)"
                $rangeWarnings | Write-Output
                $renamed++
                if ($atRef[$task.Path]) {
                    # Other mentions of a shared ID may mean either task, so only open
                    # tasks' dependencies move: waiting too long is safer than looking ready.
                    $current = Get-Tasks
                    foreach ($waiter in @($current | Where-Object { $_.State -ne 'Done' -and $_.DependsOn -contains $old })) {
                        $dependencies = @($waiter.DependsOn | ForEach-Object { if ($_ -eq $old) { $new } else { $_ } })
                        Write-Text $waiter.Path (Set-FrontMatterField (Read-Text $waiter.Path) 'depends-on' "[$($dependencies -join ', ')]")
                        Write-Output "$($waiter.Id) depends-on: $old -> $new"
                    }
                }
                else {
                    # This lane's other changes that mention the old ID meant this task.
                    foreach ($file in $changed) {
                        if ($groupPaths -contains $file -or -not (Test-Path -LiteralPath $file)) { continue }
                        if ($file -match '[\\/]Tasks[\\/]Done[\\/][^\\/]+[\\/]') { continue }
                        $body = Read-Text $file
                        $updated = Rename-TaskIdMentions $body $old $new
                        if ($updated -ne $body) {
                            Write-Text $file $updated
                            Get-RenamedRangeWarnings $body $old $new $file | Write-Output
                        }
                    }
                }
                $changed = @($changed | ForEach-Object { if ($_ -eq $task.Path) { $target } else { $_ } })
            }
        }
        if ($renamed -eq 0) { Write-Output 'No duplicate IDs.' }
    }

    'archive' {
        $tasks = Get-Tasks
        $finished = @($tasks | Where-Object { $_.State -eq 'Done' -and -not $_.Archived })
        if ($WhenDoneIsLong) {
            if ($finished.Count -le $DoneListLimit) {
                Write-Output ('Done holds {0} task(s); it is archived once it holds more than {1}.' -f $finished.Count, $DoneListLimit)
                break
            }
            $OlderThanDays = 0
        }
        $cutoff = (Get-Date).Date.AddDays(-$OlderThanDays)
        $due = @()

        foreach ($task in $finished) {
            $completed = [datetime]::MinValue
            $parsed = [datetime]::TryParseExact($task.Completed, 'yyyy-MM-dd',
                [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$completed)
            if (-not $parsed) {
                $completed = (Get-Item -LiteralPath $task.Path).LastWriteTime.Date
                Write-Warning ("{0} has no completed date; using its file date, {1}." -f $task.Id, $completed.ToString('yyyy-MM-dd'))
            }
            if ($completed -le $cutoff) { $due += $task }
        }

        if ($due.Count -eq 0) {
            Write-Output ('Nothing in Done was completed on or before {0}.' -f $cutoff.ToString('yyyy-MM-dd'))
            break
        }

        $stamp = (Get-Date).ToString('yyyy-MM-dd_HHmm')
        $folder = Join-Path $DoneFolder $stamp
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        foreach ($task in $due) {
            Move-Item -LiteralPath $task.Path -Destination (Join-Path $folder (Split-Path $task.Path -Leaf))
        }
        $ids = ($due | Sort-Object Number | ForEach-Object { $_.Id }) -join ', '
        Write-Output ('Archived {0} task(s) to {1}: {2}' -f $due.Count, (Join-Path (Join-Path 'Tasks' 'Done') $stamp), $ids)
    }
}
