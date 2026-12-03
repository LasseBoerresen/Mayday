# Mayday.Behaviors integration tests

## Overview

Tests of [Mayday.Behaviors](../../../Mayday/Behaviors/README.md) with a real
motion planner (namespace `MaydayTests.Integration.Behaviors`): the sway's
goals through `TrackingMaydayMotionPlanner` on an echo structure, and the sway
on the real robot, judged by the person watching.

## Interface

### `SwayBehaviorManualTests`

Test subject: `SwayBehaviorController`. File: `SwayBehaviorManualTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMeasuredBudget_WhenSettingTwoHundredSwayTargetsOnEcho_ThenEveryGoalIsKeptAndCovered` | The echo twin: 200 seeded (111) sway goals, `Motion.StandingStill` with its lean from `SwayStep.RandomTarget(random, ReachBudget.Measured)`, set on a `TrackingMaydayMotionPlanner` with `ReachBudget.Measured` over an echo structure with the default map. The planner keeps each goal unclamped (same instance), `SetStance` applies it, and every leg's tip target is covered by its map. |
| `GivenSittingRobot_WhenSwayingForAMinute_ThenBodyShiftsTiltsAndTurnsAroundTheCentre` (`[ManualRobotFact]`) | Confirms Mayday is sitting with 30 cm of clear space, runs `SwayBehaviorController` (wake-up, then a goal every 2 s) for 60 s, and asks whether the body kept moving, shifting up to about 1.5 cm and tilting and turning up to about 0.04 rev, in changing directions, and stayed around the centre. |

## Invariants

- The echo twin applies each goal with `SetStance` directly: the planner's
  periodic scheduler cannot be stepped under fake time. It uses `SwayStep`, not
  the controller, whose `Random` is unseeded.
- The manual test skips unless both `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` and
  `MAYDAY_HUMAN_IS_PRESENT` are `True`; it is not `[PhysicalRobotFact]`, so the
  pre-push gate never runs it.
- In a `finally`, even after a failed assertion or a missing answer, the manual
  test cancels the sway's token (which also stops the planner's tracking),
  waits up to 5 s for `Start()` to return, waits 1 s more, sets `Sitting` and
  cancels the joints' token; `using` disposes the `DynamixelJointFactory`.

## Side Effects

- The echo twin reads `DefaultLegPostureByPositionMap.json`.
- The manual test opens the FTDI adapter and serial port, initializes all 18
  joints, starts the joint loop, the planner's tracking loop and the sway's
  `PeriodicScheduler`, and moves the robot for about 70 s. It writes each goal
  lean to the console and shows its messages and questions in one PowerShell
  prompt window (`ConsoleWindowHumanPrompt`, Windows only, 10 minute timeout).

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Behaviors&Tier!=Manual"`
  for the echo twin alone. Without `&Tier!=Manual` it also runs the manual
  test, which moves the robot and needs a person at it: run it only after the
  operator confirms the robot, port and conditions.
