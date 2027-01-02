# Shows what front-door.ps1 does when a hook is broken, that three failures in a row turn a hook off until it,
# Claude Code or a reset changes that, and that the Python guard still refuses through it.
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
    # The time settings.json gives it: the first dotnet format on a fresh runner can take longer than the default.
    $result = Invoke-FrontDoor 'format-cs' (@{ tool_input = @{ file_path = $source } } | ConvertTo-Json -Compress) @('-Seconds', '110')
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

    # Three failures in a row. Each run of the hook adds a line to runs.log, so a run that did not happen shows.
    $runLog = Join-Path $work 'runs.log'
    $counted = Join-Path $work 'counted.ps1'
    $mended = Join-Path $work 'mended'
    $broken = "Add-Content -LiteralPath (Join-Path `$PSScriptRoot 'runs.log') -Value run`r`nif (Test-Path -LiteralPath (Join-Path `$PSScriptRoot 'mended')) { exit 0 }`r`nthrow 'boom'"
    Set-Content -LiteralPath $counted -Value $broken
    function Get-RunCount { if (Test-Path -LiteralPath $runLog) { return @(Get-Content -LiteralPath $runLog).Count } return 0 }
    function Invoke-Counted([string]$Agent = 'claude-code_1-0-0_agent') { return Invoke-FrontDoor 'counted' $tool -Agent $Agent }

    foreach ($call in 1..3) { Assert-OffLine "failure $call is reported" 'counted' 'boom' (Invoke-Counted) }
    $result = Invoke-Counted
    $message = Get-Message $result
    Assert-That 'the fourth call does not run the hook and says it is off and how to reset it' ($result.Code -eq 0 -and (Get-RunCount) -eq 3 -and $message.StartsWith('counted is off:') -and $message -match 'delete the file .+\.json' -and $message -match 'Claude Code works as normal') $result
    $failureFile = if ($message -match 'delete the file (.+?\.json)') { $Matches[1] } else { '' }
    $saved = if ($failureFile) { Get-Content -LiteralPath $failureFile -Raw | ConvertFrom-Json }
    Assert-That 'the failure count has a version number and is under LOCALAPPDATA, outside the repository' ($saved.version -eq 1 -and $saved.failures -eq 3 -and $failureFile.StartsWith($work)) $result

    $result = Invoke-Counted 'claude-code_1-0-1_agent'
    Assert-That 'another Claude Code release runs it again' ((Get-RunCount) -eq 4 -and (Get-Message $result) -match 'is off line') $result

    Add-Content -LiteralPath $counted -Value '# changed'
    $result = Invoke-Counted
    Assert-That 'a changed hook file runs it again' ((Get-RunCount) -eq 5 -and (Get-Message $result) -match 'is off line') $result

    Set-Content -LiteralPath $counted -Value $broken
    $result = Invoke-Counted
    Assert-That 'with the hook file and release as before, it is still off' ((Get-RunCount) -eq 5 -and (Get-Message $result) -match '^counted is off:') $result
    [System.IO.File]::Delete($failureFile)
    $result = Invoke-Counted
    Assert-That 'deleting the failure file runs it again' ((Get-RunCount) -eq 6 -and (Get-Message $result) -match 'is off line') $result

    $null = Invoke-Counted
    $null = New-Item -ItemType File -Path $mended
    $result = Invoke-Counted
    Assert-That 'a run that succeeds forgets the earlier failures' ((Get-RunCount) -eq 8 -and -not (Test-Path -LiteralPath $failureFile)) $result
    [System.IO.File]::Delete($mended)

    foreach ($corrupt in 'garbage', '', '{"version":1,"failures":"many"}', '{"version":99,"failures":99}') {
        [System.IO.File]::WriteAllText($failureFile, $corrupt)
        $before = Get-RunCount
        $result = Invoke-Counted
        Assert-That "a failure file holding '$corrupt' does not stop the hook running" ($result.Code -eq 0 -and (Get-RunCount) -eq ($before + 1) -and (Get-Message $result) -match 'is off line') $result
    }

    # A folder where the file should be: the count can be neither read nor saved.
    [System.IO.File]::Delete($failureFile)
    $null = [System.IO.Directory]::CreateDirectory($failureFile)
    $before = Get-RunCount
    foreach ($call in 1..4) { $result = Invoke-Counted }
    Assert-OffLine 'a failure count that cannot be saved does not block' 'counted' 'boom' $result
    Assert-That 'and the hook keeps being run' ((Get-RunCount) -eq ($before + 4)) $result

    # The guard reports its own failures and exits 0; they count too.
    foreach ($call in 1..3) { $null = Invoke-FrontDoor 'refuse-python' $empty @('-CanRefuse') 'claude-code_2-0-0_agent' }
    $result = Invoke-FrontDoor 'refuse-python' $payload @('-CanRefuse') 'claude-code_2-0-0_agent'
    Assert-That 'a guard that is off says so and refuses nothing' ($result.Code -eq 0 -and -not $result.Err -and (Get-Message $result) -match '^refuse-python is off:.*was not checked') $result
    foreach ($call in 1..4) { $result = Invoke-FrontDoor 'refuse-python' $payload @('-CanRefuse') 'claude-code_3-0-0_agent' }
    Assert-That 'refusing is no failure: the guard still refuses the fourth time' ($result.Code -eq 2 -and $result.Err -match '^Refused:') $result

    foreach ($call in 1..4) { $result = Invoke-FrontDoor 'gone' $session }
    Assert-That 'a session-start hook that is off also tells Claude' ($result.Code -eq 0 -and $result.Out -match 'additionalContext' -and (Get-Message $result) -match '^gone is off:.*may NOT be updated') $result

    $null = New-Item -ItemType Directory -Path (Split-Path $toolsOff -Parent) -Force
    $null = New-Item -ItemType File -Path $toolsOff
    $result = Invoke-FrontDoor 'gone' $session
    Assert-That 'with the off switch a hook that is off is silent' ($result.Code -eq 0 -and -not $result.Out -and -not $result.Err) $result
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
