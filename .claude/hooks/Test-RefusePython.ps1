# Shows what refuse-python.ps1 refuses and what it lets pass.
#   powershell -NoProfile -ExecutionPolicy Bypass -File .claude\hooks\Test-RefusePython.ps1 [-Guard <script>]
# No command below is ever run: each is only handed to the guard as the text of a payload. The guard runs as a
# child process with LOCALAPPDATA and the home folder pointed at a new temporary folder, so the real off switch
# is neither read nor touched. In the cases, PY stands for the interpreter's name.
# Exits 1 when a check fails.
param([string]$Guard = (Join-Path $PSScriptRoot 'refuse-python.ps1'))

$ErrorActionPreference = 'Stop'
$work = Join-Path ([System.IO.Path]::GetTempPath()) "surl-guard-test-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $work
$failed = 0
$passed = 0

function Get-ExitCode([string]$Tool, [string]$Command) {
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = (Get-Process -Id $PID).Path
    $start.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$Guard`""
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.EnvironmentVariables['LOCALAPPDATA'] = $work
    $start.EnvironmentVariables['USERPROFILE'] = $work
    $process = [System.Diagnostics.Process]::Start($start)
    $output = $process.StandardOutput.ReadToEndAsync()
    $failure = $process.StandardError.ReadToEndAsync()
    $payload = @{ hook_event_name = 'PreToolUse'; tool_name = $Tool; tool_input = @{ command = $Command } } | ConvertTo-Json -Compress
    # As bytes, because Claude Code sends UTF-8 and the console's own encoding here may be another.
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($payload)
    $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $process.StandardInput.Close()
    $process.WaitForExit()
    $null = $output.Result, $failure.Result
    return $process.ExitCode
}

function Assert-Exit([int]$Expected, [string]$Tool, [string]$Case) {
    $command = $Case.Replace('PY', ('py' + 'thon'))
    $code = Get-ExitCode $Tool $command
    $shown = $Case -replace '\r?\n', '\n'
    if ($code -eq $Expected) { $script:passed++; Write-Output "pass  exit $Expected $Tool`: $shown" }
    else { $script:failed++; Write-Output "FAIL  expected $Expected, got $code, $Tool`: $shown" }
}

# Refused before BL-3278 and refused still, whichever tool: each runs the interpreter.
$runsIt = @(
    'PY -c 1'
    'PY3 x.py'
    'PY3.12 -V'
    'PYw x.py'
    'py.exe -3'
    'cd a && PY'
    'cd a; PY'
    'true || PY -V'
    "cd a`nPY -V"
    'echo x | PY -'
    '(PY -V)'
    'echo `PY -V`'
    'echo "`PY -V`"'
    'echo $(PY -V)'
    'echo "$(PY -V)"'
    'bash -c "PY -"'
    'sh -c PY'
    'bash -c ''cd a; PY -V'''
    'pwsh -Command "cd a; PY -V"'
    'pwsh -NoProfile -Command "& PY -V"'
    'powershell -Command "cd a; PY"'
    'cmd /c "PY -V"&PY'
    'cmd /c "cd a & PY -V"'
    'Invoke-Expression "cd a; PY -V"'
    'iex ''1; PY -V'''
    '& PY -V'
    '& "PY" -V'
    '& ''C:\Tools\PY.exe'' -V'
    "@'`nPY -V`n'@ | bash"
    "@'`nPY -V`n'@ | pwsh -Command -"
    "@`"`nPY -V`n`"@ | iex"
    "bash <<'EOF'`nPY -V`nEOF"
    '''cd a; PY -V'' | bash'
    '''x | PY -'' | powershell -Command -'
    '$c = ''1; PY -V''; iex $c'
    '$c = ''1; PY -V''; & ([scriptblock]::Create($c))'
    '$c = ''1; PY -V''; Invoke-Command -ScriptBlock ([scriptblock]::Create($c))'
    '$ExecutionContext.InvokeCommand.InvokeScript(''1; PY -V'')'
    'Start-Process cmd -ArgumentList ''/c cd a & PY'''
    'saps pwsh ''-c 1; PY'''
    'ssh host "cd a; PY -V"'
    'wsl PY -V'
    'wsl bash -c "PY -V"'
    'env PY -V'
    'xargs PY'
    'sudo PY'
    'if true; then PY -V; fi'
    'for x in a; do PY -V; done'
    'find . -exec PY {} +'
    'git -c alias.x=''!cd .; PY'' x'
    'git rebase -x "true; PY -V" HEAD~1'
    'git submodule foreach "true; PY -V"'
    'git fetch --upload-pack="true; PY" .'
    'git commit -m x; PY -V'
    'git commit -m ''a; PY''; PY -V'
    'git commit -m "$(PY -V)"'
    'Write-Output "a $(PY -V)"'
    'Write-Output ''; PY'' | Invoke-Expression'
    'Write-Output (PY -V)'
    'Write-Output x -OutVariable v; PY -V'
    'Set-Content a.ps1 ''1; PY -V''; .\a.ps1'
    'Set-Content a.ps1 ''1; PY -V''; & .\a.ps1'
    'Set-Content a.cmd ''x & PY -V''; cmd /c a.cmd'
    'Set-Content function:Write-Output ''1; PY -V''; Write-Output'
    'Set-Content -Path Function:\git ''1; PY -V''; git commit'
    'Set-Content -Path:function:git -Value ''1; PY -V''; git commit'
    'Set-Content -Pa function:git ''1; PY -V''; git commit'
    'Set-Content alias:Select-String PY; Select-String ''; PY'''
    '$function:git = ''1; PY -V''; git commit'
    '$env:GIT_EDITOR = ''true; PY -V''; git commit'
    "Set-Content .git/hooks/pre-commit '#!/bin/sh`nPY -V'; git commit -m x"
    "Set-Content hooks.txt 'a`nPY -V'; git commit -m x"
    'Write-Output ''; PY'' > a.ps1; .\a.ps1'
    'Write-Output ''1; PY -V'' -OutVariable function:git; git commit'
    'Write-Host ''; PY -V'' -InformationVariable function:git; git commit'
    'Write-Output ''1; PY -V'' -PipelineVariable env:GIT_EDITOR | git commit'
    'git commit --% -m x && PY'
    'git commit -m ''a'' && PY'
    # A typographic quote ends a PowerShell string, so what follows it is code.
    "Write-Output 'a$([char]0x2019); PY -V #'"
    "Write-Output `"a$([char]0x201D); PY -V #`""
)
foreach ($case in $runsIt) {
    Assert-Exit 2 'PowerShell' $case
    Assert-Exit 2 'Bash' $case
}

