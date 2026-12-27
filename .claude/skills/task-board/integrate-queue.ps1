<#
.SYNOPSIS
  The integrate lock and the first-come-first-served ticket queue in front of it (ADR-0202 Amendments 2 and 4).

.DESCRIPTION
  Both live in <main checkout>.lanes, beside the main checkout of the repository this script is in,
  so the main checkout and every worktree of it agree: integrate.queue and integrate.lock. The main
  checkout is the parent of 'git rev-parse --git-common-dir', asked without any inherited GIT_DIR,
  GIT_WORK_TREE or GIT_COMMON_DIR. -QueueRoot overrides the queue; the lock is then the
  integrate.lock beside it.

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
    remove -Ticket <path>   Remove the ticket (on giving up, on aborting).
    acquire -TaskId BL-1234 Take the lock. Prints ACQUIRED (exit 0) and then removes that task's tickets,
                            or REFUSED (exit 3) and keeps them. Asking again while already holding it
                            prints ACQUIRED again.
    release -TaskId BL-1234 Remove the lock. Prints RELEASED (exit 0), or REFUSED (exit 3) and leaves
                            everything as it is unless the lock records that task as its holder.
    sweep                   Remove every stale ticket; prints each one removed.
    paths                   Print the queue and lock paths; changes nothing.
    list                    Print the queue, oldest first, with each ticket's heartbeat age.
    selftest                Run the script's own checks in a temporary folder; exit 1 on a failure.

  The holder is the -TaskId written in <lock>\holder.txt; the coordinator passes a name of its own.
  The lock is prepared with that file in it and renamed to integrate.lock, which fails when
  integrate.lock exists, so a lock never appears without its holder. A lock with no holder.txt was
  made by hand with New-Item: acquire and release both refuse it, and only whoever made it removes it.
  A lock is never removed as stale.

  Stale rule: a waiting lane refreshes its ticket's LastWriteTime on every 'turn' (every ~20 s).
  A ticket whose heartbeat is older than -StaleSeconds (default 300, i.e. 15 missed polls) belongs
  to a lane that crashed or was cancelled, and 'turn' and 'sweep' remove it. A lane that holds the
  lock has already removed its ticket, so a long lock hold never makes a ticket stale.
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0, Mandatory)]
    [ValidateSet('take', 'turn', 'remove', 'acquire', 'release', 'sweep', 'list', 'paths', 'selftest')]
    [string]$Action,
    [string]$TaskId,
    [string]$Ticket,
    [string]$QueueRoot,
    [int]$StaleSeconds = 300
)

$ErrorActionPreference = 'Stop'

# Variables that would make git answer for some other repository than the one it is run in.
# They are removed with Remove-Item: PowerShell 7 can leave a variable set to nothing as an empty
# one, which git rejects.
function Clear-GitLocationVariables {
    $saved = @{}
    foreach ($name in 'GIT_DIR', 'GIT_WORK_TREE', 'GIT_COMMON_DIR') {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name)
        if (Test-Path "env:$name") { Remove-Item "env:$name" }
    }
    return $saved
}

function Restore-GitLocationVariables([hashtable]$Saved) {
    foreach ($name in $Saved.Keys) {
        if ($Saved[$name]) { Set-Item "env:$name" $Saved[$name] }
        elseif (Test-Path "env:$name") { Remove-Item "env:$name" }
    }
}

function Get-LanesFolder([string]$Folder) {
    $saved = Clear-GitLocationVariables
    try { $common = & git -C $Folder rev-parse --path-format=absolute --git-common-dir }
    finally { Restore-GitLocationVariables $saved }
    if ($LASTEXITCODE -ne 0 -or -not $common) { throw "cannot find the repository of $Folder; pass -QueueRoot" }
    $common = [System.IO.Path]::GetFullPath($common)
    if ((Split-Path $common -Leaf) -ne '.git') { throw "no main checkout: the git folder of $Folder is $common; pass -QueueRoot" }
    return (Split-Path $common -Parent) + '.lanes'
}

function Get-LockPath([string]$Root) {
    return Join-Path (Split-Path $Root -Parent) 'integrate.lock'
}

# The task id recorded in the lock; nothing when the lock was made by hand.
function Get-LockHolder([string]$Lock) {
    $file = Join-Path $Lock 'holder.txt'
    if (Test-Path -LiteralPath $file) { return "$(Get-Content -LiteralPath $file -TotalCount 1)".Trim() }
}

function Get-LockDescription([string]$Lock) {
    $holder = Get-LockHolder $Lock
    if (-not $holder) { $holder = 'no recorded holder (made by hand)' }
    $age = [int]([datetime]::UtcNow - (Get-Item -LiteralPath $Lock).CreationTimeUtc).TotalSeconds
    return "$holder, made ${age}s ago"
}

function Get-TicketTaskId([string]$Path) {
    return (Split-Path $Path -Leaf).Substring(18)   # after '<17 digits>-'
}

