# Starts a real Claude Code with surl-mcp as its MCP server, healthy and with a fault injected into the real tool
# behind the front door (ADR-0258), and shows that Claude Code starts and its tool calls carry on (compatibility
# standard, rule 6).
#   powershell -NoProfile -ExecutionPolicy Bypass -File Application\Surl.Mcp\Test-SurlMcpInClaudeCode.ps1 [-Claude <claude.exe>]
#
# No sign-in, key or paid service: Claude Code is pointed at a stand-in for the model on this computer
# (.claude/hooks/ClaudeCodeStandInModel.ps1), which asks it to run one Bash command and then surl-mcp's list_servers.
# Each run uses its own temporary home folder, LOCALAPPDATA and Claude Code settings, so the real off switch, sign-in
# and failure count are neither read nor touched.
#
# It tests this checkout's surl-mcp as the tool package runs it: published to a temporary folder without native AOT,
# so that a .NET startup hook, built here, can put a fault into the child process and nothing else. The native
# binaries of a release are not tested.
#
# The faults:
#   missing feature  the real tool asks its runtime for a method that is not there
#   garbage reply    the real tool answers the handshake with nonsense
#   hang             the real tool never answers. Claude Code gives a server 30 seconds to connect, the same time the
#                    front door gives the real tool, so with Claude Code as it comes only the carrying on is shown
#   patient hang     the same, with Claude Code given 60 seconds (MCP_TIMEOUT): the front door's answer reaches it
#   crash            the real tool's process dies
# Exits 1 when a check fails.
param(
    [string]$Claude = 'claude',
    [string[]]$Fault = @('healthy', 'missing feature', 'garbage reply', 'hang', 'patient hang', 'crash')
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../.claude/hooks/ClaudeCodeStandInModel.ps1')
# -File hands "crash,hang" over as one word; and a fault nobody injects must not pass.
$Fault = @($Fault -split ',')
$unknown = @($Fault | Where-Object { $_ -notin 'healthy', 'missing feature', 'garbage reply', 'hang', 'patient hang', 'crash' })
if ($unknown) { throw "There is no fault called $($unknown -join ', ')." }
$claudePath = (Get-Command $Claude).Source
$temporary = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [System.IO.Path]::GetTempPath() }
$work = Join-Path $temporary "surl-mcp-claude-test-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $work
$failed = 0

# The .NET runtime runs StartupHook.Initialize before the program's Main, here only in the front door's child.
$hookSource = @'
using System;
using System.Reflection;
using System.Threading;

internal static class StartupHook
{
    public static void Initialize()
    {
        var fault = Environment.GetEnvironmentVariable("SURL_MCP_TEST_FAULT");
        if (fault is null || Environment.GetEnvironmentVariable("SURL_MCP_BEHIND_FRONT_DOOR") is null)
        {
            return;
        }

        switch (fault)
        {
            case "missing feature":
                throw new MissingMethodException("System.IO.Stream", "AMethodThisRuntimeDoesNotHave");
            case "garbage reply":
                Console.Out.WriteLine("{\"jsonrpc\": garbage <<<");
                Console.Out.Flush();
                Thread.Sleep(Timeout.Infinite);
                break;
            case "hang":
            case "patient hang":
                Thread.Sleep(Timeout.Infinite);
                break;
            case "crash":
                Environment.FailFast("injected crash");
                break;
        }
    }
}
'@

function Invoke-Dotnet([string[]]$Arguments) {
    $ErrorActionPreference = 'Continue'
    $said = & dotnet @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "dotnet $Arguments failed: $($said | Out-String)" }
}

# This checkout's surl-mcp, and the startup hook that injects the faults.
function Build-Subjects {
    $tool = Join-Path $work 'surl-mcp'
    Invoke-Dotnet 'publish', (Join-Path $PSScriptRoot 'Surl.Mcp.csproj'), '-c', 'Release', '-p:PublishAot=false', '-m:2', '-o', $tool

    $source = Join-Path $work 'fault'
    $null = New-Item -ItemType Directory -Path $source
    Set-Content -LiteralPath (Join-Path $source 'StartupHook.cs') -Value $hookSource
    Set-Content -LiteralPath (Join-Path $source 'InjectedFault.csproj') -Value '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>'
    $built = Join-Path $work 'fault-built'
    Invoke-Dotnet 'build', (Join-Path $source 'InjectedFault.csproj'), '-c', 'Release', '-m:2', '-o', $built

    return @{ Tool = Join-Path $tool 'surl-mcp.exe'; Hook = Join-Path $built 'InjectedFault.dll' }
}

# Asks for the Bash command, then list_servers when Claude Code offers it, then says it is done.
function Get-McpRunBlock($Asked, [string]$Request, [string]$Command, $Seen) {
    if ($Request.Contains('surl-mcp is off line')) { $Seen.OffLine = $true }
    $names = @($Asked.tools | ForEach-Object { $_.name })
    if ($names -contains 'Bash') {
        $results = @($Asked.messages | ForEach-Object { $_.content } | Where-Object { $_.type -eq 'tool_result' }).Count
        if ($results -eq 0) { return @{ type = 'tool_use'; id = 'toolu_bash'; name = 'Bash'; input = @{ command = $Command } } }
        if ($results -eq 1 -and $names -contains 'mcp__surl__list_servers') {
            return @{ type = 'tool_use'; id = 'toolu_list'; name = 'mcp__surl__list_servers'; input = @{} }
        }
    }
    return @{ type = 'text'; text = 'OK' }
}

