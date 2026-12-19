# Mayday.Domain motion planning integration tests

## Overview

Measures and guards `ReachBudget.Measured` of
[Mayday.Domain.MotionPlanning](../../../../Mayday/Domain/MotionPlanning/README.md)
against the robot's default posture map, measures and guards each leg's room
to step at the standing lean, checks that the planner clamps goals
to a reach budget, checks that the direct motion commanders pass posture and
tip commands on and that the learning one moves tips with its network's
postures, and tilts and turns the body on the robot and on echo
(namespace `MaydayTests.Integration.Domain.MotionPlanning`). The sweeps compute
each leg's tip target with `Stance` and ask whether it lies in the leg's hard
region of `LegRegions` (the reach sweep) or whether the leg's posture map
covers it (the echo twins); no joint moves. Three manual tests move the real Mayday and ask the
person watching what they saw.

## Interface

The walking core's building blocks have their own integration tests in
[Internal/Gait](./Internal/Gait/README.md).

### `ReachSweepTests`

Checks that every lean within the measured budget leaves every leg's tip in
its hard region of `LegRegions`, built from the default posture map, so the
budget leaves the feet the map's full coverage around them. File:
`ReachSweepTests.cs`.

| Test | What it checks |
|---|---|
| `GivenDefaultMap_WhenStandingStill_ThenEveryLegIsInItsHardRegion` | `Motion.StandingStill` itself puts all six tips in their hard regions. |
| `GivenDefaultMap_WhenSearchingTheLargestRotationAndShiftAlone_ThenMeasuredBudgetKeepsAMarginBelowThem` | Scans outward along 26 rotation axes (steps of 0.0003 rev) and 26 shift directions (steps of 0.5 mm) to the first lean that puts a tip outside its hard region, prints every result, and asserts R0 and T0 are at most the smallest found less one map cell (1/64 m, or about 0.0089 rev at the farthest tip). |
| `GivenMeasuredBudget_WhenLeaningAnywhereWithinIt_ThenEveryLegIsInItsHardRegion` | Every rotation axis paired with every shift direction at five splits of the whole budget (3,380 leans on its edge), and 500 seeded random leans on and inside it, leave every tip in its hard region. Names the legs, rotation and shift of the first failures, and prints the lowest leg mount height. |

The 26 directions run from the centre of a 3×3×3 grid to its other cells: the
6 axes, the 12 edge diagonals (which include the leg-mount directions and axes
mixing in yaw) and the 8 corner diagonals. They serve as both rotation axes and
shift directions.

### `StepRoomTests`

Measures and guards how much room each leg has to step on flat ground at the
standing lean (ground 8 cm below the thorax), against the default posture map.
File: `StepRoomTests.cs`.

| Test | What it checks |
|---|---|
| `GivenDefaultMap_WhenStandingStill_ThenEveryLegsShareHoldsA6CmStep` | On a 5 mm ground-plane grid, finds each leg's coverage as [`LegRegions`](../../../../Mayday/Domain/MotionPlanning/Internal/Gait/README.md) filters it: tips the map covers, at least 6 cm beyond the coxa mount along the leg's outward direction, with the femur at −0.25 rev or above, and overlaps between legs split by the nearer mount. Prints each leg's area, its largest disc and a coverage map, and asserts every leg's largest disc has a radius of at least 3 cm plus one map cell (a 6 cm step in any direction, with margin). |

### `TrackingMaydayMotionPlannerTests`

Checks that the planner keeps goals within its reach budget, on an echo
structure with the default map and test limits (R0 = 0.05 rev, T0 = 4 cm). The
planner is not started, so no joint moves. File:
`TrackingMaydayMotionPlannerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenGoalWithinBudget_WhenSetGoal_ThenGoalReadsBackAsTheSameInstance` | A goal within budget is stored untouched. |
| `GivenGoalOverBudget_WhenSetGoal_ThenGoalAndPlanHoldTheClampedMotion` | A goal at 1.3 times the budget reads back scaled by 1/1.3 about the same axis and direction, with its times kept and b = 1, and the plan tracks the clamped goal. |
| `GivenGoal_WhenSetGoalToNone_ThenNoGoalAndNoPlan` | Setting `None` clears goal and plan. |

### `DefaultMaydayDirectMotionCommanderTests`

Checks that the default commander passes direct posture and tip commands to
an echo structure with the default map. File:
`DefaultMaydayDirectMotionCommanderTests.cs`.

