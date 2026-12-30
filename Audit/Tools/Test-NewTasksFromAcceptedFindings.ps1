<#
.SYNOPSIS
    Self-test of New-TasksFromAcceptedFindings.ps1 on a throwaway board and findings folder.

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
$script = Join-Path $PSScriptRoot 'New-TasksFromAcceptedFindings.ps1'

$work = Join-Path ([IO.Path]::GetTempPath()) ('new-tasks-selftest-' + [guid]::NewGuid().ToString('N'))
$board = Join-Path $work 'board'
$findings = Join-Path $work 'findings'
# Parents before children; removed in reverse, each only when empty.
$folders = @($work, $findings, $board) + @(
    'Tasks', 'Tasks/Backlog', 'Tasks/Doing', 'Tasks/Done', '.claude', '.claude/skills', '.claude/skills/task-board',
    'Protocols', 'Protocols/Surl.Sample.UnitLibrary' | ForEach-Object { Join-Path $board $_ })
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

function Add-Finding([string] $FindingId, [string] $Status, [string] $Task, [string] $Severity = 'Medium',
    [string] $Auditor = 'quality', [string] $Title = '', [string] $Location = 'Protocols/Surl.Sample.UnitLibrary/Sample.cs:3') {
    if (-not $Title) { $Title = "Sample defect $FindingId" }
    $text = [IO.File]::ReadAllText((Join-Path $repo 'Audit/Findings/FINDING-TEMPLATE.md'))
    $values = @{
        ID = $FindingId; TITLE = $Title; AUDITOR = $Auditor; SEVERITY = $Severity; KEY = "k:$FindingId"
        FOUND = '2026-01-01'; FOUND_AT = 'abc'; SCORECARD = 's.md'; SUMMARY = 'summary'; LOCATION = $Location
        EVIDENCE = 'The evidence costs $1 and $0.'; REPRODUCTION_COMMAND = 'Select-String sample'
        REPRODUCTION_EXPECTED = 'expected'; REPRODUCTION_ACTUAL = 'actual'
    }
    foreach ($name in $values.Keys) { $text = $text.Replace("{{$name}}", $values[$name]) }
    $text = $text.Replace('status: proposed', "status: $Status").Replace('task: none', "task: $Task")
    New-TestFile (Join-Path $findings "$FindingId-sample.md") $text
}

function Read-FindingText([string] $FindingId) {
    return [IO.File]::ReadAllText((Join-Path $findings "$FindingId-sample.md"))
}

function Get-TaskFiles {
    return @([IO.Directory]::GetFiles((Join-Path $board 'Tasks/Backlog')))
}

