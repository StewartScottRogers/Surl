<#
.SYNOPSIS
    Runs the task board and integration scripts against a throwaway repository and reports
    each check as "ok" or "FAIL". Exit 0 when every check passed, 1 otherwise.

.DESCRIPTION
    It never touches this repository's board, queue, lock or origin: it copies the scripts
    into a new temporary folder holding a main checkout, a worktree of it and a bare origin,
    and runs only those copies. Before the queue or the lock is used it asks the copy where
    they are, and stops unless that is inside the temporary folder. CLAUDE_PROJECT_DIR and
    the GIT_ location variables are cleared while it runs and put back afterwards.

    Each script runs in a new process of the PowerShell that runs this one, so running it
    with powershell checks Windows PowerShell 5.1 and running it with pwsh checks
    PowerShell 7, on any operating system. .github/workflows/board-scripts.yml does both.

    Test-AffectedProjects.ps1 is run here only for a change that affects no test project;
    the workflow runs it against a real test project of this repository.

    Keep this file ASCII only: Windows PowerShell 5.1 reads a script without a byte-order
    mark in the system code page.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .claude\skills\task-board\Test-BoardScripts.ps1

.EXAMPLE
    pwsh -NoProfile -File ./.claude/skills/task-board/Test-BoardScripts.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

# By name from PATH: a pwsh installed as a .NET tool runs as dotnet, so the process path will not do.
$shell = if ($PSVersionTable.PSEdition -eq 'Core') { 'pwsh' } else { 'powershell' }
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$base = Join-Path ([IO.Path]::GetTempPath()) ('surl board scripts ' + [guid]::NewGuid().ToString('N'))
$main = Join-Path $base 'main checkout'
$tree = Join-Path $base 'work tree'
$origin = Join-Path $base 'origin.git'
$skill = Join-Path (Join-Path '.claude' 'skills') 'task-board'
$utf8 = New-Object System.Text.UTF8Encoding $false
$script:failures = 0

function Assert-Check([bool] $Condition, [string] $Name, $Detail) {
    if ($Condition) { Write-Host "ok   $Name"; return }
    Write-Host "FAIL $Name"
    if ($Detail) { @($Detail) | ForEach-Object { Write-Host "     $_" } }
    $script:failures++
}

function Invoke-TestGit {
    $ErrorActionPreference = 'Continue'   # git writes progress to stderr
    $lines = @(& git -c user.name=selftest -c user.email=selftest@invalid -c commit.gpgsign=false @args 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) { throw "git $args failed: $lines" }
    return $lines
}

# Runs one of the copied scripts in the given checkout; returns its exit code and output.
function Invoke-Script([string] $Checkout, [string] $Script, [string[]] $Arguments) {
    $ErrorActionPreference = 'Continue'
    Push-Location -LiteralPath $Checkout
    try {
        $lines = @(& $shell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Checkout $Script) @Arguments 2>&1 |
                ForEach-Object { "$_" })
        return New-Object psobject -Property @{ Exit = $LASTEXITCODE; Lines = $lines; Text = ($lines -join "`n") }
    }
    finally { Pop-Location }
}

function Invoke-Board { Invoke-Script $main (Join-Path $skill 'task-board.ps1') $args }
function Invoke-Queue { Invoke-Script $tree (Join-Path $skill 'integrate-queue.ps1') $args }

function Write-Fixture([string] $Relative, [string] $Text) {
    $path = Join-Path $main $Relative
    New-Item -ItemType Directory -Force -Path (Split-Path $path -Parent) | Out-Null
    [IO.File]::WriteAllText($path, $Text, $utf8)
}

