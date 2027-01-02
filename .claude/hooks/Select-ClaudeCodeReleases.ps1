# Picks the Claude Code releases a compatibility workflow tests: the newest and the two before it, or the newest alone
# on the daily run. Writes `versions` (a JSON list) and `newest` to GITHUB_OUTPUT, or to standard output without one.
# It only asks npm for numbers: nothing from outside is installed or run here.
$ErrorActionPreference = 'Stop'
$latest = npm view '@anthropic-ai/claude-code' dist-tags.latest
if ($latest -notmatch '^\d+\.\d+\.\d+$') { throw "npm gave no newest release: $latest" }
$count = if ($env:GITHUB_EVENT_NAME -eq 'schedule') { 1 } else { 3 }
$published = npm view '@anthropic-ai/claude-code' versions --json | ConvertFrom-Json
$picked = @($published | Where-Object { $_ -match '^\d+\.\d+\.\d+$' -and [version]$_ -le [version]$latest } |
    Sort-Object { [version]$_ } | Select-Object -Last $count)
$lines = "versions=$(ConvertTo-Json -InputObject $picked -Compress)", "newest=$latest"
if ($env:GITHUB_OUTPUT) { $lines >> $env:GITHUB_OUTPUT } else { $lines }