function Enter-Lock([string]$Root, [string]$Id) {
    if (-not $Id) { throw 'acquire needs -TaskId' }
    $lock = Get-LockPath $Root
    New-Item -ItemType Directory -Force -Path (Split-Path $lock -Parent) | Out-Null
    $message = "ACQUIRED by $Id"
    if (Test-Path -LiteralPath $lock) {
        if ((Get-LockHolder $lock) -ne $Id) { return @{ Ok = $false; Message = "REFUSED: the lock is held: $(Get-LockDescription $lock)" } }
        $message = "ACQUIRED by $Id (it already held the lock)"
    }
    else {
        $staging = "$lock.taking-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $staging | Out-Null
        Set-Content -LiteralPath (Join-Path $staging 'holder.txt') -Value $Id -Encoding UTF8
        try { [System.IO.Directory]::Move($staging, $lock) }   # fails when the lock exists
        catch {
            Remove-Item -LiteralPath $staging -Recurse -Force
            if (-not (Test-Path -LiteralPath $lock)) { throw }
            return @{ Ok = $false; Message = "REFUSED: the lock is held: $(Get-LockDescription $lock)" }
        }
    }
    foreach ($path in Get-TicketPaths $Root) {
        if ((Get-TicketTaskId $path) -eq $Id) { Remove-Item -LiteralPath $path -Force -Recurse -ErrorAction SilentlyContinue }
    }
    return @{ Ok = $true; Message = $message }
}

function Exit-Lock([string]$Root, [string]$Id) {
    if (-not $Id) { throw 'release needs -TaskId' }
    $lock = Get-LockPath $Root
    if (-not (Test-Path -LiteralPath $lock)) { return @{ Ok = $false; Message = "REFUSED: there is no lock, so $Id does not hold it" } }
    if ((Get-LockHolder $lock) -ne $Id) { return @{ Ok = $false; Message = "REFUSED: $Id does not hold the lock: $(Get-LockDescription $lock)" } }
    # Rename first, so that the lock goes in one step and is never left without its holder.
    $released = "$lock.released-$([guid]::NewGuid().ToString('N'))"
    [System.IO.Directory]::Move($lock, $released)
    Remove-Item -LiteralPath $released -Recurse -Force -ErrorAction SilentlyContinue
    return @{ Ok = $true; Message = "RELEASED by $Id" }
}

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
    $existing = Get-TicketPaths $Root | Where-Object { (Get-TicketTaskId $_) -eq $Id }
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
    # By name: the caller may spell the folders in another case than git does.
    $names = @($all | ForEach-Object { Split-Path $_ -Leaf })
    $position = [array]::IndexOf($names, (Split-Path $Path -Leaf)) + 1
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
    Test-LockInTemporaryCheckouts
    if ($script:failures -gt 0) { Write-Output "SELFTEST FAILED ($($script:failures))"; exit 1 }
    Write-Output 'SELFTEST PASSED'
}

