# Runs a real Claude Code with no sign-in, key or paid service: a stand-in for the model on this computer answers it.
# Dot-source it. Test-HooksInClaudeCode.ps1 (the hooks) and Application/Surl.Mcp/Test-SurlMcpInClaudeCode.ps1
# (surl-mcp) do.

$utf8 = New-Object System.Text.UTF8Encoding($false)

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

# Answers one request. $ChooseBlock is given each request for a message, and its text, and returns the block to answer.
function Send-ModelReply($Context, [scriptblock]$ChooseBlock) {
    $request = (New-Object System.IO.StreamReader($Context.Request.InputStream, [System.Text.Encoding]::UTF8)).ReadToEnd()
    $response = $Context.Response
    $path = $Context.Request.Url.AbsolutePath
    if ($path -ne '/v1/messages') {
        $body = if ($path -eq '/v1/messages/count_tokens') { '{"input_tokens":1}' } else { '{}' }
        $response.ContentType = 'application/json'
    }
    else {
        $asked = $request | ConvertFrom-Json
        $block = & $ChooseBlock $asked $request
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

# Runs Claude Code once in $WorkingDirectory, with its home, LOCALAPPDATA and settings under $Folder, and answers it
# until it ends. Arguments is its command line; Environment adds variables of its own.
function Invoke-ClaudeCode([string]$ClaudePath, [string]$Folder, [string]$WorkingDirectory, [string]$Arguments, [scriptblock]$ChooseBlock, [hashtable]$Environment = @{}) {
    $model = Start-ModelStandIn
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $ClaudePath
    $start.Arguments = $Arguments
    $start.WorkingDirectory = $WorkingDirectory
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = $utf8
    # Nothing of a session this may be run from, and nothing that signs in.
    foreach ($name in @($start.EnvironmentVariables.Keys)) {
        if ($name -match '^(CLAUDECODE|CLAUDE_(?!CODE_GIT_BASH_PATH)|ANTHROPIC_|AI_AGENT|HERDR|GIT_DIR|GIT_WORK_TREE|MCP_)') {
            $start.EnvironmentVariables.Remove($name)
        }
    }
    $userFolder = Join-Path $Folder 'home'
    $null = New-Item -ItemType Directory -Path $userFolder -Force
    foreach ($name in 'USERPROFILE', 'HOME', 'LOCALAPPDATA', 'APPDATA') { $start.EnvironmentVariables[$name] = $userFolder }
    $start.EnvironmentVariables['HOMEDRIVE'] = $userFolder.Substring(0, 2)
    $start.EnvironmentVariables['HOMEPATH'] = $userFolder.Substring(2)
    $start.EnvironmentVariables['CLAUDE_CONFIG_DIR'] = Join-Path $Folder 'config'
    $start.EnvironmentVariables['ANTHROPIC_BASE_URL'] = $model.Url
    $start.EnvironmentVariables['ANTHROPIC_AUTH_TOKEN'] = 'no-sign-in-stand-in'
    $start.EnvironmentVariables['DISABLE_AUTOUPDATER'] = '1'
    $start.EnvironmentVariables['CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC'] = '1'

    foreach ($name in $Environment.Keys) { $start.EnvironmentVariables[$name] = $Environment[$name] }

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
                Send-ModelReply $next.Result $ChooseBlock
                $next = $model.Listener.GetContextAsync()
            }
        }
        $ended = $process.HasExited
        if (-not $ended) { $null = & "$env:SystemRoot\System32\taskkill.exe" /PID $process.Id /T /F }
        # Bounded, because a process Claude Code did not wait for can hold these pipes open.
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