function New-FixtureRepository {
    New-Item -ItemType Directory -Force -Path (Join-Path $main $skill) | Out-Null
    foreach ($file in Get-ChildItem -LiteralPath $PSScriptRoot -File) {
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path (Join-Path $main $skill) $file.Name)
    }
    foreach ($name in 'Get-AffectedProjects.ps1', 'Test-AffectedProjects.ps1') {
        Copy-Item -LiteralPath (Join-Path $repository $name) -Destination (Join-Path $main $name)
    }
    foreach ($state in 'Backlog', 'Doing', 'Blocked', 'Deferred', 'Done') { Write-Fixture "Tasks/$state/.gitkeep" '' }
    Write-Fixture '.github/workflows/ci.yml' "name: CI`n"
    Write-Fixture 'Area/A.UnitLibrary/A.UnitLibrary.csproj' '<Project Sdk="Microsoft.NET.Sdk" />'
    Write-Fixture 'Area/A.UnitTests/A.UnitTests.csproj' '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\A.UnitLibrary\A.UnitLibrary.csproj" /></ItemGroup></Project>'

    Invoke-TestGit init -q --bare $origin | Out-Null
    Invoke-TestGit init -q $main | Out-Null
    foreach ($setting in @('user.name selftest', 'user.email selftest@invalid', 'commit.gpgsign false', 'core.autocrlf false')) {
        $key, $value = $setting -split ' '
        Invoke-TestGit -C $main config $key $value | Out-Null
    }
    Invoke-TestGit -C $main checkout -q -b factory/phase-1 | Out-Null
    Invoke-TestGit -C $main add . | Out-Null
    Invoke-TestGit -C $main commit -q -m fixture | Out-Null
    Invoke-TestGit -C $main remote add origin $origin | Out-Null
    Invoke-TestGit -C $main push -q origin factory/phase-1 | Out-Null
    Invoke-TestGit -C $main worktree add -q -b lane $tree | Out-Null
}

# Nothing below may use a queue or lock outside the temporary folder.
function Assert-QueueIsThrowaway {
    $answer = Invoke-Queue paths
    $folderName = Split-Path $base -Leaf
    $inside = @($answer.Lines | Where-Object { $_.Contains($folderName) -and $_.Contains('main checkout.lanes') })
    if ($answer.Exit -ne 0 -or $answer.Lines.Count -ne 2 -or $inside.Count -ne 2) {
        throw "the queue and lock are not inside the temporary folder, so nothing was run against them: $($answer.Text)"
    }
    Assert-Check $true 'the queue and lock are inside the temporary folder'
}

function Test-Queue {
    $selftest = Invoke-Queue selftest
    Assert-Check ($selftest.Exit -eq 0 -and $selftest.Text -match 'SELFTEST PASSED') 'integrate-queue selftest passes' $selftest.Lines

    $first = Invoke-Queue take -TaskId BL-001
    Start-Sleep -Milliseconds 20
    Invoke-Queue take -TaskId BL-002 | Out-Null
    Assert-Check ((Invoke-Queue turn -Ticket $first.Text).Text -eq 'YES') 'the oldest ticket has the turn'
    $list = Invoke-Queue list
    Assert-Check ($list.Lines.Count -eq 2 -and $list.Lines[0] -match '-BL-001  heartbeat \d+s ago') 'list shows the queue oldest first' $list.Lines
    Invoke-Queue remove -Ticket $first.Text | Out-Null
    Assert-Check ((Invoke-Queue list).Lines.Count -eq 1) 'remove takes a ticket out'

    $script = Join-Path (Join-Path $tree $skill) 'integrate-queue.ps1'
    $racers = @()
    foreach ($number in 1..8) {
        $out = Join-Path $base "race-$number.txt"
        $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}" acquire -TaskId BL-10{1}' -f $script, $number
        $process = Start-Process -FilePath $shell -ArgumentList $arguments -WorkingDirectory $tree -RedirectStandardOutput $out -PassThru
        $racers += New-Object psobject -Property @{ Process = $process; Out = $out; Id = "BL-10$number" }
    }
    $racers | ForEach-Object { $_.Process.WaitForExit() }
    $winners = @($racers | Where-Object { (Get-Content -LiteralPath $_.Out -Raw) -match '^ACQUIRED' })
    $refused = @($racers | Where-Object { (Get-Content -LiteralPath $_.Out -Raw) -match '^REFUSED' })
    Assert-Check ($winners.Count -eq 1 -and $refused.Count -eq 7) 'of eight acquires at once exactly one gets the lock' (
        $racers | ForEach-Object { "$($_.Id): $(Get-Content -LiteralPath $_.Out -Raw)" })
    $loser = Invoke-Queue release -TaskId BL-999
    Assert-Check ($loser.Exit -eq 3 -and $loser.Text -like 'REFUSED*') 'another task may not release the lock' $loser.Lines
    if ($winners.Count -eq 1) {
        $done = Invoke-Queue release -TaskId $winners[0].Id
        Assert-Check ($done.Exit -eq 0 -and $done.Text -eq "RELEASED by $($winners[0].Id)") 'the winner releases the lock' $done.Lines
    }
}