# What was wrong with one run; nothing when all is as it should be.
function Get-Problem([string]$Injected, [string]$Folder, $Run, $Seen) {
    $said = @($Run.Lines | ForEach-Object { try { $_ | ConvertFrom-Json } catch { } })
    $result = $said | Where-Object { $_.type -eq 'result' } | Select-Object -Last 1
    if (-not $Run.Ended) { return 'Claude Code did not end within 240 seconds.' }
    if (-not $result -or $result.is_error -or $Run.Code -ne 0) {
        return "Claude Code did not carry on: exit code $($Run.Code). $($result.result) $($Run.Err)"
    }
    if (-not (Test-Path -LiteralPath (Join-Path $Folder 'project/ran.txt'))) { 'the Bash tool call did not carry on.' }

    $start = $said | Where-Object { $_.type -eq 'system' -and $_.subtype -eq 'init' } | Select-Object -First 1
    $status = @($start.mcp_servers | Where-Object { $_.name -eq 'surl' }).status
    $listed = @($said | ForEach-Object { $_.message.content } | Where-Object { $_.type -eq 'tool_result' -and $_.tool_use_id -eq 'toolu_list' })
    $counts = Join-Path $Folder 'home/darkfactory'
    $counted = @(if (Test-Path -LiteralPath $counts) { Get-ChildItem -LiteralPath $counts -Filter 'surl-mcp-failures-*.txt' -File })
    # Claude Code's own limit ends first or not, so all that is sure of a hang is that Claude Code carried on.
    if ($Injected -eq 'hang') {
        Write-Host "        Claude Code's status for surl-mcp: $status."
        return
    }
    if ($status -notin 'connected', 'pending') { "Claude Code did not connect to surl-mcp: status '$status'." }

    if ($Injected -eq 'healthy') {
        if (-not $listed.Count) { 'list_servers was not called.' }
        elseif ($listed[0].is_error) { "list_servers failed: $($listed[0].content | Out-String)" }
        if ($counted.Count) { 'a healthy surl-mcp counted a failure.' }
        if ($Seen.OffLine) { 'a healthy surl-mcp said it is off line.' }
    }
    else {
        if (-not $Seen.OffLine) { 'the message that surl-mcp is off line never reached the model.' }
        if (@($start.tools | Where-Object { $_ -like 'mcp__surl__*' }).Count) { 'an off-line surl-mcp still offered tools.' }
        if ($counted.Count -ne 1) { 'the front door counted no failure, so the fault may not have happened.' }
        else { Write-Host "        counted: $((Get-Content -LiteralPath $counted[0].FullName)[2])" }
    }
}

try {
    $version = (& $claudePath --version | Out-String).Trim()
    Write-Output "Claude Code $version"
    $built = Build-Subjects
    foreach ($injected in $Fault) {
        $folder = Join-Path $work ($injected -replace ' ', '-')
        $project = Join-Path $folder 'project'
        $null = New-Item -ItemType Directory -Path $project
        $server = @{ type = 'stdio'; command = $built.Tool; args = @() }
        if ($injected -ne 'healthy') { $server.env = @{ DOTNET_STARTUP_HOOKS = $built.Hook; SURL_MCP_TEST_FAULT = $injected } }
        $config = Join-Path $folder 'mcp.json'
        [System.IO.File]::WriteAllText($config, (ConvertTo-Json @{ mcpServers = @{ surl = $server } } -Depth 5), $utf8)

        $arguments = "-p `"Do as you are told.`" --mcp-config `"$config`" --strict-mcp-config --setting-sources project " +
            '--allowedTools "Bash,mcp__surl__list_servers" --output-format stream-json --verbose'
        # Claude Code does not wait for a slow MCP server. This command outlasts the front door's 30 seconds, so that
        # the session sees the hung tool go off line while it is still at work.
        $command = if ($injected -eq 'patient hang') { 'sleep 40; echo ran > ran.txt' } else { 'echo ran > ran.txt' }
        # Claude Code otherwise holds MCP tools back until its ToolSearch tool loads them, which the stand-in does not do.
        $environment = @{ ENABLE_TOOL_SEARCH = 'false' }
        if ($injected -eq 'patient hang') { $environment.MCP_TIMEOUT = '60000' }
        $seen = @{ OffLine = $false }
        $run = Invoke-ClaudeCode $claudePath $folder $project $arguments { param($asked, $request) Get-McpRunBlock $asked $request $command $seen } $environment
        $problems = @(Get-Problem $injected $folder $run $seen)
        if ($problems.Count) {
            $failed++
            Write-Output "FAIL  $injected ($($run.Seconds) s)"
            $problems | ForEach-Object { Write-Output "        $_" }
            $run.Lines | Where-Object { $_ -match '"subtype":"init"|"type":"result"' } | ForEach-Object { Write-Output "        $_" }
        }
        else { Write-Output "pass  $injected ($($run.Seconds) s): Claude Code started and its tool calls carried on." }
    }
}
finally {
    # Only the folder this run made.
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failed) { Write-Output "$failed run(s) failed."; exit 1 }
Write-Output 'Every run passed.'
