<#
.SYNOPSIS
    Self-test of New-TasksFromGaps.ps1 on a throwaway board and findings folder.

.DESCRIPTION
    Builds both under the temporary folder, from this checkout's task-board.ps1, task template and
    finding template, runs the script as a child process of the PowerShell running the test
    (Windows PowerShell or pwsh), then deletes what it made, file by file. It never touches the
    real board or a real finding. Exit 0 when every check passes, 1 otherwise.
#>
$ErrorActionPreference = 'Stop'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
# By name: under a pwsh installed as a .NET tool the running process is dotnet.
$PowerShellExe = if ($PSVersionTable.PSEdition -eq 'Desktop') { 'powershell' } else { 'pwsh' }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).ProviderPath
$script = Join-Path $PSScriptRoot 'New-TasksFromGaps.ps1'

$work = Join-Path ([IO.Path]::GetTempPath()) ('new-gap-tasks-selftest-' + [guid]::NewGuid().ToString('N'))
$board = Join-Path $work 'board'
$findings = Join-Path $work 'findings'
# Parents before children; removed in reverse, each only when empty.
$folders = @($work, $findings, $board) + @(
    'Tasks', 'Tasks/Backlog', 'Tasks/Doing', 'Tasks/Blocked', 'Tasks/Deferred', 'Tasks/Done', 'Tasks/Done/2026-01-01_0000',
    '.claude', '.claude/skills', '.claude/skills/task-board' | ForEach-Object { Join-Path $board $_ })
$made = New-Object System.Collections.Generic.List[string]
$failed = 0

function New-TestFile([string] $Path, [string] $Text) {
    [IO.File]::WriteAllText($Path, $Text, $Utf8NoBom)
    $made.Add($Path)
}

function Test-Check([string] $Name, [bool] $Passed, [string] $Detail = '') {
    if ($Passed) { Write-Output "PASS $Name" }
    else { $script:failed++; Write-Output "FAIL $Name $Detail" }
}

function Add-Finding([string] $FindingId, [string] $Status = 'open', [string] $Tasks = '', [string] $Severity = 'Medium',
    [string] $Area = 'behaviour', [string] $Title = '') {
    if (-not $Title) { $Title = "Sample gap $FindingId" }
    $text = [IO.File]::ReadAllText((Join-Path $repo 'Gap/Findings/FINDING-TEMPLATE.md')).Replace("`r`n", "`n")
    $task = if ($Tasks) { @($Tasks -split ', ')[-1] } else { 'none' }
    $text = $text.Replace('GF-0000', $FindingId).Replace('One line naming the cause', $Title)
    $text = $text.Replace('area: behaviour', "area: $Area").Replace('severity: Medium', "severity: $Severity")
    $text = $text.Replace('status: open', "status: $Status").Replace('task: none', "task: $task")
    $text = $text -replace '(?m)^tasks:$', "tasks: $Tasks"
    $text = $text.Replace('platforms: win-x64', 'platforms: win-x64, linux-x64').Replace('How to close the gap.', 'A fix that costs $1 and $0.')
    New-TestFile (Join-Path $findings "$FindingId-sample.md") $text
}

function Add-Task([string] $Folder, [string] $TaskId, [string] $Title) {
    New-TestFile (Join-Path $board "Tasks/$Folder/$TaskId-sample.md") "---`nid: $TaskId`ntitle: $Title`n---`n"
}

function Read-FindingText([string] $FindingId) {
    return [IO.File]::ReadAllText((Join-Path $findings "$FindingId-sample.md"))
}

# The tasks the script filed: the backlog files the test did not make.
function Get-FiledFiles {
    return @([IO.Directory]::GetFiles((Join-Path $board 'Tasks/Backlog')) | Where-Object { $made -notcontains (Join-Path $board "Tasks/Backlog/$(Split-Path $_ -Leaf)") })
}

