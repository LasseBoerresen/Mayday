# EllieMainTests

## Overview

The xUnit project (`EllieMainTests.csproj`, AwesomeAssertions, Moq) for Ellie.
Its end-to-end tests start a whole Ellie from
[EllieMain](../EllieMain/README.md) with a mocked `ActuatorDriver`, so they
touch no hardware. The gate (`scripts\gate.ps1`) runs them, except the
quarantined ones.

## Responsibility

Ellie end-to-end tests in `EndToEnd`, and unit tests in `Unit`.

## Public APIs

`EllieTests` and test extensions; not a production API.

## Interface

- [EndToEnd](./EndToEnd/README.md): `EllieTests` (creating Ellie, wheel
  initialization on start, forward acceleration reaching the wheels) and
  `EllieTestExtensions.StartWaitActWaitStopWait`.
- [Unit/Behaviors](./Unit/Behaviors/README.md):
  `TerminalMovementBehaviorControllerTests` (the controller's loop ends in a
  sleep that does not throw).

No source files at the project root.

## Key Concepts

Exercises Ellie composition and motion behavior: the real
`TerminalMovementBehaviorController`, `ArticulatedSteeringEllieMotionPlanner`,
`DefaultEllieStructure` and `PeriodicallyBatchedWheelDriver`, driven through a
`TestTerminal`, with Moq standing in for the `ActuatorDriver`.

## Dependencies

`EllieMain`, `Dynamixel`, and the shared [TestSupport](../../TestSupport/README.md)
project, which references no Mayday project and which every test project shares. The tests use `TestSupport`
(`TestTerminal`, `RecordingFatalErrorHandler`) from it; no test uses
`Dynamixel` directly.

## Dependency Rules

Keep tests outside Ellie production code; inspect hardware usage before running.

## Invariants

Unimplemented Ellie structure/planning methods remain unimplemented; tests must
not imply otherwise. Two tests do: they expect `ActuatorDriver.Initialize` and
`RotateAt` calls that the current code never makes, and fail. They are
quarantined (`[Quarantine]`) with
[MAY-120](https://linear.app/mayday-robot/issue/MAY-120) as the reason. Details in
[EndToEnd](./EndToEnd/README.md#invariants).

No test here uses `PhysicalRobotFact`, `PhysicalRobotTheory` or
`ManualRobotFact`, and none constructs a serial bus, `Driver` or
`DynamixelJointFactory`: the current tests initialize no physical device.
The Stop hook's gate runs every test here that has no `Tier` trait, so a test
that initializes a device must carry one of those attributes (`Tier=Physical`
or `Tier=Manual`).

## Architectural Constraints

Avoid running tests that initialize physical devices without explicit confirmation.

## Side Effects

- Starting Ellie creates a `PeriodicScheduler`, which raises the test process
  to `ProcessPriorityClass.High`, requests a 1 ms Windows timer resolution and
  busy-waits on a thread-pool thread until `Stop`.
- Console output from `TestTerminal` and the behavior controller.

## Verification

- Run: `dotnet test Ellie\EllieMainTests\EllieMainTests.csproj`. All tests
  are hardware-free; the two quarantined ones fail (above). Add
  `--filter "Quarantine!=true"` to run only the others.

## Common Pitfalls

[Physical runs](../../knowledge/pitfalls/physical-runs.md).

## Related ADRs

[Hardware boundary](../../docs/adr/0002-hardware-adapter-boundary.md),
[quarantine](../../docs/adr/0004-quarantine-failing-tests-with-a-trait.md).

## Related Findings

[Scheduler constructed inside domain classes](../../knowledge/findings/scheduler-constructed-inside-domain-classes.md)
(why tests pass a recording fatal-error handler).

## Related Root Causes

None recorded.

## Related Lessons Learned

None recorded.

## Related Failed Attempts

None recorded.
