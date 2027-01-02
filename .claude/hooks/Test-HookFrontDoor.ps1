# Shows what front-door.ps1 does when a hook is broken, and that the Python guard still refuses through it.
#   powershell -NoProfile -ExecutionPolicy Bypass -File .claude\hooks\Test-HookFrontDoor.ps1
# Every hook runs as a child process from a copy in a new temporary folder, with LOCALAPPDATA and the home
# folder pointed there, so the real off switch and whisper.off are neither read nor touched.
# Exits 1 when a check fails.

$ErrorActionPreference = 'Stop'
$work = Join-Path ([System.IO.Path]::GetTempPath()) "surl-hook-test-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $work
$toolsOff = Join-Path $work 'darkfactory/tools-off'
$failed = 0
$passed = 0

function Invoke-Script([string]$Name, [string[]]$Arguments, [string]$Payload, [string]$Agent = '') {
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = (Get-Process -Id $PID).Path
    $start.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $work $Name)`" $($Arguments -join ' ')"
    $start.WorkingDirectory = $work
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.EnvironmentVariables['LOCALAPPDATA'] = $work
    $start.EnvironmentVariables['USERPROFILE'] = $work
    $start.EnvironmentVariables['HOMEDRIVE'] = $work.Substring(0, 2)
    $start.EnvironmentVariables['HOMEPATH'] = $work.Substring(2)
    $start.EnvironmentVariables['CLAUDE_PROJECT_DIR'] = $work
    $start.EnvironmentVariables['AI_AGENT'] = $Agent
    $process = [System.Diagnostics.Process]::Start($start)
    $output = $process.StandardOutput.ReadToEndAsync()
    $failure = $process.StandardError.ReadToEndAsync()
    $process.StandardInput.Write($Payload)
    $process.StandardInput.Close()
    $process.WaitForExit()
    return @{ Code = $process.ExitCode; Out = $output.Result.Trim(); Err = $failure.Result.Trim() }
}

function Invoke-FrontDoor([string]$Hook, [string]$Payload, [string[]]$More = @(), [string]$Agent = '') {
    return Invoke-Script 'front-door.ps1' (@('-Hook', $Hook) + $More) $Payload $Agent
}

function Assert-That([string]$Name, [bool]$Holds, $Result) {
    if ($Holds) { $script:passed++; Write-Output "pass  $Name" }
    else { $script:failed++; Write-Output "FAIL  $Name (exit $($Result.Code); out: $($Result.Out); err: $($Result.Err))" }
}

function Get-Message($Result) {
    try { return [string]($Result.Out | ConvertFrom-Json).systemMessage } catch { return '' }
}

# A broken hook must be named, with its reason and the way to turn it off, and must not block.
function Assert-OffLine([string]$Name, [string]$Hook, [string]$Reason, $Result) {
    $message = Get-Message $Result
    $holds = $Result.Code -eq 0 -and $message.StartsWith("$Hook is off line") -and $message -match $Reason -and
        $message -match 'Claude Code works as normal' -and $message -match 'tools-off' -and $message -match 'git pull|update the checkout'
    Assert-That $Name $holds $Result
}

try {
    foreach ($file in 'front-door.ps1', 'tested-claude-code.txt', 'format-cs.ps1', 'refuse-python.ps1', 'whisper-milestone.ps1') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $work
    }
    Set-Content -LiteralPath (Join-Path $work 'unparsable.ps1') -Value 'if ('
    Set-Content -LiteralPath (Join-Path $work 'throws.ps1') -Value "throw 'boom'"
    Set-Content -LiteralPath (Join-Path $work 'exits-two.ps1') -Value 'exit 2'
    Set-Content -LiteralPath (Join-Path $work 'hangs.ps1') -Value 'Start-Sleep 60'
    Set-Content -LiteralPath (Join-Path $work 'session.ps1') -Value "'Checkout up to date.'"

    $tool = '{"hook_event_name":"PreToolUse","tool_input":{"command":"git status"}}'
    Assert-OffLine 'missing script' 'absent' 'is missing' (Invoke-FrontDoor 'absent' $tool)
    Assert-OffLine 'script that does not parse' 'unparsable' 'does not parse' (Invoke-FrontDoor 'unparsable' $tool)
    Assert-OffLine 'script that throws' 'throws' 'exit code 1.*boom' (Invoke-FrontDoor 'throws' $tool)
    Assert-OffLine 'broken guard does not block' 'throws' 'was not checked' (Invoke-FrontDoor 'throws' $tool @('-CanRefuse'))
    Assert-OffLine 'exit 2 from a hook that is no guard does not block' 'exits-two' 'exit code 2' (Invoke-FrontDoor 'exits-two' $tool)
    Assert-OffLine 'script that hangs' 'hangs' 'did not finish within 5 seconds' (Invoke-FrontDoor 'hangs' $tool @('-Seconds', '5'))

    $empty = '{"tool_input":{}}'
    Assert-OffLine 'guard without tool_input.command' 'refuse-python' 'no tool_input\.command' (Invoke-FrontDoor 'refuse-python' $empty @('-CanRefuse'))
    Assert-OffLine 'format-cs without tool_input.file_path' 'format-cs' 'no tool_input\.file_path' (Invoke-FrontDoor 'format-cs' $empty)
    Assert-OffLine 'format-cs with a payload that is not JSON' 'format-cs' 'exit code 1' (Invoke-FrontDoor 'format-cs' 'garbage')
    Assert-OffLine 'whisper without tool_input.command' 'whisper-milestone' 'no tool_input\.command' (Invoke-FrontDoor 'whisper-milestone' $empty)
    Assert-OffLine 'whisper without tool_response' 'whisper-milestone' 'no tool_response' (Invoke-FrontDoor 'whisper-milestone' $tool)

    $result = Invoke-FrontDoor 'whisper-milestone' '{"tool_input":{"command":"git status"},"tool_response":{"stdout":""}}'
    Assert-That 'whisper with nothing to say is silent' ($result.Code -eq 0 -and -not $result.Out -and -not $result.Err) $result

    $source = Join-Path $work 'Spaced.cs'
    Set-Content -LiteralPath $source -Value "class Spaced`r`n{`r`n        int _a;`r`n}"
    $result = Invoke-FrontDoor 'format-cs' (@{ tool_input = @{ file_path = $source } } | ConvertTo-Json -Compress)
    Assert-That 'format-cs formats through the front door' ($result.Code -eq 0 -and -not $result.Out -and (Get-Content -LiteralPath $source -Raw) -match '\n    int _a;') $result

    $session = '{"hook_event_name":"SessionStart","source":"startup"}'
    $result = Invoke-FrontDoor 'session' $session -Agent 'claude-code_999-0-0_agent'
    Assert-That 'newer Claude Code keeps working, with a note' ($result.Code -eq 0 -and $result.Out -match '^Checkout up to date\.' -and $result.Out -match 'Note: Claude Code 999\.0\.0 is newer') $result
    $tested = (Get-Content -LiteralPath (Join-Path $work 'tested-claude-code.txt') -TotalCount 1).Trim() -replace '\.', '-'
    $result = Invoke-FrontDoor 'session' $session -Agent "claude-code_${tested}_agent"
    Assert-That 'tested Claude Code gets no note' ($result.Code -eq 0 -and $result.Out -eq 'Checkout up to date.') $result
    $result = Invoke-FrontDoor 'absent' $session
    Assert-That 'broken session-start hook also tells Claude' ($result.Code -eq 0 -and $result.Out -match 'additionalContext' -and $result.Out -match 'may NOT be updated') $result

    # The interpreter's name is put together here, so that no command line that shows this script runs it.
    $py = 'py' + 'thon'
    $commands = "$py -c 1", "${py}3 x.$($py.Substring(0,2))", "cd a && $py", "bash -c `"$py -`"", "echo `$($py -V)", 'py.exe -3', 'git status', "git commit -m 'no $py here'"
    foreach ($command in $commands) {
        $payload = @{ hook_event_name = 'PreToolUse'; tool_input = @{ command = $command } } | ConvertTo-Json -Compress
        $direct = Invoke-Script 'refuse-python.ps1' @() $payload
        $through = Invoke-FrontDoor 'refuse-python' $payload @('-CanRefuse')
        Assert-That "guard answers the same through the front door (exit $($direct.Code)): $command" ($through.Code -eq $direct.Code -and $through.Out -eq $direct.Out -and $through.Err -eq $direct.Err) $through
    }
    $payload = @{ tool_input = @{ command = "$py -c 1" } } | ConvertTo-Json -Compress
    $result = Invoke-FrontDoor 'refuse-python' $payload @('-CanRefuse')
    Assert-That 'guard refuses through the front door' ($result.Code -eq 2 -and $result.Err -match '^Refused:') $result

    $null = New-Item -ItemType Directory -Path (Split-Path $toolsOff -Parent)
    $null = New-Item -ItemType File -Path $toolsOff
    $result = Invoke-FrontDoor 'throws' $tool
    Assert-That 'with the off switch a broken hook is silent' ($result.Code -eq 0 -and -not $result.Out -and -not $result.Err) $result
    $result = Invoke-FrontDoor 'refuse-python' $payload @('-CanRefuse')
    Assert-That 'with the off switch the guard says it is off and does not refuse' ($result.Code -eq 0 -and (Get-Message $result) -match 'refuse-python is off') $result
}
finally {
    # Only the folder this run made.
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Output "$passed passed, $failed failed."
if ($failed) { exit 1 }
