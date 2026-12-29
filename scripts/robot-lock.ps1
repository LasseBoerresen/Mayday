# The robot lock: one holder at a time drives the robot, and anyone can see who (MAY-168, ADR 0023).
#
# Dot-sourced, not run. The lock is the file robot.lock in the git common directory, so every worktree of the
# repository shares it. Holding the lock is holding that file open for writing; the holder writes who it is into it.
# Windows closes the file when the holder's process ends, however it ends, so a crashed holder never leaves the robot
# locked. The file's content outlives the hold: after a release it names the last holder and when it let go.

# The lock file of the repository $RepoRoot belongs to, shared by all its worktrees.
function Get-RobotLockPath([string] $RepoRoot = (Get-Location).Path) {
    $commonDir = git -C $RepoRoot rev-parse --path-format=absolute --git-common-dir
    if ($LASTEXITCODE -ne 0 -or -not $commonDir) { throw "Not a git repository: $RepoRoot" }
    [IO.Path]::GetFullPath((Join-Path $commonDir 'robot.lock'))
}

# Opens the lock file for writing, others reading only. $null when another handle has it open for writing.
function Open-RobotLockFile([string] $Path) {
    try { return [IO.FileStream]::new($Path, 'OpenOrCreate', 'ReadWrite', 'Read') }
    catch {
        # 32 and 33: the sharing and lock violations Windows reports while another handle holds the file.
        $hResult = $_.Exception.GetBaseException().HResult -band 0xFFFF
        if ($hResult -eq 32 -or $hResult -eq 33) { return $null }
        throw
    }
}

function Write-RobotLockRecord([IO.FileStream] $Stream, $Record) {
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($Record | ConvertTo-Json -Compress))
    $Stream.SetLength(0)
    $Stream.Write($bytes, 0, $bytes.Length)
    $Stream.Flush($true)
}

# The record in the lock file: Pid, Branch, Worktree, Purpose, Since and, once released, Released. $null when empty.
function Read-RobotLockRecord([string] $Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    # Shares writing, so it reads while the holder has the file open.
    $stream = [IO.FileStream]::new($Path, 'Open', 'Read', 'ReadWrite')
    try { $text = [IO.StreamReader]::new($stream).ReadToEnd() } finally { $stream.Dispose() }
    if (-not $text.Trim()) { return $null }
    try { $text | ConvertFrom-Json } catch { $null }
}

function Format-RobotLockTimeout([TimeSpan] $Timeout) {
    if ($Timeout.TotalMinutes -ge 1) { "$([math]::Round($Timeout.TotalMinutes, 1)) min" } else { "$([math]::Round($Timeout.TotalSeconds, 1)) s" }
}

function Format-RobotLockTime($Value) { if ($Value) { ([datetime] $Value).ToString('HH:mm:ss') } else { '?' } }

# A holder as one line: what it runs, its branch, worktree and process, and since when.
function Format-RobotLockHolder($Record) {
    if (-not $Record) { return 'an unknown holder' }
    "$($Record.Purpose) on $($Record.Branch) in $($Record.Worktree) (pid $($Record.Pid), since $(Format-RobotLockTime $Record.Since))"
}

<#
.SYNOPSIS
    Whether the robot is busy, and who holds it or held it last.
.OUTPUTS
    Busy, and Record: the holder when busy, the last holder (with Released) when free, $null when never held.
#>
function Get-RobotLockStatus([string] $Path = (Get-RobotLockPath)) {
    if (-not (Test-Path -LiteralPath $Path)) { return [pscustomobject]@{ Busy = $false; Record = $null } }
    $record = Read-RobotLockRecord $Path
    # A release is recorded last, so the lock is free. Not probed: that opens the file for writing for a moment, which a
    # gate taking the lock just then would see as a holder.
    if ($record -and $record.Released) { return [pscustomobject]@{ Busy = $false; Record = $record } }
    $probe = Open-RobotLockFile $Path
    if ($probe) { $probe.Dispose() }
    [pscustomobject]@{ Busy = -not $probe; Record = $record }
}

<#
.SYNOPSIS
    Takes the robot lock, waiting while another holder has it.
