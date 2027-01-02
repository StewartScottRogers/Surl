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
$utf8 = New-Object System.Text.UTF8Encoding($false)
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

# One server-sent event stream or message holding a single block, as the model's API answers.
function Get-ModelReply($Block, [bool]$Streamed) {
    $stop = if ($Block.type -eq 'tool_use') { 'tool_use' } else { 'end_turn' }
    $message = [ordered]@{
        id = "msg_$([guid]::NewGuid().ToString('N'))"; type = 'message'; role = 'assistant'; model = 'claude-stand-in'
        content = @($Block); stop_reason = $stop; stop_sequence = $null; usage = @{ input_tokens = 1; output_tokens = 1 }
    }
    if (-not $Streamed) { return ConvertTo-Json $message -Depth 8 -Compress }

    $message.content = @()
    $message.stop_reason = $null
    if ($Block.type -eq 'tool_use') {
        $start = @{ type = 'tool_use'; id = $Block.id; name = $Block.name; input = @{} }
        $delta = @{ type = 'input_json_delta'; partial_json = (ConvertTo-Json $Block.input -Compress) }
    }
    else {
        $start = @{ type = 'text'; text = '' }
        $delta = @{ type = 'text_delta'; text = $Block.text }
    }
    $parts = @(
        @{ type = 'message_start'; message = $message },
        @{ type = 'content_block_start'; index = 0; content_block = $start },
        @{ type = 'content_block_delta'; index = 0; delta = $delta },
        @{ type = 'content_block_stop'; index = 0 },
        @{ type = 'message_delta'; delta = @{ stop_reason = $stop; stop_sequence = $null }; usage = @{ output_tokens = 1 } },
        @{ type = 'message_stop' })
    return -join ($parts | ForEach-Object { "event: $($_.type)`ndata: $(ConvertTo-Json $_ -Depth 8 -Compress)`n`n" })
}

# Asks for the Bash command, then the file, then says it is done, going by how many tool results it has been sent.
function Send-ModelReply($Context, [string]$Project) {
    $request = (New-Object System.IO.StreamReader($Context.Request.InputStream, [System.Text.Encoding]::UTF8)).ReadToEnd()
    $response = $Context.Response
    $path = $Context.Request.Url.AbsolutePath
    if ($path -ne '/v1/messages') {
        $body = if ($path -eq '/v1/messages/count_tokens') { '{"input_tokens":1}' } else { '{}' }
        $response.ContentType = 'application/json'
    }
    else {
        $asked = $request | ConvertFrom-Json
        $block = @{ type = 'text'; text = 'OK' }
        if (@($asked.tools | Where-Object { $_.name -eq 'Bash' }).Count) {
            $results = @($asked.messages | ForEach-Object { $_.content } | Where-Object { $_.type -eq 'tool_result' }).Count
            if ($results -eq 0) { $block = @{ type = 'tool_use'; id = 'toolu_bash'; name = 'Bash'; input = @{ command = 'echo ran > ran.txt' } } }
            elseif ($results -eq 1) {
                $file = Join-Path $Project 'Spaced.cs'
                $block = @{ type = 'tool_use'; id = 'toolu_write'; name = 'Write'; input = @{ file_path = $file; content = "class Spaced`n{`n        int _a;`n}`n" } }
            }
        }
        $response.ContentType = if ($asked.stream) { 'text/event-stream' } else { 'application/json' }
        $body = Get-ModelReply $block ([bool]$asked.stream)
    }
    $bytes = $utf8.GetBytes($body)
    $response.ContentLength64 = $bytes.Length
    $response.OutputStream.Write($bytes, 0, $bytes.Length)
    $response.Close()
}

# A loopback port that was free a moment ago, and the stand-in listening on it.
function Start-ModelStandIn {
    $probe = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
    $probe.Start()
    $port = $probe.LocalEndpoint.Port
    $probe.Stop()
    $listener = New-Object System.Net.HttpListener
    $listener.Prefixes.Add("http://localhost:$port/")
    $listener.Start()
    return @{ Listener = $listener; Url = "http://localhost:$port" }
}

# Runs Claude Code once in the project and answers it until it ends.
function Invoke-ClaudeCode([string]$Folder, [string]$Project) {
    $model = Start-ModelStandIn
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $claudePath
    $start.Arguments = '-p "Do as you are told." --setting-sources project --allowedTools "Bash,Write" --output-format stream-json --verbose --include-hook-events'
    $start.WorkingDirectory = $Project
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = $utf8
    # Nothing of a session this may be run from, and nothing that signs in.
    foreach ($name in @($start.EnvironmentVariables.Keys)) {
        if ($name -match '^(CLAUDECODE|CLAUDE_(?!CODE_GIT_BASH_PATH)|ANTHROPIC_|AI_AGENT|HERDR|GIT_DIR|GIT_WORK_TREE)') {
            $start.EnvironmentVariables.Remove($name)
        }
    }
    $userFolder = Join-Path $Folder 'home'
    $null = New-Item -ItemType Directory -Path $userFolder
    foreach ($name in 'USERPROFILE', 'HOME', 'LOCALAPPDATA', 'APPDATA') { $start.EnvironmentVariables[$name] = $userFolder }
    $start.EnvironmentVariables['HOMEDRIVE'] = $userFolder.Substring(0, 2)
    $start.EnvironmentVariables['HOMEPATH'] = $userFolder.Substring(2)
    $start.EnvironmentVariables['CLAUDE_CONFIG_DIR'] = Join-Path $Folder 'config'
    $start.EnvironmentVariables['ANTHROPIC_BASE_URL'] = $model.Url
    $start.EnvironmentVariables['ANTHROPIC_AUTH_TOKEN'] = 'no-sign-in-stand-in'
    $start.EnvironmentVariables['DISABLE_AUTOUPDATER'] = '1'
    $start.EnvironmentVariables['CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC'] = '1'

    $process = $null
    try {
        $process = [System.Diagnostics.Process]::Start($start)
        $output = $process.StandardOutput.ReadToEndAsync()
        $complaint = $process.StandardError.ReadToEndAsync()
        $process.StandardInput.Close()
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        $next = $model.Listener.GetContextAsync()
        while (-not $process.HasExited -and $clock.Elapsed.TotalSeconds -lt 240) {
            if ($next.Wait(100)) {
                Send-ModelReply $next.Result $Project
                $next = $model.Listener.GetContextAsync()
            }
        }
        $ended = $process.HasExited
        if (-not $ended) { $null = & "$env:SystemRoot\System32\taskkill.exe" /PID $process.Id /T /F }
        # Bounded, because a hook Claude Code did not wait for can hold these pipes open.
        $null = [System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]@($output, $complaint), 5000)
        return @{
            Ended   = $ended
            Code    = if ($ended) { $process.ExitCode } else { -1 }
            Seconds = [int]$clock.Elapsed.TotalSeconds
            Lines   = if ($output.IsCompleted) { $output.Result -split "`n" } else { @() }
            Err     = if ($complaint.IsCompleted) { $complaint.Result.Trim() } else { '' }
        }
    }
    finally { $model.Listener.Close() }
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
        $run = Invoke-ClaudeCode $folder $project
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
