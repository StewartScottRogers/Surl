# Brings this checkout up to date from GitHub before work starts (Stewart, 2026-12-23).
# RunClaude.cmd runs it before Claude starts, and the SessionStart hook runs it however Claude was started.
#
# It only fast-forwards the branch the checkout is on. It never merges, rebases, stashes, pushes or discards: when the
# branch has commits of its own, or a changed file is in the way, it leaves everything as it is and says so.
# What it prints is for the person starting Claude and, from the hook, for Claude.
# Always exits 0, so being offline never stops Claude from starting.

$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent

# Runs git in the checkout and gives back its exit code and output; a git that hangs is stopped.
function Invoke-Git([string]$Arguments, [int]$TimeoutSeconds = 20) {
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = 'git'
    $start.Arguments = $Arguments
    $start.WorkingDirectory = $root
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    # An inherited GIT_DIR would make git act on some other repository.
    foreach ($name in 'GIT_DIR', 'GIT_WORK_TREE', 'GIT_COMMON_DIR', 'GIT_INDEX_FILE') { $start.EnvironmentVariables.Remove($name) }
    $start.EnvironmentVariables['GIT_TERMINAL_PROMPT'] = '0'
    $start.EnvironmentVariables['GCM_INTERACTIVE'] = 'never'
    $process = [System.Diagnostics.Process]::Start($start)
    $output = $process.StandardOutput.ReadToEndAsync()
    $failure = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill()
        return @{ Code = -1; Text = '' }
    }
    $process.WaitForExit()
    $null = $failure.Result
    return @{ Code = $process.ExitCode; Text = $output.Result.Trim() }
}

function Get-CommitCount([string]$Range) {
    $counted = Invoke-Git "rev-list --count $Range"
    if ($counted.Code -ne 0) { throw "git could not compare $Range" }
    return [int]$counted.Text
}

try {
    # The off switch of all our tools (compatibility standard, rule 3).
    $localData = if ($env:LOCALAPPDATA) { $env:LOCALAPPDATA } else { Join-Path $HOME '.local/share' }
    $toolsOff = Join-Path $localData 'darkfactory/tools-off'
    if (Test-Path -LiteralPath $toolsOff -PathType Leaf) {
        Write-Output "Checkout NOT updated: update-checkout is off because $toolsOff exists, which turns off all our hooks. Claude Code works as normal. Run `"git pull --ff-only`" yourself, or delete that file to turn the hooks back on."
        exit 0
    }

    if ((Invoke-Git 'fetch --quiet origin' 45).Code -ne 0) {
        Write-Output 'Checkout NOT updated: GitHub could not be reached. This may be old; run "git pull --ff-only" when it can.'
        exit 0
    }

    $branch = (Invoke-Git 'symbolic-ref --quiet --short HEAD').Text
    if (-not $branch) {
        Write-Output 'Checkout NOT updated: it is on no branch.'
        exit 0
    }
    if ((Invoke-Git "rev-parse --verify --quiet `"refs/remotes/origin/$branch`"").Code -ne 0) {
        Write-Output "Checkout NOT updated: GitHub has no branch $branch."
        exit 0
    }

    $remote = "refs/remotes/origin/$branch"
    $behind = Get-CommitCount "`"HEAD..$remote`""
    $ahead = Get-CommitCount "`"$remote..HEAD`""

    if ($behind -gt 0 -and $ahead -gt 0) {
        Write-Output "Checkout NOT updated: $branch has $ahead commit(s) that are not on GitHub, and GitHub has $behind that are not here. Rebase before working."
    }
    elseif ($behind -gt 0) {
        $before = (Invoke-Git 'rev-parse HEAD').Text
        if ((Invoke-Git "merge --ff-only --quiet `"$remote`"" 120).Code -ne 0) {
            Write-Output "Checkout NOT updated: $branch is $behind commit(s) behind GitHub, and git could not bring them in. A changed or untracked file is probably in the way; see `"git status`"."
        }
        else {
            Write-Output "Checkout updated: $behind new commit(s) on $branch from GitHub."
            $rules = (Invoke-Git "diff --name-only $before HEAD -- CLAUDE.md .claude").Text
            if ($rules) {
                Write-Output "Claude's own instructions changed, so read them again before working: $(($rules -split "`r?`n") -join ', ')"
            }
        }
    }
    elseif ($ahead -gt 0) {
        Write-Output "Checkout up to date on ${branch}, with $ahead commit(s) that are only on this computer. Push them."
    }
    else {
        Write-Output "Checkout up to date on $branch."
    }

    if ($branch -ne 'master' -and (Invoke-Git 'rev-parse --verify --quiet refs/remotes/origin/master').Code -eq 0) {
        $lacking = Get-CommitCount '"HEAD..refs/remotes/origin/master"'
        if ($lacking -gt 0) { Write-Output "master has $lacking commit(s) that $branch does not have yet." }
    }
}
catch {
    Write-Output "Checkout NOT updated: update-checkout is off line: $($_.Exception.Message) Claude Code works as normal. Run `"git pull --ff-only`" yourself; to turn this hook off, create darkfactory\tools-off under LOCALAPPDATA."
}
exit 0
