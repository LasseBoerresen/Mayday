# Unit tests of MaydayRobot

## Overview

Tests `MaydayRobot` of the [Robots](../../../../../Mayday/Mayday/Robots/README.md)
namespace (`Mayday.Robots.Base`; test namespace `MaydayTests.Unit.Robots.Base`)
with a mocked `BehaviorController` (Moq): how it stops. Hardware-free.

## Interface

### `MaydayRobotTests`

Test subject: `MaydayRobot`. File: `MaydayRobotTests.cs`.

| Test | What it checks |
|---|---|
| `GivenRobot_WhenStopNow_ThenCancelsItsLoopsAtOnceWithoutAskingTheBehavior` | `StopNow` cancels the robot's token source and never calls the behavior's `StopAsync`. |
| `GivenBehaviorThatOutlastsTheDeadline_WhenStopAsync_ThenCancelsItsLoopsOnlyAfterTheDeadline` | With a behavior whose `StopAsync` completes only when its deadline token is cancelled, `StopAsync(50 ms)` asks the behavior first, while the robot's token is still uncancelled, and cancels it after the deadline. |

The echo test of the sway robot's stop is in
[Integration](../../../Integration/README.md) (`MaydayRobotTests`).

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Robots.Base"`.
