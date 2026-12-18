# Mayday.Behaviors integration tests

## Overview

Tests of [Mayday.Behaviors](../../../Mayday/Behaviors/README.md) (namespace
`MaydayTests.Integration.Behaviors`): each controller's postures and tip
movements through a direct motion commander on an echo structure (a recording
stand-in for baby-legs' kicks), the sway's goals through a real
`TrackingMaydayMotionPlanner` on an echo structure, and the sway on the real
robot, judged by the person watching.

## Interface

### `SwayBehaviorControllerTests`

Test subject: `SwayBehaviorController`. File: `SwayBehaviorControllerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenCancelledToken_WhenStart_ThenWakesUpIntoStandingWideAndSetsNoGoal` | On an echo structure with a token cancelled before `Start`, the wake-up still runs (2 s of sleeps) and leaves every leg at `StandingWide`, and the planner has no goal. |

### `BabyLegsBehaviorControllerTests`

Test subject: `BabyLegsBehaviorController`. File:
`BabyLegsBehaviorControllerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenEchoStructure_WhenStartUntilTheFirstKick_ThenLegsAreNeutralAndEveryTipIsKickedAtMostTwoCentimetres` | On an echo structure, `Start` sets every leg `Neutral`, then kicks; a recording stand-in for `MoveTipPositions` cancels after the first kick, whose six tip offsets are each within ±0.02 m on every axis. |

### `TerminalPostureBehaviorControllerTests`

Test subject: `TerminalPostureBehaviorController`. File:
`TerminalPostureBehaviorControllerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenTerminalWithStandWide_WhenStart_ThenEveryLegEndsStandingWide` | With a `TestTerminal` holding `StandWide`, `Start` wakes up, executes the command, prints the tip positions and returns when the input ends (about 4 s of sleeps), with every leg of the echo structure at `StandingWide`. |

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
