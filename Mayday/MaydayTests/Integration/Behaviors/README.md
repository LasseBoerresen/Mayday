# Mayday.Behaviors integration tests

## Overview

Tests of [Mayday.Behaviors](../../../Mayday/Behaviors/README.md) (namespace
`MaydayTests.Integration.Behaviors`): each controller's postures and tip
movements through a direct motion commander on an echo structure (a recording
stand-in for baby-legs' kicks), the sway and baby-legs graceful stops, the sway's goals through a real
`TrackingMaydayMotionPlanner` on an echo structure, and the sway on the real
robot, judged by the person watching.

## Interface

### `SwayBehaviorControllerTests`

Test subject: `SwayBehaviorController`. File: `SwayBehaviorControllerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenCancelledToken_WhenStart_ThenWakesUpOntoItsFootprintsAndSetsNoGoal` | On an echo structure with a token cancelled before `Start`, the wake-up still runs (3 s of sleeps) and leaves every tip on its footprint within 1.2 cm, and the planner has no goal. |
| `GivenCancelledToken_WhenStart_ThenStartsThePlannerBeforeWakingUp` | With a mocked planner and commander, `Start` starts the planner before the wake-up's first posture, so the leg regions are worked out while the robot wakes up. |
| `GivenStopBeforeStart_WhenStart_ThenWakesUpAndReturnsWithoutSettingAGoal` | After `StopAsync` before `Start`, `Start` still wakes up onto the footprints, then returns without setting a goal on a mocked planner. |
| `GivenSwaySettingGoals_WhenStopAsync_ThenClearsTheGoalCompletesOnceThePlannerIsIdleAndStartReturns` | With a real `TrackingMaydayMotionPlanner` on an echo structure, once sway has set a goal, `StopAsync` clears the goal at once and completes with the planner idle; `Start` returns within 10 s (the current 0.25 s renewal), no goal is set after the stop and the robot's token stays uncancelled. |
| `GivenSwayAfterWakeUp_WhenItSetsGoals_ThenRenewsThemWithinTheGoalTimeoutWithATwistAndWidthNearTheDefault` | In `WallClockCollection`, with the class, so no parallel test stalls it. On a mocked planner and commander and the real clock, after the 3 s wake-up, ten goals in a row: none is cleared, less than 0.4 s passes between two (the planner's goal timeout is 0.5 s), some carries a twist, every stance width is within 5% of the default even though the goal sway took over has 0.9 times the default, and some goal renews an earlier one's arrival time. |
| `GivenPlannerStillMovingItsFeet_WhenStopAsync_ThenCompletesOnlyOnceThePlannerIsIdle` | On a mocked planner that is not idle, `StopAsync` clears the goal and is still running after 200 ms; it completes once the status turns idle. |
| `GivenPlannerThatNeverTurnsIdle_WhenStopAsyncWithADeadline_ThenCompletesAtTheDeadlineWithoutFailing` | On a mocked planner that never turns idle, `StopAsync` with a 200 ms deadline completes successfully once the deadline passes. |

### `BabyLegsBehaviorControllerTests`

Test subject: `BabyLegsBehaviorController`. File:
`BabyLegsBehaviorControllerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenEchoStructure_WhenStartUntilTheFirstKick_ThenLegsAreNeutralAndEveryTipIsKickedAtMostTwoCentimetres` | On an echo structure, `Start` sets every leg `Neutral`, then kicks; a recording stand-in for `MoveTipPositions` cancels after the first kick, whose six tip offsets are each within ±0.02 m on every axis. |
| `GivenKickingBabyLegs_WhenStopAsync_ThenCompletesOnceStartHasReturnedWithoutCancellingTheRobot` | Once a counting stand-in for `MoveTipPositions` has seen a kick, `StopAsync` completes, `Start` has returned, no kick follows and the robot's token stays uncancelled. |
| `GivenStopBeforeStart_WhenStart_ThenSetsNeutralAndReturnsWithoutKicking` | `StopAsync` before `Start` completes at once; `Start` then sets every leg `Neutral` and returns without a kick. |
| `GivenTheNeutralPostureInProgress_WhenStopAsyncWithAPassedDeadline_ThenCompletesBeforeStartReturns` | With a mocked commander, once `Start` has set the neutral posture, `StopAsync` with an already cancelled deadline completes without failing while `Start` is still in its 1 s sleep; `Start` then returns without a kick. |

### `TerminalPostureBehaviorControllerTests`

Test subject: `TerminalPostureBehaviorController`. File:
`TerminalPostureBehaviorControllerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenTerminalWithStandWide_WhenStartUntilInputEnds_ThenWakesStandsWideThenSleepsSitting` | With a `TestTerminal` holding `StandWide`, `Start` sets the leg postures `Sitting`, `SittingTall`, `Sitting` (wake-up), `StandingWide`, then `Sitting` (sleep, as input ended), recorded by a commander that also sets them on the echo structure, and returns (about 5 s of sleeps) with every leg at `Sitting`. |

### `SwayBehaviorManualTests`

Test subject: `SwayBehaviorController`. File: `SwayBehaviorManualTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMeasuredBudget_WhenSettingTwoHundredSwayTargetsOnEcho_ThenEveryGoalIsKeptAndCovered` | The echo twin: 200 seeded (111) sway goals, `Motion.StandingStill` with its lean from `SwayStep.RandomTarget(random, ReachBudget.Measured)`, set on a `TrackingMaydayMotionPlanner` with `ReachBudget.Measured` over an echo structure with the default map, standing on its footprints. The planner keeps each goal unclamped (same instance), is ticked under a fake clock through each 2 s period, and every leg's tip target is covered by its map. |
| `GivenSittingRobot_WhenSwayingForAMinute_ThenBodyShiftsTiltsTurnsAndStepsAroundWhereItStarted` (`[ManualRobotFact]`) | Confirms Mayday is sitting with 30 cm of clear space, runs `SwayBehaviorController` (wake-up, then a new target every 5 s, renewed every 0.25 s) for 60 s, and asks whether the body kept moving, shifting up to about 3 cm and tilting and turning up to about 0.03 rev, in changing directions; whether each leg stepped about once every 5 s, never two neighbours at once, while the stance changed by about 1 cm; and whether it stayed where it stood up, its body never more than about 7 cm or 0.05 rev from where it started (the walked body pose plus the lean). |

## Invariants

- The echo twin calls the planner's `TickOnce` itself: the planner's
  periodic scheduler cannot be stepped under fake time. It uses `SwayStep`, not
  the controller, whose `Random` is unseeded. The sway with twist and width is
  driven the same way, through `SwayGoals`, in
  [WalkingPropertyTests](../Domain/MotionPlanning/README.md).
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
  `PeriodicScheduler`, and moves the robot for about 70 s. It writes each sway
  target to the console and shows its messages and questions in one PowerShell
  prompt window (`ConsoleWindowHumanPrompt`, Windows only, 10 minute timeout).

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Behaviors&Tier!=Manual"`
  for the echo twin alone. Without `&Tier!=Manual` it also runs the manual
  test, which moves the robot and needs a person at it: run it only after the
  operator confirms the robot, port and conditions.
