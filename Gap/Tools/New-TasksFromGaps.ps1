<#
.SYNOPSIS
    Files a board task for each open gap finding that has no open task, and writes the task's ID
    into the finding.

.DESCRIPTION
    Gap/Triage.md (ADR-0243, BL-3151). Claude files these without asking Stewart. For each
    GF-*.md in -FindingsFolder with `status: open`, the finding's tasks are those its `tasks`
    line names and every board task, archives included, titled "Close GF-####: ..." or
    "Re-close GF-####: ...". A task is open in Backlog, Doing, Blocked or Deferred.

      - No task at all: the board checkout's task-board.ps1 new files "Close GF-####: <title>".
      - Every task Done: it files "Re-close GF-####: <title>". So run this only after the gap
        analysis has measured again and Write-GapFindings.ps1 has left the finding open.
      - An open task: nothing is filed. When the finding does not name it, its ID is recorded.
      - A named task that is not on this board: nothing is filed, and the run says so.

    A closed or rejected finding gets nothing. A filed task's priority comes from the severity
    (High for Critical or High, Normal for Medium, Low for Low), its pipeline is protocol for
    the area protocols and feature otherwise, and it has no touches, since a gap finding names
    no files, so it runs alone. Its Goal, Context and Acceptance criteria are filled from the
    finding. The finding's `task` names the new ID, `tasks` gains it and the Log says so.

    It commits and pushes nothing.

    Keep this file ASCII only: Windows PowerShell 5.1 reads a script without a byte-order mark
    in the system code page.

.PARAMETER FindingsFolder
    The folder holding the finding files. Default: Gap/Findings beside this script's folder.

.PARAMETER BoardRoot
    The checkout whose Tasks folder the tasks are filed in. Default: the one holding this script.

.PARAMETER Id
    Limit the run to these findings, for example GF-0001,GF-0002. Default: all.

.PARAMETER WhatIf
    Print what would be filed or recorded and change nothing.

.EXAMPLE
    powershell -NoProfile -File Gap/Tools/New-TasksFromGaps.ps1 -WhatIf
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
$OpenStates = @('Backlog', 'Doing', 'Blocked', 'Deferred')

function Get-Section([string] $Text, [string] $Name) {
    $match = [regex]::Match($Text, "(?s)\n## $Name[ \t]*\r?\n(.*?)(\r?\n## |\z)")
    if ($match.Success) { return $match.Groups[1].Value.Trim() }
    return ''
}

