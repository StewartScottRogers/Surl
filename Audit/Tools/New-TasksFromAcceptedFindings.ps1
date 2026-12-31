<#
.SYNOPSIS
    Files a board task for each accepted audit finding that has none, and a Re-fix task for one a
    re-audit still reproduces after its tasks were Done, and writes the task's ID into the finding.

.DESCRIPTION
    Audit/Triage.md (ADR-0243, BL-3143, BL-3156). For each AF-*.md in -FindingsFolder with
    `status: accepted`, its tasks are its `task`, its `tasks` list and every task on the board
    (archives included) titled "Fix ..." or "Re-fix ..." that names its ID before the colon. For
    a finding with no task it runs the board checkout's task-board.ps1 new with:

      -Title     "Fix AF-####: <the finding's title>"
      -Priority  High for a Critical or High finding, Normal for Medium, Low for Low
      -Pipeline  docs for a truthfulness finding, direct for a process finding, feature otherwise
      -Touches   the files the finding's Location line names (the project or folder, when a file
                 is gone); none when it names nothing in the checkout, so the task runs alone

    fills the task's Goal, Context and Acceptance criteria from the finding, and sets the
    finding's `task` and `tasks` to the new ID.

    For a finding with tasks, it first records any the board holds and the finding does not list
    (`tasks` in ID order, `task` the newest one not Done, else the newest), and files no "Fix"
    task. When every one of its tasks is on the board and Done, and the latest line of its
    `## Re-audits` says "reproduces: yes" with a date after the day the last task was completed,
    it files "Re-fix AF-####: <title>" as above, with that line in the task's Context, and adds it
    to `tasks`. With any task not Done, or not on the board, nothing is filed.

    Every other finding is left as it is. It commits and pushes nothing.

    Keep this file ASCII only: Windows PowerShell 5.1 reads a script without a byte-order mark
    in the system code page.

.PARAMETER FindingsFolder
    The folder holding the finding files: Audit/Findings in a worktree of the audit branch.

.PARAMETER BoardRoot
    The checkout whose Tasks folder the tasks are filed in. Default: the one holding this script.

.PARAMETER Id
    Limit the run to these findings, for example AF-0001,AF-0002. Default: all.

.PARAMETER WhatIf
    Print what would be filed and change nothing.

.EXAMPLE
    powershell -NoProfile -File Audit/Tools/New-TasksFromAcceptedFindings.ps1 -FindingsFolder <audit worktree>/Audit/Findings -WhatIf
#>
[CmdletBinding()]
param(
    [string] $FindingsFolder,

    [string] $BoardRoot,

    [string[]] $Id = @(),

    [switch] $WhatIf
)

$ErrorActionPreference = 'Stop'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Get-Section([string] $Text, [string] $Name) {
    $match = [regex]::Match($Text, "(?s)\n## $Name[ \t]*\r?\n(.*?)(\r?\n## |\z)")
    if ($match.Success) { return $match.Groups[1].Value.Trim() }
    return ''
}

function Read-Finding([string] $Path) {
    $text = [IO.File]::ReadAllText($Path)
    $header = [regex]::Match($text, '(?s)\A---\r?\n(.*?)\r?\n---')
    $fields = @{}
    foreach ($line in ($header.Groups[1].Value -split '\r?\n')) {
        if ($line -match '^([a-z-]+):\s*(.*)$') { $fields[$Matches[1]] = $Matches[2].Trim() }
    }
    foreach ($key in 'id', 'title', 'auditor', 'severity', 'status', 'task') {
        if (-not $fields.ContainsKey($key)) { throw "$Path has no '$key' in its front matter." }
    }
    $location = [regex]::Match($text, '(?m)^Location: `([^`]*)`')
    return [pscustomobject]@{
        Path         = $Path
        Text         = $text
        Id           = $fields['id']
        Title        = $fields['title']
        Auditor      = $fields['auditor']
        Severity     = $fields['severity']
        Status       = $fields['status']
        Task         = $fields['task']
        Tasks        = [string]$fields['tasks']
        Location     = $location.Groups[1].Value
        Evidence     = ((Get-Section $text 'Evidence') -replace '(?m)^Location: `[^`]*`\r?\n?', '').Trim()
        Reproduction = Get-Section $text 'Reproduction'
        Reaudits     = Get-Section $text 'Re-audits'
    }
}

