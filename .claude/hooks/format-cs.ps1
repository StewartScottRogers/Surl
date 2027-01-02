# PostToolUse hook: format a C# file right after Claude edits or writes it.
# Claude Code passes a JavaScript Object Notation payload on standard input;
# tool_input.file_path is the file that was just touched.
# front-door.ps1 runs it; a failure here ends it with an error, which the front door reports without
# blocking Claude.

$ErrorActionPreference = 'Stop'
$raw = [Console]::In.ReadToEnd() -replace '^[\uFEFF\u00EF\u00BB\u00BF\u2229\u2557\u2510]+', ''  # strip any byte-order mark
$payload = $raw.Trim() | ConvertFrom-Json
$file = $payload.tool_input.file_path
if (-not $file) { throw 'the payload has no tool_input.file_path.' }
if ($file -notmatch '\.cs$') { exit 0 }

# The off switch of all our tools (compatibility standard, rule 3).
$localData = if ($env:LOCALAPPDATA) { $env:LOCALAPPDATA } else { Join-Path $HOME '.local/share' }
$toolsOff = Join-Path $localData 'darkfactory/tools-off'
if (Test-Path -LiteralPath $toolsOff -PathType Leaf) {
    Write-Output (@{ systemMessage = "format-cs is off because $toolsOff exists: $file was not formatted." } | ConvertTo-Json -Compress)
    exit 0
}

$root = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { (Get-Location).Path }
Set-Location $root

$relative = (Resolve-Path -LiteralPath $file -Relative) -replace '^\.[\\/]', ''

# Whitespace-only folder mode: fast, and works even before a solution file exists.
# Continue, or Windows PowerShell would stop at the first line dotnet writes to its error stream.
$ErrorActionPreference = 'Continue'
$said = dotnet format whitespace --folder --include $relative --verbosity quiet 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { throw "dotnet format exited $LASTEXITCODE and $file was not formatted: $($said.Trim())" }
exit 0
