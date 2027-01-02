# PreToolUse hook for Bash and PowerShell: refuses any command that runs Python.
# The repository has no Python, committed or throwaway (CLAUDE.md, "No Python"). Lanes kept typing a
# stray `python -` or `python3 -` despite the rule in their briefs (2026-12-12), so the rule is enforced
# here. Only a Python interpreter run as a command is refused. The text is searched for one, so the word
# in a commit message, a grep pattern or a document can look like one. Such a match is let through only when
# the command is PowerShell and every part of it is known never to run a string (Test-OnlyMentionsText).
# Bash, and any PowerShell the guard cannot be sure of, stays refused, harmless or not.
# Test-RefusePython.ps1 shows both.
#
# The user overrides it with the off switch of all our tools, the file darkfactory\tools-off under
# LOCALAPPDATA (~/.local/share without it). When the hook itself fails it refuses nothing and says so.

$ErrorActionPreference = 'Stop'

# A file that a later part of the same command cannot run by writing it: no other PowerShell drive
# (function:, alias:, env:), no wildcard or short name, and nothing under .git.
function Test-PlainFilePath($Element) {
    return $Element -is [System.Management.Automation.Language.StringConstantExpressionAst] -and
        $Element.Value -match '^(?:[A-Za-z]:(?=[\\/]))?[^:*?~\[\]]+$' -and
        $Element.Value -notmatch '(^|[\\/])\.git[. ]*([\\/]|$)'
}

# Set-Content, Add-Content and Out-File with only these parameters, writing one plain file path.
function Test-PlainFileWrite($Elements) {
    $pathAt = @()
    for ($i = 1; $i -lt $Elements.Count; $i++) {
        $parameter = $Elements[$i] -as [System.Management.Automation.Language.CommandParameterAst]
        if ($null -eq $parameter) { continue }
        if ($parameter.Argument) { return $false }
        if ($parameter.ParameterName -in 'Path', 'LiteralPath', 'FilePath') { $pathAt += $i + 1 }
        elseif ($parameter.ParameterName -notin 'Value', 'InputObject', 'Encoding', 'NoNewline', 'Append') { return $false }
    }
    if ($pathAt.Count -eq 0) { $pathAt = @(1) }
    return $pathAt.Count -eq 1 -and $pathAt[0] -lt $Elements.Count -and (Test-PlainFilePath $Elements[$pathAt[0]])
}

# Write-Output, Write-Host and Select-String with only these parameters. Not -OutVariable, -PipelineVariable
# and the like, whose variable name could be on a drive such as function:.
function Test-PlainTextParameters($Elements) {
    $plain = 'InputObject', 'NoEnumerate', 'Object', 'NoNewline', 'Separator', 'ForegroundColor', 'BackgroundColor',
        'Pattern', 'Path', 'LiteralPath', 'SimpleMatch', 'CaseSensitive', 'NotMatch', 'AllMatches', 'Context', 'Quiet',
        'List', 'Encoding'
    foreach ($element in $Elements) {
        if ($element -is [System.Management.Automation.Language.CommandParameterAst] -and $element.ParameterName -notin $plain) {
            return $false
        }
    }
    return $true
}

# True only when the PowerShell command is made of nothing that could run a string: it parses; it holds only
# literals, plain variables, assignments to them and pipelines; and each command is one of a short list that
# treats its arguments as text. git is limited to add and commit, and not beside a file write, which could
# plant a hook or a filter for git to run.
function Test-OnlyMentionsText([string]$Command) {
    # Parsing "using module" loads the module; control characters may be read differently by pwsh.
    if ($Command -match '\busing[\s`]+(module|assembly)\b' -or $Command -match '[^\P{C}\t\r\n]|[\u0085\u2028\u2029]') { return $false }
    $tokens = $null
    $parseErrors = $null
    $tree = [System.Management.Automation.Language.Parser]::ParseInput($Command, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors) { return $false }

    $inert = 'ScriptBlockAst', 'NamedBlockAst', 'PipelineAst', 'CommandAst', 'CommandExpressionAst',
        'CommandParameterAst', 'StringConstantExpressionAst', 'ExpandableStringExpressionAst',
        'ConstantExpressionAst', 'ArrayLiteralAst', 'VariableExpressionAst', 'AssignmentStatementAst'
    $writesFile = $false
    $runsGit = $false
    foreach ($node in $tree.FindAll({ $true }, $true)) {
        $type = $node.GetType().Name
        if ($type -notin $inert) { return $false }
        # --% hands the rest of the line on in a way Windows PowerShell and pwsh do not agree on.
        if ($type -eq 'StringConstantExpressionAst' -and $node.Value -eq '--%') { return $false }
        if ($type -eq 'VariableExpressionAst' -and $node.Splatted) { return $false }
        if ($type -eq 'AssignmentStatementAst' -and
            ($node.Left.GetType().Name -ne 'VariableExpressionAst' -or -not $node.Left.VariablePath.IsUnqualified)) { return $false }
        if ($type -ne 'CommandAst') { continue }

        $elements = $node.CommandElements
        if ($node.InvocationOperator -ne 'Unknown' -or $elements[0].StringConstantType -ne 'BareWord') { return $false }
        $name = $elements[0].Value
        if ($name -in 'Set-Content', 'Add-Content', 'Out-File') {
            if (-not (Test-PlainFileWrite $elements)) { return $false }
            $writesFile = $true
        }
        elseif ($name -eq 'git') {
            if ($elements.Count -lt 2 -or $elements[1].Extent.Text -cnotin 'add', 'commit') { return $false }
            $runsGit = $true
        }
        elseif ($name -notin 'Write-Output', 'Write-Host', 'Select-String' -or -not (Test-PlainTextParameters $elements)) { return $false }
    }
    return -not ($writesFile -and $runsGit)
}

try {
$received = New-Object System.IO.MemoryStream
[Console]::OpenStandardInput().CopyTo($received)
$received.Position = 0
$hookInput = (New-Object System.IO.StreamReader($received, [Console]::InputEncoding, $true)).ReadToEnd() | ConvertFrom-Json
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
    # Judged from the payload read as UTF-8, which is how it was sent: a typographic quote read in the
    # console's code page would not end a string here as it does when the command runs. Any failure to
    # judge leaves the refusal standing.
    try {
        $utf8 = New-Object System.Text.UTF8Encoding($false, $true)
        $sent = $utf8.GetString($received.ToArray()).TrimStart([char]0xFEFF) | ConvertFrom-Json
        if ($sent.tool_name -ceq 'PowerShell' -and (Test-OnlyMentionsText ([string]$sent.tool_input.command))) { exit 0 }
    }
    catch { }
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
    [Console]::Error.WriteLine('Refused: this command runs Python, and Surl has no Python, committed or throwaway (CLAUDE.md, "No Python"). Use PowerShell, or a C# file-based app (dotnet run tool.cs). If the command only mentions it in text, the guard cannot tell that the text is never run: write that text with the Write or Edit tool. Only the user may override this, by creating the file ' + $toolsOff + ', which turns off all our hooks.')
    exit 2
}
}
catch {
    Write-Output (@{ systemMessage = "refuse-python is off line, so this command was not checked for Python: $($_.Exception.Message) Claude Code works as normal. To mend it, update the checkout (git pull --ff-only); to turn it off, create darkfactory\tools-off under LOCALAPPDATA." } | ConvertTo-Json -Compress)
}

exit 0
