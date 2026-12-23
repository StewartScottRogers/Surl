<#
.SYNOPSIS
    Reports what would be lost by retiring this computer: everything about this checkout of
    Surl that may exist nowhere else (ADR-0231, decision 6). See
    Documentation/Wiki/New-Computer.md, "Retiring a computer".

.DESCRIPTION
    It only reads: it deletes, drops, pushes, commits, prunes, fetches and changes nothing.
    It asks origin which branches and tags it has with "git ls-remote", which writes
    nothing, so the answer does not rest on remote-tracking refs that may be old. A commit
    origin has but this clone has never fetched cannot be compared, so run
    "git fetch origin --tags" first.

    It looks at the main checkout and every worktree of it, wherever it is run from, and
    reports, each with its count:

      uncommitted and untracked files
      a merge, rebase, cherry-pick, revert or bisect left half done
      commits on no branch or tag of origin, split by whether "git cherry" finds the same
        patch on origin's master
      stashes, split by whether every task the stash names is in Tasks/Done
      tags origin lacks, or has as something else
      tasks in Tasks/Doing
      the integrate lock and its queue tickets
      ignored files, which git never carries, by name, leaving out bin, obj, .vs and TestResults; data/
        is named and never opened
      files in the folders beside the checkout, such as <checkout>.lanes
      Claude's memory notes and .claude/settings.local.json

    Exit 0: none of these was found. Exit 1: something needs a decision, or something could
    not be checked. Every item of every kind above counts. Finished worktrees that hold
    nothing uncommitted or ignored do not count, and neither does <checkout>.logs.

    "Its task is Done" and "its patch is on master" are evidence, not proof, that a stash or
    commit is not needed.

    Not looked for: commits no ref names (a dropped stash, a deleted branch), files marked
    assume-unchanged or skip-worktree, the repository's own git settings and hooks, and
    anything outside the folders above.

    No file content, email address, token or user profile path is printed, so the output
    can be pasted in public. Names of files, branches, stashes and commit subjects are.

    It runs in Windows PowerShell 5.1 and in PowerShell 7.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-ReadyToRetire.ps1
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:counted = New-Object System.Collections.Generic.List[string]
$userProfilePath = [Environment]::GetFolderPath('UserProfile')
# A failure must not read as "nothing to decide", nor print a path in full.
trap { Write-Line "The check did not finish: $_ (line $($_.InvocationInfo.ScriptLineNumber))"; exit 1 }

# --- Output ---------------------------------------------------------------------------------

