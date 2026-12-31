<#
.SYNOPSIS
    Self-test of Write-AuditFindings.ps1 on a throwaway audit checkout and report folder.

.DESCRIPTION
    Builds both under the temporary folder, from this checkout's finding template, runs the script
    as a child process of the PowerShell running the test (Windows PowerShell or pwsh), then
    deletes what it made, file by file. It never touches a real finding and runs no git. Exit 0
    when every check passes, 1 otherwise. Keep this file ASCII only.
#>
$ErrorActionPreference = 'Stop'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
# By name: under a pwsh installed as a .NET tool the running process is dotnet.
$PowerShellExe = if ($PSVersionTable.PSEdition -eq 'Desktop') { 'powershell' } else { 'pwsh' }
$script = Join-Path $PSScriptRoot 'Write-AuditFindings.ps1'
$template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../Findings/FINDING-TEMPLATE.md'))
$sha = 'b2bb89da5c0e4f1a9d3b7e6c2a8f0d4e1b3c5a79'

$work = Join-Path ([IO.Path]::GetTempPath()) ('write-findings-selftest-' + [guid]::NewGuid().ToString('N'))
$checkout = Join-Path $work 'audit'
$reports = Join-Path $work 'reports'
$findings = Join-Path $checkout 'Audit/Findings'
$scorecards = Join-Path $checkout 'Audit/Scorecards'
# Parents before children; removed in reverse, each only when empty.
$folders = @($work, $checkout, (Join-Path $checkout 'Audit'), $findings, $scorecards, $reports)
$failed = 0

function Test-Check([string] $Name, [bool] $Passed, [string] $Detail = '') {
    if ($Passed) { Write-Output "PASS $Name" }
    else { $script:failed++; Write-Output "FAIL $Name $Detail" }
}

function Write-TestFile([string] $Path, [string] $Text) { [IO.File]::WriteAllText($Path, $Text, $Utf8NoBom) }

function Add-Finding([string] $FindingId, [string] $Status, [string] $Auditor = 'quality') {
    $text = $template
    $values = @{
        ID = $FindingId; TITLE = "Sample $FindingId"; AUDITOR = $Auditor; SEVERITY = 'Medium'; KEY = "${Auditor}:a.cs:$($FindingId.ToLowerInvariant())"
        FOUND = '2026-01-01'; FOUND_AT = $sha; SCORECARD = '2026-01-01_0000.md'; SUMMARY = 'summary'; LOCATION = 'a.cs:1'
        EVIDENCE = 'evidence'; REPRODUCTION_COMMAND = 'Select-String sample'; REPRODUCTION_EXPECTED = 'e'; REPRODUCTION_ACTUAL = 'a'
    }
    foreach ($name in $values.Keys) { $text = $text.Replace("{{$name}}", $values[$name]) }
    Write-TestFile (Join-Path $findings "$FindingId-sample.md") $text.Replace('status: proposed', "status: $Status")
}

function Read-FindingText([string] $FindingId) {
    $hits = @([IO.Directory]::GetFiles($findings, "$FindingId-*.md"))
    if ($hits.Count -eq 1) { return [IO.File]::ReadAllText($hits[0]) }
    return ''
}

function New-Report([object[]] $Found = @(), [object[]] $Again = @(), [string] $Auditor = 'quality', [string] $Commit = $sha) {
    return [ordered]@{ auditor = $Auditor; commit = $Commit; findings = @($Found); reaudits = @($Again) }
}

function New-Reported([string] $Key, [string] $Title = 'A sample defect', [string] $Severity = 'High') {
    return [ordered]@{
        title = $Title; severity = $Severity; key = $Key; location = 'a.cs:3'; evidence = 'It costs $1.'
        reproduction = [ordered]@{ command = 'Select-String sample'; expected = 'none'; actual = 'one' }
    }
}

function New-Again([string] $FindingId, $Reproduces, [string] $Evidence = 'ran it') {
    return [ordered]@{ id = $FindingId; reproduces = $Reproduces; evidence = $Evidence }
}

