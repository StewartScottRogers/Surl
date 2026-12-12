# Publishes the board branch's status.json (ADR-0029 schema 1) from the task board as it
# stands on origin/factory/phase-1: one lane object per task in Tasks/Doing. The Claude Code
# coordinator runs it after each claim or landing, since subagent lanes write no heartbeat
# files and RunDarkFactory.ps1 no longer runs (CLAUDE.md, Dark factory). Force-pushing the
# board branch needs no confirmation (CLAUDE.md, third standing exception).
param([string]$Ref = 'origin/factory/phase-1')

$ErrorActionPreference = 'Stop'
$root = (git rev-parse --show-toplevel).Trim()
git -C $root fetch -q origin factory/phase-1 2>&1 | Out-Null
$stamp = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')

$lanes = @()
$number = 0
foreach ($path in @(git -C $root ls-tree --name-only "$Ref" 'Tasks/Doing/')) {
    if ($path -notmatch '/(BL-\d+)-[^/]+\.md$') { continue }
    $id = $Matches[1]
    $text = (git -C $root show "${Ref}:$path") -join "`n"
    $title = if ($text -match '(?m)^title:\s*(.+)$') { $Matches[1].Trim() } else { $id }
    $claimedAt = "$(git -C $root log -1 --format=%cI "$Ref" -- $path)".Trim()
    $number++
    $lanes += [pscustomobject][ordered]@{
        lane = $number
        task = $id
        title = $title
        phase = 'run'
        step = 'subagent'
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
$utf8 = New-Object System.Text.UTF8Encoding $false
$file = Join-Path ([IO.Path]::GetTempPath()) "SurlBoardStatus-$PID.json"
$treeFile = "$file.tree"
try {
    [IO.File]::WriteAllText($file, $json, $utf8)
    $blob = "$(git -C $root hash-object -w -- $file)".Trim()
    [IO.File]::WriteAllText($treeFile, "100644 blob $blob`tstatus.json`n", $utf8)
    $tree = "$(cmd /s /c ('git -C "{0}" mktree < "{1}"' -f $root, $treeFile))".Trim()
} finally { Remove-Item $file, $treeFile -ErrorAction SilentlyContinue }
$commit = "$(git -C $root commit-tree $tree -m "chore(board): lane status $stamp")".Trim()
git -C $root push -q --force origin "${commit}:refs/heads/board" 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "git push exited $LASTEXITCODE" }
"board: $($lanes.Count) lane(s) published at $stamp"