# Takes personal details and secrets out of a line before it is printed.
function Hide-PrivateDetails([string] $text) {
    if ($userProfilePath) {
        foreach ($form in $userProfilePath, $userProfilePath.Replace('\', '/'), ($userProfilePath -replace '[^A-Za-z0-9]', '-')) {
            $text = $text -replace [regex]::Escape($form), '~'
        }
    }
    $text = $text -replace '(?i)\b[A-Z]:[\\/]Users[\\/][^\\/"'']+', '~'
    $text = $text -replace '(?<![\w.~-])/(home|Users)/[^/\s"'']+', '~'
    $text = $text -replace '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}', '<email>'
    return $text -replace '\b(gh[pousr]_[A-Za-z0-9]{16,}|github_pat_[A-Za-z0-9_]{20,}|sk-[A-Za-z0-9_-]{16,})', '<token>'
}

function Write-Line([string] $text = '') {
    Write-Host (Hide-PrivateDetails $text)
}

# A heading with the count of one kind of thing; a count above zero needs a decision.
function Write-Kind([string] $kind, [int] $count, [string] $show) {
    Write-Line ''
    Write-Line "$($kind): $count"
    if ($count -gt 0) {
        $script:counted.Add("$kind ($count)")
        if ($show) { Write-Line "  to look: $show" }
    }
}

# --- Git ------------------------------------------------------------------------------------

function Format-ProcessArgument([string] $argument) {
    if ($argument -ne '' -and $argument -notmatch '[\s"]') { return $argument }
    $escaped = $argument -replace '(\\*)"', '$1$1\"'
    $escaped = $escaped -replace '(\\+)$', '$1$1'
    return '"' + $escaped + '"'
}

function New-GitJob([string] $folder, [string[]] $arguments, [string[]] $standardInput = @()) {
    return @{ Folder = $folder; Arguments = $arguments; StandardInput = $standardInput }
}

# Windows PowerShell 5.1 writes the console's byte order mark into a new process's input, which git
# reads as part of the first line; the console's input encoding is set aside for the start.
function Start-WithPlainInput($start) {
    $before = [Console]::InputEncoding
    if ($before.GetPreamble().Length -eq 0) { return [System.Diagnostics.Process]::Start($start) }
    [Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false)
    try { return [System.Diagnostics.Process]::Start($start) }
    finally { [Console]::InputEncoding = $before }
}

# Starts git without the variables that would point it at another repository, and with the
# ones that stop it writing an index or asking for a password.
function Start-Git($job) {
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = 'git'
    $all = @('--no-optional-locks', '-c', 'core.fsmonitor=false', '-c', 'core.quotepath=false') + $job.Arguments
    $start.Arguments = ($all | ForEach-Object { Format-ProcessArgument $_ }) -join ' '
    $start.WorkingDirectory = $job.Folder
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    foreach ($name in 'GIT_DIR', 'GIT_WORK_TREE', 'GIT_COMMON_DIR', 'GIT_INDEX_FILE') { $start.EnvironmentVariables.Remove($name) }
    $start.EnvironmentVariables['GIT_OPTIONAL_LOCKS'] = '0'
    $start.EnvironmentVariables['GIT_TERMINAL_PROMPT'] = '0'
    $start.EnvironmentVariables['GCM_INTERACTIVE'] = 'never'
    $process = Start-WithPlainInput $start
    $running = @{
        Process = $process
        Output = $process.StandardOutput.ReadToEndAsync()
        Error = $process.StandardError.ReadToEndAsync()
    }
    $standardInput = $process.StandardInput.BaseStream
    if ($job.StandardInput.Count -gt 0) {
        $bytes = [Text.Encoding]::UTF8.GetBytes((($job.StandardInput -join "`n") + "`n"))
        $standardInput.Write($bytes, 0, $bytes.Length)
    }
    $standardInput.Close()
    return $running
}

# Runs git commands, up to eight at once, and returns their results in the order given.
function Invoke-GitJobs([object[]] $jobs) {
    $results = New-Object System.Collections.Generic.List[object]
    for ($first = 0; $first -lt $jobs.Count; $first += 8) {
        $last = [Math]::Min($first + 7, $jobs.Count - 1)
        $batch = @(foreach ($job in $jobs[$first..$last]) { Start-Git $job })
        foreach ($running in $batch) {
            $finished = $running.Process.WaitForExit(120000)
            if (-not $finished) { $running.Process.Kill() }
            $text = $running.Output.Result
            $results.Add((New-Object psobject -Property @{
                Ok = ($finished -and $running.Process.ExitCode -eq 0)
                Text = $text
                Lines = @($text -split "`r?`n" | Where-Object { $_ })
            }))
            $running.Process.Dispose()
        }
    }
    return $results.ToArray()
}

function Invoke-Git([string] $folder, [string[]] $arguments, [string[]] $standardInput = @()) {
    return @(Invoke-GitJobs @(New-GitJob $folder $arguments $standardInput))[0]
}

$script:unchecked = New-Object System.Collections.Generic.List[string]

# Anything git could not answer must not read as "nothing there".
function Add-Unchecked([string] $what) {
    $script:unchecked.Add($what)
}

# --- Paths ----------------------------------------------------------------------------------

function Get-FullPath([string] $path) {
    return [IO.Path]::GetFullPath($path).TrimEnd('\', '/')
}

function Test-IsInside([string] $path, [string] $folder) {
    return $path.StartsWith($folder + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
}

# A path as the report shows it: from the main checkout where it can be.
function Get-ShownPath([string] $path) {
    if ($path -eq $mainCheckout) { return '.' }
    if (Test-IsInside $path $mainCheckout) { return $path.Substring($mainCheckout.Length + 1) }
    $parent = Split-Path $mainCheckout -Parent
    if ($parent -and (Test-IsInside $path $parent)) { return Join-Path '..' $path.Substring($parent.TrimEnd('\', '/').Length + 1) }
    return $path
}

function Get-ShownWorktree([string] $path) {
    if ($path -eq $mainCheckout) { return 'main checkout' }
    return Get-ShownPath $path
}

# --- The repository -------------------------------------------------------------------------

function Get-Worktrees([string] $folder) {
    $listed = Invoke-Git $folder @('worktree', 'list', '--porcelain')
    if (-not $listed.Ok) { throw 'git worktree list failed' }
    $worktree = $null
    foreach ($line in $listed.Lines) {
        if ($line.StartsWith('worktree ')) {
            if ($worktree) { $worktree }
            $path = Get-FullPath $line.Substring(9)
            $worktree = New-Object psobject -Property @{ Path = $path; Head = $null; Exists = (Test-Path -LiteralPath $path -PathType Container) }
        }
        elseif ($line.StartsWith('HEAD ') -and $line.Substring(5) -notmatch '^0+$') { $worktree.Head = $line.Substring(5) }
    }
    if ($worktree) { $worktree }
}

# What origin has now: branch and tag names with the objects they name. Writes nothing.
function Get-OriginRefs {
    $asked = Invoke-Git $mainCheckout @('ls-remote', '--heads', '--tags', 'origin')
    if (-not $asked.Ok) { return $null }
    $refs = @{}
    foreach ($line in $asked.Lines) {
        $sha, $name = $line -split "`t", 2
        $refs[$name] = $sha
    }
    return $refs
}

# Those of the given object names that this clone holds.
function Get-HeldObjects([string[]] $shas) {
    if ($shas.Count -eq 0) { return @() }
    $checked = Invoke-Git $mainCheckout @('cat-file', '--batch-check') $shas
    if (-not $checked.Ok) { Add-Unchecked 'which of origin''s commits this clone holds'; return @() }
    return @($checked.Lines | Where-Object { $_ -notmatch ' missing$' } | ForEach-Object { ($_ -split ' ')[0] })
}

function Get-LocalRefs {
    $listed = Invoke-Git $mainCheckout @('for-each-ref', '--format=%(objectname)%09%(objecttype)%09%(refname)')
    if (-not $listed.Ok) { throw 'git for-each-ref failed' }
    foreach ($line in $listed.Lines) {
        $sha, $type, $name = $line -split "`t", 3
        New-Object psobject -Property @{ Sha = $sha; Type = $type; Name = $name }
    }
}

# --- Working folders ------------------------------------------------------------------------

# The files under a folder that no registered worktree holds, build output left out. A git
# repository inside is named and not opened.
function Get-StrayFiles([string] $folder) {
    $entries = @()
    try { $entries = @(Get-ChildItem -LiteralPath $folder -Force) }
    catch { Add-Unchecked "the folder $(Get-ShownPath $folder) cannot be read"; return }
    foreach ($entry in $entries) {
        $path = Get-FullPath $entry.FullName
        if (-not $entry.PSIsContainer) { Get-ShownPath $path; continue }
        if ($worktreePaths -contains $path) { continue }
        if ('bin', 'obj', '.vs', 'TestResults' -contains $entry.Name) { continue }
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { "$(Get-ShownPath $path) (a link)"; continue }
        if (Test-Path -LiteralPath (Join-Path $path '.git') -PathType Container) { "$(Get-ShownPath $path) (a git repository of its own, not examined)"; continue }
        $found = @(Get-StrayFiles $path)
        if ($found.Count -eq 0) { continue }
        if (@($worktreePaths | Where-Object { Test-IsInside $_ $path }).Count -gt 0) { $found; continue }
        "$(Get-ShownPath $path)$([IO.Path]::DirectorySeparatorChar) ($($found.Count) files)"
    }
}

# Sorts one worktree's "git status -z" entries into uncommitted and ignored paths.
function Get-StatusEntries($worktree, [string] $text) {
    $tokens = $text.Split([char]0)
    for ($index = 0; $index -lt $tokens.Count; $index++) {
        if ($tokens[$index].Length -lt 4) { continue }
        $code = $tokens[$index].Substring(0, 2)
        $path = $tokens[$index].Substring(3)
        # A rename or copy is followed by the path it came from.
        if ($code -match '[RC]') { $index++ }
        $isIgnored = $code -eq '!!'
        if ($isIgnored -and $path -match '(^|/)(bin|obj|\.vs|TestResults)/') { continue }
        # The caller names data/ itself, and nothing inside it is ever printed.
        if ($path -eq 'data/' -or $path.StartsWith('data/')) { continue }
        $full = Get-FullPath (Join-Path $worktree.Path $path)
        if ($worktreePaths -contains $full) { continue }
        $holdsWorktrees = @($worktreePaths | Where-Object { Test-IsInside $_ $full }).Count -gt 0
        if ($holdsWorktrees -or $path -eq '.claude/worktrees/') {
            foreach ($stray in Get-StrayFiles $full) { New-Object psobject -Property @{ Ignored = $isIgnored; Text = $stray } }
            continue
        }
        if ($isIgnored -and $worktree.Path -eq $mainCheckout -and $path -eq '.claude/settings.local.json') { continue }
        $shown = if ($isIgnored) { $path } else { "$code $path" }
        New-Object psobject -Property @{ Ignored = $isIgnored; Text = $shown }
    }
}

# The git folder of a worktree, read from its ".git" without starting git.
function Get-GitFolder($worktree) {
    $dotGit = Join-Path $worktree.Path '.git'
    if (Test-Path -LiteralPath $dotGit -PathType Container) { return $dotGit }
    if (-not (Test-Path -LiteralPath $dotGit -PathType Leaf)) { return $null }
    $named = (Get-Content -LiteralPath $dotGit -TotalCount 1) -replace '^gitdir:\s*', ''
    return Get-FullPath ([IO.Path]::Combine($worktree.Path, $named))
}

function Get-HalfDoneOperations($worktree) {
    $gitFolder = Get-GitFolder $worktree
    if (-not $gitFolder) { Add-Unchecked "the git folder of $(Get-ShownWorktree $worktree.Path)"; return }
    $marks = [ordered]@{ 'MERGE_HEAD' = 'merge'; 'rebase-merge' = 'rebase'; 'rebase-apply' = 'rebase'; 'CHERRY_PICK_HEAD' = 'cherry-pick'; 'REVERT_HEAD' = 'revert'; 'BISECT_LOG' = 'bisect' }
    foreach ($mark in $marks.Keys) {
        if (Test-Path -LiteralPath (Join-Path $gitFolder $mark)) { "$(Get-ShownWorktree $worktree.Path): a $($marks[$mark]) is half done" }
    }
}

# --- Tasks ----------------------------------------------------------------------------------

function Get-BoardFiles([string] $commit, [string] $folder) {
    $listed = Invoke-Git $mainCheckout @('ls-tree', '-r', '--name-only', $commit, '--', "Tasks/$folder")
    if (-not $listed.Ok) { Add-Unchecked "Tasks/$folder at $commit"; return }
    $listed.Lines | Where-Object { $_ -match '/BL-\d+[^/]*\.md$' }
}

function Get-TaskIds([string] $text) {
    [regex]::Matches($text, '(?i)(?<![A-Za-z])BL-?(\d+)') | ForEach-Object { "BL-$([int]$_.Groups[1].Value)" } | Sort-Object -Unique
}

# The task a task file is for: the id its name starts with. Its title may name other tasks.
function Get-TaskFileId([string] $file) {
    if ((Split-Path $file -Leaf) -match '^BL-(\d+)') { return "BL-$([int]$Matches[1])" }
}

# --------------------------------------------------------------------------------------------

$common = Invoke-Git $PSScriptRoot @('rev-parse', '--git-common-dir')
if (-not $common.Ok) {
    Write-Line 'This script is not in a git checkout, so nothing was checked.'
    exit 1
}
$commonFolder = Get-FullPath ([IO.Path]::Combine($PSScriptRoot, $common.Lines[0]))
if ((Split-Path $commonFolder -Leaf) -ne '.git') {
    Write-Line 'This repository has no main checkout, so nothing was checked.'
    exit 1
}
$mainCheckout = Split-Path $commonFolder -Parent

$worktrees = @(Get-Worktrees $mainCheckout)
$worktreePaths = @($worktrees | ForEach-Object { $_.Path })
$present = @($worktrees | Where-Object { $_.Exists })

Write-Line "Surl: what would be lost by retiring this computer"
Write-Line "Looked at the main checkout and $($worktrees.Count - 1) other worktrees. Commands below are run from the main checkout."
if ($present.Count -lt $worktrees.Count) {
    Write-Line "$($worktrees.Count - $present.Count) worktrees have no folder left, so they have no files to lose; their commits are still checked."
}

$originRefs = Get-OriginRefs
$localRefs = @(Get-LocalRefs)

# Origin's commits, to subtract. Without an answer the remote-tracking refs stand in, and the
# report says so.
if ($null -ne $originRefs) {
    $originShas = @($originRefs.Values | Sort-Object -Unique)
    $heldShas = @(Get-HeldObjects $originShas)
    if ($heldShas.Count -lt $originShas.Count) {
        Write-Line "Origin names $($originShas.Count - $heldShas.Count) objects this clone has not fetched: run 'git fetch origin --tags' and run this again, or commits origin has may be listed."
    }
    $masterSha = $originRefs['refs/heads/master']
    $boardSha = $originRefs['refs/heads/factory/phase-1']
}
else {
    Add-Unchecked 'origin could not be asked (git ls-remote): commits are compared with what was last fetched, and tags not at all'
    $heldShas = @($localRefs | Where-Object { $_.Name -like 'refs/remotes/origin/*' } | ForEach-Object { $_.Sha })
    $masterSha = $null
    $boardSha = $null
}
foreach ($pair in @(@('master', 'refs/remotes/origin/master'), @('board', 'refs/remotes/origin/factory/phase-1'))) {
    $tracked = @($localRefs | Where-Object { $_.Name -eq $pair[1] } | ForEach-Object { $_.Sha })
    if ($pair[0] -eq 'master' -and (-not $masterSha -or $heldShas -notcontains $masterSha)) { $masterSha = $tracked | Select-Object -First 1 }
    if ($pair[0] -eq 'board' -and (-not $boardSha -or $heldShas -notcontains $boardSha)) { $boardSha = $tracked | Select-Object -First 1 }
}
if (-not $boardSha) { $boardSha = $masterSha }
if (-not $boardSha) { $boardSha = 'HEAD' }

# --- Uncommitted, ignored and half done ---

$statusJobs = @(foreach ($worktree in $present) {
    New-GitJob $worktree.Path @('status', '--porcelain=v1', '-z', '--untracked-files=normal', '--ignored=matching', '--', '.', ':(top,exclude)data')
})
$statuses = @(if ($statusJobs.Count -gt 0) { Invoke-GitJobs $statusJobs })

$uncommitted = New-Object System.Collections.Generic.List[object]
$ignored = New-Object System.Collections.Generic.List[object]
$halfDone = @()
for ($index = 0; $index -lt $present.Count; $index++) {
    $worktree = $present[$index]
    if (-not $statuses[$index].Ok) { Add-Unchecked "git status in $(Get-ShownWorktree $worktree.Path)"; continue }
    $entries = @(Get-StatusEntries $worktree $statuses[$index].Text)
    # data/ is kept out of git status, so that nothing in it is opened or listed.
    if (Test-Path -LiteralPath (Join-Path $worktree.Path 'data')) {
        $entries += New-Object psobject -Property @{ Ignored = $true; Text = 'data/ (exists; not opened)' }
    }
    foreach ($entry in $entries) {
        if ($entry.Ignored) { $list = $ignored } else { $list = $uncommitted }
        $list.Add((New-Object psobject -Property @{ Worktree = $worktree.Path; Text = $entry.Text }))
    }
    $halfDone += @(Get-HalfDoneOperations $worktree)
}

function Write-ByWorktree($items) {
    foreach ($group in $items | Group-Object Worktree) {
        Write-Line "  in $(Get-ShownWorktree $group.Name)"
        foreach ($item in $group.Group) { Write-Line "    $($item.Text)" }
    }
}

Write-Kind 'Uncommitted and untracked paths' $uncommitted.Count 'git -C "<worktree>" status   and   git -C "<worktree>" diff HEAD'
Write-ByWorktree $uncommitted

Write-Kind 'Operations left half done' $halfDone.Count 'git -C "<worktree>" status'
foreach ($line in $halfDone) { Write-Line "  $line" }

# --- Commits on no remote ---

$wanted = @($localRefs | Where-Object { $_.Name -ne 'refs/stash' -and 'commit', 'tag' -contains $_.Type } | ForEach-Object { $_.Sha })
$wanted += @($worktrees | Where-Object { $_.Head } | ForEach-Object { $_.Head })
$revisions = @($wanted | Sort-Object -Unique) + @($heldShas | ForEach-Object { "^$_" })
$walked = Invoke-Git $mainCheckout @('rev-list', '--parents', '--stdin') $revisions
if (-not $walked.Ok) { Add-Unchecked 'commits on no remote (git rev-list failed)' }
$unpushed = @()
$parents = @{}
foreach ($line in @(if ($walked.Ok) { $walked.Lines })) {
    $shas = @($line -split ' ')
    $unpushed += $shas[0]
    for ($index = 1; $index -lt $shas.Count; $index++) { $parents[$shas[$index]] = $true }
}

# The newest commit of each unpushed line of work: git cherry and the ref names start there.
$tips = @($unpushed | Where-Object { -not $parents.ContainsKey($_) })
$onMaster = @{}
$heldBy = @{}
if ($tips.Count -gt 0) {
    if ($masterSha) {
        foreach ($result in Invoke-GitJobs @(foreach ($tip in $tips) { New-GitJob $mainCheckout @('cherry', $masterSha, $tip) })) {
            if (-not $result.Ok) { Add-Unchecked 'git cherry against origin''s master' }
            foreach ($line in $result.Lines) { if ($line.StartsWith('- ')) { $onMaster[$line.Substring(2)] = $true } }
        }
    }
    $holders = @(Invoke-GitJobs @(foreach ($tip in $tips) { New-GitJob $mainCheckout @('for-each-ref', "--contains=$tip", '--format=%(refname:short)') }))
    for ($index = 0; $index -lt $tips.Count; $index++) {
        $names = @($holders[$index].Lines | Where-Object { $_ -ne 'stash' })
        if ($names.Count -eq 0) { $names = @($worktrees | Where-Object { $_.Head -eq $tips[$index] } | ForEach-Object { "HEAD of $(Get-ShownWorktree $_.Path)" }) }
        $more = if ($names.Count -gt 3) { " and $($names.Count - 3) more" }
        $heldBy[$tips[$index]] = (@($names | Select-Object -First 3) -join ', ') + $more
    }
}

$described = @()
if ($unpushed.Count -gt 0) {
    $log = Invoke-Git $mainCheckout @('log', '--no-walk=unsorted', '--stdin', '--format=%H%x09%h%x09%cs%x09%s') $unpushed
    if (-not $log.Ok) { Add-Unchecked 'the commits on no remote (git log failed)' }
    $described = @(foreach ($line in $log.Lines) {
        $sha, $short, $date, $subject = $line -split "`t", 4
        $where = if ($heldBy.ContainsKey($sha)) { "  [$($heldBy[$sha])]" }
        New-Object psobject -Property @{ OnMaster = $onMaster.ContainsKey($sha); Text = "    $short $date $subject$where" }
    })
}
Write-Kind 'Commits on no branch or tag of origin' $unpushed.Count 'git show <commit>   and   git branch --contains <commit>'
$notOnMaster = @($described | Where-Object { -not $_.OnMaster })
$samePatch = @($described | Where-Object { $_.OnMaster })
if ($notOnMaster.Count -gt 0) {
    Write-Line "  whose patch git cherry does not find on origin's master (it does not compare merges): $($notOnMaster.Count)"
    foreach ($commit in $notOnMaster) { Write-Line $commit.Text }
}
if ($samePatch.Count -gt 0) {
    Write-Line "  whose patch is already on origin's master (evidence they are not needed, not proof): $($samePatch.Count)"
    foreach ($commit in $samePatch) { Write-Line $commit.Text }
}

# --- Stashes ---

$doneIds = @{}
$doneCommits = @(@($boardSha, $masterSha) | Where-Object { $_ } | Sort-Object -Unique)
foreach ($commit in $doneCommits) {
    foreach ($file in Get-BoardFiles $commit 'Done') { $doneIds[(Get-TaskFileId $file)] = $true }
}

$stashList = Invoke-Git $mainCheckout @('stash', 'list', '--format=%h%x09%cs%x09%gs')
if (-not $stashList.Ok) { Add-Unchecked 'stashes (git stash list failed)' }
$stashes = @(foreach ($line in $stashList.Lines) {
    $sha, $date, $subject = $line -split "`t", 3
    $ids = @(Get-TaskIds $subject)
    $finished = $ids.Count -gt 0 -and @($ids | Where-Object { -not $doneIds.ContainsKey($_) }).Count -eq 0
    New-Object psobject -Property @{ Finished = $finished; Text = "    $sha $date $subject" }
})
Write-Kind 'Stashes' $stashes.Count 'git stash show --include-untracked --stat <commit>   (-p instead of --stat shows the changes)'
$unfinished = @($stashes | Where-Object { -not $_.Finished })
$finishedStashes = @($stashes | Where-Object { $_.Finished })
if ($unfinished.Count -gt 0) {
    Write-Line "  that name no task, or a task not in Tasks/Done: $($unfinished.Count)"
    foreach ($stash in $unfinished) { Write-Line $stash.Text }
}
if ($finishedStashes.Count -gt 0) {
    Write-Line "  whose every named task is in Tasks/Done (evidence they are not needed, not proof): $($finishedStashes.Count)"
    foreach ($stash in $finishedStashes) { Write-Line $stash.Text }
}

# --- Tags ---

$tags = @()
if ($null -ne $originRefs) {
    $tags = @(foreach ($ref in $localRefs | Where-Object { $_.Name -like 'refs/tags/*' }) {
        $name = $ref.Name.Substring(10)
        if (-not $originRefs.ContainsKey($ref.Name)) { "$name (origin has no tag of this name)" }
        elseif ($originRefs[$ref.Name] -ne $ref.Sha) { "$name (origin's tag of this name is different)" }
    })
}
Write-Kind 'Tags only here' $tags.Count 'git show <tag>'
foreach ($tag in $tags) { Write-Line "  $tag" }

# --- Tasks in Doing ---

$doing = @{}
foreach ($file in Get-BoardFiles $boardSha 'Doing') { $doing[(Split-Path $file -Leaf)] = "git show $($boardSha):$file" }
$doingFolder = Join-Path $mainCheckout 'Tasks/Doing'
if (Test-Path -LiteralPath $doingFolder) {
    foreach ($file in Get-ChildItem -LiteralPath $doingFolder -Filter 'BL-*.md') {
        $id = Get-TaskFileId $file.Name
        if (-not $doneIds.ContainsKey($id) -and -not $doing.ContainsKey($file.Name)) { $doing[$file.Name] = "Get-Content Tasks/Doing/$($file.Name)" }
    }
}
Write-Kind 'Tasks in Tasks/Doing' $doing.Count ''
foreach ($name in $doing.Keys | Sort-Object) { Write-Line "  $name   (to look: $($doing[$name]))" }

# --- The integrate lock and queue ---

$held = @()
$queueScript = Join-Path $PSScriptRoot '.claude/skills/task-board/integrate-queue.ps1'
if (Test-Path -LiteralPath $queueScript) {
    try {
        $lockPath = @(& $queueScript paths)[1]
        if (Test-Path -LiteralPath $lockPath) {
            $holderFile = Join-Path $lockPath 'holder.txt'
            $holder = if (Test-Path -LiteralPath $holderFile) { "$(Get-Content -LiteralPath $holderFile -TotalCount 1)".Trim() } else { 'no recorded holder' }
            $held += "the integrate lock is held: $holder"
        }
        $held += @(& $queueScript list | ForEach-Object { "queue ticket $_" })
    }
    catch { Add-Unchecked 'the integrate lock and queue (integrate-queue.ps1 failed)' }
}
else { Add-Unchecked 'the integrate lock and queue (integrate-queue.ps1 is not beside this script)' }
Write-Kind 'Integrate lock and queue tickets' $held.Count 'powershell -NoProfile -File .claude\skills\task-board\integrate-queue.ps1 list'
foreach ($line in $held) { Write-Line "  $line" }

# --- Ignored files ---

Write-Kind 'Ignored paths, which git never carries (bin, obj, .vs and TestResults left out)' $ignored.Count 'Get-Item -Force "<worktree>\<path>"'
Write-ByWorktree $ignored

# --- Folders beside the checkout ---

$beside = @()
$logs = @()
$parentFolder = Split-Path $mainCheckout -Parent
$leaf = Split-Path $mainCheckout -Leaf
foreach ($folder in Get-ChildItem -LiteralPath $parentFolder -Directory -Force) {
    if (-not $folder.Name.StartsWith("$leaf.", [StringComparison]::OrdinalIgnoreCase)) { continue }
    $path = Get-FullPath $folder.FullName
    if ($worktreePaths -contains $path) { continue }
    if ($folder.Name -eq "$leaf.logs") {
        $count = @(Get-ChildItem -LiteralPath $path -Recurse -File -Force -ErrorAction SilentlyContinue).Count
        $logs += "$(Get-ShownPath $path) holds $count files of logs, which are not counted."
        continue
    }
    # The lock and queue are reported above.
    $beside += @(Get-StrayFiles $path | Where-Object { (Split-Path ($_ -replace ' \(.*\)$', '') -Leaf) -notlike 'integrate.*' })
}
Write-Kind 'Files beside the checkout that no worktree holds' $beside.Count 'Get-ChildItem -Force -Recurse "<path>"'
foreach ($line in $beside) { Write-Line "  $line" }
foreach ($line in $logs) { Write-Line "  note: $line" }

# --- Claude's own files ---

$claudeFolder = if ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { Join-Path $userProfilePath '.claude' }
# Claude Code names a project's folder after its path, each character but a letter or digit as '-'.
$memory = Join-Path $claudeFolder "projects/$($mainCheckout -replace '[^A-Za-z0-9]', '-')/memory"
$notes = @()
if (Test-Path -LiteralPath $memory) {
    $notes = @(Get-ChildItem -LiteralPath $memory -Recurse -File -Force | Where-Object { $_.Name -ne 'MEMORY.md' })
}
$settings = Test-Path -LiteralPath (Join-Path $mainCheckout '.claude/settings.local.json')
Write-Kind 'Claude''s memory notes for this checkout' $notes.Count 'the folder projects\<this checkout''s path>\memory under %USERPROFILE%\.claude (or CLAUDE_CONFIG_DIR)'
if ($notes.Count -gt 0) {
    Write-Line '  A person has to read them: only a person can say whether the repository already holds what they say.'
}
Write-Kind '.claude/settings.local.json of this checkout' ([int]$settings) 'Get-Content .claude\settings.local.json   (read it before showing it to anyone)'

# --- Verdict ---

Write-Kind 'Things that could not be checked' $script:unchecked.Count ''
foreach ($line in $script:unchecked) { Write-Line "  $line" }

Write-Line ''
if ($script:counted.Count -eq 0) {
    Write-Line 'Nothing to decide: none of the things this script looks for exists only here.'
    exit 0
}
Write-Line "$($script:counted.Count) kinds need a decision before this computer is retired:"
foreach ($kind in $script:counted) { Write-Line "  $kind" }
exit 1
