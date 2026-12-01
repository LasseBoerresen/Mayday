# Mayday.Domain motion planning integration tests

## Overview

Measures and guards `ReachBudget.Measured` of
[Mayday.Domain.MotionPlanning](../../../../Mayday/Domain/MotionPlanning/README.md)
against the robot's default posture map, and checks that the planner clamps
goals to a reach budget, hardware-free (namespace
`MaydayTests.Integration.Domain.MotionPlanning`). The sweeps compute each leg's
tip target with `Stance` and ask the leg's posture map whether it covers it;
no joint moves.

## Interface

### `ReachSweepTests`

Checks that every lean within the measured budget leaves every leg's tip
covered by the default posture map. File: `ReachSweepTests.cs`.

| Test | What it checks |
|---|---|
| `GivenDefaultMap_WhenStandingStill_ThenEveryLegIsCovered` | `Motion.StandingStill` itself is covered for all six legs. |
| `GivenDefaultMap_WhenSearchingTheLargestRotationAndShiftAlone_ThenMeasuredBudgetKeepsAMarginBelowThem` | Scans outward along 26 rotation axes (steps of 0.0003 rev) and 26 shift directions (steps of 0.5 mm) to the first uncovered lean, prints every result, and asserts R0 and T0 are at most the smallest found less one map cell (1/64 m, or about 0.0106 rev at the farthest tip). |
| `GivenMeasuredBudget_WhenLeaningAnywhereWithinIt_ThenEveryLegIsCovered` | Every rotation axis paired with every shift direction at five splits of the whole budget (3,380 leans on its edge), and 500 seeded random leans on and inside it, leave every leg covered. Names the legs, rotation and shift of the first failures, and prints the lowest leg mount height. |

The 26 directions run from the centre of a 3×3×3 grid to its other cells: the
6 axes, the 12 edge diagonals (which include the leg-mount directions and axes
mixing in yaw) and the 8 corner diagonals. They serve as both rotation axes and
shift directions.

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

Helper: [Base](./Base/README.md).

## Invariants

- The extremes are found by a scan, not a binary search: the map has holes, so
  coverage can stop and start again along a ray (about (0, −1, −1)/√2 it stops
  at 0.047 rev and resumes from about 0.049 to 0.051 rev), and bisection can
  step over a hole.
- Sampling is not proof: a lean between samples can still be uncovered.
- The first run gave the values `ReachBudget.Measured` holds (smallest
  rotation 0.0468 rev, smallest shift 3.10 cm, both about (0, −1, −1)/√2;
  lowest mount 5.46 cm above the ground). When the map, leg geometry or default
  stance changes, rerun with detailed console output and lower R0 and T0 to
  what it prints. If the coverage test still fails, shrink both by a common
  factor until it passes.

## Side Effects

- Reads `DefaultLegPostureByPositionMap.json` from the output directory, once
  per process; writes the measurements to the test output.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain.MotionPlanning" --logger "console;verbosity=detailed"`.
  Together the sweeps take about 2 s.