function Test-Board {
    $created = Invoke-Board new -Title 'First task' -Pipeline direct -Touches Area/A.UnitLibrary
    $firstFile = Join-Path (Join-Path 'Tasks' 'Backlog') 'BL-000-first-task.md'
    Assert-Check ($created.Exit -eq 0 -and $created.Text -eq "BL-000  $firstFile") 'new files a task and prints its path' $created.Lines
    Invoke-Board new -Title 'Second task' -DependsOn BL-000 | Out-Null
    $status = Invoke-Board status
    Assert-Check ($status.Text -match 'BL-001 .*waiting on BL-000') 'status shows what a task waits on' $status.Lines
    $next = Invoke-Board next
    Assert-Check ($next.Text -eq "BL-000  pipeline: direct  $firstFile" -and (Test-Path -LiteralPath (Join-Path $main $firstFile))) 'next names a file that exists' $next.Lines
    Assert-Check ((Invoke-Board capacity).Text -match '^Capacity 1: 0 in Doing') 'capacity counts the ready task'

    $claimed = Invoke-Board move -Id BL-000 -To Doing
    $doingFile = Join-Path (Join-Path 'Tasks' 'Doing') 'BL-000-first-task.md'
    Assert-Check ($claimed.Exit -eq 0 -and $claimed.Text -eq "BL-000  Backlog -> Doing  $doingFile") 'move claims a task' $claimed.Lines
    $early = Invoke-Board move -Id BL-000 -To Done -Reason 'done'
    Assert-Check ($early.Exit -ne 0 -and (Test-Path -LiteralPath (Join-Path $main $doingFile))) 'Done is refused while a box is unticked' $early.Lines

    Invoke-TestGit -C $main add . | Out-Null
    Invoke-TestGit -C $main commit -q -m claim | Out-Null
    Invoke-TestGit -C $main push -q origin factory/phase-1 | Out-Null
    Test-PublishedBoard

    $path = Join-Path $main $doingFile
    $text = [IO.File]::ReadAllText($path, $utf8)
    [IO.File]::WriteAllText($path, $text.Replace('- [ ]', '- [x]'), $utf8)
    $finished = Invoke-Board move -Id BL-000 -To Done -Reason 'it works'
    Assert-Check ($finished.Exit -eq 0) 'move finishes a task' $finished.Lines

    Write-Fixture 'Tasks/Backlog/BL-001-a-duplicate.md' "---`nid: BL-001`ntitle: A duplicate`nassignee: Claude`ndepends-on: []`n---`n# BL-001`n"
    $deduped = Invoke-Board dedupe -Since origin/factory/phase-1
    Assert-Check ($deduped.Exit -eq 0 -and $deduped.Text -match 'BL-001 -> BL-002') 'dedupe renumbers a duplicate ID' $deduped.Lines
    $archived = Invoke-Board archive -OlderThanDays 0
    Assert-Check ($archived.Exit -eq 0 -and $archived.Text -match '^Archived 1 task\(s\) to Tasks') 'archive files the finished task' $archived.Lines

    $admin = Join-Path $skill 'task-admin.ps1'
    $shown = Invoke-Script $main $admin @('show', '-Id', 'BL-001')
    $shownFile = Join-Path (Join-Path 'Tasks' 'Backlog') 'BL-001-second-task.md'
    Assert-Check ($shown.Exit -eq 0 -and $shown.Text.Contains($shownFile)) 'task-admin shows a task and its path' $shown.Lines
    $report = Invoke-Script $main $admin @('report')
    Assert-Check ($report.Exit -eq 0 -and $report.Text -match 'By state:') 'task-admin reports the board' $report.Lines
    $checked = Invoke-Script $main $admin @('check')
    Assert-Check ($checked.Exit -eq 0 -and $checked.Text -match 'Checked 3 task') 'task-admin checks the board' $checked.Lines
}

