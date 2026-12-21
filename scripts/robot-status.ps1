<#
.SYNOPSIS
    Says whether the robot is busy and who holds it, or who held it last.

.DESCRIPTION
    Reads the robot lock (scripts/robot-lock.ps1) that the pre-push gate holds while it drives the robot, shared by
    every worktree of the repository. Prints one line and changes nothing. Exits 0 either way.

.PARAMETER RepoRoot
    A working tree of the repository. Defaults to the repository this script lives in.

.PARAMETER Short
    Prints a short line for a status line or prompt: "robot: free" or "robot: busy, <purpose> on <branch> (<n> min)".
#>
[CmdletBinding()]
param(
    [string] $RepoRoot,
    [switch] $Short
)

. (Join-Path $PSScriptRoot 'robot-lock.ps1')
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $PSScriptRoot }

$status = Get-RobotLockStatus (Get-RobotLockPath $RepoRoot)
$record = $status.Record
if ($Short) {
    if (-not $status.Busy) { return 'robot: free' }
    $minutes = if ($record) { [math]::Floor(((Get-Date) - [datetime] $record.Since).TotalMinutes) } else { '?' }
    return "robot: busy, $(if ($record) { "$($record.Purpose) on $($record.Branch)" } else { 'unknown holder' }) ($minutes min)"
}
if ($status.Busy) { return "Robot busy: held by $(Format-RobotLockHolder $record)." }
if (-not $record) { return 'Robot free. No holder recorded yet.' }
# No release time: the holder's process ended without releasing, which frees the lock all the same.
$until = if ($record.Released) { Format-RobotLockTime $record.Released } else { 'its process ended' }
"Robot free. Last held by $(Format-RobotLockHolder $record) until $until."
