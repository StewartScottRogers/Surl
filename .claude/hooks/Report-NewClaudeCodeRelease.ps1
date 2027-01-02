# Reports a task, as a GitHub issue, when a Claude Code release is newer than the one Surl's hooks were tested with
# (the first line of tested-claude-code.txt), and only once for a release. hook-compatibility.yml runs it daily.
#   powershell -NoProfile -ExecutionPolicy Bypass -File .claude\hooks\Report-NewClaudeCodeRelease.ps1 -Latest 2.1.359 [-DryRun]
# It needs gh signed in with the right to write issues, except with -DryRun, which only prints what it would file.
param(
    # It comes from outside, so nothing but three numbers gets further.
    [Parameter(Mandatory = $true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Latest,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$tested = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'tested-claude-code.txt') -TotalCount 1).Trim()
if ([version]$Latest -le [version]$tested) {
    Write-Output "Nothing new: Claude Code $Latest is not newer than $tested, the newest Surl's hooks were tested with."
    exit 0
}

$title = "Try Surl's hooks on Claude Code $Latest"
$body = @"
Claude Code $Latest is out. Surl's hooks were last recorded as tested with $tested.

To do, as a task on the board:

- See that the Hook compatibility workflow passes on $Latest, or mend the hooks until it does.
- Record $Latest in ``.claude/hooks/tested-claude-code.txt``, and close this issue.

Filed by ``.claude/hooks/Report-NewClaudeCodeRelease.ps1``.
"@

if ($DryRun) {
    Write-Output "Would file the issue `"$title`":"
    Write-Output $body
    exit 0
}

# Closed ones too: a release already reported is not reported again.
$found = gh issue list --state all --limit 100 --search "in:title `"$title`"" --json title
if ($LASTEXITCODE -ne 0) { throw 'gh could not list the issues.' }
if (@($found | ConvertFrom-Json | ForEach-Object { $_ } | Where-Object { $_.title -eq $title }).Count) {
    Write-Output "Already reported: $title"
    exit 0
}

gh issue create --title $title --body $body
if ($LASTEXITCODE -ne 0) { throw 'gh could not file the issue.' }
