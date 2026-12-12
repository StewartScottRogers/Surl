# PreToolUse hook for Bash and PowerShell: refuses any command that runs Python.
# The repository has no Python, committed or throwaway (CLAUDE.md, "No Python"). Lanes kept typing a
# stray `python -` or `python3 -` despite the rule in their briefs (2026-12-12), so the rule is enforced
# here. Only a Python interpreter run as a command is refused: the word in a commit message, a grep
# pattern or a document is not.

$ErrorActionPreference = 'Stop'

$hookInput = [Console]::In.ReadToEnd() | ConvertFrom-Json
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
    [Console]::Error.WriteLine('Refused: this command runs Python, and Surl has no Python, committed or throwaway (CLAUDE.md, "No Python"). Use PowerShell, or a C# file-based app (dotnet run tool.cs).')
    exit 2
}

exit 0