function Get-FiledText([string] $FindingId) {
    $hits = @(Get-FiledFiles | ForEach-Object { [IO.File]::ReadAllText($_) } | Where-Object { $_ -match "(?m)^title: (Re-c|C)lose ${FindingId}:" })
    if ($hits.Count -eq 1) { return $hits[0] }
    return ''
}

# Every file's path and content, to show that a run changed nothing.
function Get-Snapshot {
    return (@([IO.Directory]::GetFiles($work, '*', 'AllDirectories')) | Sort-Object |
        ForEach-Object { "$_`n$([IO.File]::ReadAllText($_))" }) -join "`n"
}

function Invoke-Script([string[]] $Arguments) {
    $ErrorActionPreference = 'Continue'
    $output = & $PowerShellExe -NoProfile -ExecutionPolicy Bypass -File $script -FindingsFolder $findings -BoardRoot $board @Arguments 2>&1 |
        ForEach-Object { "$_" }
    return [pscustomobject]@{ Exit = $LASTEXITCODE; Output = ($output -join "`n") }
}

try {
    foreach ($folder in $folders) { [void][IO.Directory]::CreateDirectory($folder) }
    foreach ($name in 'task-board.ps1', 'TASK-TEMPLATE.md') {
        New-TestFile (Join-Path $board ".claude/skills/task-board/$name") ([IO.File]::ReadAllText((Join-Path $repo ".claude/skills/task-board/$name")))
    }
    Add-Task 'Done' 'BL-001' 'Close GF-0004: earlier'
    Add-Task 'Done/2026-01-01_0000' 'BL-002' 'Re-close GF-0004: earlier again'
    Add-Task 'Backlog' 'BL-003' 'Waiting'
    Add-Task 'Doing' 'BL-004' 'Being worked'
    Add-Task 'Blocked' 'BL-005' 'Stuck'
    Add-Task 'Deferred' 'BL-006' 'Parked'
    Add-Task 'Backlog' 'BL-007' 'Close GF-0009: filed, never recorded'

    Add-Finding 'GF-0001' -Severity 'Critical' -Area 'protocols' -Title 'A "quoted word" for <scheme>'
    Add-Finding 'GF-0002' -Status 'rejected'
    Add-Finding 'GF-0003' -Status 'closed'
    Add-Finding 'GF-0004' -Tasks 'BL-001, BL-002' -Severity 'Low'
    Add-Finding 'GF-0005' -Tasks 'BL-003'
    Add-Finding 'GF-0006' -Tasks 'BL-001, BL-004'
    Add-Finding 'GF-0007' -Tasks 'BL-005'
    Add-Finding 'GF-0008' -Tasks 'BL-006'
    Add-Finding 'GF-0009'
    Add-Finding 'GF-0010' -Tasks 'BL-900'
    Add-Finding 'GF-0011'

    $before = Get-Snapshot
    $run = Invoke-Script @('-WhatIf')
    Test-Check '-WhatIf lists what would be filed' ($run.Exit -eq 0 -and $run.Output -match 'would file: Close GF-0001' -and $run.Output -match 'would file: Re-close GF-0004' -and $run.Output -match 'would record BL-007 for GF-0009' -and $run.Output -notmatch 'GF-000[235678]:') $run.Output
    Test-Check '-WhatIf changes no file' ((Get-Snapshot) -ceq $before)

    foreach ($bad in 'GF-0001,GF-2', 'GF-0001,GF-9999') {
        $run = Invoke-Script @('-Id', $bad)
        Test-Check "-Id $bad stops with a non-zero exit and no change" ($run.Exit -ne 0 -and (Get-Snapshot) -ceq $before) "exit $($run.Exit): $($run.Output)"
    }

    $run = Invoke-Script @('-Id', 'GF-0001,GF-0002')
    Test-Check '-Id limits the run to the findings named' ($run.Exit -eq 0 -and @(Get-FiledFiles).Count -eq 1) $run.Output

    $task = Get-FiledText 'GF-0001'
    $taskId = [regex]::Match($task, '(?m)^id: (BL-\d+)').Groups[1].Value
    Test-Check 'the task is titled "Close GF-####: <title>"' ($task -match '(?m)^title: Close GF-0001: A "quoted word" for <scheme>\r?$') $task
    Test-Check 'the finding''s task, tasks and Log name it' ($taskId -and (Read-FindingText 'GF-0001') -match "(?m)^task: $taskId\r?\ntasks: $taskId\r?$" -and (Read-FindingText 'GF-0001') -match "Filed $taskId\.") (Read-FindingText 'GF-0001')
    Test-Check 'a Critical protocols finding is priority High, pipeline protocol, with no touches' ($task -match '(?m)^priority: High\r?$' -and $task -match '(?m)^pipeline: protocol\r?$' -and $task -match '(?m)^touches: \[\]\r?$') $task
    Test-Check 'the task carries the suggestion and items, with no template comment left' ($task -match 'costs \$1 and \$0\.' -and $task -match '- \[ \] `libtest` measures `match` on win-x64, linux-x64' -and $task -notmatch '<!--' -and $task -match '## Notes') $task

    $run = Invoke-Script @()
    Test-Check 'the full run files the rest' ($run.Exit -eq 0 -and $run.Output -match 'tasks filed: 2' -and $run.Output -match 'nothing filed for GF-0010') $run.Output
    $again = Get-FiledText 'GF-0004'
    $againId = [regex]::Match($again, '(?m)^id: (BL-\d+)').Groups[1].Value
    Test-Check 'a finding whose tasks are all Done gets "Re-close GF-####", Low feature' ($again -match '(?m)^title: Re-close GF-0004:' -and $again -match '(?m)^priority: Low\r?$' -and $again -match '(?m)^pipeline: feature\r?$') $again
    Test-Check 'the new ID is appended to tasks' ((Read-FindingText 'GF-0004') -match "(?m)^task: $againId\r?\ntasks: BL-001, BL-002, $againId\r?$") (Read-FindingText 'GF-0004')
    Test-Check 'a Medium finding is priority Normal' ((Get-FiledText 'GF-0011') -match '(?m)^priority: Normal\r?$')
    Test-Check 'an open task already on the board is recorded, not filed again' ((Read-FindingText 'GF-0009') -match '(?m)^task: BL-007\r?\ntasks: BL-007\r?$' -and -not (Get-FiledText 'GF-0009'))

    $untouched = @('GF-0002', 'GF-0003', 'GF-0005', 'GF-0006', 'GF-0007', 'GF-0008', 'GF-0010' | Where-Object { $before.IndexOf((Read-FindingText $_), [StringComparison]::Ordinal) -lt 0 })
    Test-Check 'rejected, closed, open-task and missing-task findings are unchanged and get nothing' ($untouched.Count -eq 0 -and @(Get-FiledFiles).Count -eq 3) ($untouched -join ', ')

    $before = Get-Snapshot
    $run = Invoke-Script @()
    Test-Check 'a second run files nothing and changes nothing' ($run.Exit -eq 0 -and $run.Output -match 'tasks filed: 0' -and (Get-Snapshot) -ceq $before) $run.Output
}
finally {
    # The tasks the script filed, each by the full path the backlog folder lists.
    if ([IO.Directory]::Exists((Join-Path $board 'Tasks/Backlog'))) {
        foreach ($file in (Get-FiledFiles)) { [IO.File]::Delete($file) }
    }
    foreach ($file in $made) { if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) } }
    for ($i = $folders.Count - 1; $i -ge 0; $i--) {
        try { if ([IO.Directory]::Exists($folders[$i])) { [IO.Directory]::Delete($folders[$i]) } }
        catch { Write-Warning "Left $($folders[$i]): $($_.Exception.Message)" }
    }
}

if ($failed) { Write-Output "$failed check(s) failed."; exit 1 }
Write-Output 'All checks passed.'
exit 0
