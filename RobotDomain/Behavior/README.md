# Shared behavior contracts

## Responsibility

Model robot behavior that holds for any robot: deciding what the robot should do, starting it and stopping it gracefully. Today it holds a start and stop contract and a terminal-driven controller (see Known Issues).

## Interface

- **Contract:** `BehaviorController`, an interface (`BehaviorController.cs`):
  - `Unit Start()` starts the behavior; implementations may block until it ends.
  - `Task StopAsync(CancellationToken deadline)` asks the behavior to stop gracefully: to finish what it is doing and leave the robot holding still while the robot's planner and joint loops still run. The task completes when the behavior has stopped or when `deadline` is cancelled, whichever comes first, and never fails because of the deadline. Called before `Start()`, or before the behavior has started its loop, it may complete at once; the behavior then ends soon after it starts. In the style of .NET's `IHostedService.StopAsync`.
- **Terminal control:** `TerminalBehaviorController<TCommand>(Terminal terminal, CancellationToken cancelToken)`, an abstract `BehaviorController` where `TCommand : struct, Enum` (`TerminalBehaviorController.cs`).
  - `Start()`: blocking; wakes up, prints each command as `<number>: <name>`, then reads, parses and executes commands, calling `PrintUpdate()` after each, until cancelled, stopped or input ends. On a stop request or the end of input it calls `Sleep()`; on cancellation it does not. Returns `Unit.Default`.
  - `StopAsync(deadline)`: requests a stop, which the loop sees before it reads its next command, on each retry after invalid input and when a read returns, so a line read after the request is not executed. It completes when `Start()` has returned or at the deadline. A command in progress or a blocked `Terminal.ReadLine()` finishes first. Before `Start()`, completes at once.
  - Subclass hooks (protected abstract): `WakeUpBehavior()`, `SleepBehavior()`, `ExecuteCommand(TCommand)`, `PrintUpdate()`.
  - Protected helpers: `WakeUp()` and `Sleep()` print a line, then call their hook. `Start()` calls `WakeUp()` first and `Sleep()` when it ends on a stop request or the end of input; a subclass may also call either from a command.

## Key Concepts

- **Layers:** a behavior decides *what* the robot does; planners and drivers decide *how* (see the layers of ports in [Motion](../Motion/README.md)).
- **Commands:** a subclass's `TCommand` enum is its menu. Each value can be typed by name, in any case, or by its number.
- **Injected terminal:** all input and output goes through the `Terminal` passed in, so tests and other front ends can replace the console.

## Dependencies

Part of `RobotDomain`, using nothing else in it. Uses:
- `Generic` for `Terminal`;
- `LanguageExt` for `Unit`.

## Dependency Rules

Do not reference robot-specific behavior implementations here.

## Invariants

Preserve cancellation and start lifecycle when implementing controllers.

- **Graceful stop and cancellation:** `StopAsync` is the graceful stop: the behavior ends its own loop, then the caller cancels the token that drives the robot's loops. `Start()` checks `cancelToken` only between commands, and a stop request before each read; the blocking `Terminal.ReadLine()` and `ExecuteCommand` observe neither.
- **Sleep:** `SleepBehavior()` runs, on the loop's thread, exactly when the loop ends on a stop request or the end of input.
- **Input:** `ReadLine()` returning `null` (end of input) ends the loop. Input is parsed with `Enum.TryParse<TCommand>(…, ignoreCase: true)`. Invalid input prints `Invalid command: '…'` and prompts again.
- **Errors:** exceptions from the hooks propagate out of `Start()`; no hook is called after cancellation or a failure. `StopAsync` still completes.

## Known Issues

- `TerminalBehaviorController` is a console menu, user interface rather than a domain concept: [MAY-109: Need: Terminal user interface lives outside RobotDomain](https://linear.app/mayday-robot/issue/MAY-109).
- Invalid input is retried by recursion, so a long run of it overflows the stack, and cancellation (but not a stop request) is not checked while retrying: [MAY-108: Need: TerminalBehaviorController keeps prompting after any number of invalid commands](https://linear.app/mayday-robot/issue/MAY-108).
- `HighLevelWalking.puml` describes one robot's gamepad walking, with types that no longer exist: [MAY-99: Need: RobotDomain code names no specific robot](https://linear.app/mayday-robot/issue/MAY-99).

## Side Effects

- Terminal I/O through the injected `Generic.Terminals.Terminal` only (prompt, command list, wake-up/sleep and invalid-command lines); no direct `Console` access.
- `Start()` blocks the calling thread; this namespace starts no threads. `StopAsync` returns a task that completes on the thread that ends `Start()`, or on the deadline's.

## Verification

[RobotDomainTests/Unit/Behavior](../../RobotDomainTests/Unit/Behavior/README.md) tests `TerminalBehaviorController`'s loop, sleep and `StopAsync` through a test subclass: `dotnet test RobotDomainTests\RobotDomainTests.csproj --filter "FullyQualifiedName~Unit.Behavior"`.

## Architectural Constraints

Concrete terminal/hardware creation belongs at composition roots.

## Common Pitfalls

Do not reach devices or the console directly from a behavior; take them through the constructor.

## Related ADRs

[Stable abstractions](../../docs/adr/0001-stable-robot-abstractions.md), [behaviors stop gracefully](../../docs/adr/0019-behaviors-stop-gracefully.md).

## Related Findings

None recorded.

## Related Root Causes

None recorded.

## Related Lessons Learned

None recorded.

## Related Failed Attempts

None recorded.