function ConvertTo-List([string] $Value) {
    return @($Value.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Read-Finding([string] $Path) {
    $text = [IO.File]::ReadAllText($Path)
    $header = [regex]::Match($text, '(?s)\A---\r?\n(.*?)\r?\n---')
    $fields = @{}
    foreach ($line in ($header.Groups[1].Value -split '\r?\n')) {
        if ($line -match '^([a-z-]+):\s*(.*)$') { $fields[$Matches[1]] = $Matches[2].Trim() }
    }
    foreach ($key in 'id', 'title', 'area', 'severity', 'status', 'platforms', 'items', 'task', 'tasks') {
        if (-not $fields.ContainsKey($key)) { throw "$Path has no '$key' in its front matter." }
    }
    return [pscustomobject]@{
        Path       = $Path
        Text       = $text
        Id         = $fields['id']
        Title      = $fields['title']
        Area       = $fields['area']
        Severity   = $fields['severity']
        Status     = $fields['status']
        Platforms  = @(ConvertTo-List $fields['platforms'])
        Items      = @(ConvertTo-List $fields['items'])
        Tasks      = @(ConvertTo-List $fields['tasks'])
        Evidence   = Get-Section $text 'Evidence'
        Suggestion = Get-Section $text 'Suggestion'
    }
}

# Every BL-*.md under <Root>/Tasks: its ID, title and state (the first folder under Tasks).
function Get-BoardTasks([string] $Root) {
    $board = Join-Path $Root 'Tasks'
    foreach ($file in @(Get-ChildItem -LiteralPath $board -Recurse -File -Filter 'BL-*.md')) {
        $title = [regex]::Match([IO.File]::ReadAllText($file.FullName), '(?m)^title:[ \t]*([^\r\n]*)').Groups[1].Value.Trim()
        [pscustomobject]@{
            Id    = [regex]::Match($file.Name, '^BL-\d+').Value
            Title = $title
            State = ($file.FullName.Substring($board.Length).TrimStart('\', '/') -split '[\\/]')[0]
        }
    }
}

# What the finding needs: Kind is 'Close', 'Re-close', 'record' (TaskId is an open task the
# finding does not name), 'missing' (TaskId is a named task this board does not hold) or ''.
function Get-NeededAction($Finding, [object[]] $BoardTasks) {
    $titled = "^(Re-c|C)lose $([regex]::Escape($Finding.Id)):"
    $tasks = @($BoardTasks | Where-Object { $Finding.Tasks -contains $_.Id -or $_.Title -cmatch $titled })
    $open = @($tasks | Where-Object { $OpenStates -contains $_.State } | Sort-Object { [int]($_.Id -replace '\D', '') })
    $known = @($tasks | ForEach-Object { $_.Id })
    $missing = @($Finding.Tasks | Where-Object { $known -notcontains $_ })
    $kind = ''
    $taskId = ''
    if ($open.Count) {
        $taskId = $open[-1].Id
        if ($Finding.Tasks -notcontains $taskId) { $kind = 'record' }
    }
    elseif ($missing.Count) { $kind = 'missing'; $taskId = $missing[-1] }
    elseif ($tasks.Count) { $kind = 'Re-close' }
    else { $kind = 'Close' }
    return [pscustomobject]@{ Kind = $kind; TaskId = $taskId }
}

function Get-TaskPriority([string] $Severity) {
    switch ($Severity) { 'Critical' { 'High' } 'High' { 'High' } 'Medium' { 'Normal' } default { 'Low' } }
}

# Sets the finding's task, appends it to tasks and logs why, keeping the file's line endings.
function Set-FindingTask($Finding, [string] $TaskId, [string] $LogText) {
    $newline = if ($Finding.Text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $tasks = @(@($Finding.Tasks) + $TaskId | Select-Object -Unique) -join ', '
    $text = ([regex]'(?m)^task:[^\r\n]*').Replace($Finding.Text, "task: $TaskId", 1)
    $text = ([regex]'(?m)^tasks:[^\r\n]*').Replace($text, "tasks: $tasks", 1)
    # Log is the last section of a finding.
    $text = $text.TrimEnd("`r", "`n") + "$newline- $([DateTime]::UtcNow.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)): $LogText$newline"
    [IO.File]::WriteAllText($Finding.Path, $text, $Utf8NoBom)
}

function Format-TaskBody($Finding, [string] $Kind) {
    $platforms = $Finding.Platforms -join ', '
    $items = @($Finding.Items | ForEach-Object { "``$_``" }) -join ', '
    $lines = @(
        '## Goal'
        ''
        "Gap finding $($Finding.Id) is closed: a later gap analysis measures $items as ``match``, or ``excluded`` with a reason, on $platforms."
        ''
        '## Context'
        ''
    )
    if ($Kind -eq 'Re-close') {
        $lines += "Every earlier task for $($Finding.Id) ($($Finding.Tasks -join ', ')) is Done, but the finding still measures open, so the gap was not closed."
        $lines += ''
    }
    $lines += @(
        "- Finding: $($Finding.Id), ``Gap/Findings/$(Split-Path $Finding.Path -Leaf)``, filed by the gap analysis office (ADR-0243)."
        "- Area: $($Finding.Area). Severity: $($Finding.Severity)."
        "- Platforms: $platforms. Lanes test only on Windows, so another platform's proof is a CI run on it."
        "- Items: $items."
        '- Touches: none, since a gap finding names no files, so this task runs alone.'
        '- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.'
        ''
        'Evidence, copied from the finding:'
        ''
        $Finding.Evidence
        ''
        'Suggestion, copied from the finding:'
        ''
        $Finding.Suggestion
        ''
        '## Acceptance criteria'
        ''
    )
    foreach ($item in $Finding.Items) {
        $lines += "- [ ] ``$item`` measures ``match`` on $platforms, or is ``excluded`` with a reason recorded in an ADR."
    }
    $lines += "- [ ] ``dotnet build -warnaserror`` is clean and the fast tests (``dotnet test --filter `"TestCategory!=Integration`"``) pass."
    return ($lines -join "`n") + "`n`n"
}

# Files the finding's task through the board checkout's own task-board.ps1, in this process, so
# that a title holding quotes needs no escaping. Returns the new task's ID.
function New-FindingTask($Finding, [string] $Kind, [hashtable] $NewTask, [string] $Root) {
    $boardScript = Join-Path $Root '.claude/skills/task-board/task-board.ps1'
    $savedProjectDirectory = $env:CLAUDE_PROJECT_DIR
    try {
        $env:CLAUDE_PROJECT_DIR = $Root
        $output = (& $boardScript new @NewTask) -join "`n"
    }
    finally { $env:CLAUDE_PROJECT_DIR = $savedProjectDirectory }
    $filed = [regex]::Match($output, '(?m)^(BL-\d+)\s+(Tasks.+\.md)\s*$')
    if (-not $filed.Success) { throw "task-board.ps1 new filed no task for $($Finding.Id): $output" }

    $path = Join-Path $Root $filed.Groups[2].Value
    $text = [IO.File]::ReadAllText($path).Replace("`r`n", "`n")
    $start = $text.IndexOf("## Goal`n")
    $end = $text.IndexOf("## Notes`n")
    if ($start -lt 0 -or $end -lt $start) { throw "$path has no '## Goal' before '## Notes'." }
    $text = $text.Substring(0, $start) + (Format-TaskBody $Finding $Kind) + $text.Substring($end)
    [IO.File]::WriteAllText($path, $text, $Utf8NoBom)
    return $filed.Groups[1].Value
}

# Everything that can refuse the run is checked before any file changes.
if (-not $FindingsFolder) { $FindingsFolder = Join-Path $PSScriptRoot '../Findings' }
if (-not (Test-Path -LiteralPath $FindingsFolder -PathType Container)) { throw "There is no findings folder $FindingsFolder." }
$FindingsFolder = (Resolve-Path -LiteralPath $FindingsFolder).ProviderPath
if (-not $BoardRoot) { $BoardRoot = Join-Path $PSScriptRoot '../..' }
$BoardRoot = (Resolve-Path -LiteralPath $BoardRoot).ProviderPath
foreach ($needed in 'Tasks', '.claude/skills/task-board/task-board.ps1') {
    if (-not (Test-Path -LiteralPath (Join-Path $BoardRoot $needed))) { throw "$BoardRoot is not a board checkout: it has no $needed." }
}

# powershell -File passes "GF-0001,GF-0002" as one string, so split it here.
$wanted = @($Id | ForEach-Object { $_ -split '[,\s]+' } | Where-Object { $_ })
foreach ($item in $wanted) {
    if ($item -notmatch '^GF-\d{4}$') { throw "'$item' is not a finding ID (GF-####)." }
}
$findings = @(Get-ChildItem -LiteralPath $FindingsFolder -File -Filter 'GF-*.md' | Sort-Object Name |
    ForEach-Object { Read-Finding $_.FullName })
foreach ($item in $wanted) {
    if (@($findings | Where-Object { $_.Id -eq $item }).Count -eq 0) { throw "There is no finding $item in $FindingsFolder." }
}

$boardTasks = @(Get-BoardTasks $BoardRoot)
$filedCount = 0
foreach ($finding in $findings) {
    if ($wanted.Count -and $wanted -notcontains $finding.Id) { continue }
    if ($finding.Status -cne 'open') { continue }

    $action = Get-NeededAction $finding $boardTasks
    if (-not $action.Kind) { continue }
    if ($action.Kind -eq 'missing') {
        Write-Output "nothing filed for $($finding.Id): its task $($action.TaskId) is not on this board"
        continue
    }
    if ($action.Kind -eq 'record') {
        if ($WhatIf) { Write-Output "would record $($action.TaskId) for $($finding.Id), already on the board"; continue }
        Set-FindingTask $finding $action.TaskId "Recorded $($action.TaskId), already on the board."
        Write-Output "recorded $($action.TaskId) for $($finding.Id), already on the board"
        continue
    }

    $newTask = @{
        Title    = "$($action.Kind) $($finding.Id): $($finding.Title)"
        Priority = Get-TaskPriority $finding.Severity
        Pipeline = if ($finding.Area -eq 'protocols') { 'protocol' } else { 'feature' }
    }
    if ($WhatIf) {
        Write-Output "would file: $($newTask.Title) [priority $($newTask.Priority), pipeline $($newTask.Pipeline)]"
        continue
    }
    $taskId = New-FindingTask $finding $action.Kind $newTask $BoardRoot
    Set-FindingTask $finding $taskId "Filed $taskId."
    Write-Output "filed $taskId for $($finding.Id)"
    $filedCount++
}
Write-Output "tasks filed: $filedCount"
