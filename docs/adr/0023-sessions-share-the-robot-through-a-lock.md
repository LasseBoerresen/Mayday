# Sessions share the robot through a lock

## Status

Accepted. Amends [ADR 0011](0011-pre-push-gate-drives-the-robot.md): the pre-push gate holds the robot lock while it drives the robot.

## Context

Several Claude Code sessions work on orthogonal problems at once, each in its own worktree, and every code push runs the physical gate on the one robot ([ADR 0011](0011-pre-push-gate-drives-the-robot.md)). Only one process can open the robot's FTDI serial adapter. A second push while one gate drives the robot fails at the connected check (`port ... does not open`) or in its physical tests with device errors, and the owner saw sessions spend time and tokens finding out why they could not connect. Nothing told the owner whether the robot was under test ([MAY-168](https://linear.app/mayday-robot/issue/MAY-168)).

The gate holds the robot only for part of its run. Gate results from December 2026 (`gate-results` of eight worktrees): the physical runs took 65 to 75 s together, the connected check under a second, while the whole gate took 4 to 5 minutes before coverage, most of it the build and the hardware-free `MaydayTests` run (170 s).

## Decision

- One lock per repository, shared by every worktree: the file `robot.lock` in the git common directory. Holding the lock is holding that file open for writing; `scripts/robot-lock.ps1` (`Enter-RobotLock`, `Exit-RobotLock`, `Invoke-WithRobotLock`, `Get-RobotLockStatus`) takes and releases it. The holder writes its purpose, branch, worktree, process id and start time into the file, and its release time when it lets go.
- `gate.ps1 -Physical` holds the lock around the connected check and around the physical test runs, each time released right after. The build and the hardware-free runs hold nothing.
- A gate that finds the lock held waits, printing the holder once per holder, and fails after `-RobotLockTimeout` (15 minutes by default) naming the holder.
- `scripts/robot-status.ps1` prints whether the robot is busy and who holds it, or who held it last and until when; `-Short` prints one line for a status line or prompt. While a session in a console holds the lock, that console's window title says the robot is in use.
- A physical run by hand holds the lock too, through `Invoke-WithRobotLock`. The tests themselves take no lock.

## Alternatives Considered

- A named OS mutex: released when its owner dies too, but owned by a thread, so a waiting runspace in the same process re-enters it instead of waiting, and it carries no record of the holder; a status file would be needed beside it.
- A lock file that records a process id and is taken over when that process is gone: needs liveness checks and has a race between two takers; an open file handle gives both for free.
- Hold the lock for the whole physical gate: simpler, but the robot would sit idle and locked for minutes of build and hardware-free tests, keeping the bottleneck.
- Take the lock in the C# physical test attributes: covers hand runs that forget the wrapper, but a test process started by the gate would wait on its own parent, and it puts a cross-session concern into `TestSupport`.
- A machine-wide lock under `%LOCALAPPDATA%`: would also cover a second clone, but the gate's script tests would then contend for the real lock; per-repository keeps every scratch repository apart.
- A desktop notification or tray icon for the owner: visible without asking, but more machinery than a status line can show.

## Why

The lock removes the confusing failure at its cause: a session meets a clear wait with the holder's name instead of a port error. An open file handle is the smallest mechanism that is released by the operating system on any exit, so a crashed gate never leaves the robot locked, and the same file carries the holder record the owner and other sessions read. Locking only the moments the robot is used keeps it available for most of each gate.

## Consequences

- Benefits: pushes from different sessions queue for the robot instead of failing; the wait names the holder; anyone can ask `robot-status.ps1`; the robot is locked about 70 s per push instead of the whole gate.
- Costs: a push may wait up to 15 minutes for another; a hand run must remember to use `Invoke-WithRobotLock`.
- Limitations: Windows only (file sharing modes). A push runs its own branch's gate, so a branch cut before this change neither waits for the lock nor takes it until it is rebased. A second clone of the repository has its own lock. A process that opens the port without the lock, such as `Mayday/Mayday` or a hand `dotnet test`, is not excluded. Between the connected check and the physical runs another session may take the robot; the gate then waits again. The window title shows only in a visible console; sessions whose shells are hidden show nothing until asked.

## Related Components

[scripts](../../scripts/README.md)

## Related ADRs

[0011](0011-pre-push-gate-drives-the-robot.md), [0006](0006-run-quality-gates-locally.md)

## Related Root Causes

[Physical tests leak the robot's serial adapter](../../knowledge/root-causes/physical-tests-leak-the-serial-adapter.md)