function Get-TaskPriority([string] $Severity) {
    switch ($Severity) { 'Critical' { 'High' } 'High' { 'High' } 'Medium' { 'Normal' } default { 'Low' } }
}

function Get-TaskPipeline([string] $Auditor) {
    switch ($Auditor) { 'truthfulness' { 'docs' } 'process' { 'direct' } default { 'feature' } }
}

# The repository paths a finding's location names: each file that exists; for a missing file its
# Surl.* project folder, else its parent folder. A location is "path:line" or several joined by ", ".
function Get-TaskTouches([string] $Location, [string] $Root) {
    $touches = @()
    foreach ($part in ($Location -split ',\s*')) {
        $path = ($part.Replace('\', '/') -replace ':\d+(-\d+)?$', '').Trim().TrimEnd('/')
        $segments = @($path -split '/')
        if (-not $path -or [IO.Path]::IsPathRooted($path) -or $segments -contains '..') { continue }
        if (Test-Path -LiteralPath (Join-Path $Root $path)) { $touches += $path; continue }
        $last = $segments.Count - 2
        for ($i = 0; $i -lt $segments.Count; $i++) {
            if ($segments[$i] -like 'Surl.*') { $last = $i; break }
        }
        if ($last -lt 0) { continue }
        $folder = $segments[0..$last] -join '/'
        if (Test-Path -LiteralPath (Join-Path $Root $folder) -PathType Container) { $touches += $folder }
    }
    return @($touches | Select-Object -Unique)
}

# Every task on the board, archives included: its ID, title, completion date and whether it is Done.
function Read-BoardTasks([string] $Root) {
    Get-ChildItem -LiteralPath (Join-Path $Root 'Tasks') -Recurse -File -Filter 'BL-*.md' | ForEach-Object {
        $text = [IO.File]::ReadAllText($_.FullName)
        [pscustomobject]@{
            Id        = [regex]::Match($_.Name, '^BL-\d+').Value
            Title     = [regex]::Match($text, '(?m)^title:[ \t]*([^\r\n]*)').Groups[1].Value.Trim()
            Completed = [regex]::Match($text, '(?m)^completed:[ \t]*(\d{4}-\d{2}-\d{2})').Groups[1].Value
            Done      = $_.FullName -match '[\\/]Tasks[\\/]Done[\\/]'
        }
    }
}

function Get-ListedTasks($Finding) {
    return @("$($Finding.Task),$($Finding.Tasks)" -split '[,\s]+' | Where-Object { $_ -match '^BL-\d+$' })
}

# The finding's tasks, in ID order: those it lists and those on the board whose title starts "Fix"
# or "Re-fix" and names its ID before the colon.
function Get-FindingTasks($Finding, [object[]] $Board) {
    $pattern = "^(Fix|Re-fix)\b[^:]*\b$([regex]::Escape($Finding.Id))\b"
    $titled = @($Board | Where-Object { $_.Title -match $pattern } | ForEach-Object { $_.Id })
    return @(@(Get-ListedTasks $Finding) + $titled | Sort-Object { [int]($_ -replace '\D', '') } -Unique)
}

# The task the finding's `task` names: the newest one not Done, else the newest.
function Get-CurrentTask([string[]] $TaskIds, [object[]] $Board) {
    $open = @($TaskIds | Where-Object { $id = $_; @($Board | Where-Object { $_.Id -eq $id -and -not $_.Done }).Count })
    if ($open.Count) { return $open[-1] }
    return $TaskIds[-1]
}

# The Re-audits line that calls for a Re-fix, or '': every task is on the board and Done, and the
# finding's latest re-audit says it still reproduces, dated after the day the last one was completed.
# A re-audit of that same day does not count, since it may have audited a commit without the fix.
function Get-RefixReaudit($Finding, [string[]] $TaskIds, [object[]] $Board) {
    $lastCompleted = ''
    foreach ($id in $TaskIds) {
        $copies = @($Board | Where-Object { $_.Id -eq $id })
        if (-not $copies.Count -or @($copies | Where-Object { -not $_.Done -or -not $_.Completed }).Count) { return '' }
        foreach ($copy in $copies) {
            if ([string]::CompareOrdinal($copy.Completed, $lastCompleted) -gt 0) { $lastCompleted = $copy.Completed }
        }
    }
    # [string] so that a finding never re-audited gives '', not the nothing that -notmatch skips.
    $latest = [string](@($Finding.Reaudits -split '\r?\n' | Where-Object { $_ -match '^- \d{4}-\d{2}-\d{2} \|' }) | Select-Object -Last 1)
    if ($latest -notmatch '^- (\d{4}-\d{2}-\d{2}) \| [^|]+\| reproduces: yes \|') { return '' }
    if ([string]::CompareOrdinal($Matches[1], $lastCompleted) -le 0) { return '' }
    return $latest
}

function Set-FindingTask($Finding, [string[]] $TaskIds, [string] $Current) {
    $list = $TaskIds -join ', '
    $text = ([regex]'(?m)^task:[^\r\n]*').Replace($Finding.Text, "task: $Current", 1)
    $tasksLine = [regex]'(?m)^tasks:[^\r\n]*'
    if ($tasksLine.IsMatch($text)) { $text = $tasksLine.Replace($text, "tasks: $list", 1) }
    else {
        $newline = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
        $text = ([regex]'(?m)^task:[^\r\n]*').Replace($text, "`$0${newline}tasks: $list", 1)
    }
    $Finding.Text = $text
    [IO.File]::WriteAllText($Finding.Path, $text, $Utf8NoBom)
}

function Set-TaskBody([string] $Path, $Finding, [string] $Reaudit, [string[]] $Earlier) {
    $goal = "The defect the audit office reported as $($Finding.Id) is fixed: its reproduction no longer reproduces, so a re-audit can close the finding."
    $again = @()
    if ($Reaudit) {
        $again = @(
            "Re-fix: the earlier task(s) $($Earlier -join ', ') reached Done, and a later re-audit by the $($Finding.Auditor) auditor found the reproduction still reproduces:"
            ''
            $Reaudit
            '')
    }
    $context = @($again) + @(
        "Filed from audit finding $($Finding.Id) ($($Finding.Severity), $($Finding.Auditor) auditor), which Stewart accepted. The finding is ``Audit/Findings/$(Split-Path $Finding.Path -Leaf)`` on the ``audit`` branch."
        ''
        "Location: ``$($Finding.Location)``"
        ''
        $Finding.Evidence
        ''
        'Reproduction, from the finding:'
        ''
        $Finding.Reproduction
        ''
        "The finding closes only when a later re-audit by the $($Finding.Auditor) auditor confirms the fix, never because this task reaches Done."
    ) -join "`n"
    $criteria = @(
        "- [ ] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded."
        "- [ ] ``dotnet build`` and the fast tests (``dotnet test --filter `"TestCategory!=Integration`"``) pass."
    ) -join "`n"

    $text = [IO.File]::ReadAllText($Path)
    $text = $text.Replace('<!-- One sentence: the observable outcome once this task is done. -->', $goal)
    $text = $text.Replace([regex]::Match($text, '<!-- Why this matters.*?-->').Value, $context)
    $text = $text.Replace('- [ ] <!-- A statement someone else can check from the repository without asking a question. -->', $criteria)
    [IO.File]::WriteAllText($Path, $text, $Utf8NoBom)
}

# Files the finding's task through the board checkout's own task-board.ps1, in this process, so
# that a title holding quotes needs no escaping. Returns the new task's ID.
function New-FindingTask($Finding, [hashtable] $NewTask, [string] $Root, [string] $Reaudit, [string[]] $Earlier) {
    $boardScript = Join-Path $Root '.claude/skills/task-board/task-board.ps1'
    $savedProjectDirectory = $env:CLAUDE_PROJECT_DIR
    try {
        $env:CLAUDE_PROJECT_DIR = $Root
        $output = (& $boardScript new @NewTask) -join "`n"
    }
    finally { $env:CLAUDE_PROJECT_DIR = $savedProjectDirectory }
    $filed = [regex]::Match($output, '(?m)^(BL-\d+)\s+(Tasks.+\.md)\s*$')
    if (-not $filed.Success) { throw "task-board.ps1 new filed no task for $($Finding.Id): $output" }
    Set-TaskBody (Join-Path $Root $filed.Groups[2].Value) $Finding $Reaudit $Earlier
    return $filed.Groups[1].Value
}

# Everything that can refuse the run is checked before any file changes.
if (-not $FindingsFolder) { throw 'Name the folder of findings with -FindingsFolder: Audit/Findings in a worktree of the audit branch.' }
if (-not (Test-Path -LiteralPath $FindingsFolder -PathType Container)) { throw "There is no findings folder $FindingsFolder." }
$FindingsFolder = (Resolve-Path -LiteralPath $FindingsFolder).ProviderPath
if (-not $BoardRoot) { $BoardRoot = Join-Path $PSScriptRoot '../..' }
$BoardRoot = (Resolve-Path -LiteralPath $BoardRoot).ProviderPath
foreach ($needed in 'Tasks', '.claude/skills/task-board/task-board.ps1') {
    if (-not (Test-Path -LiteralPath (Join-Path $BoardRoot $needed))) { throw "$BoardRoot is not a board checkout: it has no $needed." }
}

# powershell -File passes "AF-0001,AF-0002" as one string, so split it here.
$wanted = @($Id | ForEach-Object { $_ -split '[,\s]+' } | Where-Object { $_ })
foreach ($item in $wanted) {
    if ($item -notmatch '^AF-\d{4}$') { throw "'$item' is not a finding ID (AF-####)." }
}
$findings = @(Get-ChildItem -LiteralPath $FindingsFolder -File -Filter 'AF-*.md' | Sort-Object Name |
    ForEach-Object { Read-Finding $_.FullName })
foreach ($item in $wanted) {
    if (@($findings | Where-Object { $_.Id -eq $item }).Count -eq 0) { throw "There is no finding $item in $FindingsFolder." }
}

$board = @(Read-BoardTasks $BoardRoot)
$filedCount = 0
foreach ($finding in $findings) {
    if ($wanted.Count -and $wanted -notcontains $finding.Id) { continue }
    if ($finding.Status -cne 'accepted') { continue }

    $history = @(Get-FindingTasks $finding $board)
    $verb = 'Fix'
    $reaudit = ''
    if ($history.Count) {
        $listed = @(Get-ListedTasks $finding)
        $unlisted = @($history | Where-Object { $listed -notcontains $_ })
        if ($unlisted.Count) {
            $named = $unlisted -join ', '
            if ($WhatIf) { Write-Output "would record $named for $($finding.Id), already on the board" }
            else {
                Set-FindingTask $finding $history (Get-CurrentTask $history $board)
                Write-Output "recorded $named for $($finding.Id), already on the board"
            }
        }
        $verb = 'Re-fix'
        $reaudit = Get-RefixReaudit $finding $history $board
        if (-not $reaudit) { continue }
    }

    $newTask = @{
        Title    = "$verb $($finding.Id): $($finding.Title)"
        Priority = Get-TaskPriority $finding.Severity
        Pipeline = Get-TaskPipeline $finding.Auditor
    }
    $touches = @(Get-TaskTouches $finding.Location $BoardRoot)
    if ($touches.Count) { $newTask['Touches'] = $touches }

    if ($WhatIf) {
        Write-Output "would file: $($newTask.Title) [priority $($newTask.Priority), pipeline $($newTask.Pipeline), touches $($touches -join ', ')]"
        continue
    }
    $taskId = New-FindingTask $finding $newTask $BoardRoot $reaudit $history
    Set-FindingTask $finding (@($history) + $taskId) $taskId
    Write-Output "filed $taskId for $($finding.Id)"
    $filedCount++
}
Write-Output "tasks filed: $filedCount"
