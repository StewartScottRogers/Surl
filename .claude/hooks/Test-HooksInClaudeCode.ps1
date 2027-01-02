# Starts a real Claude Code with Surl's hooks, healthy and with a fault injected into every one of them, and shows
# that it starts and that its tool calls carry on (compatibility standard, rule 6).
#   powershell -NoProfile -ExecutionPolicy Bypass -File .claude\hooks\Test-HooksInClaudeCode.ps1 [-Claude <claude.exe>]
#
# No sign-in, key or paid service: Claude Code is pointed at a stand-in for the model on this computer, which asks it
# to run one Bash command and write one C# file, so that the session-start hook and every tool hook fire. The token it
# is given is a made-up word that only that stand-in sees.
#
# Each run uses its own temporary project, home folder, LOCALAPPDATA and Claude Code settings, so the real off switch,
# sign-in and checkout are neither read nor touched. The project's .claude holds a copy of this checkout's settings.json
# and hooks. Only the hang run changes the settings: it shortens the front door's -Seconds.
#
# The faults, each in all four hooks at once:
#   missing feature  the hook looks for something its host does not give it (a payload field; git for update-checkout)
#   garbage reply    the hook writes nonsense and ends well
#   hang             the hook never ends
#   crash            the hook's process dies
# Exits 1 when a check fails.
param(
    [string]$Claude = 'claude',
    [string[]]$Fault = @('healthy', 'missing feature', 'garbage reply', 'hang', 'crash')
)

$ErrorActionPreference = 'Stop'
# -File hands "crash,hang" over as one word; and a fault nobody injects must not pass.
$Fault = @($Fault -split ',')
$unknown = @($Fault | Where-Object { $_ -notin 'healthy', 'missing feature', 'garbage reply', 'hang', 'crash' })
if ($unknown) { throw "There is no fault called $($unknown -join ', ')." }
$hooks = 'update-checkout', 'refuse-python', 'format-cs', 'whisper-milestone'
# whisper-milestone is async: Claude Code does not wait for it, and a run may end before it does.
$awaited = 'update-checkout', 'refuse-python', 'format-cs'
# The name Claude Code gives each one's run. whisper-milestone's is PostToolUse:Bash, which Claude Code may cancel,
# with exit code 1, when it ends first.
$runs = @{ 'update-checkout' = 'SessionStart:startup'; 'refuse-python' = 'PreToolUse:Bash'; 'format-cs' = 'PostToolUse:Write' }
. (Join-Path $PSScriptRoot 'ClaudeCodeStandInModel.ps1')
$claudePath = (Get-Command $Claude).Source
# A GitHub runner's temporary folder has a shortened name, which Claude Code and the hooks may not spell alike.
$temporary = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [System.IO.Path]::GetTempPath() }
$work = Join-Path $temporary "surl-claude-test-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $work
$failed = 0

function Invoke-Git([string]$Folder, [string[]]$Arguments) {
    $ErrorActionPreference = 'Continue'
    $said = & git -C $Folder -c user.name=test -c user.email=test@example.invalid -c commit.gpgsign=false -c core.autocrlf=false @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "git $Arguments failed: $said" }
}