function Test-PublishedBoard {
    $published = Invoke-Script $main (Join-Path $skill 'publish-board.ps1') @('-Id', 'BL-000', '-Step', 'checking the board')
    Assert-Check ($published.Exit -eq 0 -and $published.Text -match 'board: 1 lane') 'publish-board publishes' $published.Lines
    $json = (Invoke-TestGit -C $origin show board:status.json) -join "`n" | ConvertFrom-Json
    $lane = @($json.lanes)[0]
    Assert-Check ($lane.task -eq 'BL-000' -and $lane.title -eq 'First task' -and $lane.step -like 'checking the board (since *') 'the published status names the task and step' $lane
}

function Test-Dispatch {
    $dispatch = Join-Path $skill 'dispatch-workflow.ps1'
    $dry = Invoke-Script $main $dispatch @('-Id', 'BL-000', '-Workflow', 'ci', '-Ref', 'factory/phase-1', '-DryRun')
    Assert-Check ($dry.Exit -eq 0 -and $dry.Text -match 'dry-run: gh workflow run ci --ref factory/phase-1') 'dispatch-workflow dry run passes its guards' $dry.Lines
    $master = Invoke-Script $main $dispatch @('-Id', 'BL-000', '-Workflow', 'ci', '-Ref', 'master', '-DryRun')
    Assert-Check ($master.Exit -eq 2) 'dispatch-workflow refuses master with exit 2' $master.Lines
    $unpushed = Invoke-Script $main $dispatch @('-Id', 'BL-000', '-Workflow', 'ci', '-Ref', 'factory/absent', '-DryRun')
    Assert-Check ($unpushed.Exit -eq 4) 'dispatch-workflow refuses a ref that is not pushed with exit 4' $unpushed.Lines
}

function Test-Affected {
    $start = @(Invoke-TestGit -C $main rev-parse HEAD)[0]
    Write-Fixture 'Area/A.UnitLibrary/Changed.cs' '// changed'
    Invoke-TestGit -C $main add . | Out-Null
    Invoke-TestGit -C $main commit -q -m library | Out-Null
    $library = Invoke-Script $main 'Get-AffectedProjects.ps1' @('-From', $start)
    Assert-Check ($library.Exit -eq 0 -and $library.Text -match '1 changed project\(s\), 2 affected of 2' -and
        $library.Lines -contains 'Area/A.UnitTests/A.UnitTests.csproj') 'a changed library affects its tests' $library.Lines

    $start = @(Invoke-TestGit -C $main rev-parse HEAD)[0]
    Write-Fixture 'README.md' 'changed'
    Invoke-TestGit -C $main add . | Out-Null
    Invoke-TestGit -C $main commit -q -m document | Out-Null
    $document = Invoke-Script $main 'Test-AffectedProjects.ps1' @('-From', $start)
    Assert-Check ($document.Exit -eq 0 -and $document.Text -match 'TESTS PASSED: 0 test project') 'a changed document runs no tests and passes' $document.Lines
}

$saved = @{}
foreach ($name in 'CLAUDE_PROJECT_DIR', 'GIT_DIR', 'GIT_WORK_TREE', 'GIT_COMMON_DIR') {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name)
    if (Test-Path "env:$name") { Remove-Item "env:$name" }
}
try {
    Write-Host "Task board scripts, PowerShell $($PSVersionTable.PSVersion)"
    New-FixtureRepository
    Assert-QueueIsThrowaway
    Test-Queue
    Test-Board
    Test-Dispatch
    Test-Affected
}
finally {
    foreach ($name in $saved.Keys) { if ($saved[$name]) { Set-Item "env:$name" $saved[$name] } }
    if (Test-Path -LiteralPath $base) { Remove-Item -LiteralPath $base -Recurse -Force }
}

if ($script:failures -gt 0) { Write-Host "BOARD SCRIPT CHECKS FAILED ($($script:failures))"; exit 1 }
Write-Host 'BOARD SCRIPT CHECKS PASSED'
exit 0