.DESCRIPTION
    Returns the held lock for Exit-RobotLock. While the lock is busy it prints who holds it, once per holder, and
    polls. Throws, naming the holder, when the lock is still busy after -Timeout. A holder whose process has ended no
    longer holds the lock. Sets the console window title to say the robot is in use until Exit-RobotLock.
#>
function Enter-RobotLock {
    param(
        [Parameter(Mandatory)] [string] $Purpose,
        [string] $RepoRoot = (Get-Location).Path,
        [string] $Path = (Get-RobotLockPath $RepoRoot),
        [TimeSpan] $Timeout = [TimeSpan]::FromMinutes(15),
        [TimeSpan] $PollInterval = [TimeSpan]::FromSeconds(1)
    )
    # Asked before the lock is taken: until the record is written, the file still names the previous holder.
    # Continue: under a caller's Stop preference Windows PowerShell would turn git's stderr into a terminating error.
    $branch = & { $ErrorActionPreference = 'Continue'; git -C $RepoRoot branch --show-current 2>$null }
    $worktree = & { $ErrorActionPreference = 'Continue'; git -C $RepoRoot rev-parse --show-toplevel 2>$null }
    $deadline = [DateTime]::UtcNow + $Timeout
    $announced = $null
    while (-not ($stream = Open-RobotLockFile $Path)) {
        $holder = Format-RobotLockHolder (Read-RobotLockRecord $Path)
        if ([DateTime]::UtcNow -ge $deadline) {
            throw "Robot still busy after $(Format-RobotLockTimeout $Timeout): held by $holder. " +
                'Run scripts/robot-status.ps1 to see when it is free, then try again.'
        }
        if ($holder -ne $announced) {
            Write-Host "Robot busy: held by $holder. Waiting up to $(Format-RobotLockTimeout $Timeout)..."
            $announced = $holder
        }
        Start-Sleep -Milliseconds ([math]::Max(1, $PollInterval.TotalMilliseconds))
    }
    $record = [ordered]@{
        Pid = $PID; Branch = $(if ($branch) { "$branch" } else { '(detached)' }); Worktree = "$worktree"
        Purpose = $Purpose; Since = (Get-Date).ToString('o')
    }
    Write-RobotLockRecord $stream $record
    $previousTitle = $null
    try {
        $previousTitle = $Host.UI.RawUI.WindowTitle
        $Host.UI.RawUI.WindowTitle = "Mayday robot in use: $Purpose ($($record.Branch))"
    }
    catch { $previousTitle = $null }
    [pscustomobject]@{ Stream = $stream; Record = $record; PreviousTitle = $previousTitle }
}

<#
.SYNOPSIS
    Releases a lock from Enter-RobotLock, recording when, and restores the console window title.
#>
function Exit-RobotLock($Lock) {
    if (-not $Lock -or -not $Lock.Stream) { return }
    try {
        $Lock.Record['Released'] = (Get-Date).ToString('o')
        Write-RobotLockRecord $Lock.Stream $Lock.Record
    }
    finally {
        $Lock.Stream.Dispose()
        if ($null -ne $Lock.PreviousTitle) { try { $Host.UI.RawUI.WindowTitle = $Lock.PreviousTitle } catch { } }
    }
}

<#
.SYNOPSIS
    Runs -ScriptBlock while holding the robot lock, waiting for it as Enter-RobotLock does, and releases it after.
.EXAMPLE
    . scripts/robot-lock.ps1
    Invoke-WithRobotLock -Purpose 'hand run of MaydayRobotTests' -ScriptBlock { dotnet test ... }
#>
function Invoke-WithRobotLock {
    param(
        [Parameter(Mandatory)] [string] $Purpose,
        [Parameter(Mandatory)] [scriptblock] $ScriptBlock,
        [string] $RepoRoot = (Get-Location).Path,
        [string] $Path = (Get-RobotLockPath $RepoRoot),
        [TimeSpan] $Timeout = [TimeSpan]::FromMinutes(15)
    )
    $lock = Enter-RobotLock -Purpose $Purpose -RepoRoot $RepoRoot -Path $Path -Timeout $Timeout
    try { & $ScriptBlock } finally { Exit-RobotLock $lock }
}
