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
The tests that stand up run on a
[`SimulatedClock`](../Domain/MotionPlanning/Base/README.md) that ticks the
planner; the goal renewal test runs the sway's own `PeriodicScheduler` on it,
one renewal at a time.

| Test | What it checks |
|---|---|
| `GivenCancelledToken_WhenStart_ThenStartsThePlannerAndReturnsWithoutSettingAGoal` | With a mocked planner and a token cancelled before `Start`, the planner is started, and no goal is set. |
| `GivenStopBeforeStart_WhenStart_ThenReturnsWithoutSettingAGoal` | After `StopAsync` before `Start`, `Start` returns without setting a goal on a mocked planner. |
| `GivenSwaySettingGoalsAfterStandingUp_WhenStopAsync_ThenClearsTheGoalCompletesOnceThePlannerIsIdleAndStartReturns` | With a real `TrackingMaydayMotionPlanner` on an echo structure at `Sitting`, sway sets its first goal other than `Motion.StandingStill` once the body is within 0.003 m of the standing height; `StopAsync` then clears the goal at once and completes with the planner idle; `Start` returns once the current 0.25 s renewal has passed, no goal is set after the stop and the robot's token stays uncancelled. |
| `GivenSwayStandingUp_WhenStopAsync_ThenTheStandUpEndsWithoutAGoalAndStartReturns` | With a real `TrackingMaydayMotionPlanner` on an echo structure at `Sitting`, a `StopAsync` 1 s into the stand-up, well below the standing height, completes and `Start` returns, leaving the planner without a goal and idle. |
| `GivenSwayAfterWakeUp_WhenItSetsGoals_ThenRenewsThemWithinTheGoalTimeoutWithATwistAndWidthNearTheDefault` | On a mocked planner already at the standing lean, on a `SimulatedClock`, sway starts at once; then the clock runs 0.25 s ten times, each time until sway has set a new goal: none is cleared, less than 0.4 s passes between two (the planner's goal timeout is 0.5 s), some carries a twist, none is the standing goal, every stance width is within 5% of the default even though the planner's goal has 0.9 times the default, and some goal renews an earlier one's arrival time. |
| `GivenPlannerStillMovingItsFeet_WhenStopAsync_ThenCompletesOnlyOnceThePlannerIsIdle` | On a mocked planner that is not idle, `StopAsync` clears the goal and is still running after 200 ms; it completes once the status turns idle. |
| `GivenPlannerThatNeverTurnsIdle_WhenStopAsyncWithADeadline_ThenCompletesAtTheDeadlineWithoutFailing` | On a mocked planner that never turns idle, `StopAsync` with a 200 ms deadline completes successfully once the deadline passes. |

### `KeyboardBehaviorControllerTests`

Test subject: `KeyboardBehaviorController`. File:
`KeyboardBehaviorControllerTests.cs`. Each test drives an echo structure at
`Sitting` through a real `TrackingMaydayMotionPlanner` on a `SimulatedClock`,
one 0.1 s renewal at a time, waiting each time until the behavior has read the
keys. The keys come from a `TestKeyboard` (`Base/TestKeyboard.cs`), a `Keyboard`
whose keys the test presses; it also counts the reads that found none. What is
shown goes to a `TestScreen` (`Base/TestScreen.cs`), which keeps the latest lines,
and all lines and highlights shown before them.

| Test | What it checks |
|---|---|
| `GivenSitting_WhenStartedAndWalkForwardPressedTwice_ThenStandsUpWalksForwardUntilSpaceIsPressed` | It stands up by itself; `W` twice then walks at 0.02 m/s past 0.05 m without a timeout, with 0.02 m/s shown as asked for and the slower speed Mayday walks at beside it; `Space` stops the body, still standing, and both speeds shown fall to 0. |
| `GivenWalkingForward_WhenTimePasses_ThenTheForwardArrowBlinksOnceASecond` | While walking, the forward arrow is shown for five renewals and left out for five, over and over. |
| `GivenStanding_WhenAKeyIsPressed_ThenItsNameBlinksTwiceOrForAsLongAsItIsHeld` (theory) | The key's name is filled for 0.2 s, plain for 0.2 s and filled again; repeated presses keep it going. |
| `GivenStanding_WhenQuitIsPressedThenOtherKeys_ThenIgnoresThemSitsDownAndReturnsWithThePlannerIdle` | After `Escape`, `G` and `W` do nothing; the body sits, `Start` returns, the planner has no goal and is idle, and the robot's token stays uncancelled. |
| `GivenWalking_WhenStopAsync_ThenStopsWithoutSittingAndSetsNoGoalAfter` | Stopped while walking, the planner turns idle without a goal or sitting, and a key pressed later sets none. |

### `BabyLegsBehaviorControllerTests`

Test subject: `BabyLegsBehaviorController`. File:
`BabyLegsBehaviorControllerTests.cs`. The neutral posture's 1 s wait runs on a
[`SimulatedClock`](../Domain/MotionPlanning/Base/README.md), except in the last
test.

| Test | What it checks |
|---|---|
| `GivenEchoStructure_WhenStartUntilTheFirstKick_ThenLegsAreNeutralAndEveryTipIsKickedAtMostTwoCentimetres` | On an echo structure, `Start` sets every leg `Neutral`, then kicks; a recording stand-in for `MoveTipPositions` cancels after the first kick, whose six tip offsets are each within ±0.02 m on every axis. |
| `GivenKickingBabyLegs_WhenStopAsync_ThenCompletesOnceStartHasReturnedWithoutCancellingTheRobot` | Once a counting stand-in for `MoveTipPositions` has seen a kick, `StopAsync` completes, `Start` has returned, no kick follows and the robot's token stays uncancelled. |
| `GivenStopBeforeStart_WhenStart_ThenSetsNeutralAndReturnsWithoutKicking` | `StopAsync` before `Start` completes at once; `Start` then sets every leg `Neutral`, waits 1 s on the clock it was given and returns without a kick. |
| `GivenTheNeutralPostureInProgress_WhenStopAsyncWithAPassedDeadline_ThenCompletesBeforeStartReturns` | With a mocked commander, once `Start` has set the neutral posture, `StopAsync` with an already cancelled deadline completes without failing while `Start` is still in its 1 s wait, on the real clock; `Start` then returns without a kick. |

### `TerminalPostureBehaviorControllerTests`

Test subject: `TerminalPostureBehaviorController`. File:
`TerminalPostureBehaviorControllerTests.cs`. Its waits run on a
[`SimulatedClock`](../Domain/MotionPlanning/Base/README.md).

| Test | What it checks |
|---|---|
| `GivenTerminalWithStandWide_WhenStartUntilInputEnds_ThenWakesStandsWideThenSleepsSitting` | With a `TestTerminal` holding `StandWide`, `Start` sets the leg postures `Sitting`, `SittingTall`, `Sitting` (wake-up), `StandingWide`, then `Sitting` (sleep, as input ended), recorded by a commander that also sets them on the echo structure, and returns with every leg at `Sitting`, 1 s per posture later on the clock it was given. |

### `SwayBehaviorManualTests`

Test subject: `SwayBehaviorController`. File: `SwayBehaviorManualTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMeasuredBudget_WhenSettingTwoHundredSwayTargetsOnEcho_ThenEveryGoalIsKeptAndCovered` | The echo twin: 200 seeded (111) sway goals, `Motion.StandingStill` with its lean from `SwayStep.RandomTarget(random, ReachBudget.Measured)`, set on a `TrackingMaydayMotionPlanner` with `ReachBudget.Measured` over an echo structure with the default map, standing on its footprints. The planner keeps each goal unclamped (same instance), is ticked under a fake clock through each 2 s period, and every leg's tip target is covered by its map. |
| `GivenSittingRobot_WhenSwayingForAMinute_ThenBodyShiftsTiltsTurnsAndStepsAroundWhereItStarted` (`[ManualRobotFact]`) | Confirms Mayday is sitting with 0.3 m of clear space, runs `SwayBehaviorController` (it stands up, then a new target every 5 s, renewed every 0.25 s) for 60 s in all, stops it with `StopAsync`, and asks whether the body kept moving, shifting up to about 0.016 m and tilting and turning up to about 0.025 rev, in changing directions; whether each leg stepped about once every 5 s, never two neighbours at once, while the stance widened by up to about 0.01 m and narrowed by up to about 0.005 m; and whether it stayed where it stood up, its body never more than about 0.05 m or 0.05 rev from where it started (the walked body pose plus the lean). It then sits the robot down (see Invariants). |

## Invariants

- The echo twin calls the planner's `TickOnce` itself: the planner's
  periodic scheduler cannot be stepped under fake time. It uses `SwayStep`, not
  the controller, whose `Random` is unseeded. The sway with twist and width is
  driven the same way, through `SwayGoals`, in
  [SwayWalkingPropertyTests](../Domain/MotionPlanning/README.md).
- The manual test skips unless both `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` and
  `MAYDAY_HUMAN_IS_PRESENT` are `True`; it is not `[PhysicalRobotFact]`, so the
  pre-push gate never runs it.
- In a `finally`, even after a failed assertion or a missing answer, the manual
  test stops the sway with `StopAsync`, which clears the goal and keeps the
  planner tracking, waiting up to 5 s for it and up to 5 s more for `Start()` to
  return (a `Start()` that failed is written to the console); sits down by the
  goal `Motion.Sitting` (`SittingAndStanding.TrySitDown`); then cancels the sway's token (which stops the planner's
  tracking), waits 1 s and cancels the joints' token; `using` disposes the
  `DynamixelJointFactory`. A sit-down timeout is written to
  the console, not thrown, so it does not hide the test's own failure; the
  robot then stays where it is.

## Side Effects

- The echo twin reads `DefaultLegPostureByPositionMap.json`.
- The manual test opens the FTDI adapter and serial port, initializes all 18
  joints, starts the joint loop, the planner's tracking loop and the sway's
  `PeriodicScheduler`, and moves the robot for about 70 s. It writes each sway
  target, and any sit-down failure, to the console and shows its messages and questions in one PowerShell
  prompt window (`ConsoleWindowHumanPrompt`, Windows only, 10 minute timeout).

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Behaviors&Tier!=Manual"`
  for the echo twin alone. Without `&Tier!=Manual` it also runs the manual
  test, which moves the robot and needs a person at it: run it only after the
  operator confirms the robot, port and conditions.