# A main checkout and a worktree of it under a temporary folder with a space in its name, each
# running its own copy of this script without -QueueRoot.
function Test-LockInTemporaryCheckouts {
    $base = Join-Path ([System.IO.Path]::GetTempPath()) ("integrate queue selftest " + [guid]::NewGuid().ToString('N'))
    $main = Join-Path $base 'main checkout'
    $tree = Join-Path $base 'work tree'
    $decoy = Join-Path $base 'decoy'
    $inside = '.claude\skills\task-board'
    $saved = Clear-GitLocationVariables
    function Invoke-Git {
        $ErrorActionPreference = 'Continue'   # git writes progress to stderr
        & git -c user.name=selftest -c user.email=selftest@invalid -c commit.gpgsign=false -c core.autocrlf=false @args | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "git $args failed" }
    }
    function Invoke-Copy([string]$Checkout) {
        # Run in this PowerShell: its 'exit' ends only the copy and sets the exit code.
        $copy = Join-Path $Checkout "$inside\integrate-queue.ps1"
        $action, $option, $value = $args
        $named = @{ $option.TrimStart('-') = $value }
        $global:LASTEXITCODE = 0
        $output = & $copy $action @named
        return @{ Exit = $global:LASTEXITCODE; Text = "$output" }
    }
    try {
        New-Item -ItemType Directory -Force -Path (Join-Path $main $inside) | Out-Null
        Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $main "$inside\integrate-queue.ps1")
        Invoke-Git init -q $main
        Invoke-Git -C $main add .
        Invoke-Git -C $main commit -q -m selftest
        Invoke-Git -C $main worktree add -q -b lane $tree
        Invoke-Git init -q $decoy

        $expected = "$main.lanes"
        # git may spell the temporary folder in full where TEMP holds a short (8.3) name.
        $fromMain = Get-LanesFolder (Join-Path $main $inside)
        $fromTree = Get-LanesFolder (Join-Path $tree $inside)
        Check ($fromMain.EndsWith([System.IO.Path]::DirectorySeparatorChar + 'main checkout.lanes')) 'the lanes folder is found from the main checkout'
        Check ($fromTree -eq $fromMain) 'the lanes folder is found from a worktree'

        # Point git somewhere else, as an inherited environment would.
        $env:GIT_DIR = Join-Path $decoy '.git'
        $env:GIT_WORK_TREE = $decoy
        $env:GIT_COMMON_DIR = Join-Path $decoy '.git'
        Check ((Get-LanesFolder (Join-Path $tree $inside)) -eq $fromMain) 'inherited GIT_DIR, GIT_WORK_TREE and GIT_COMMON_DIR are ignored'
        Check ($env:GIT_DIR -eq (Join-Path $decoy '.git')) 'the inherited variables are put back'

        $lock = Join-Path $expected 'integrate.lock'
        $queue = Join-Path $expected 'integrate.queue'
        $first = Invoke-Copy $tree take -TaskId BL-1
        $second = Invoke-Copy $main take -TaskId BL-2
        Check ($first.Exit -eq 0 -and @(Get-TicketPaths $queue).Count -eq 2) 'both checkouts use one queue'
        if ($env:OS -eq 'Windows_NT') {   # elsewhere a path in another case names another folder
            $turn = Invoke-Copy $tree turn -Ticket $first.Text.ToUpperInvariant()
            Check ($turn.Text -eq 'YES') 'turn accepts a ticket path spelled in another case'
        }

        $got = Invoke-Copy $tree acquire -TaskId BL-1
        Check ($got.Exit -eq 0 -and $got.Text -like 'ACQUIRED*' -and (Get-LockHolder $lock) -eq 'BL-1') 'acquire makes the lock and records the holder'
        Check (@(Get-TicketPaths $queue).Count -eq 1) 'acquire removes the ticket of the new holder only'
        $no = Invoke-Copy $main acquire -TaskId BL-2
        Check ($no.Exit -eq 3 -and $no.Text -like 'REFUSED*BL-1*') 'acquire is refused while another task holds the lock'
        Check (@(Get-TicketPaths $queue).Count -eq 1) 'a refused acquire keeps its ticket'
        $again = Invoke-Copy $main acquire -TaskId BL-1
        Check ($again.Exit -eq 0 -and $again.Text -like 'ACQUIRED*already*') 'the holder asking again is told it holds the lock'
        $other = Invoke-Copy $main release -TaskId BL-2
        Check ($other.Exit -eq 3 -and $other.Text -like 'REFUSED*' -and (Test-Path -LiteralPath $lock)) 'release is refused to a task that does not hold the lock'
        $done = Invoke-Copy $main release -TaskId BL-1
        Check ($done.Exit -eq 0 -and -not (Test-Path -LiteralPath $lock)) 'the holder releases the lock'
        $twice = Invoke-Copy $main release -TaskId BL-1
        Check ($twice.Exit -eq 3) 'release without a lock is refused'

        New-Item -ItemType Directory -Path $lock | Out-Null   # as a lane does by hand
        $byHand = Invoke-Copy $tree acquire -TaskId BL-2
        $byHandRelease = Invoke-Copy $tree release -TaskId BL-2
        Check ($byHand.Exit -eq 3 -and $byHandRelease.Exit -eq 3 -and (Test-Path -LiteralPath $lock)) 'a lock made by hand is neither taken nor removed'
        Remove-Item -LiteralPath $lock

        Invoke-Copy $tree acquire -TaskId BL-2 | Out-Null
        $madeByHand = $true
        try { New-Item -ItemType Directory -Path $lock -ErrorAction Stop | Out-Null } catch { $madeByHand = $false }
        Check (-not $madeByHand) 'New-Item by hand fails on a lock the script holds'
        Check (@(Get-ChildItem -LiteralPath $expected -Directory | Where-Object { $_.Name -like 'integrate.lock.?*' }).Count -eq 0) 'no half-made or half-removed lock is left behind'
    }
    finally {
        Restore-GitLocationVariables $saved
        if (Test-Path -LiteralPath $base) { Remove-Item -LiteralPath $base -Recurse -Force }
    }
}

$now = [datetime]::UtcNow
if ($Action -ne 'selftest') {
    if ($QueueRoot) { $QueueRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($QueueRoot) }
    else { $QueueRoot = Join-Path (Get-LanesFolder $PSScriptRoot) 'integrate.queue' }
}
switch ($Action) {
    'acquire' {
        $result = Enter-Lock $QueueRoot $TaskId
        Write-Output $result.Message
        if (-not $result.Ok) { exit 3 }
    }
    'release' {
        $result = Exit-Lock $QueueRoot $TaskId
        Write-Output $result.Message
        if (-not $result.Ok) { exit 3 }
    }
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
    'paths' {
        Write-Output $QueueRoot
        Write-Output (Get-LockPath $QueueRoot)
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
