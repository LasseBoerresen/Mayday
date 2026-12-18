# RobotDomain behavior unit tests

## Overview

Unit tests of `TerminalBehaviorController<TCommand>` in `RobotDomain.Behavior`
([production README](../../../RobotDomain/Behavior/README.md)): its command
loop, when it sleeps, and its graceful stop. They drive the abstract class
through a test subclass and test terminals, on thread-pool threads, with a
`FakeTimeProvider` for the stop deadline.

## Interface

### `TerminalBehaviorControllerTests`

Test subject: `TerminalBehaviorController<>`. File:
`TerminalBehaviorControllerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenInputThatEnds_WhenStart_ThenExecutesItAndSleepsOnce` | With one `Do` queued on a `TestTerminal`, `Start` executes it, sleeps once when input ends and returns. |
| `GivenCancelledToken_WhenStart_ThenReturnsWithoutSleeping` | With the token cancelled before `Start`, it executes nothing and does not sleep. |
| `GivenNoStart_WhenStopAsync_ThenCompletesAtOnce` | `StopAsync` before `Start` returns a completed task. |
| `GivenACommandInProgressAndAnotherQueued_WhenStopAsync_ThenTheLoopEndsAfterTheCurrentCommandAndSleeps` | While the first of two queued commands is held in progress, `StopAsync` does not complete; once the command finishes, the loop sleeps and ends without executing the second, and `StopAsync` completes. |
| `GivenAStopDuringABlockedRead_WhenTheReadReturnsInvalidInput_ThenTheLoopSleepsWithoutReadingAgain` | A stop requested while the read blocks is seen in the retry after invalid input: the queued valid command is never executed, the loop sleeps and `StopAsync` completes. |
| `GivenAStopDuringABlockedRead_WhenTheReadReturnsAValidCommand_ThenTheLoopSleepsWithoutExecutingIt` | A stop requested while the read blocks is seen when the read returns: the valid command it returns is not executed, the loop sleeps and `StopAsync` completes. |
| `GivenABlockedRead_WhenStopAsyncWithADeadline_ThenCompletesAtTheDeadline` | While the read blocks, `StopAsync` with a token from a `CancellationTokenSource` on a `FakeTimeProvider` completes, without failing, once the fake clock passes the 2 s deadline; `Start` is still running until the read is released. |

### `TestBehaviorController`

A concrete `TerminalBehaviorController<TestCommand>` that counts executed
commands (`ExecutedCommands`) and `SleepBehavior` calls (`Sleeps`). Each
command sets `CommandStarted`, then waits for `CommandMayFinish` (set at
first), so a test can hold a command in progress. `TestCommand` has one value,
`Do`. File: `TestBehaviorController.cs`.

### `BlockingTestTerminal`

A `Terminal` whose `ReadLine` blocks until a line is input (`InputLine`) or
input ends (`EndInput`, after which it returns `null` once the lines are read),
unlike `TestSupport.TestTerminal`, which returns `null` at once when empty. It
sets `Reading` on each read and discards output. File:
`BlockingTestTerminal.cs`.

## Invariants

- Every wait on another thread is bounded (10 s), so a broken controller fails
  the test instead of hanging the run.
- Each test that starts the loop on another thread awaits `Start` before it
  ends, releasing a blocked read first.

## Verification

- Run: `dotnet test RobotDomainTests\RobotDomainTests.csproj --filter "FullyQualifiedName~Unit.Behavior"`.