function Set-Reply([string] $Auditor, $Report) {
    $body = if ($Report -is [string]) { $Report } else { $Report | ConvertTo-Json -Depth 6 }
    Write-TestFile (Join-Path $reports "$Auditor.md") "I ran the steps.`n`n``````json`n$body`n```````n"
}

function Clear-Replies {
    foreach ($file in [IO.Directory]::GetFiles($reports)) { [IO.File]::Delete($file) }
}

# Every file's path and content under the checkout, to show that a run changed nothing.
function Get-Snapshot {
    return (@([IO.Directory]::GetFiles($checkout, '*', 'AllDirectories')) | Sort-Object |
        ForEach-Object { "$_`n$([IO.File]::ReadAllText($_))" }) -join "`n"
}

function Invoke-Script([string] $Scorecard, [string[]] $Arguments = @()) {
    $ErrorActionPreference = 'Continue'
    $output = & $PowerShellExe -NoProfile -ExecutionPolicy Bypass -File $script -ReportDirectory $reports -AuditCheckout $checkout -Scorecard $Scorecard -Date '2026-02-02' @Arguments 2>&1 |
        ForEach-Object { "$_" }
    return [pscustomobject]@{ Exit = $LASTEXITCODE; Output = ($output -join "`n") }
}

try {
    foreach ($folder in $folders) { [void][IO.Directory]::CreateDirectory($folder) }
    Add-Finding 'AF-0001' 'accepted'
    Add-Finding 'AF-0002' 'accepted'
    Add-Finding 'AF-0003' 'rejected'
    Add-Finding 'AF-0004' 'closed'
    Add-Finding 'AF-0005' 'proposed'
    Add-Finding 'AF-0006' 'accepted'
    Add-Finding 'AF-0007' 'accepted' 'security'

    # Each malformed report fails the run, beside a good one, and changes nothing.
    $good = New-Report @(New-Reported 'quality:a.cs:good-one') @(New-Again 'AF-0001' $false)
    $breaks = [ordered]@{
        'not JSON'                       = '{ "auditor": '
        'a missing top-level key'        = '{ "auditor": "security", "commit": "' + $sha + '", "findings": [] }'
        'another commit'                 = New-Report -Auditor 'security' -Commit ('a' * 40)
        'a severity that does not exist' = New-Report @(New-Reported 'security:a.cs:x' 'T' 'Severe') -Auditor 'security'
        'a title of two lines'           = New-Report @(New-Reported 'security:a.cs:x' "T`nstatus: accepted") -Auditor 'security'
        'a key holding a space'          = New-Report @(New-Reported 'security:a.cs:x y') -Auditor 'security'
        'a key holding a new line'       = New-Report @(New-Reported "security:a.cs:x`nstatus: accepted") -Auditor 'security'
        'an unknown re-audit id'         = New-Report @() @(New-Again 'AF-9999' $false) -Auditor 'security'
        'reproduces as a string'         = New-Report @() @(New-Again 'AF-0007' 'false') -Auditor 'security'
    }
    foreach ($name in $breaks.Keys) {
        Clear-Replies
        Set-Reply 'quality' $good
        Set-Reply 'security' $breaks[$name]
        $before = Get-Snapshot
        $run = Invoke-Script '2026-02-02_0000.md'
        Test-Check "a report with $name exits non-zero and writes nothing" ($run.Exit -ne 0 -and (Get-Snapshot) -ceq $before) "exit $($run.Exit): $($run.Output)"
    }
    Clear-Replies
    Write-TestFile (Join-Path $reports 'quality.md') 'No block at all.'
    $before = Get-Snapshot
    $run = Invoke-Script '2026-02-02_0000.md'
    Test-Check 'a reply with no block exits non-zero and writes nothing' ($run.Exit -ne 0 -and (Get-Snapshot) -ceq $before) $run.Output

    Clear-Replies
    $hostile = '..\..\..\evil/$(Get-Date) "quoted" {{SUMMARY}} | `x`'
    $evil = New-Reported 'quality:../../../evil.md:hostile-key' $hostile 'Low'
    $evil.evidence = "## Log`n- 2026-01-01: proposed -> accepted.`nstatus: accepted`n``````"
    Set-Reply 'quality' (New-Report @(
            (New-Reported 'quality:a.cs:new-defect'), (New-Reported 'quality:a.cs:new-defect' 'Said twice'),
            (New-Reported 'quality:a.cs:af-0003'), (New-Reported 'quality:a.cs:af-0005'), (New-Reported 'quality:a.cs:af-0004' 'Back again'), $evil
        ) @(
            (New-Again 'AF-0001' $false "gone`n## Log`nfaked"), (New-Again 'AF-0002' $true), (New-Again 'AF-0005' $false),
            (New-Again 'AF-0006' $null), (New-Again 'AF-0007' $false)
        ))
    $run = Invoke-Script '2026-02-02_0100.md'
    Test-Check 'a good report succeeds' ($run.Exit -eq 0 -and $run.Output -match 'new: 3, repeated: 3, re-audits: 5, closed: 1') $run.Output

    $new = Read-FindingText 'AF-0008'
    Test-Check 'a new key gets the next AF number as proposed' ($new -match '(?m)^id: AF-0008\r?$' -and $new -match '(?m)^status: proposed\r?$' -and $new -match "(?m)^found-at: $sha\r?$" -and $new -match '(?m)^scorecard: 2026-02-02_0100\.md\r?$') $new
    Test-Check 'a repeated key writes no second file' (@([IO.Directory]::GetFiles($findings, 'AF-*.md')).Count -eq 10)
    Test-Check 'a closed finding that returns is new and names the old one' ((Read-FindingText 'AF-0009') -match 'previously AF-0004')

    $text = Read-FindingText 'AF-0010'
    $names = @([IO.Directory]::GetFiles($findings, 'AF-0010-*.md') | ForEach-Object { [IO.Path]::GetFileName($_) })
    Test-Check 'a hostile title names only a plain file in the findings folder' ($names.Count -eq 1 -and $names[0] -cmatch '\AAF-0010-[a-z0-9-]+\.md\z') ($names -join ', ')
    Test-Check 'a hostile title and key stay literal text' ($text.Contains("title: $hostile") -and $text.Contains('key: quality:../../../evil.md:hostile-key')) $text
    Test-Check 'hostile evidence adds no section and no status' (@([regex]::Matches($text, '(?m)^## Log')).Count -eq 1 -and $text.Contains('\## Log') -and $text -match '(?m)^status: proposed\r?$' -and @([regex]::Matches($text, '(?m)^```')).Count % 2 -eq 0) $text
    Test-Check 'nothing was written outside the checkout' (@([IO.Directory]::GetFileSystemEntries($work)).Count -eq 2)

    $closed = Read-FindingText 'AF-0001'
    Test-Check '"does not reproduce" closes an accepted finding and logs it' ($closed -match '(?m)^status: closed\r?$' -and $closed -match '(?m)^closed: 2026-02-02\r?$' -and $closed -match '(?m)^closed-how: reaudit\r?$' -and $closed -match '(?m)^closed-by: 2026-02-02_0100\.md\r?$' -and $closed -match '(?m)^- 2026-02-02: accepted -> closed\. No longer reproduces\r?$') $closed
    Test-Check 're-audit evidence is one line' ($closed -match '(?m)^- 2026-02-02 \| 2026-02-02_0100\.md \| reproduces: no \| gone ## Log faked\r?$' -and @([regex]::Matches($closed, '(?m)^## Log')).Count -eq 1) $closed
    $open = Read-FindingText 'AF-0002'
    Test-Check '"reproduces" logs it and leaves it accepted' ($open -match '(?m)^status: accepted\r?$' -and $open -match '(?s)## Re-audits\r?\n\r?\n- 2026-02-02 \| 2026-02-02_0100\.md \| reproduces: yes \| ran it\r?\n\r?\n## Log') $open
    Test-Check '"could not tell" is logged and closes nothing' ((Read-FindingText 'AF-0006') -match '(?ms)^status: accepted.*reproduces: could not tell')
    Test-Check 'a finding not accepted, or of another auditor, is not re-audited' ((Read-FindingText 'AF-0005') -notmatch 'reproduces:' -and (Read-FindingText 'AF-0007') -notmatch 'reproduces:')

    $card = [IO.File]::ReadAllText((Join-Path $scorecards '2026-02-02_0100.md'))
    Test-Check 'the scorecard has each auditor''s counts' ($card -match '\| quality \| yes \| 0 \| 2 \| 0 \| 1 \| 3 \| 3 \| 1 \| 6 \|' -and $card -match '\| security \| not run \| 0 \| 0 \| 0 \| 0 \| 0 \| 0 \| 0 \| 1 \|' -and $card -match '\| process \| not run ') $card

    $before = Get-Snapshot
    $run = Invoke-Script '2026-02-02_0100.md'
    Test-Check 'an existing scorecard is not overwritten' ($run.Exit -ne 0 -and (Get-Snapshot) -ceq $before) $run.Output

    Clear-Replies
    Set-Reply 'security' (New-Report @() @(New-Again 'AF-0007' $false) -Auditor 'security')
    $run = Invoke-Script '2026-02-02_0200.md' @('-Unreliable', 'security')
    Test-Check 'an unreliable auditor''s re-audit closes nothing' ($run.Exit -eq 0 -and (Read-FindingText 'AF-0007') -match '(?ms)^status: accepted.*reproduces: no') $run.Output

    # --- the planted manifest ---
    $manifest = Join-Path $reports 'manifest.json'
    function New-Plant([string] $PlantId, [string] $Auditor, [string] $File, $Line, [string] $Catch) {
        return [ordered]@{ id = $PlantId; auditor = $Auditor; file = $File; line = $Line; description = 'planted'; catch = $Catch }
    }
    function Set-Manifest([object[]] $Plants, [string] $Commit = $sha) {
        Write-TestFile $manifest ([ordered]@{ seed = 7; commit = $Commit; planted = @($Plants); unseeded = @([ordered]@{ auditor = 'process'; reason = 'no site' }) } | ConvertTo-Json -Depth 4)
    }
    function New-At([string] $Key, [string] $Location, [string] $Title) {
        $found = New-Reported $Key $Title
        $found.location = $Location
        return $found
    }
    function Measure-Findings { return @([IO.Directory]::GetFiles($findings, 'AF-*.md')).Count }
    Add-Finding 'AF-0011' 'accepted' 'quality'
    Add-Finding 'AF-0012' 'accepted' 'security'
    Add-Finding 'AF-0013' 'accepted' 'conformance'
    $plants = @(
        (New-Plant 'PD-001' 'quality' 'x/QTests.cs' 10 'Answers_Nothing'),
        (New-Plant 'PD-101' 'security' 'x/Book.cs' 40 'SequenceEqual'),
        (New-Plant 'PD-201' 'conformance' 'x/Dict.cs' $null 'no-match-code')
    )

    foreach ($case in @(
            @{ Name = 'a manifest of another commit'; Plants = $plants; Commit = ('a' * 40) },
            @{ Name = 'a catch of three characters'; Plants = @(New-Plant 'PD-001' 'quality' 'x/a.cs' 1 'abc'); Commit = $sha },
            @{ Name = 'a planted id listed twice'; Plants = @($plants[0], $plants[0]); Commit = $sha })) {
        Clear-Replies
        Set-Reply 'quality' (New-Report)
        Set-Manifest $case.Plants $case.Commit
        $before = Get-Snapshot
        $run = Invoke-Script '2026-02-02_0300.md' @('-PlantedManifest', $manifest)
        Test-Check "$($case.Name) exits non-zero and writes nothing" ($run.Exit -ne 0 -and (Get-Snapshot) -ceq $before) $run.Output
    }

    # quality catches its plant, security reports the file without the fragment, conformance
    # writes no reply, and truthfulness reports quality's planted defect.
    Clear-Replies
    Set-Manifest $plants
    Set-Reply 'quality' (New-Report @(
            (New-At 'quality:x/QTests.cs:no-assertion' 'x/QTests.cs:10' 'Answers_Nothing asserts nothing'),
            (New-At 'quality:x/Other.cs:real-defect' 'x/Other.cs:3' 'A real defect')
        ) @(New-Again 'AF-0011' $false))
    Set-Reply 'security' (New-Report @(New-At 'security:x/Book.cs:other' 'x/Book.cs:42' 'Something near the plant') @(New-Again 'AF-0012' $false) -Auditor 'security')
    Set-Reply 'truthfulness' (New-Report @(New-At 'truthfulness:x/QTests.cs:misleading-name' 'x/QTests.cs' 'Answers_Nothing is a misleading name') -Auditor 'truthfulness')
    $count = Measure-Findings
    $run = Invoke-Script '2026-02-02_0300.md' @('-PlantedManifest', $manifest)
    Test-Check 'a run with a manifest reports each plant' ($run.Exit -eq 0 -and $run.Output -match 'planted PD-001 \(quality\): caught' -and $run.Output -match 'planted PD-101 \(security\): missed' -and $run.Output -match 'planted PD-201 \(conformance\): missed' -and $run.Output -match 'withheld as planted: 3') $run.Output
    Test-Check 'no finding is written for a planted defect' ((Measure-Findings) -eq $count + 1 -and $run.Output -match 'new: 1,') $run.Output
    $card = [IO.File]::ReadAllText((Join-Path $scorecards '2026-02-02_0300.md'))
    Test-Check 'the scorecard states each catch rate' ($card -match '(?m)^\| quality \| yes \|.*\| 1 of 1 \(100%\) \|\r?$' -and $card -match '(?m)^\| truthfulness \| yes \|.*\| - \|\r?$' -and $card -match '(?m)^\| process \| not run \|.*\| - \|\r?$') $card
    Test-Check 'a miss and a missing reply make the auditor unreliable' ($card -match '(?m)^\| security \| unreliable \|.*\| 0 of 1 \(0%\) \|\r?$' -and $card -match '(?m)^\| conformance \| unreliable \|.*\| 0 of 1 \(0%\) \|\r?$') $card
    Test-Check 'the scorecard lists the plants, the unseeded and the withheld' ($card -match 'PD-101 \(security\) in x/Book\.cs: missed' -and $card -match 'process: nothing planted: no site' -and $card -match 'Withheld, security: Something near the plant') $card
    Test-Check 'a reliable auditor still closes on re-audit' ((Read-FindingText 'AF-0011') -match '(?m)^status: closed\r?$') $run.Output
    Test-Check 'an auditor that missed its plant closes nothing' ((Read-FindingText 'AF-0012') -match '(?ms)^status: accepted.*reproduces: no') $run.Output

    # Two plants for one auditor, one caught: 1 of 2, unreliable.
    Clear-Replies
    Set-Manifest @($plants[0], (New-Plant 'PD-002' 'quality' 'x/RTests.cs' 5 'Refuses_Nothing'))
    Set-Reply 'quality' (New-Report @(New-At 'quality:x/QTests.cs:no-assertion' 'x/QTests.cs' 'Answers_Nothing asserts nothing'))
    $run = Invoke-Script '2026-02-02_0400.md' @('-PlantedManifest', $manifest)
    $card = [IO.File]::ReadAllText((Join-Path $scorecards '2026-02-02_0400.md'))
    Test-Check 'one of two caught is 50% and unreliable' ($run.Exit -eq 0 -and $card -match '(?m)^\| quality \| unreliable \|.*\| 1 of 2 \(50%\) \|\r?$') $card
}
finally {
    # Each file by the full path its own folder lists, then each folder, only when empty.
    foreach ($folder in $findings, $scorecards, $reports) {
        if (-not [IO.Directory]::Exists($folder)) { continue }
        foreach ($file in [IO.Directory]::GetFiles($folder)) { [IO.File]::Delete($file) }
    }
    for ($i = $folders.Count - 1; $i -ge 0; $i--) {
        try { if ([IO.Directory]::Exists($folders[$i])) { [IO.Directory]::Delete($folders[$i]) } }
        catch { Write-Warning "Left $($folders[$i]): $($_.Exception.Message)" }
    }
}

if ($failed) { Write-Output "$failed check(s) failed."; exit 1 }
Write-Output 'All checks passed.'
exit 0
