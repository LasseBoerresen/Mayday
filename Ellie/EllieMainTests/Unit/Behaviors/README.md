# Ellie behavior unit tests

## Overview

Unit tests of [EllieMain.Behaviors](../../../EllieMain/Behaviors/README.md)
(namespace `EllieMainTests.Unit.Behaviors`), with Moq standing in for the
motion planner. Hardware-free.

## Interface

### `TerminalMovementBehaviorControllerTests`

Test subject: `TerminalMovementBehaviorController`. File:
`TerminalMovementBehaviorControllerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenEmptyTerminal_WhenStartRunsToItsEnd_ThenSleepsWithoutThrowing` | With an empty `TestTerminal` and a `Mock<EllieMotionPlanner>`, `Start` wakes up, sleeps as input ends (`Brake`, then `StraightenUp`) and returns without throwing. It fails if `SleepBehavior` throws again. |

## Verification

- Run: `dotnet test Ellie\EllieMainTests\EllieMainTests.csproj --filter "FullyQualifiedName~Unit"`.
