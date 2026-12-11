<#
.SYNOPSIS
  First-come-first-served ticket queue in front of integrate.lock (ADR-0202 Amendment 2, BL-2604).

.DESCRIPTION
  A ticket is a directory <QueueRoot>\<yyyyMMddHHmmssfff UTC>-<task id>. Names sort ordinally in
  the order tickets were taken, so the oldest ticket is the first name. Creating the directory
  without -Force is the atomic take. There is no background loop or job: a lane calls Wait-Turn
  style polling itself with a foreground Start-Sleep, calling 'turn' each time.

  Actions
    take  -TaskId BL-1234   Create a ticket; prints its full path. Reusing a live ticket for the
                            same task id returns that ticket instead of a second one.
    turn  -Ticket <path>    Refreshes the ticket's heartbeat, removes stale tickets ahead of it,
                            then prints YES (it is the oldest: acquire the lock now) or
                            NO <position> of <count> (wait 20 s and call turn again). Exit 0 either way;
                            exit 2 when the ticket no longer exists (it went stale: take a new one).
    remove -Ticket <path>   Remove the ticket (when the lock is held, on giving up, on aborting).
    sweep                   Remove every stale ticket; prints each one removed.
    list                    Print the queue, oldest first, with each ticket's heartbeat age.
    selftest                Run the script's own checks in a temporary folder; exit 1 on a failure.

  Stale rule: a waiting lane refreshes its ticket's LastWriteTime on every 'turn' (every ~20 s).
  A ticket whose heartbeat is older than -StaleSeconds (default 300, i.e. 15 missed polls) belongs
  to a lane that crashed or was cancelled, and 'turn' and 'sweep' remove it. A lane that holds the
  lock has already removed its ticket, so a long lock hold never makes a ticket stale.
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0, Mandatory)]
    [ValidateSet('take', 'turn', 'remove', 'sweep', 'list', 'selftest')]
    [string]$Action,
    [string]$TaskId,
    [string]$Ticket,
    [string]$QueueRoot = 'Z:\repos\Surl.lanes\integrate.queue',
    [int]$StaleSeconds = 300
)

$ErrorActionPreference = 'Stop'

function Get-TicketPaths([string]$Root) {
    if (-not (Test-Path -LiteralPath $Root)) { return @() }
    $names = @(Get-ChildItem -LiteralPath $Root -Directory | ForEach-Object { $_.Name })
    [array]::Sort($names, [System.StringComparer]::Ordinal)
    return @($names | ForEach-Object { Join-Path $Root $_ })
}

function Test-TicketStale([string]$Path, [int]$Seconds, [datetime]$Now) {
    $heartbeat = (Get-Item -LiteralPath $Path).LastWriteTimeUtc
    return (($Now - $heartbeat).TotalSeconds -gt $Seconds)
}

function Remove-StaleTickets([string]$Root, [int]$Seconds, [datetime]$Now) {
    foreach ($path in Get-TicketPaths $Root) {
        if (Test-TicketStale $path $Seconds $Now) {
            Remove-Item -LiteralPath $path -Force -Recurse -ErrorAction SilentlyContinue
            Write-Output "stale ticket removed: $path"
        }
    }
}

function New-Ticket([string]$Root, [string]$Id, [datetime]$Now) {
    if (-not $Id) { throw 'take needs -TaskId' }
    $existing = Get-TicketPaths $Root | Where-Object { (Split-Path $_ -Leaf) -like "*-$Id" }
    foreach ($path in $existing) {
        if (-not (Test-TicketStale $path $StaleSeconds $Now)) { return $path }
    }
    New-Item -ItemType Directory -Force -Path $Root | Out-Null
    $stamp = $Now.ToString('yyyyMMddHHmmssfff')
    while ($true) {
        $path = Join-Path $Root "$stamp-$Id"
        try {
            New-Item -ItemType Directory -Path $path | Out-Null   # no -Force: existing means a clash
            return $path
        }
        catch [System.IO.IOException] {
            $stamp = ([datetime]::ParseExact($stamp, 'yyyyMMddHHmmssfff', $null).AddMilliseconds(1)).ToString('yyyyMMddHHmmssfff')
        }
    }
}

function Get-TurnAnswer([string]$Root, [string]$Path, [int]$Seconds, [datetime]$Now) {
    if (-not (Test-Path -LiteralPath $Path)) { return @{ Exists = $false } }
    (Get-Item -LiteralPath $Path).LastWriteTimeUtc = $Now
    Remove-StaleTickets $Root $Seconds $Now | ForEach-Object { Write-Output $_ } | Out-Null
    $all = @(Get-TicketPaths $Root)
    $position = [array]::IndexOf($all, $Path) + 1
    return @{ Exists = $true; Position = $position; Count = $all.Count }
}

