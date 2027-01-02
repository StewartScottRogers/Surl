# PreToolUse hook for Bash and PowerShell: refuses any command that runs Python.
# The repository has no Python, committed or throwaway (CLAUDE.md, "No Python"). Lanes kept typing a
# stray `python -` or `python3 -` despite the rule in their briefs (2026-12-12), so the rule is enforced
# here. Only a Python interpreter run as a command is refused: the word in a commit message, a grep
# pattern or a document is not.

#
# The user overrides it with the off switch of all our tools, the file darkfactory\tools-off under
# LOCALAPPDATA (~/.local/share without it). When the hook itself fails it refuses nothing and says so.

$ErrorActionPreference = 'Stop'

try {
$hookInput = [Console]::In.ReadToEnd() | ConvertFrom-Json
if ($null -eq $hookInput.tool_input.command) { throw 'the payload has no tool_input.command.' }
$command = [string]$hookInput.tool_input.command
if ([string]::IsNullOrEmpty($command)) {
    exit 0
}

# A command word starts a line or follows ; & | ( ` or `then`/`do`/`exec`/`env`/`sudo`/`xargs`/`wsl`
# or `bash -c`/`sh -c`, may carry a path and a quote, and is python, python3, python3.12, pythonw or
# py, with or without .exe.
$commandStart = '(?:^|[\r\n;&|(`]|\bthen\b|\bdo\b|\bexec\b|\benv\b|\bsudo\b|\bxargs\b|\bwsl(?:\.exe)?(?:\s+-\S+)*|\b(?:ba)?sh\s+-c\b)'
$interpreter = '\s*["'']?(?:[^\s"'';&|]*[\\/])?(?:python(?:w|\d+(?:\.\d+)?)?|py)(?:\.exe)?["'']?(?=\s|$)'
if ($command -match ($commandStart + $interpreter)) {
    # A failure to look for the switch leaves the refusal standing.
    $isOff = $false
    $toolsOff = 'darkfactory\tools-off under LOCALAPPDATA'
    try {
        $localData = if ($env:LOCALAPPDATA) { $env:LOCALAPPDATA } else { Join-Path $HOME '.local/share' }
        $toolsOff = Join-Path $localData 'darkfactory/tools-off'
        $isOff = Test-Path -LiteralPath $toolsOff -PathType Leaf
    }
    catch { }
    if ($isOff) {
        Write-Output (@{ systemMessage = "refuse-python is off because $toolsOff exists: this command runs Python and was not refused. Delete that file to turn the guard back on." } | ConvertTo-Json -Compress)
        exit 0
    }
    [Console]::Error.WriteLine('Refused: this command runs Python, and Surl has no Python, committed or throwaway (CLAUDE.md, "No Python"). Use PowerShell, or a C# file-based app (dotnet run tool.cs). Only the user may override this, by creating the file ' + $toolsOff + ', which turns off all our hooks.')
    exit 2
}
}
catch {
    Write-Output (@{ systemMessage = "refuse-python is off line, so this command was not checked for Python: $($_.Exception.Message) Claude Code works as normal. To mend it, update the checkout (git pull --ff-only); to turn it off, create darkfactory\tools-off under LOCALAPPDATA." } | ConvertTo-Json -Compress)
}

exit 0
