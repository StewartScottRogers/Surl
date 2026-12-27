# Publishes the board branch's status.json (ADR-0029 schema 1, Amendment 1) from the task board as
# it stands on origin/factory/phase-1: one lane object per task in Tasks/Doing. Force-pushing the
# board branch needs no confirmation (CLAUDE.md, third standing exception).
#
#   publish-board.ps1                          Publish now: after every claim, move or landing.
#   publish-board.ps1 -Id BL-1 -Step "<text>"  Record what is being done on a task in Doing, then
#                                              publish. Works from the main checkout or a worktree.
#   publish-board.ps1 -Watch                   Republish every -EveryMinutes for -ForMinutes, then
#                                              exit; prints only failures. The coordinator runs it
#                                              in the background and starts it again when it exits.
#
# A step is a text file, <main checkout>.lanes\steps\<ID>.txt, which goes once its task leaves Doing.
# heartbeatAt is the time of publishing: it says the coordinating session is alive, not that a lane
# has made progress. The step's own start time, shown with the step, says that.
param(
    [string]$Ref = 'origin/factory/phase-1',
    [string]$Id,
    [string]$Step,
    [switch]$Watch,
    [int]$EveryMinutes = 4,
    [int]$ForMinutes = 120
)

$ErrorActionPreference = 'Stop'
$root = (git rev-parse --show-toplevel).Trim()
$queueFolder = @(& (Join-Path $PSScriptRoot 'integrate-queue.ps1') paths)[0]
$stepsFolder = Join-Path (Split-Path $queueFolder -Parent) 'steps'
$utf8 = New-Object System.Text.UTF8Encoding $false

function Update-FactoryBranch {
    git -C $root fetch -q origin factory/phase-1 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "git fetch exited $LASTEXITCODE" }
}

# The recorded step and when it began, or a plain statement that none was recorded.
function Get-StepText([string]$TaskId) {
    $file = Join-Path $stepsFolder "$TaskId.txt"
    if (-not (Test-Path -LiteralPath $file)) { return 'no step recorded' }
    $since = (Get-Item -LiteralPath $file).LastWriteTimeUtc.ToString('yyyy-MM-dd HH:mm')
    return "$([IO.File]::ReadAllText($file, $utf8).Trim()) (since $since UTC)"
}

# Deletes the step file of every task that is no longer in Doing.
function Clear-FinishedSteps([string[]]$DoingIds) {
    if (-not (Test-Path -LiteralPath $stepsFolder)) { return }
    foreach ($file in Get-ChildItem -LiteralPath $stepsFolder -File) {
        if ($file.Name -match '^(BL-\d+)\.txt$' -and $DoingIds -notcontains $Matches[1]) { $file.Delete() }
    }
}

function Publish-Board {
    Update-FactoryBranch
    $stamp = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')

    $lanes = @()
    $number = 0
    foreach ($path in @(git -C $root ls-tree --name-only "$Ref" 'Tasks/Doing/')) {
        if ($path -notmatch '/(BL-\d+)-[^/]+\.md$') { continue }
        $taskId = $Matches[1]
        $text = (git -C $root show "${Ref}:$path") -join "`n"
        $title = if ($text -match '(?m)^title:\s*(.+)$') { $Matches[1].Trim() } else { $taskId }
        # The commit that put the file in Doing, not a later edit of it.
        $claimedAt = "$(git -C $root log -1 --no-renames --diff-filter=A --format=%cI "$Ref" -- $path)".Trim()
        $number++
        $lanes += [pscustomobject][ordered]@{
            lane = $number
            task = $taskId
            title = $title
            phase = 'run'
            step = Get-StepText $taskId
            taskStartedAt = $(if ($claimedAt) { ([datetime]$claimedAt).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ') } else { $stamp })
            heartbeatAt = $stamp
        }
    }

    $json = [pscustomobject][ordered]@{
        schema = 1
        shift = 'claude-subagents'
        branch = 'factory/phase-1'
        state = 'running'
        publishedAt = $stamp
        autoLanes = $null
        lanes = $lanes
    } | ConvertTo-Json -Depth 4

    # Plumbing only, nothing piped to git, so the checkout's index and working tree never change.
    $file = Join-Path ([IO.Path]::GetTempPath()) "SurlBoardStatus-$PID.json"
    $treeFile = "$file.tree"
    try {
        [IO.File]::WriteAllText($file, $json, $utf8)
        $blob = "$(git -C $root hash-object -w -- $file)".Trim()
        [IO.File]::WriteAllText($treeFile, "100644 blob $blob`tstatus.json`n", $utf8)
        # mktree reads a file redirected by the system shell, which on Linux and macOS is sh, not cmd.
        if ($env:OS -eq 'Windows_NT') { $tree = "$(cmd /s /c ('git -C "{0}" mktree < "{1}"' -f $root, $treeFile))".Trim() }
        else { $tree = "$(sh -c 'git -C "$1" mktree < "$2"' sh $root $treeFile)".Trim() }
    } finally { [IO.File]::Delete($file); [IO.File]::Delete($treeFile) }
    $commit = "$(git -C $root commit-tree $tree -m "chore(board): lane status $stamp")".Trim()
    git -C $root push -q --force origin "${commit}:refs/heads/board" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "git push exited $LASTEXITCODE" }
    Clear-FinishedSteps @($lanes | ForEach-Object { $_.task })
    "board: $($lanes.Count) lane(s) published at $stamp"
}

if ($Id -or $Step) {
    if ($Id -notmatch '^BL-\d+$' -or -not $Step.Trim()) { throw 'recording a step needs both -Id BL-<number> and -Step "<text>"' }
    Update-FactoryBranch
    $inDoing = @(git -C $root ls-tree --name-only "$Ref" 'Tasks/Doing/') | Where-Object { $_ -like "Tasks/Doing/$Id-*" }
    if (-not $inDoing) { throw "$Id is not in Doing on $Ref" }
    New-Item -ItemType Directory -Force -Path $stepsFolder | Out-Null
    [IO.File]::WriteAllText((Join-Path $stepsFolder "$Id.txt"), $Step.Trim(), $utf8)
}

if (-not $Watch) { Publish-Board; return }

$until = (Get-Date).AddMinutes($ForMinutes)
while ((Get-Date) -lt $until) {
    try { Publish-Board | Out-Null } catch { "board: not published, trying again in $EveryMinutes min: $_" }
    Start-Sleep -Seconds (60 * $EveryMinutes)
}
"board: watch ended after $ForMinutes min; start it again while the session works the board"