function Get-TaskText([string] $FindingId) {
    $hits = @(Get-TaskFiles | ForEach-Object { [IO.File]::ReadAllText($_) } | Where-Object { $_ -match "(?m)^title: Fix ${FindingId}:" })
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
    New-TestFile (Join-Path $board 'Protocols/Surl.Sample.UnitLibrary/Sample.cs') '// sample'
    New-TestFile (Join-Path $board 'Tasks/Done/BL-007-earlier.md') "---`nid: BL-007`ntitle: Fix AF-0008: earlier`n---`n"

    Add-Finding 'AF-0001' 'accepted' 'none' 'Critical' 'security' 'A "quoted word" in a title'
    Add-Finding 'AF-0002' 'accepted' 'BL-900'
    Add-Finding 'AF-0003' 'proposed' 'none'
    Add-Finding 'AF-0004' 'deferred' 'none'
    Add-Finding 'AF-0005' 'blocked' 'none'
    Add-Finding 'AF-0006' 'rejected' 'none'
    Add-Finding 'AF-0007' 'closed' 'none'
    Add-Finding 'AF-0008' 'accepted' 'none'
    Add-Finding 'AF-0009' 'accepted' 'none' 'Medium' 'truthfulness' '' 'Protocols/Surl.Sample.UnitLibrary/Gone.cs:9'
    Add-Finding 'AF-0010' 'accepted' 'none' 'Low' 'process' '' 'the shift logs'

    $before = Get-Snapshot
    $run = Invoke-Script @('-WhatIf')
    Test-Check '-WhatIf lists what would be filed' ($run.Exit -eq 0 -and $run.Output -match 'would file: Fix AF-0001' -and $run.Output -match 'would record BL-007 for AF-0008' -and $run.Output -notmatch 'AF-000[2-7]') $run.Output
    Test-Check '-WhatIf changes no file' ((Get-Snapshot) -ceq $before)

    foreach ($bad in 'AF-0001,AF-2', 'AF-0001,AF-9999') {
        $run = Invoke-Script @('-Id', $bad)
        Test-Check "-Id $bad stops with a non-zero exit and no change" ($run.Exit -ne 0 -and (Get-Snapshot) -ceq $before) "exit $($run.Exit): $($run.Output)"
    }

    $run = Invoke-Script @('-Id', 'AF-0001,AF-0003')
    Test-Check '-Id limits the run to the findings named' ($run.Exit -eq 0 -and @(Get-TaskFiles).Count -eq 1) $run.Output
    Test-Check '-Id leaves an accepted finding it does not name' ((Read-FindingText 'AF-0009') -match '(?m)^task: none\r?$')

    $task = Get-TaskText 'AF-0001'
    $taskId = [regex]::Match($task, '(?m)^id: (BL-\d+)').Groups[1].Value
    Test-Check 'the task is titled "Fix AF-####: <title>"' ($task -match '(?m)^title: Fix AF-0001: A "quoted word" in a title\r?$')
    Test-Check 'the finding''s task and tasks name it' ($taskId -and (Read-FindingText 'AF-0001') -match "(?m)^task: $taskId\r?\ntasks: $taskId\r?$") (Read-FindingText 'AF-0001')
    Test-Check 'a Critical security finding is priority High, pipeline feature' ($task -match '(?m)^priority: High\r?$' -and $task -match '(?m)^pipeline: feature\r?$')
    Test-Check 'the task touches the file the location names' ($task -match '(?m)^touches: \[Protocols/Surl\.Sample\.UnitLibrary/Sample\.cs\]\r?$')
    Test-Check 'the task carries the evidence and reproduction, with no template comment left' ($task -match 'costs \$1 and \$0\.' -and $task -match 'Select-String sample' -and $task -notmatch '<!--')

    $run = Invoke-Script @()
    Test-Check 'the full run succeeds' ($run.Exit -eq 0 -and $run.Output -match 'tasks filed: 2') $run.Output
    $docs = Get-TaskText 'AF-0009'
    Test-Check 'a Medium truthfulness finding is Normal docs, touching the project of a missing file' ($docs -match '(?m)^priority: Normal\r?$' -and $docs -match '(?m)^pipeline: docs\r?$' -and $docs -match '(?m)^touches: \[Protocols/Surl\.Sample\.UnitLibrary\]\r?$') $docs
    $process = Get-TaskText 'AF-0010'
    Test-Check 'a Low process finding is Low direct, with no touches' ($process -match '(?m)^priority: Low\r?$' -and $process -match '(?m)^pipeline: direct\r?$' -and $process -match '(?m)^touches: \[\]\r?$') $process
    Test-Check 'a task already on the board is recorded, not filed again' ((Read-FindingText 'AF-0008') -match '(?m)^task: BL-007\r?$' -and -not (Get-TaskText 'AF-0008'))

    $untouched = @('AF-0002', 'AF-0003', 'AF-0004', 'AF-0005', 'AF-0006', 'AF-0007' | Where-Object { $before.IndexOf((Read-FindingText $_), [StringComparison]::Ordinal) -lt 0 })
    Test-Check 'other statuses, and a finding with a task, are unchanged and get nothing' ($untouched.Count -eq 0 -and @(Get-TaskFiles).Count -eq 3) ($untouched -join ', ')

    $before = Get-Snapshot
    $run = Invoke-Script @()
    Test-Check 'a second run files nothing and changes nothing' ($run.Exit -eq 0 -and $run.Output -match 'tasks filed: 0' -and (Get-Snapshot) -ceq $before) $run.Output
}
finally {
    foreach ($file in $made) { if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) } }
    # The tasks the script filed, each by the full path the backlog folder lists.
    if ([IO.Directory]::Exists((Join-Path $board 'Tasks/Backlog'))) {
        foreach ($file in (Get-TaskFiles)) { [IO.File]::Delete($file) }
    }
    for ($i = $folders.Count - 1; $i -ge 0; $i--) {
        try { if ([IO.Directory]::Exists($folders[$i])) { [IO.Directory]::Delete($folders[$i]) } }
        catch { Write-Warning "Left $($folders[$i]): $($_.Exception.Message)" }
    }
}

if ($failed) { Write-Output "$failed check(s) failed."; exit 1 }
Write-Output 'All checks passed.'
exit 0
