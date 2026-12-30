<#
.SYNOPSIS
    Files a board task for each accepted audit finding that has none, and writes the task's ID
    into the finding.

.DESCRIPTION
    Audit/Triage.md (ADR-0243, BL-3143). For each AF-*.md in -FindingsFolder with
    `status: accepted` and `task: none` (and `tasks` empty), it runs the board checkout's
    task-board.ps1 new with:

      -Title     "Fix AF-####: <the finding's title>"
      -Priority  High for a Critical or High finding, Normal for Medium, Low for Low
      -Pipeline  docs for a truthfulness finding, direct for a process finding, feature otherwise
      -Touches   the files the finding's Location line names (the project or folder, when a file
                 is gone); none when it names nothing in the checkout, so the task runs alone

    fills the task's Goal, Context and Acceptance criteria from the finding, and sets the
    finding's `task` and `tasks` to the new ID. When the board already holds a task titled
    "Fix AF-####: ..." for such a finding, it records that ID and files nothing. Every other
    finding is left as it is. It commits and pushes nothing. Re-fixing is not done here.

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

# The newest board task, archives included, already titled "Fix AF-####: ...", or ''.
function Find-FiledTask([string] $FindingId, [string] $Root) {
    $pattern = "(?m)^title:[ \t]*Fix $([regex]::Escape($FindingId)):"
    $found = @(Get-ChildItem -LiteralPath (Join-Path $Root 'Tasks') -Recurse -File -Filter 'BL-*.md' |
        Where-Object { [IO.File]::ReadAllText($_.FullName) -match $pattern } |
        ForEach-Object { [regex]::Match($_.Name, '^BL-\d+').Value } |
        Sort-Object { [int]($_ -replace '\D', '') })
    if ($found.Count) { return $found[-1] }
    return ''
}

function Set-FindingTask($Finding, [string] $TaskId) {
    $text = ([regex]'(?m)^task:[^\r\n]*').Replace($Finding.Text, "task: $TaskId", 1)
    $tasksLine = [regex]'(?m)^tasks:[^\r\n]*'
    if ($tasksLine.IsMatch($text)) { $text = $tasksLine.Replace($text, "tasks: $TaskId", 1) }
    else {
        $newline = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
        $text = ([regex]'(?m)^task:[^\r\n]*').Replace($text, "`$0${newline}tasks: $TaskId", 1)
    }
    [IO.File]::WriteAllText($Finding.Path, $text, $Utf8NoBom)
}

function Set-TaskBody([string] $Path, $Finding) {
    $goal = "The defect the audit office reported as $($Finding.Id) is fixed: its reproduction no longer reproduces, so a re-audit can close the finding."
    $context = @(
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
function New-FindingTask($Finding, [hashtable] $NewTask, [string] $Root) {
    $boardScript = Join-Path $Root '.claude/skills/task-board/task-board.ps1'
    $savedProjectDirectory = $env:CLAUDE_PROJECT_DIR
    try {
        $env:CLAUDE_PROJECT_DIR = $Root
        $output = (& $boardScript new @NewTask) -join "`n"
    }
    finally { $env:CLAUDE_PROJECT_DIR = $savedProjectDirectory }
    $filed = [regex]::Match($output, '(?m)^(BL-\d+)\s+(Tasks.+\.md)\s*$')
    if (-not $filed.Success) { throw "task-board.ps1 new filed no task for $($Finding.Id): $output" }
    Set-TaskBody (Join-Path $Root $filed.Groups[2].Value) $Finding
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

$filedCount = 0
foreach ($finding in $findings) {
    if ($wanted.Count -and $wanted -notcontains $finding.Id) { continue }
    if ($finding.Status -cne 'accepted' -or $finding.Task -ne 'none' -or $finding.Tasks) { continue }

    $existing = Find-FiledTask $finding.Id $BoardRoot
    if ($existing) {
        if ($WhatIf) { Write-Output "would record $existing for $($finding.Id), already on the board" }
        else { Set-FindingTask $finding $existing; Write-Output "recorded $existing for $($finding.Id), already on the board" }
        continue
    }

    $newTask = @{
        Title    = "Fix $($finding.Id): $($finding.Title)"
        Priority = Get-TaskPriority $finding.Severity
        Pipeline = Get-TaskPipeline $finding.Auditor
    }
    $touches = @(Get-TaskTouches $finding.Location $BoardRoot)
    if ($touches.Count) { $newTask['Touches'] = $touches }

    if ($WhatIf) {
        Write-Output "would file: $($newTask.Title) [priority $($newTask.Priority), pipeline $($newTask.Pipeline), touches $($touches -join ', ')]"
        continue
    }
    $taskId = New-FindingTask $finding $newTask $BoardRoot
    Set-FindingTask $finding $taskId
    Write-Output "filed $taskId for $($finding.Id)"
    $filedCount++
}
Write-Output "tasks filed: $filedCount"