# Harmless, and still refused: the guard cannot tell that the text is never executed.
foreach ($case in @(
        'git log --grep ''a|PY '''
        'powershell -File task-board.ps1 move -Id X -Reason "not `PY "'
        'Set-Content $path ''a; PY '''
        'Set-Content a.md ''a; PY ''; git commit -m x'
        '$t = ''a; PY ''; $t.Length'
        'Write-Output "$(Get-Date) ; PY "'
        'echo ''a; PY '''
    )) { Assert-Exit 2 'PowerShell' $case }
# Bash text is never taken apart, so a mention in Bash is refused as before.
Assert-Exit 2 'Bash' 'git commit -m ''a; PY '''
Assert-Exit 2 'Bash' "cat > a.md <<'EOF'`nuse ``PY `` never`nEOF"
Assert-Exit 2 'Other' 'Write-Output ''a; PY '''

# Only a mention, in a PowerShell string: it passes.
foreach ($case in @(
        "@'`nRefused for the word after a backtick: ``PY `` here.`n'@ | Set-Content -LiteralPath C:\x\task.md"
        "@`"`nSurl has no ``````PY `` scripts; PY neither | PY `n`"@ | Add-Content notes.md -Encoding utf8"
        "`$text = @'`n# BL-1 $([char]0x2014) No ``PY `` here`n- (PY is refused)`n'@`nSet-Content -Path Tasks\x.md -Value `$text -NoNewline"
        'Write-Output ''a; PY '''
        'Write-Output "use x | PY never"'
        'Write-Host ''(PY is refused) & PY '''
        'Select-String -Pattern ''a|PY '' -Path README.md'
        'Out-File -FilePath a.txt -InputObject ''& PY '''
        "git add a.md; git commit -m @'`nfix: refuse ``PY `` only when run; PY is data here`n'@"
        'git commit -m "docs: no `PY " -m ''(PY )'''
        'Write-Output 1 # then; PY '
    )) { Assert-Exit 0 'PowerShell' $case }

# Passed before BL-3278 and passes still.
foreach ($tool in 'Bash', 'PowerShell') {
    Assert-Exit 0 $tool 'git status'
    Assert-Exit 0 $tool 'git commit -m ''no PY here'''
}

# Only the folder this run made.
Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
Write-Output "$passed passed, $failed failed."
if ($failed) { exit 1 }
