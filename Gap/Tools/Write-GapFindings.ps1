<#
.SYNOPSIS
    Records the measured gap and unmeasured items as Gap/Findings/GF-####-<slug>.md, one per
    cause, and closes or reopens findings by what is measured (ADR-0243).

.DESCRIPTION
    Reads the scheme measurements (area protocols) and the pass-rate file (area behaviour). It
    builds nothing, runs no curl and commits nothing. The format is Gap/Findings/README.md.

    behaviour items are the reasons of the pass-rate file's skip table, per platform, and
    "failed" for the Failed column of the "Current" table. A reason with a count of 0 is
    match, test-server-choice is excluded, so is a reason the behaviour exclusions file names for
    the platform (no higher than its atMost, when it has one), and any other reason is
    unmeasured. A platform whose Passed cell says "not run" is not measured.

    In this order:
    1. An open finding whose every item is match, or excluded with a reason, on each of its
       platforms is closed. A platform or item this run did not measure closes nothing.
    2. A closed finding with an item measured gap or unmeasured again reopens with
       regression: true.
    3. A rejected finding gets only a Measurements line.
    4. Each cause of the analysts' report blocks takes those of its items and platforms that
       measure gap or unmeasured and that no finding lists.
    5. What is still unlisted is grouped one cause per area and reason, severity Medium.
    A cause whose key is an open finding's is added to it; any other gets the next GF number.

    A finding gets a Measurements line only when what it measures differs from its last one,
    so a second run over the same measurements writes nothing.

    Report blocks are untrusted text. Only items and platforms this run measured are taken
    from them, their title and text are written as text only, and file names are made of the
    script's number and the title's letters and digits.

.PARAMETER FindingsPath
    The findings folder. Default: Gap/Findings.

.PARAMETER ProtocolsPath
    Default: Gap/Measurements/protocols.json.

.PARAMETER PassRatePath
    Default: Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md.

.PARAMETER ExclusionsPath
    Default: Gap/Baselines/behaviour-exclusions.json.

.PARAMETER ReportPath
    Analysts' report files. The last fenced json block of each is read: area, and causes,
    each with title, severity, platforms, items, evidence and suggestion.

.PARAMETER Stamp
    The run's name, yyyy-MM-dd_HHmm. Default: now, UTC.

.PARAMETER Commit
    The commit the run is made at. Default: HEAD of this checkout.

.PARAMETER DryRun
    Say what would be written and write nothing.

.EXAMPLE
    pwsh -NoProfile -File Gap/Tools/Write-GapFindings.ps1
#>
[CmdletBinding()]
param(
    [string]$FindingsPath,
    [string]$ProtocolsPath,
    [string]$PassRatePath,
    [string]$ExclusionsPath,
    [string[]]$ReportPath = @(),
    [ValidatePattern('^\d{4}-\d{2}-\d{2}_\d{4}$')]
    [string]$Stamp,
    [ValidatePattern('^[0-9a-f]{7,40}$')]
    [string]$Commit,
    [switch]$DryRun
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $FindingsPath) { $FindingsPath = Join-Path $repositoryRoot 'Gap/Findings' }
if (-not $ProtocolsPath) { $ProtocolsPath = Join-Path $repositoryRoot 'Gap/Measurements/protocols.json' }
if (-not $PassRatePath) { $PassRatePath = Join-Path $repositoryRoot 'Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md' }
if (-not $ExclusionsPath) { $ExclusionsPath = Join-Path $repositoryRoot 'Gap/Baselines/behaviour-exclusions.json' }
if (-not $Stamp) { $Stamp = [DateTime]::UtcNow.ToString('yyyy-MM-dd_HHmm', [System.Globalization.CultureInfo]::InvariantCulture) }
if (-not $Commit) {
    $Commit = [string](git -C $repositoryRoot rev-parse HEAD)
    if ($LASTEXITCODE -ne 0) { throw 'git rev-parse HEAD failed; give -Commit.' }
}
$today = $Stamp.Substring(0, 10)

