<#
.SYNOPSIS
    Turns one audit's auditor reports into proposed findings, re-audit results and a scorecard in
    a checkout of the audit branch. It commits and pushes nothing.

.DESCRIPTION
    ADR-0243; formats: Audit/Findings/README.md and Audit/Instructions/Report-Format.md. It reads
    <auditor>.md, the auditor's full reply, from -ReportDirectory for each auditor that ran, in
    the order quality, security, conformance, truthfulness, process, so that new IDs are
    deterministic.

      new       A finding whose key matches no open or rejected finding is filed as the next
                AF-####, status proposed. When the key matches a closed finding, the new one's
                Summary names it.
      repeated  A key matching an open or rejected finding, or one already filed by this run,
                files nothing and changes nothing.
      re-audit  Each re-audit of an accepted finding by its own auditor appends a line to
                Re-audits: "- <date> | <scorecard> | reproduces: yes|no|could not tell | <evidence>".
                "no" also closes it (closed-how: reaudit) and logs the move, unless the auditor is
                named in -Unreliable. Any other re-audit is ignored, and said so.
      planted   With -PlantedManifest, a finding of a planted defect is never filed. A defect is
                caught when a finding of its own auditor names its file and holds its catch
                fragment in title, key or evidence. A finding of any auditor is also withheld
                when it names the planted file and holds the fragment or a line within 5 of the
                planted one, or holds the fragment and mentions the file. The scorecard lists
                each withheld finding, states each auditor's catch rate, and an auditor that
                missed a defect planted for it, or wrote no reply, is unreliable.

    Every report is checked before any file is written: one that does not match Report-Format.md
    ends the run with a non-zero exit and nothing changed. Report text is untrusted. It never
    names a file (only a finding's ASCII slug of its title does), one-line values may hold no line
    break or control character, and lines of the evidence that would start a section are escaped.

    Keep this file ASCII only: Windows PowerShell 5.1 reads a script without a byte-order mark
    in the system code page.

.PARAMETER ReportDirectory
    Holds <auditor>.md for each auditor that ran.

.PARAMETER AuditCheckout
    A worktree of the audit branch. Findings are read and written in its Audit/Findings, and the
    scorecard in its Audit/Scorecards.

.PARAMETER Commit
    The audited commit, 40 hex digits. Every report must name it. Default: the commit the reports
    name, which must be one and the same.

.PARAMETER Scorecard
    This audit's scorecard file name, yyyy-MM-dd_HHmm.md. It must not exist yet. Default: now.

.PARAMETER Date
    The audit's date, yyyy-MM-dd. Default: today.

.PARAMETER Unreliable
    Auditors that are unreliable for this audit (ADR-0243 section 6): their re-audits close nothing.
    Those that -PlantedManifest shows to have missed a defect are added to them.

.PARAMETER PlantedManifest
    The manifest the audit-seeder wrote for this audit (.claude/agents/audit-seeder.md):
    { "seed", "commit", "planted": [ { "id", "auditor", "file", "line", "description", "catch" } ],
    "unseeded": [ { "auditor", "reason" } ] }. Its commit must be the audited one. Without it
    nothing is withheld and no catch rate is measured.

.EXAMPLE
    powershell -NoProfile -File Audit/Tools/Write-AuditFindings.ps1 -ReportDirectory <reports> -AuditCheckout <audit worktree>
#>
[CmdletBinding()]
param(
    [string] $ReportDirectory,
    [string] $AuditCheckout,
    [string] $Commit,
    [string] $Scorecard = ((Get-Date -Format 'yyyy-MM-dd_HHmm') + '.md'),
    [string] $Date = (Get-Date -Format 'yyyy-MM-dd'),
    [string[]] $Unreliable = @(),
    [string] $PlantedManifest
)

$ErrorActionPreference = 'Stop'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$Auditors = 'quality', 'security', 'conformance', 'truthfulness', 'process'
$Severities = 'Critical', 'High', 'Medium', 'Low'
$OpenStatuses = 'proposed', 'accepted', 'deferred', 'blocked'

# --- reading and checking the reports ----------------------------------------------------------

function Assert-Keys($Object, [string[]] $Keys, [string] $Where) {
    if ($Object -isnot [System.Management.Automation.PSCustomObject]) { throw "$Where is not a JSON object." }
    $found = (@($Object.PSObject.Properties | ForEach-Object { $_.Name }) | Sort-Object) -join ','
    $wanted = ($Keys | Sort-Object) -join ','
    if ($found -cne $wanted) { throw "$Where must have exactly the keys $wanted, and has $found." }
}

function Assert-Text($Value, [string] $Where, [switch] $OneLine) {
    if ($Value -isnot [string] -or -not $Value.Trim()) { throw "$Where must be a non-empty string." }
    if ($OneLine -and $Value -match '[\x00-\x1F\x7F-\x9F\u2028\u2029]') { throw "$Where must be one line with no control character." }
}

function Assert-Finding($Finding, [string] $Auditor, [string] $Where) {
    Assert-Keys $Finding 'title', 'severity', 'key', 'location', 'evidence', 'reproduction' $Where
    Assert-Keys $Finding.reproduction 'command', 'expected', 'actual' "$Where.reproduction"
    Assert-Text $Finding.title "$Where.title" -OneLine
    Assert-Text $Finding.key "$Where.key" -OneLine
    Assert-Text $Finding.location "$Where.location" -OneLine
    Assert-Text $Finding.evidence "$Where.evidence"
    Assert-Text $Finding.reproduction.command "$Where.reproduction.command" -OneLine
    Assert-Text $Finding.reproduction.expected "$Where.reproduction.expected"
    Assert-Text $Finding.reproduction.actual "$Where.reproduction.actual"
    if ($Severities -cnotcontains $Finding.severity) { throw "$Where.severity is not Critical, High, Medium or Low." }
    if ($Finding.key -cnotmatch "\A${Auditor}:[^:\s]+:[a-z0-9]+(-[a-z0-9]+)*\z") { throw "$Where.key is not ${Auditor}:<file or subject>:<kebab-case-slug>." }
    if ($Finding.location -match '`|\\|\A/|\A[A-Za-z]:|(\A|/)\.\.(/|:|\z)') { throw "$Where.location is not a repository-relative path." }
    if ($Finding.reproduction.command.TrimStart().StartsWith('```')) { throw "$Where.reproduction.command would end its code block." }
}

# The report of one auditor: the one json block that ends the reply, checked field by field.
function Read-Report([string] $Path, [string] $Auditor) {
    $text = [IO.File]::ReadAllText($Path)
    $blocks = [regex]::Matches($text, '(?ms)^```json[ \t]*\r?\n(.*?)^```[ \t]*\r?$')
    if ($blocks.Count -ne 1) { throw "$Auditor.md must hold exactly one json block, and holds $($blocks.Count)." }
    if ($text.Substring($blocks[0].Index + $blocks[0].Length).Trim()) { throw "$Auditor.md has text after its json block." }
    $body = $blocks[0].Groups[1].Value.Trim()
    if (-not $body.StartsWith('{')) { throw "$Auditor.md: the json block is not one object." }
    try { $report = $body | ConvertFrom-Json }
    catch { throw "$Auditor.md: the json block does not parse. $($_.Exception.Message)" }

    Assert-Keys $report 'auditor', 'commit', 'findings', 'reaudits' "$Auditor.md"
    if ($report.auditor -cne $Auditor) { throw "$Auditor.md names another auditor." }
    if ($report.commit -isnot [string] -or $report.commit -cnotmatch '\A[0-9a-f]{40}\z') { throw "$Auditor.md: commit is not a full SHA." }
    if ($report.findings -isnot [array] -or $report.reaudits -isnot [array]) { throw "$Auditor.md: findings and reaudits must be arrays." }
    $index = 0
    foreach ($finding in $report.findings) { Assert-Finding $finding $Auditor "$Auditor.md findings[$($index++)]" }
    $seen = @{}
    foreach ($reaudit in $report.reaudits) {
        Assert-Keys $reaudit 'id', 'reproduces', 'evidence' "$Auditor.md reaudits"
        if ($reaudit.id -isnot [string] -or $reaudit.id -cnotmatch '\AAF-\d{4}\z') { throw "$Auditor.md: a re-audit id is not AF-####." }
        if ($seen.ContainsKey($reaudit.id)) { throw "$Auditor.md re-audits $($reaudit.id) twice." }
        $seen[$reaudit.id] = $true
        if ($null -ne $reaudit.reproduces -and $reaudit.reproduces -isnot [bool]) { throw "$Auditor.md: reproduces of $($reaudit.id) is not true, false or null." }
        Assert-Text $reaudit.evidence "$Auditor.md reaudits $($reaudit.id).evidence"
    }
    return $report
}

# --- planted defects ---------------------------------------------------------------------------

function Read-Manifest([string] $Path) {
    try { $manifest = [IO.File]::ReadAllText($Path) | ConvertFrom-Json }
    catch { throw "The planted manifest does not parse. $($_.Exception.Message)" }
    Assert-Keys $manifest 'seed', 'commit', 'planted', 'unseeded' 'The planted manifest'
    if ($manifest.commit -isnot [string] -or $manifest.commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'The planted manifest: commit is not a full SHA.' }
    if ($manifest.planted -isnot [array] -or $manifest.unseeded -isnot [array]) { throw 'The planted manifest: planted and unseeded must be arrays.' }
    $ids = @{}
    foreach ($plant in $manifest.planted) {
        Assert-Keys $plant 'id', 'auditor', 'file', 'line', 'description', 'catch' 'A planted defect'
        foreach ($name in 'id', 'auditor', 'file', 'description', 'catch') { Assert-Text $plant.$name "A planted defect's $name" -OneLine }
        if ($Auditors -cnotcontains $plant.auditor) { throw "Planted defect $($plant.id) names no auditor." }
        if ($plant.file -match '\\|\A/|\A[A-Za-z]:') { throw "Planted defect $($plant.id): file is not a repository-relative path." }
        if ($null -ne $plant.line -and $plant.line -isnot [int] -and $plant.line -isnot [long]) { throw "Planted defect $($plant.id): line is not a number or null." }
        # A shorter fragment would withhold findings that have nothing to do with the plant.
        if ($plant.catch.Length -lt 4) { throw "Planted defect $($plant.id): catch is shorter than 4 characters." }
        if ($ids.ContainsKey($plant.id)) { throw "Planted defect $($plant.id) is listed twice." }
        $ids[$plant.id] = $true
    }
    foreach ($missing in $manifest.unseeded) {
        Assert-Keys $missing 'auditor', 'reason' 'An unseeded auditor'
        Assert-Text $missing.reason "An unseeded auditor's reason" -OneLine
        if ($Auditors -cnotcontains $missing.auditor) { throw 'An unseeded entry names no auditor.' }
    }
    return $manifest
}

function Test-Holds([string] $Text, [string] $Fragment) {
    return $Text.IndexOf($Fragment, [StringComparison]::OrdinalIgnoreCase) -ge 0
}

# Matches one reported finding to the planted defects: the ids of those it catches, and whether it
# is a finding of any of them and so must not be filed.
function Find-Planted($Reported, [string] $Auditor) {
    $locationFile = $Reported.location -replace ':\d[\d,:-]*\z', ''
    $locationLine = if ($Reported.location -match ':(\d{1,9})[\d,:-]*\z') { [int] $Matches[1] } else { $null }
    $keyFile = $Reported.key.Split(':')[1]
    $words = "$($Reported.title)`n$($Reported.key)`n$($Reported.evidence)"
    $caught = @()
    $withheld = $false
    foreach ($plant in $Planted) {
        $inFile = $locationFile -eq $plant.file -or $keyFile -eq $plant.file
        $holds = Test-Holds $words $plant.catch
        $near = $null -ne $plant.line -and $null -ne $locationLine -and [Math]::Abs($locationLine - $plant.line) -le 5
        if ($inFile -and $holds -and $plant.auditor -ceq $Auditor) { $caught += $plant.id }
        if (($inFile -and ($holds -or $near)) -or ($holds -and (Test-Holds "$($Reported.location)`n$words" $plant.file))) { $withheld = $true }
    }
    return [pscustomobject]@{ Caught = $caught; Withheld = $withheld }
}

function Get-PlantedSection($Caught, $Withheld) {
    if (-not $Manifest) { return @('No manifest: no catch rate was measured.') }
    $lines = @($Planted | ForEach-Object {
            $outcome = if ($Caught.ContainsKey($_.id)) { 'caught' } else { 'missed' }
            "- $($_.id) ($($_.auditor)) in $($_.file): $outcome"
        })
    $lines += @($Manifest.unseeded | ForEach-Object { "- $($_.auditor): nothing planted: $($_.reason)" })
    $lines += @($Withheld | ForEach-Object { "- Withheld, $($_.Auditor): $($_.Title)" })
    if (-not $lines.Count) { return @('None.') }
    return $lines
}

# "1 of 2 (50%)", or "-" when nothing was planted for the auditor.
function Get-CatchRate([string] $Auditor, $Caught) {
    $mine = @($Planted | Where-Object { $_.auditor -ceq $Auditor })
    if (-not $mine.Count) { return '-' }
    $hits = @($mine | Where-Object { $Caught.ContainsKey($_.id) }).Count
    return "$hits of $($mine.Count) ($([int] [Math]::Floor(100 * $hits / $mine.Count))%)"
}

# --- finding files -----------------------------------------------------------------------------

function Read-Finding([string] $Path) {
    $text = [IO.File]::ReadAllText($Path)
    $fields = @{}
    $header = [regex]::Match($text, '(?s)\A---\r?\n(.*?)\r?\n---')
    foreach ($line in ($header.Groups[1].Value -split '\r?\n')) {
        if ($line -match '^([a-z-]+):\s*(.*)$') { $fields[$Matches[1]] = $Matches[2].Trim() }
    }
    foreach ($key in 'id', 'auditor', 'status', 'key') {
        if (-not $fields[$key]) { throw "$Path has no '$key' in its front matter." }
    }
    return [pscustomobject]@{
        Path = $Path; Text = $text; Changed = $false
        Id = $fields['id']; Auditor = $fields['auditor']; Status = $fields['status']; Key = $fields['key']
    }
}

function ConvertTo-Line([string] $Text) { return ($Text -replace '[\s\x00-\x1F\x7F-\x9F\u2028\u2029]+', ' ').Trim() }

# Multi-line report text that cannot start a section or leave a code fence open.
function ConvertTo-Block([string] $Text) {
    $lines = @($Text.Trim() -split '\r\n|[\r\n\u0085\u2028\u2029]' | ForEach-Object { $_ -replace '\A(\s{0,3})(#|Location:)', '$1\$2' })
    if (@($lines | Where-Object { $_ -match '\A\s{0,3}```' }).Count % 2) { $lines += '```' }
    return $lines -join "`n"
}

function Get-Slug([string] $Title) {
    $slug = ($Title.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
    if ($slug.Length -gt 60) { $slug = $slug.Substring(0, 60).TrimEnd('-') }
    if (-not $slug) { return 'finding' }
    return $slug
}

# A new finding made from the template in one pass, so that a value holding "{{NAME}}" stays as it is.
function New-Finding($Reported, [string] $Auditor, [string] $FindingId, [string] $Previous) {
    $title = $Reported.title.Trim()
    $summary = "The $Auditor auditor reported this at severity $($Reported.severity): $title"
    if ($Previous) { $summary += "`n`nIt reappeared; previously $Previous." }
    $values = @{
        ID = $FindingId; TITLE = $title; AUDITOR = $Auditor; SEVERITY = $Reported.severity; KEY = $Reported.key
        FOUND = $Date; FOUND_AT = $script:Commit; SCORECARD = $Scorecard; SUMMARY = $summary
        LOCATION = $Reported.location; EVIDENCE = ConvertTo-Block $Reported.evidence
        REPRODUCTION_COMMAND = $Reported.reproduction.command
        REPRODUCTION_EXPECTED = ConvertTo-Line $Reported.reproduction.expected
        REPRODUCTION_ACTUAL = ConvertTo-Line $Reported.reproduction.actual
    }
    $text = [regex]::Replace($Template, '\{\{([A-Z_]+)\}\}', [System.Text.RegularExpressions.MatchEvaluator] {
            param($match)
            $name = $match.Groups[1].Value
            if (-not $values.ContainsKey($name)) { throw "The finding template has an unknown placeholder $name." }
            return [string] $values[$name]
        })
    return [pscustomobject]@{
        Path = Join-Path $FindingsFolder "$FindingId-$(Get-Slug $title).md"; Text = $text; Changed = $true
        Id = $FindingId; Auditor = $Auditor; Status = 'proposed'; Key = $Reported.key
        Severity = $Reported.severity; Title = $title
    }
}

# Appends a line at the end of a section of a finding's text, keeping its line ends.
function Add-SectionLine([string] $Text, [string] $Section, [string] $Line) {
    $newline = if ($Text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $match = [regex]::Match($Text, "(?ms)^## $Section[ \t]*\r?`$(.*?)(?=^## |\z)")
    if (-not $match.Success) { throw "A finding has no '## $Section' section." }
    $body = $match.Groups[1].Value.Trim()
    $body = if ($body) { "$body$newline$Line" } else { $Line }
    $rest = $Text.Substring($match.Index + $match.Length)
    $gap = if ($rest) { "$newline$newline" } else { $newline }
    return $Text.Substring(0, $match.Index) + "## $Section$newline$newline$body$gap$rest"
}

function Set-FrontMatter([string] $Text, [string] $Name, [string] $Value) {
    $line = [regex] "(?m)^${Name}:[^\r\n]*"
    if (-not $line.IsMatch($Text)) { throw "A finding has no '$Name' in its front matter." }
    return $line.Replace($Text, "${Name}: $Value", 1)
}

# Records one re-audit in the finding, closing it when its auditor says it no longer reproduces.
# Returns what happened: ignored, reproduces, unknown, kept-open or closed.
function Add-Reaudit($Finding, $Reaudit, [string] $Auditor) {
    if ($Finding.Status -cne 'accepted' -or $Finding.Auditor -cne $Auditor) { return 'ignored' }
    $verdict = if ($null -eq $Reaudit.reproduces) { 'could not tell' } elseif ($Reaudit.reproduces) { 'yes' } else { 'no' }
    $line = "- $Date | $Scorecard | reproduces: $verdict | $(ConvertTo-Line $Reaudit.evidence)"
    $Finding.Text = Add-SectionLine $Finding.Text 'Re-audits' $line
    $Finding.Changed = $true
    if ($verdict -eq 'yes') { return 'reproduces' }
    if ($verdict -ne 'no') { return 'unknown' }
    if ($Unreliable -ccontains $Auditor) { return 'kept-open' }
    $reason = 'No longer reproduces'
    foreach ($pair in @('status', 'closed'), @('reason', $reason), @('closed', $Date), @('closed-how', 'reaudit'), @('closed-by', $Scorecard)) {
        $Finding.Text = Set-FrontMatter $Finding.Text $pair[0] $pair[1]
    }
    $Finding.Text = Add-SectionLine $Finding.Text 'Log' "- ${Date}: accepted -> closed. $reason"
    $Finding.Status = 'closed'
    return 'closed'
}

# --- the scorecard -----------------------------------------------------------------------------

function Get-ScorecardText($Reports, $Findings, $Filed, $Repeated, $Reaudited, $Caught, $Withheld) {
    $rows = foreach ($auditor in $Auditors) {
        $new = @($Filed | Where-Object { $_.Auditor -eq $auditor })
        $counts = @($Severities | ForEach-Object { $severity = $_; @($new | Where-Object { $_.Severity -ceq $severity }).Count })
        $mine = @($Reaudited | Where-Object { $_.Auditor -eq $auditor })
        $ran = if ($Unreliable -ccontains $auditor) { 'unreliable' } elseif (-not $Reports.Contains($auditor)) { 'not run' } else { 'yes' }
        $cells = @($auditor, $ran) + $counts + @(
            @($Repeated | Where-Object { $_ -eq $auditor }).Count
            @($mine | Where-Object { $_.Outcome -ne 'ignored' }).Count
            @($mine | Where-Object { $_.Outcome -eq 'closed' }).Count
            @($Findings | Where-Object { $_.Auditor -eq $auditor -and $OpenStatuses -ccontains $_.Status }).Count
            Get-CatchRate $auditor $Caught)
        "| $($cells -join ' | ') |"
    }
    $new = @($Filed | ForEach-Object { "- $($_.Id) ($($_.Severity), $($_.Auditor)): $($_.Title)" })
    $again = @($Reaudited | ForEach-Object { "- $($_.Id) ($($_.Auditor)): $($_.Outcome)" })
    if (-not $new.Count) { $new = @('None.') }
    if (-not $again.Count) { $again = @('None.') }
    return (@(
            "# Audit scorecard $($Scorecard -replace '\.md$', '')"
            ''
            "Date: $Date. Commit audited: $script:Commit."
            ''
            '| Auditor | Ran | Critical | High | Medium | Low | Repeated | Re-audited | Closed | Still open | Caught of planted |'
            '| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |'
        ) + $rows + @('', 'The four severity columns count the findings this audit filed.', '', '## New findings', '') +
        $new + @('', '## Re-audits', '') + $again + @('', '## Planted defects', '') + (Get-PlantedSection $Caught $Withheld)) -join "`n"
}

# --- the run -----------------------------------------------------------------------------------

if (-not $ReportDirectory -or -not (Test-Path -LiteralPath $ReportDirectory -PathType Container)) { throw 'Name the folder of auditor replies with -ReportDirectory.' }
if (-not $AuditCheckout) { throw 'Name a worktree of the audit branch with -AuditCheckout.' }
$ReportDirectory = (Resolve-Path -LiteralPath $ReportDirectory).ProviderPath
$FindingsFolder = Join-Path $AuditCheckout 'Audit/Findings'
if (-not (Test-Path -LiteralPath $FindingsFolder -PathType Container)) { throw "$AuditCheckout has no Audit/Findings folder." }
$FindingsFolder = (Resolve-Path -LiteralPath $FindingsFolder).ProviderPath
$scorecardFolder = Join-Path (Resolve-Path -LiteralPath $AuditCheckout).ProviderPath 'Audit/Scorecards'
if ($Scorecard -cnotmatch '\A\d{4}-\d{2}-\d{2}_\d{4}\.md\z') { throw '-Scorecard is not yyyy-MM-dd_HHmm.md.' }
if ($Date -cnotmatch '\A\d{4}-\d{2}-\d{2}\z') { throw '-Date is not yyyy-MM-dd.' }
$scorecardPath = Join-Path $scorecardFolder $Scorecard
if (Test-Path -LiteralPath $scorecardPath) { throw "There is already a scorecard $Scorecard." }
# powershell -File passes "quality,security" as one string, so split it here.
$Unreliable = @($Unreliable | ForEach-Object { $_ -split '[,\s]+' } | Where-Object { $_ })
foreach ($name in $Unreliable) {
    if ($Auditors -cnotcontains $name) { throw "'$name' is not an auditor." }
}
$Template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../Findings/FINDING-TEMPLATE.md'))

$reports = [ordered]@{}
foreach ($auditor in $Auditors) {
    $path = Join-Path $ReportDirectory "$auditor.md"
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
    $reports[$auditor] = Read-Report $path $auditor
    if (-not $Commit) { $Commit = $reports[$auditor].commit }
    if ($reports[$auditor].commit -cne $Commit) { throw "$auditor.md audited another commit than $Commit." }
}
if (-not $reports.Count) { throw "$ReportDirectory holds no auditor reply." }

$Manifest = $null
$Planted = @()
if ($PlantedManifest) {
    if (-not (Test-Path -LiteralPath $PlantedManifest -PathType Leaf)) { throw "There is no planted manifest $PlantedManifest." }
    $Manifest = Read-Manifest (Resolve-Path -LiteralPath $PlantedManifest).ProviderPath
    if ($Manifest.commit -cne $Commit) { throw "The planted manifest is of another commit than $Commit." }
    $Planted = @($Manifest.planted)
}

$findings = New-Object System.Collections.Generic.List[object]
Get-ChildItem -LiteralPath $FindingsFolder -File -Filter 'AF-*.md' | Sort-Object Name |
    ForEach-Object { $findings.Add((Read-Finding $_.FullName)) }
$highest = 0
foreach ($finding in $findings) { $highest = [Math]::Max($highest, [int] ($finding.Id -replace '\D', '')) }
foreach ($auditor in $reports.Keys) {
    foreach ($reaudit in $reports[$auditor].reaudits) {
        if (@($findings | Where-Object { $_.Id -ceq $reaudit.id }).Count -ne 1) { throw "$auditor.md re-audits $($reaudit.id), which is not one finding." }
    }
}

# Everything is worked out in memory; files are written only once it all has succeeded.
$filed = New-Object System.Collections.Generic.List[object]
$repeated = New-Object System.Collections.Generic.List[string]
$reaudited = New-Object System.Collections.Generic.List[object]
$caught = @{}
$withheld = New-Object System.Collections.Generic.List[object]
foreach ($auditor in $reports.Keys) {
    foreach ($reported in $reports[$auditor].findings) {
        $match = Find-Planted $reported $auditor
        foreach ($id in $match.Caught) { $caught[$id] = $true }
        if ($match.Withheld) { $withheld.Add([pscustomobject]@{ Auditor = $auditor; Title = $reported.title.Trim() }); continue }
        $same = @($findings | Where-Object { $_.Key -ceq $reported.key })
        if (@($same | Where-Object { $_.Status -cne 'closed' }).Count) { $repeated.Add($auditor); continue }
        $previous = if ($same.Count) { $same[-1].Id } else { '' }
        $highest++
        $finding = New-Finding $reported $auditor ('AF-{0:0000}' -f $highest) $previous
        $findings.Add($finding)
        $filed.Add($finding)
    }
}
# A missed plant, a reply that was never written included, makes its auditor unreliable before
# any re-audit is applied.
$Unreliable = @($Unreliable) + @($Planted | Where-Object { -not $caught.ContainsKey($_.id) } | ForEach-Object { $_.auditor })
$Unreliable = @($Unreliable | Select-Object -Unique)
foreach ($auditor in $reports.Keys) {
    foreach ($reaudit in $reports[$auditor].reaudits) {
        $finding = @($findings | Where-Object { $_.Id -ceq $reaudit.id })[0]
        $outcome = Add-Reaudit $finding $reaudit $auditor
        $reaudited.Add([pscustomobject]@{ Id = $finding.Id; Auditor = $auditor; Outcome = $outcome })
    }
}
$scorecardText = Get-ScorecardText $reports $findings $filed $repeated $reaudited $caught $withheld

foreach ($finding in $findings) {
    if ($finding.Changed) { [IO.File]::WriteAllText($finding.Path, $finding.Text, $Utf8NoBom) }
}
[void] [IO.Directory]::CreateDirectory($scorecardFolder)
[IO.File]::WriteAllText($scorecardPath, "$scorecardText`n", $Utf8NoBom)

foreach ($finding in $filed) { Write-Output "filed $($finding.Id)" }
foreach ($item in $reaudited) { Write-Output "re-audit $($item.Id): $($item.Outcome)" }
foreach ($plant in $Planted) {
    $outcome = if ($caught.ContainsKey($plant.id)) { 'caught' } else { 'missed' }
    Write-Output "planted $($plant.id) ($($plant.auditor)): $outcome"
}
if ($withheld.Count) { Write-Output "withheld as planted: $($withheld.Count)" }
$closedCount = @($reaudited | Where-Object { $_.Outcome -eq 'closed' }).Count
Write-Output "new: $($filed.Count), repeated: $($repeated.Count), re-audits: $($reaudited.Count), closed: $closedCount"
Write-Output "scorecard: Audit/Scorecards/$Scorecard"