# A checkout with a remote to update from, holding a copy of the settings and hooks, with the fault put in.
function New-Project([string]$Folder, [string]$Injected) {
    $project = Join-Path $Folder 'project'
    $hookFolder = Join-Path $project '.claude/hooks'
    $null = New-Item -ItemType Directory -Path $hookFolder
    foreach ($file in @($hooks | ForEach-Object { "$_.ps1" }) + 'front-door.ps1', 'tested-claude-code.txt') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $hookFolder
    }
    $settings = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot '../settings.json'))
    if ($Injected -eq 'hang') { $settings = $settings -replace '-Seconds \d+', '-Seconds 8' }
    [System.IO.File]::WriteAllText((Join-Path $project '.claude/settings.json'), $settings, $utf8)

    foreach ($hook in $hooks) {
        $script = Join-Path $hookFolder "$hook.ps1"
        $code = switch ($Injected) {
            'garbage reply' { "Write-Output '{`"hookSpecificOutput`": garbage <<<'`r`nexit 0" }
            'hang' { 'Start-Sleep 600' }
            'crash' { 'Stop-Process -Id $PID -Force' }
            'missing feature' {
                $was = [System.IO.File]::ReadAllText($script)
                $now = if ($hook -eq 'update-checkout') { $was.Replace("FileName = 'git'", "FileName = 'git-that-is-absent'") }
                else { $was -replace 'tool_input\.(command|file_path)', 'tool_input.absent_field' }
                if ($now -ceq $was) { throw "$hook.ps1 no longer has what the missing feature takes away." }
                $now
            }
            default { $null }
        }
        if ($null -ne $code) { [System.IO.File]::WriteAllText($script, $code, $utf8) }
    }

    Invoke-Git $project 'init', '--quiet', '--initial-branch=main'
    Invoke-Git $project 'add', '-A'
    Invoke-Git $project 'commit', '--quiet', '-m', 'start'
    $remote = Join-Path $Folder 'remote.git'
    Invoke-Git $Folder 'clone', '--quiet', '--bare', $project, $remote
    Invoke-Git $project 'remote', 'add', 'origin', $remote
    Invoke-Git $project 'fetch', '--quiet', 'origin'
    return $project
}

# Asks for the Bash command, then the file, then says it is done, going by how many tool results it has been sent.
function Get-HookRunBlock($Asked, [string]$Project) {
    if (@($Asked.tools | Where-Object { $_.name -eq 'Bash' }).Count) {
        $results = @($Asked.messages | ForEach-Object { $_.content } | Where-Object { $_.type -eq 'tool_result' }).Count
        if ($results -eq 0) { return @{ type = 'tool_use'; id = 'toolu_bash'; name = 'Bash'; input = @{ command = 'echo ran > ran.txt' } } }
        if ($results -eq 1) {
            $file = Join-Path $Project 'Spaced.cs'
            return @{ type = 'tool_use'; id = 'toolu_write'; name = 'Write'; input = @{ file_path = $file; content = "class Spaced`n{`n        int _a;`n}`n" } }
        }
    }
    return @{ type = 'text'; text = 'OK' }
}

# What was wrong with one run; nothing when all is as it should be.
function Get-Problem([string]$Injected, [string]$Folder, [string]$Project, $Run) {
    $said = @($Run.Lines | ForEach-Object { try { $_ | ConvertFrom-Json } catch { } })
    $result = $said | Where-Object { $_.type -eq 'result' } | Select-Object -Last 1
    if (-not $Run.Ended) { return 'Claude Code did not end within 240 seconds.' }
    if (-not $result -or $result.is_error -or $Run.Code -ne 0) {
        return "Claude Code did not carry on: exit code $($Run.Code). $($result.result) $($Run.Err)"
    }
    if (-not (Test-Path -LiteralPath (Join-Path $Project 'ran.txt'))) { 'the Bash tool call did not carry on.' }
    $source = Join-Path $Project 'Spaced.cs'
    if (-not (Test-Path -LiteralPath $source)) { 'the Write tool call did not carry on.' }
    elseif ($Injected -eq 'healthy' -and (Get-Content -LiteralPath $source -Raw) -notmatch '\n    int _a;') { 'format-cs did not format the file.' }

    $responses = @($said | Where-Object { $_.type -eq 'system' -and $_.subtype -eq 'hook_response' })
    foreach ($hook in $awaited) {
        $ofHook = @($responses | Where-Object { $_.hook_name -eq $runs[$hook] })
        if (-not $ofHook.Count) { "Claude Code reported no $($runs[$hook]) hook." }
        foreach ($response in $ofHook) {
            if ($response.exit_code -ne 0) { "the $($runs[$hook]) hook ended with exit code $($response.exit_code): $($response.output)" }
        }
    }

    $everything = $Run.Lines -join "`n"
    $counted = Join-Path $Folder 'home/darkfactory/surl-hook-failures'
    foreach ($hook in $awaited) {
        $failures = @(if (Test-Path -LiteralPath $counted) { Get-ChildItem -LiteralPath $counted -File | Where-Object { $_.Name.StartsWith("$hook-") } })
        if ($Injected -in 'missing feature', 'hang', 'crash') {
            if (-not $everything.Contains("$hook is off line")) { "no message that $hook is off line." }
            if (-not $failures.Count) { "the front door counted no failure of $hook, so the fault may not have happened." }
        }
        elseif ($failures.Count) { "$hook failed." }
    }
    if ($Injected -eq 'garbage reply' -and -not $everything.Contains('garbage <<<')) { 'the garbage reply never reached Claude Code.' }
    if ($Injected -eq 'healthy' -and $everything.Contains(' is off line')) { 'a healthy hook said it is off line.' }
}

try {
    $version = (& $claudePath --version | Out-String).Trim()
    Write-Output "Claude Code $version"
    foreach ($injected in $Fault) {
        $folder = Join-Path $work ($injected -replace ' ', '-')
        $null = New-Item -ItemType Directory -Path $folder
        $project = New-Project $folder $injected
        $arguments = '-p "Do as you are told." --setting-sources project --allowedTools "Bash,Write" --output-format stream-json --verbose --include-hook-events'
        $run = Invoke-ClaudeCode $claudePath $folder $project $arguments { param($asked) Get-HookRunBlock $asked $project }
        $problems = @(Get-Problem $injected $folder $project $run)
        if ($problems.Count) {
            $failed++
            Write-Output "FAIL  $injected ($($run.Seconds) s)"
            $problems | ForEach-Object { Write-Output "        $_" }
            $run.Lines | Where-Object { $_ -match 'hook_response|"type":"result"' } | ForEach-Object { Write-Output "        $_" }
        }
        else { Write-Output "pass  $injected ($($run.Seconds) s): Claude Code started and both tool calls carried on." }
        if ($injected -in 'missing feature', 'hang', 'crash') {
            $seen = Test-Path -Path (Join-Path $folder 'home/darkfactory/surl-hook-failures/whisper-milestone-*.json')
            Write-Output "        whisper-milestone (async): its failure was $(if ($seen) { 'counted' } else { 'NOT seen before Claude Code ended' })."
        }
    }
}
finally {
    # Only the folder this run made.
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failed) { Write-Output "$failed run(s) failed."; exit 1 }
Write-Output 'Every run passed.'