$FrontMatterKeys = @('id', 'title', 'area', 'severity', 'status', 'reason', 'platforms', 'items', 'key', 'task', 'tasks', 'found', 'found-at', 'regression', 'closed')
$Severities = @('Critical', 'High', 'Medium', 'Low')

function Resolve-FullPath([string]$Path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

function Read-Text([string]$Path) {
    return [System.IO.File]::ReadAllText((Resolve-FullPath $Path), [System.Text.Encoding]::UTF8).Replace("`r`n", "`n")
}

function ConvertTo-Slug([string]$Text) {
    $slug = ($Text.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
    if ($slug.Length -gt 60) { $slug = $slug.Substring(0, 60).Trim('-') }
    return $slug
}

# ---- Measurements: "<area>|<platform>|<item>" -> state and what was measured.

$measured = New-Object 'System.Collections.Generic.Dictionary[string,object]' ([System.StringComparer]::Ordinal)
$measuredItems = New-Object System.Collections.Generic.List[object]

function Add-Measurement([string]$Area, [string]$Platform, [string]$Item, [string]$State, [string]$Detail, [string]$Cause, [string]$Title, [string]$MeasuredAt) {
    if ($Platform -cnotmatch '^[a-z0-9-]+$') { throw "'$Platform' is not a platform name." }
    if ($Item -match '[,\r\n]') { throw "The item '$Item' holds a comma or a line break." }
    $entry = [pscustomobject]@{ Area = $Area; Platform = $Platform; Item = $Item; State = $State; Detail = $Detail; Cause = $Cause; Title = $Title; MeasuredAt = $MeasuredAt }
    $measured.Add("$Area|$Platform|$Item", $entry)
    $measuredItems.Add($entry)
}

function Read-SchemeMeasurement {
    $platforms = (Read-Text $ProtocolsPath | ConvertFrom-Json).platforms
    foreach ($property in $platforms.PSObject.Properties) {
        $date = $property.Value.date
        if ($date -is [DateTime]) { $date = $date.ToString('yyyy-MM-dd', [System.Globalization.CultureInfo]::InvariantCulture) }
        $at = "commit $($property.Value.commit), $date"
        foreach ($item in $property.Value.items) {
            $reason = [string]$item.reason
            $state = [string]$item.state
            if ($state -ceq 'excluded' -and -not $reason) { $state = 'unmeasured' }
            $detail = ($reason -replace '\s+', ' ')
            if ($item.PSObject.Properties['message']) { $detail += " Exit code $($item.exitCode): $(([string]$item.message) -replace '\s+', ' ')" }
            # One cause is one reason: the same words, whatever scheme they name.
            $cause = [regex]::Replace($detail, "(?<![A-Za-z0-9])$([regex]::Escape($item.item))(?![A-Za-z0-9])", 'scheme')
            $title = if ($state -ceq 'gap') { "surl does not listen for the scheme $($item.item)" } else { "The scheme $($item.item) could not be measured" }
            Add-Measurement 'protocols' $property.Name $item.item $state $detail "$state $cause" $title $at
        }
    }
}

# The rows of the first table whose header starts with the given column, as hashtables.
function Read-Table([string[]]$Lines, [string]$FirstColumn) {
    $header = $null
    foreach ($line in $Lines) {
        if (-not $line.StartsWith('|')) {
            if ($null -ne $header) { return }
            continue
        }
        $cells = [string[]]@($line.Trim().Trim('|').Split('|') | ForEach-Object { $_.Trim().Trim('`') })
        if ($null -eq $header) {
            if ($cells[0] -ceq $FirstColumn) { $header = $cells }
            continue
        }
        if ($cells[0] -match '^:?-+:?$') { continue }
        if ($cells.Length -ne $header.Length) { throw "A row of the '$FirstColumn' table of $PassRatePath has $($cells.Length) cells, not $($header.Length)." }
        $row = @{}
        for ($column = 0; $column -lt $header.Length; $column++) { $row[$header[$column]] = $cells[$column] }
        $row
    }
}

function ConvertTo-Count([string]$Text) {
    return [int]::Parse($Text, [System.Globalization.NumberStyles]::AllowThousands, [System.Globalization.CultureInfo]::InvariantCulture)
}

# Why the platform's count of a skip reason is excluded, or $null when it is not.
function Get-ExclusionWhy($Exclusions, [string]$Platform, [string]$Reason, [int]$Count) {
    foreach ($entry in $Exclusions) {
        if ($entry.reason -cne $Reason -or @($entry.platforms) -cnotcontains $Platform) { continue }
        if ($entry.PSObject.Properties['atMost'] -and $Count -gt $entry.atMost) { continue }
        if (-not $entry.why) { throw "The exclusion of $Reason on $Platform states no why." }
        return [string]$entry.why
    }
    return $null
}

function Read-BehaviourMeasurement {
    $exclusions = @((Read-Text $ExclusionsPath | ConvertFrom-Json).exclusions)
    $lines = [string[]](Read-Text $PassRatePath).Split("`n")
    $start = [Array]::IndexOf($lines, '## Current')
    if ($start -lt 0) { throw "$PassRatePath has no '## Current' section." }
    $current = @(Read-Table $lines[($start + 1)..($lines.Length - 1)] 'Platform')
    $reasons = @(Read-Table $lines 'Reason')
    if ($current.Length -eq 0 -or $reasons.Length -eq 0) { throw "$PassRatePath has no '## Current' table or no skip reason table." }

    foreach ($row in $current) {
        if ($row['Passed'] -ceq 'not run') { continue }
        $platform = $row['Platform']
        $at = "commit $($row['Commit']), $($row['Date'])"
        $failed = ConvertTo-Count $row['Failed']
        $state = if ($failed -gt 0) { 'gap' } else { 'match' }
        Add-Measurement 'behaviour' $platform 'failed' $state "$failed cases failed." 'failed' 'Upstream test cases fail' $at
        if (-not $reasons[0].ContainsKey($platform)) { continue }
        $sum = 0
        foreach ($reason in $reasons) {
            $name = $reason['Reason']
            $count = ConvertTo-Count $reason[$platform]
            $sum += $count
            $detail = "$count cases skipped as $name."
            $why = Get-ExclusionWhy $exclusions $platform $name $count
            $state = if ($count -eq 0) { 'match' } elseif ($name -ceq 'test-server-choice' -or $why) { 'excluded' } else { 'unmeasured' }
            if ($state -ceq 'excluded' -and $why) { $detail += " Excluded: $why" }
            Add-Measurement 'behaviour' $platform $name $state $detail $name "Upstream test cases are skipped as $name" $at
        }
        if ($sum -ne (ConvertTo-Count $row['Skipped'])) {
            Write-Warning "${platform}: the skip reasons add to $sum, the '## Current' table says $($row['Skipped']) skipped."
        }
    }
}

# ---- Findings.

function Read-Finding([string]$Path) {
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.AddRange([string[]](Read-Text $Path).TrimEnd("`n").Split("`n"))
    $front = [ordered]@{}
    $index = 1
    while ($index -lt $lines.Count -and $lines[$index] -cne '---') {
        if ($lines[$index] -match '^([a-z-]+):(.*)$') { $front[$Matches[1]] = $Matches[2].Trim() }
        $index++
    }
    foreach ($key in $FrontMatterKeys) {
        if (-not $front.Contains($key)) { throw "$Path has no '$key' in its front matter." }
    }
    if (@('open', 'closed', 'rejected') -cnotcontains $front['status']) { throw "$Path has the unknown status '$($front['status'])'." }
    $body = New-Object System.Collections.Generic.List[string]
    for ($index++; $index -lt $lines.Count; $index++) { $body.Add($lines[$index]) }
    return [pscustomobject]@{ Path = $Path; Front = $front; Body = $body; Changed = $false; New = $false }
}

function ConvertTo-List([string]$Value) {
    return [string[]]@($Value.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

# Appends a line at the end of a section of the body.
function Add-SectionLine($Finding, [string]$Section, [string]$Line) {
    $body = $Finding.Body
    $at = $body.IndexOf("## $Section")
    if ($at -lt 0) { $body.Add(''); $body.Add("## $Section"); $body.Add(''); $at = $body.Count - 2 }
    $end = $at + 1
    while ($end -lt $body.Count -and -not $body[$end].StartsWith('## ')) { $end++ }
    while ($end -gt $at + 1 -and $body[$end - 1] -eq '') { $end-- }
    if ($end -eq $at + 1) { $body.Insert($end, ''); $end++ }
    $body.Insert($end, $Line)
    $Finding.Changed = $true
}

function Set-Front($Finding, [string]$Key, [string]$Value) {
    if ($Finding.Front[$Key] -ceq $Value) { return }
    $Finding.Front[$Key] = $Value
    $Finding.Changed = $true
}

# The measured entries of a finding's platforms and items; $null for a pair not measured.
function Get-FindingMeasurement($Finding) {
    foreach ($platform in (ConvertTo-List $Finding.Front['platforms'])) {
        foreach ($item in (ConvertTo-List $Finding.Front['items'])) {
            $key = "$($Finding.Front['area'])|$platform|$item"
            if ($measured.ContainsKey($key)) { $measured[$key] } else { $null }
        }
    }
}

function Add-MeasurementLine($Finding) {
    $states = @(Get-FindingMeasurement $Finding | Where-Object { $null -ne $_ } | ForEach-Object { "$($_.Platform) $($_.Item) $($_.State): $($_.Detail.TrimEnd('.'))" })
    if ($states.Length -eq 0) { return }
    $text = $states -join '; '
    $last = @($Finding.Body | Where-Object { $_ -match '^- \d{4}-\d{2}-\d{2}_\d{4}: ' }) | Select-Object -Last 1
    if ($null -ne $last -and $last.Substring(19) -ceq $text) { return }
    Add-SectionLine $Finding 'Measurements' "- ${Stamp}: $text"
}

function Update-Status($Finding) {
    $entries = @(Get-FindingMeasurement $Finding)
    $status = $Finding.Front['status']
    if ($status -ceq 'open') {
        $unmatched = @($entries | Where-Object { $null -eq $_ -or @('match', 'excluded') -cnotcontains $_.State })
        if ($entries.Length -gt 0 -and $unmatched.Length -eq 0) {
            Set-Front $Finding 'status' 'closed'
            Set-Front $Finding 'closed' $today
            Set-Front $Finding 'reason' "Run $Stamp measured every item match or excluded."
            Add-SectionLine $Finding 'Log' "- ${today}: open -> closed. Run $Stamp measured every item match or excluded."
            $script:closedCount++
        }
    }
    elseif ($status -ceq 'closed') {
        $again = @($entries | Where-Object { $null -ne $_ -and @('gap', 'unmeasured') -ccontains $_.State })
        if ($again.Length -gt 0) {
            $what = @($again | ForEach-Object { "$($_.Item) $($_.State) on $($_.Platform)" }) -join ', '
            Set-Front $Finding 'status' 'open'
            Set-Front $Finding 'closed' ''
            Set-Front $Finding 'regression' 'true'
            Set-Front $Finding 'reason' "Run $Stamp measured it again."
            Add-SectionLine $Finding 'Log' "- ${today}: closed -> open. Run $Stamp measured again: $what."
            $script:reopenedCount++
        }
    }
    Add-MeasurementLine $Finding
}

# Whether a finding already records this platform's item. A rejected one covers every platform.
function Test-Listed($Entry) {
    foreach ($finding in $findings) {
        if ($finding.Front['area'] -cne $Entry.Area) { continue }
        if ((ConvertTo-List $finding.Front['items']) -cnotcontains $Entry.Item) { continue }
        if ($finding.Front['status'] -ceq 'rejected' -or (ConvertTo-List $finding.Front['platforms']) -ccontains $Entry.Platform) { return $true }
    }
    return $false
}

function Get-Unlisted {
    $measuredItems | Where-Object { @('gap', 'unmeasured') -ccontains $_.State -and -not (Test-Listed $_) }
}

function Join-Ordered([string[]]$Existing, [string[]]$Added) {
    $all = New-Object System.Collections.Generic.List[string]
    foreach ($value in @($Existing) + @($Added)) { if ($value -and -not $all.Contains($value)) { $all.Add($value) } }
    return $all -join ', '
}

# Files one cause's entries: into the open finding with its key, else as the next GF number.
function Add-Cause([string]$Area, [string]$Key, [string]$Title, [string]$Severity, $Entries, [string[]]$Evidence, [string[]]$Suggestion) {
    $platforms = [string[]]@($Entries | ForEach-Object { $_.Platform })
    $items = [string[]]@($Entries | ForEach-Object { $_.Item })
    $finding = $findings | Where-Object { $_.Front['key'] -ceq $Key -and $_.Front['status'] -ceq 'open' } | Select-Object -First 1
    if ($null -ne $finding) {
        Set-Front $finding 'platforms' (Join-Ordered (ConvertTo-List $finding.Front['platforms']) $platforms)
        Set-Front $finding 'items' (Join-Ordered (ConvertTo-List $finding.Front['items']) $items)
        $what = @($Entries | ForEach-Object { "$($_.Item) on $($_.Platform)" }) -join ', '
        Add-SectionLine $finding 'Log' "- ${today}: added $what from run $Stamp."
        Add-MeasurementLine $finding
        return
    }
    $script:nextNumber++
    $id = 'GF-{0:D4}' -f $script:nextNumber
    $front = [ordered]@{
        id = $id; title = $Title; area = $Area; severity = $Severity; status = 'open'; reason = ''
        platforms = (Join-Ordered @() $platforms); items = (Join-Ordered @() $items); key = $Key
        task = 'none'; tasks = ''; found = $today; 'found-at' = $Commit; regression = 'false'; closed = ''
    }
    $body = New-Object System.Collections.Generic.List[string]
    $body.AddRange([string[]]@("# $id - $Title", '', '## Summary', '', "$Title.", '', '## Evidence', ''))
    $body.AddRange([string[]]@($Evidence))
    $body.AddRange([string[]]@('', '## Suggestion', ''))
    $body.AddRange([string[]]@($Suggestion))
    $body.AddRange([string[]]@('', '## Measurements', '', '## Log', '', "- ${today}: filed open by run $Stamp."))
    $path = Join-Path (Resolve-FullPath $FindingsPath) "$id-$(ConvertTo-Slug $Title).md"
    $finding = [pscustomobject]@{ Path = $path; Front = $front; Body = $body; Changed = $true; New = $true }
    Add-MeasurementLine $finding
    $findings.Add($finding)
}

function Get-EvidenceLines($Entries) {
    foreach ($entry in $Entries) { "- $($entry.Platform), $($entry.Item) $($entry.State) ($($entry.MeasuredAt)): $($entry.Detail)" }
}

# ---- Analysts' report blocks: untrusted text.

function Get-Field($Object, [string]$Name) {
    if ($null -eq $Object -or $null -eq $Object.PSObject.Properties[$Name]) { return $null }
    return $Object.$Name
}

# Free text of a report, quoted so that no line of it reads as a heading or front matter.
function ConvertTo-Quoted($Text) {
    $clean = ([string]$Text).Replace("`r", '') -replace '[\x00-\x09\x0B-\x1F\x7F]', ' '
    if ($clean.Length -gt 4000) { $clean = $clean.Substring(0, 4000) }
    foreach ($line in $clean.Split("`n")) { ("> $line").TrimEnd() }
}

function Add-ReportCause([string]$Path) {
    $blocks = [regex]::Matches((Read-Text $Path), '(?ms)^```json[ \t]*\n(.*?)^```')
    if ($blocks.Count -eq 0) { Write-Warning "$Path has no json block."; return }
    try { $block = $blocks[$blocks.Count - 1].Groups[1].Value | ConvertFrom-Json }
    catch { Write-Warning "$Path has a json block that does not parse."; return }
    $area = [string](Get-Field $block 'area')
    if (@('behaviour', 'protocols') -cnotcontains $area) { Write-Warning "$Path names no known area."; return }
    foreach ($cause in @(Get-Field $block 'causes')) {
        $title = (([string](Get-Field $cause 'title')) -replace '[\x00-\x1F\x7F\s]+', ' ').Trim().TrimEnd('.')
        if ($title.Length -gt 150) { $title = $title.Substring(0, 150).Trim() }
        $slug = ConvertTo-Slug $title
        if (-not $slug) { Write-Warning "$Path has a cause without a title."; continue }
        $platforms = @(Get-Field $cause 'platforms' | ForEach-Object { [string]$_ })
        $items = @(Get-Field $cause 'items' | ForEach-Object { [string]$_ })
        $entries = @(Get-Unlisted | Where-Object { $_.Area -ceq $area -and $platforms -ccontains $_.Platform -and $items -ccontains $_.Item })
        if ($entries.Length -eq 0) { continue }
        $severity = $Severities | Where-Object { $_ -eq [string](Get-Field $cause 'severity') } | Select-Object -First 1
        if (-not $severity) { $severity = 'Medium' }
        $evidence = @(Get-EvidenceLines $entries) + @('') + @(ConvertTo-Quoted (Get-Field $cause 'evidence'))
        Add-Cause $area "${area}:$slug" $title $severity $entries $evidence @(ConvertTo-Quoted (Get-Field $cause 'suggestion'))
    }
}

# ---- The run.

Read-BehaviourMeasurement
Read-SchemeMeasurement

$findings = New-Object System.Collections.Generic.List[object]
$nextNumber = 0
$closedCount = 0
$reopenedCount = 0
$folder = Resolve-FullPath $FindingsPath
if (Test-Path -LiteralPath $folder -PathType Container) {
    foreach ($file in @(Get-ChildItem -LiteralPath $folder -Filter 'GF-*.md' | Sort-Object Name)) {
        if ($file.Name -match '^GF-(\d{4})') { $nextNumber = [Math]::Max($nextNumber, [int]$Matches[1]) }
        $findings.Add((Read-Finding $file.FullName))
    }
}
foreach ($finding in $findings) { Update-Status $finding }

foreach ($path in $ReportPath) { Add-ReportCause $path }

$groups = [ordered]@{}
foreach ($entry in @(Get-Unlisted)) {
    $key = "$($entry.Area):$(ConvertTo-Slug $entry.Cause)"
    if (-not $groups.Contains($key)) { $groups[$key] = New-Object System.Collections.Generic.List[object] }
    $groups[$key].Add($entry)
}
foreach ($key in $groups.Keys) {
    $entries = $groups[$key]
    $first = $entries[0]
    $suggestion = if ($first.Area -ceq 'protocols') { 'Make `surl` listen for the scheme, then measure again.' } else { 'Make these cases run and pass, then update the pass-rate rows.' }
    Add-Cause $first.Area $key $first.Title 'Medium' $entries @(Get-EvidenceLines $entries) @($suggestion)
}

$changed = @($findings | Where-Object { $_.Changed })
foreach ($finding in $changed) {
    if ($DryRun) { Write-Output "Would write $($finding.Path)"; continue }
    $front = @(foreach ($key in $finding.Front.Keys) { ("${key}: $($finding.Front[$key])").TrimEnd() })
    $text = (@('---') + $front + @('---') + $finding.Body.ToArray()) -join "`n"
    [void][System.IO.Directory]::CreateDirectory($folder)
    [System.IO.File]::WriteAllText($finding.Path, $text + "`n", (New-Object System.Text.UTF8Encoding($false)))
}
$new = @($changed | Where-Object { $_.New }).Length
Write-Output "Gap findings ${Stamp}: $new new, $closedCount closed, $reopenedCount reopened, $($changed.Length) files changed."
