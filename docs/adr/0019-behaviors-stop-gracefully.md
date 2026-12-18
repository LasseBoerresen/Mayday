# Behaviors stop gracefully before the robot's loops are cancelled

## Status

Accepted

## Context

Until now a Mayday robot had one way to stop: `MaydayRobot.Stop()` cancelled the `CancellationTokenSource` shared by the behavior, the motion planner and the joint loop. The joint loop then ended within one 20 ms period, so the robot froze in whatever pose it was passing through, and postures the behavior still set never reached the servos.

That is acceptable while Mayday only sways or holds postures. It is not once it walks ([MAY-121](https://linear.app/mayday-robot/issue/MAY-121), [design](../designs/may-121-reactive-stepping.md#graceful-stop)): a leg in the air must finish its swing and land before the planner and joint loops end, and those loops must keep running while it does. A cancelled .NET token means "stop now"; it cannot say "you have until the deadline", and Ctrl+C did not stop the program gracefully at all.

## Decision

- **The contract.** `RobotDomain.Behavior.BehaviorController` gains `Task StopAsync(CancellationToken deadline)`, in the style of .NET's `IHostedService.StopAsync`. It asks the behavior to finish what it is doing and leave the robot holding still, while the robot's loops still run. It completes when the behavior has stopped or when `deadline` is cancelled, whichever comes first, and never fails because of the deadline. Called before `Start()`, or before the behavior has started its loop, it may complete at once.
- **The behavior owns stopping its planner.** Each behavior ends its own loop with a token of its own, linked to the robot's, and leaves the robot's token alone. A behavior that sets planner goals clears them under the lock its loop takes to set one: sway sets `Goal` to `None` (from MAY-121 Step 5c, it also waits until the planner is idle).
- **The robot owns the order.** `MaydayRobot.StopAsync(TimeSpan deadline)` replaces `Stop()`: it awaits the behavior's `StopAsync` with a token cancelled after the deadline, writes a warning to the console if the deadline passed first, then cancels the shared token, which ends the planner and joint loops. `MaydayRobot.StopNow()` cancels the shared token at once.
- **Ctrl+C.** `Program.cs` runs `Start()` on a thread-pool task. The first Ctrl+C is cancelled as a signal and starts `StopAsync(2 s)`, after which the process exits with code 0; a second Ctrl+C during that wait calls `StopNow()`. If `Start()` ends by itself, its exception, if any, fails the process. The 2 s deadline lets baby-legs finish its 1 s step; sway's walking stop is designed to take at most 0.85 s. Neither press is an emergency stop.
- **The terminal behavior sleeps on a graceful stop.** `TerminalBehaviorController` checks a stop request before each read, and calls `Sleep()` when its loop ends on a stop request or the end of input, but not on cancellation or an exception. Ellie's `SleepBehavior`, which threw, now runs its `Brake` and `StraightenUp` commands (owner, 2026-12-17); `Ellie.Stop()` still only cancels its token.

## Alternatives Considered

- **The planner lands when the shared token is cancelled** (design Alternative N). No change to `BehaviorController`. Rejected: it gives a cancelled token the meaning "finish first", against .NET's convention, and the joint loop on the same token would end before the landing.
- **A second "stop" token per loop.** Also no new method. Rejected: the stop order spreads over every component that holds a token, and a token still cannot carry a deadline.
- **The robot clears the planner's goal itself.** Rejected by the owner: the behavior sets the goals, so it is the one that knows how to stop setting them; the robot only orders graceful before hard.

## Why

A deadline token is the established .NET shape for "stop, and here is how long I will wait", and keeping the order in `MaydayRobot` puts graceful-then-hard in one place instead of in every loop. The cost is that every behavior implements `StopAsync`, and a graceful stop delays the hard cancel by up to the deadline; the second Ctrl+C covers an operator who does not want to wait.

## Consequences

- Benefits: a walking planner can land its legs before the loops end; Ctrl+C stops Mayday cleanly and exits with code 0; behaviors can be stopped and tested without cancelling the robot.
- Costs: every `BehaviorController` implements `StopAsync`; the terminal behavior and Ellie now sleep when their input ends.
- Limitations: only behaviors stop gracefully. The planner, the joint loop and `PeriodicScheduler` still stop on the shared token, and `PeriodicScheduler` notices it only at the end of its period ([finding](../../knowledge/findings/periodic-scheduler-wait-ignores-cancellation.md)), so sway's `Start()` returns up to 2 s after its stop. Moving the rest of the robot off cancellation tokens for graceful stops is later work. Ellie has no graceful robot stop yet.

## Related Components

[RobotDomain/Behavior](../../RobotDomain/Behavior/README.md), [Mayday/Behaviors](../../Mayday/Mayday/Behaviors/README.md), [Mayday/Robots](../../Mayday/Mayday/Robots/README.md), [Mayday](../../Mayday/Mayday/README.md), [Ellie/Behaviors](../../Ellie/EllieMain/Behaviors/README.md).

## Related ADRs

[ADR 0001: Stable robot abstractions](0001-stable-robot-abstractions.md) (the contract lives in `RobotDomain`).

## Related Findings

[PeriodicScheduler.Wait ignores cancellation](../../knowledge/findings/periodic-scheduler-wait-ignores-cancellation.md).

## Related Root Causes

None recorded.