| Test | What it checks |
|---|---|
| `GivenEchoStructure_WhenSetOnePostureForAllLegs_ThenEveryLegTakesIt` | `SetPosture` with one leg posture sets it on all six legs. |
| `GivenEchoStructure_WhenSetAPosturePerLeg_ThenEachLegTakesItsOwn` | `SetPosture` with a structure posture sets each leg's own posture. |
| `GivenTipPositionsOfAnotherPosture_WhenSetTipPositionsForLegs_ThenEveryTipMovesThere` | From `Standing`, `SetTipPositionsForLegs` with the tip positions of `StandingWide` moves every tip there, within 1 cm (the default map's resolution). |
| `GivenEchoStructure_WhenMoveTipPositions_ThenThrowsNotSupported` | `MoveTipPositions` throws `NotSupportedException`. |

### `StepByStepLearningMaydayDirectMotionCommanderTests`

Checks that the learning commander moves tips with the postures its network
predicts, on an echo structure with a stand-in network that always predicts
one posture. File: `StepByStepLearningMaydayDirectMotionCommanderTests.cs`.

| Test | What it checks |
|---|---|
| `GivenNetworkPredictingOnePosture_WhenMoveTipPositions_ThenEveryLegTakesThePrediction` | `MoveTipPositions` asks the network once per leg and sets the predicted posture on every leg, within float rounding; it blocks 1 s. |

### `LeanManualTests`

Tilts and turns Mayday's body about one axis at a time through
`TrackingMaydayMotionPlanner` with `ReachBudget.Measured`, in steps of 0.01 rev
up to 0.03 rev, within R0 (0.033 rev), and back: 0.01, 0.02, 0.03, back through
the same angles to 0, then the same in the negative direction. File:
`LeanManualTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMeasuredBudget_WhenSteppingTheLeanAboutAnAxisOnEcho_ThenEveryGoalIsKeptAndCovered` (theory: roll, pitch, yaw) | The echo twin of the manual tests: for each step on an echo structure with the default map, the planner keeps the goal unclamped (same instance), `SetStance` applies it, and every leg's tip target is covered by its map. It fails if the target ever exceeds the measured budget. |
| `GivenStandingRobot_WhenRollingStepByStep_ThenBodyRollsBothWays` (`[ManualRobotFact]`) | Rolling about X: the human confirms the left side rose for positive angles and the right side for negative ones. |
| `GivenStandingRobot_WhenPitchingStepByStep_ThenBodyPitchesBothWays` (`[ManualRobotFact]`) | Pitching about Y: the front dipped for positive angles and rose for negative ones. |
| `GivenStandingRobot_WhenYawingStepByStep_ThenBodyTurnsBothWays` (`[ManualRobotFact]`) | Yawing about Z: the body turned left (anticlockwise seen from above) for positive angles and right for negative ones. |

Each manual test sets `StandingWide` through a
`DefaultMaydayDirectMotionCommander`, starts the planner's tracking,
sets the standing-still goal, and asks the human to confirm Mayday
stands still and level about 8 cm above the floor, standing up at 2 s per move
plus 1 s to settle. It then sets each step's goal over 2/3 s and waits 1/3 s
more, three times the standing pace, and after each direction asks what the
body did, up to about 0.03 rev. The prompt window stays open throughout and
shows each move as it starts (`Standing up.`, `Rolling to +0.01 rev.`, …,
`Done. Sitting down.`).

`AxisInput(Id, Axis)` is the twin's theory row.

Helper: [Base](./Base/README.md).

## Invariants

- The extremes are found by a scan, not a binary search: a hard region need not
  be convex, so a ray can leave it and enter it again, and bisection can step
  over the gap. (On the 1/64 rev map, which had holes, coverage about
  (0, −1, −1)/√2 stopped at 0.047 rev and resumed from about 0.049 to
  0.051 rev.)
- Sampling is not proof: a lean between samples can still leave a hard region.
- The echo twins apply each goal with `SetStance` directly: the planner's
  periodic scheduler cannot be stepped under fake time. They share the step
  sequence with the manual tests, so a change to one changes both.
- The manual tests skip unless both `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` and
  `MAYDAY_HUMAN_IS_PRESENT` are `True` (`TestConfiguration`). They are not
  `[PhysicalRobotFact]`, so the pre-push gate never runs them unattended.
- In a `finally`, even after a failed assertion or a missing answer, a manual
  test cancels tracking, waits 1 s for the loop to stop, sets `Sitting` and
  cancels the joints' token; `using` disposes the `DynamixelJointFactory`.
- The run at the coverage-centred footprints (2026-12-19) gave the values
  `ReachBudget.Measured` holds: smallest rotation 0.0426 rev about the yaw
  axis, smallest shift 4.70 cm along (±1, ±1, −1)/√3, each less one map cell;
  lowest mount 4.90 cm above the ground. When the map, leg geometry or default
  stance changes, rerun with detailed console output and lower R0 and T0 to
  what it prints. If the hard-region test still fails, shrink both by a common
  factor until it passes.

- The step-room inward filters stand in for keeping postures clear of the body
  until that is modelled: a plain distance from the mount would keep a large
  region under the body, where every leg's coverage overlaps. On the hole-free
  map it gives a largest disc of 9.7 cm (front, back) and 9.0 cm (centre),
  centred at (±19.5, ±18.5) cm and (0, ±26.5) cm, where `Stance` puts the
  footprints. Rerun it when the map, leg geometry or standing lean changes.

## Side Effects

- Reads `DefaultLegPostureByPositionMap.json` from the output directory, once
  per process; writes the measurements to the test output.
- The manual tests open the FTDI adapter and serial port, initialize all 18
  joints, start the joint loop and the planner's tracking loop, and move the
  robot: standing, 12 steps of 1 s each, then sitting, about half a minute
  per axis. The planner logs a console line for any clamped goal. Each question
  opens a PowerShell prompt window (`ConsoleWindowHumanPrompt`, Windows only,
  10 minute timeout).

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain.MotionPlanning" --logger "console;verbosity=detailed"`.
  Together the reach sweeps take about 2 s, the step-room test about 3 s. This includes the `Tier=Manual` tests,
  which move the robot and need a person at it: run them only after the
  operator confirms the robot, port and conditions.
