# Shows when Report-NewClaudeCodeRelease.ps1 files an issue and when it does not, with a function standing in for gh,
# so that nothing reaches GitHub.
#   powershell -NoProfile -ExecutionPolicy Bypass -File .claude\hooks\Test-ReportNewClaudeCodeRelease.ps1
# Exits 1 when a check fails.

$ErrorActionPreference = 'Stop'
$report = Join-Path $PSScriptRoot 'Report-NewClaudeCodeRelease.ps1'
$tested = [version](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'tested-claude-code.txt') -TotalCount 1).Trim()
$newer = "$($tested.Major).$($tested.Minor).$($tested.Build + 1)"
$title = "Try Surl's hooks on Claude Code $newer"
$script:failed = 0

# What the script asked of gh, and the issues this gh says there are.
$global:standInAsked = @()
$global:standInIssues = '[]'
function gh {
    $global:standInAsked += , @($args)
    $global:LASTEXITCODE = 0
    if ($args[1] -eq 'list') { return $global:standInIssues }
}

function Assert-Report([string]$Name, [string]$Latest, [string]$Issues, [int]$Creates, [string]$Says) {
    $global:standInAsked = @()
    $global:standInIssues = $Issues
    $said = (& $report -Latest $Latest | Out-String)
    $created = @($global:standInAsked | Where-Object { $_[1] -eq 'create' })
    $holds = $created.Count -eq $Creates -and $said -match $Says -and (-not $Creates -or $created[0] -contains $title)
    if ($holds) { Write-Output "pass  $Name" }
    else { $script:failed++; Write-Output "FAIL  $Name (said: $said; gh asked: $($global:standInAsked | ForEach-Object { $_[0..1] -join ' ' }))" }
}

Assert-Report 'the tested release is not reported' "$tested" '[]' 0 'Nothing new'
Assert-Report 'a newer release is filed once' $newer '[]' 1 '^\s*$'
Assert-Report 'an issue for another release does not count' $newer '[{"title":"Try Surl''s hooks on Claude Code 0.0.1"}]' 1 '^\s*$'
Assert-Report 'a release already reported is not filed again' $newer (ConvertTo-Json @(@{ title = $title }) -Compress) 0 'Already reported'

$global:standInAsked = @()
$global:standInIssues = '[]'
$mcp = @{ Tool = 'surl-mcp'; TestedFile = 'Application/Surl.Mcp/tested-claude-code.txt'; Workflow = 'MCP compatibility' }
$mcpTested = [version](Get-Content -LiteralPath (Join-Path $PSScriptRoot "../../$($mcp.TestedFile)") -TotalCount 1).Trim()
$mcpNewer = "$($mcpTested.Major).$($mcpTested.Minor).$($mcpTested.Build + 1)"
$null = & $report -Latest $mcpNewer @mcp
$created = @($global:standInAsked | Where-Object { $_[1] -eq 'create' })
if ($created.Count -eq 1 -and $created[0] -contains "Try surl-mcp on Claude Code $mcpNewer" -and "$($created[0])".Contains($mcp.TestedFile)) {
    Write-Output 'pass  a newer release is filed for surl-mcp, by its own record'
}
else { $script:failed++; Write-Output "FAIL  a newer release is filed for surl-mcp (gh asked: $($created | ForEach-Object { "$_" }))" }

if ($failed) { Write-Output "$failed check(s) failed."; exit 1 }
Write-Output 'Every check passed.'