function Invoke-SelfTest {
    $root = Join-Path ([System.IO.Path]::GetTempPath()) ("integrate-queue-selftest-" + [guid]::NewGuid().ToString('N'))
    $script:failures = 0
    function Check([bool]$Condition, [string]$Name) {
        if ($Condition) { Write-Output "ok   $Name" } else { Write-Output "FAIL $Name"; $script:failures++ }
    }
    try {
        $t0 = [datetime]::UtcNow
        $a = New-Ticket $root 'BL-1' $t0
        $b = New-Ticket $root 'BL-2' $t0.AddMilliseconds(5)
        $c = New-Ticket $root 'BL-3' $t0.AddMilliseconds(9)
        $b2 = New-Ticket $root 'BL-2' $t0.AddMilliseconds(12)
        Check ($b2 -eq $b) 'taking again for the same task returns the live ticket'
        Check (@(Get-TicketPaths $root).Count -eq 3) 'three tickets exist'
        $same = New-Ticket $root 'BL-4' $t0   # same millisecond as BL-1
        Check ((Split-Path $same -Leaf) -like '*-BL-4' -and @(Get-TicketPaths $root).Count -eq 4) 'two lanes in one millisecond both get tickets'
        Remove-Item -LiteralPath $same -Recurse -Force

        $now = $t0.AddSeconds(1)
        $ta = Get-TurnAnswer $root $a $StaleSeconds $now
        $tb = Get-TurnAnswer $root $b $StaleSeconds $now
        $tc = Get-TurnAnswer $root $c $StaleSeconds $now
        Check ($ta.Position -eq 1 -and $tb.Position -eq 2 -and $tc.Position -eq 3) 'positions follow the order the tickets were taken'

        # Serve in order: each takes the lock in turn, removing its ticket on getting it.
        $served = @()
        while (@(Get-TicketPaths $root).Count -gt 0) {
            $oldest = @(Get-TicketPaths $root)[0]
            $served += (Split-Path $oldest -Leaf).Substring(18)
            Remove-Item -LiteralPath $oldest -Recurse -Force
        }
        Check (($served -join ',') -eq 'BL-1,BL-2,BL-3') 'tickets are served BL-1, BL-2, BL-3'

        # Stale rule.
        $x = New-Ticket $root 'BL-10' $t0
        $y = New-Ticket $root 'BL-11' $t0.AddMilliseconds(3)
        $later = $t0.AddSeconds($StaleSeconds + 60)
        (Get-Item -LiteralPath $y).LastWriteTimeUtc = $later   # BL-11 keeps polling, BL-10 crashed
        $answer = Get-TurnAnswer $root $y $StaleSeconds $later
        Check ((-not (Test-Path -LiteralPath $x)) -and $answer.Position -eq 1) 'a ticket with no heartbeat is removed and the next lane becomes oldest'
        $gone = Get-TurnAnswer $root $x $StaleSeconds $later
        Check (-not $gone.Exists) 'turn on a removed ticket reports it is gone'
        Remove-Item -LiteralPath $y -Recurse -Force
        Check (@(Get-TicketPaths $root).Count -eq 0) 'remove empties the queue'
    }
    finally {
        if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
    }
    if ($script:failures -gt 0) { Write-Output "SELFTEST FAILED ($($script:failures))"; exit 1 }
    Write-Output 'SELFTEST PASSED'
}

$now = [datetime]::UtcNow
switch ($Action) {
    'take' { Write-Output (New-Ticket $QueueRoot $TaskId $now) }
    'turn' {
        if (-not $Ticket) { throw 'turn needs -Ticket' }
        $answer = Get-TurnAnswer $QueueRoot $Ticket $StaleSeconds $now
        if (-not $answer.Exists) { Write-Output 'GONE (ticket went stale; take a new one)'; exit 2 }
        if ($answer.Position -eq 1) { Write-Output 'YES' } else { Write-Output "NO $($answer.Position) of $($answer.Count)" }
    }
    'remove' {
        if (-not $Ticket) { throw 'remove needs -Ticket' }
        Remove-Item -LiteralPath $Ticket -Force -Recurse -ErrorAction SilentlyContinue
    }
    'sweep' { Remove-StaleTickets $QueueRoot $StaleSeconds $now }
    'list' {
        foreach ($path in Get-TicketPaths $QueueRoot) {
            $age = [int]($now - (Get-Item -LiteralPath $path).LastWriteTimeUtc).TotalSeconds
            Write-Output ("{0}  heartbeat {1}s ago" -f (Split-Path $path -Leaf), $age)
        }
    }
    'selftest' { Invoke-SelfTest }
}
