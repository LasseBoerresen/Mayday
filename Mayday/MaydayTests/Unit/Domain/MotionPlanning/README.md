# Mayday.Domain motion planning unit tests

## Overview

Unit tests for `Stance`, the stance geometry, `ReachBudget`, the lean limit,
`WalkingParameters`, and the tracking loop of `TrackingMaydayMotionPlanner`, of
[Mayday.Domain.MotionPlanning](../../../../Mayday/Domain/MotionPlanning/README.md)
(namespace `MaydayTests.Unit.Domain.MotionPlanning`). They call the static
`Stance` methods and a `ReachBudget` built with test limits directly: pure
geometry, no legs, joints or posture maps. The planner test runs against a
mock `MaydayStructure`.

## Interface

The walking core's building blocks have their own tests in
[Internal/Gait](./Internal/Gait/README.md).

### `StanceTests`

Checks where `Stance` places each leg's footprint on the ground and each tip
in the thorax frame, for a given `Motion`.
File: `StanceTests.cs`.

Most tests are theories that run once per leg (`DataForEachLeg`, all six
`MaydayLegId` values).

| Test | What it checks |
|---|---|
| `GivenStanceRadius_WhenGetFootprint_ThenIsOnGroundPlane` | `Stance.GetFootprintInGroundFrameFor` returns a footprint with `Z` zero. |
| `GivenDefaultWidth_WhenGetFootprints_ThenAreTheTableScaledTo0_215Meters` | At `Stance.DefaultStanceRadius` each footprint is its coverage centre from the table, (±0.195, ±0.185) m for the front and back legs and (0, ±0.265) m for the centre legs, scaled about the origin to 0.215 m. |
| `GivenScaledWidth_WhenGetFootprints_ThenAreTheTableScaledAboutTheOrigin` | At 0.15 m each footprint is the table's, scaled about the origin by 0.15 m over the table's mean distance. |
| `GivenAnyWidth_WhenGetFootprints_ThenMeanDistanceIsStanceRadius` (0.15, 0.22, 0.3 m) | The footprints' mean distance from the origin is the stance width, within 1 µm. |
| `GivenScaledWidth_WhenGetTipPositions_ThenTipsStandOnTheScaledTable` | `Stance.GetTipPositionsInThoraxFrameFor` places each tip on its table footprint scaled to the motion's 0.15 m width, the ground clearance below the thorax: the tips follow `Motion.StanceRadius`. |
| `GivenMountMovedFurtherFromOrigin_WhenGetFootprint_ThenFootprintIsUnchanged` | The footprint is the table's, not placed relative to the leg mount (`Thorax.TransformFor`), which is offset from the origin. |
| `GivenStandingStill_WhenGetTipPositions_ThenAllTipsAreGroundClearanceBelowThorax` | `Stance.GetTipPositionsInThoraxFrameFor` puts every tip the ground clearance below the thorax. |
| `GivenStandingStill_WhenGetTipPositions_ThenTipsAreSymmetricAroundThorax` | The mean of the six tips lies straight below the thorax origin (single `Fact`). |
| `GivenLeanForward1cm_WhenGetTipPositions_ThenAllTipsMoveBackward1cm` | A lean 1 cm forward moves every tip 1 cm back in the thorax frame. |
| `GivenLeanUp1cm_WhenGetTipPositions_ThenAllTipsMoveDown1cm` | A lean 1 cm up moves every tip 1 cm down. |
| `GivenLean_WhenGetTipPosition_ThenMatchesTrigonometry` (theory, 72 rows) | For roll, pitch and yaw at ±0.1 rev, two combined rotations, a 2 cm shift on each axis and a shift with a roll, each leg's tip at the table's own width, on its table footprint, equals the position computed by plain trigonometry in the test (`TipByTrigonometry`). |
| `GivenPositiveRollLean_WhenGetTipPositions_ThenLeftTipIsFurtherBelowThoraxThanRightTip` | Right-hand rule: a +0.1 rev roll raises the left side, so the left center tip is lower than the right center tip (single `Fact`). |
| `GivenPositivePitchLean_WhenGetTipPositions_ThenFrontTipIsLessFarBelowThoraxThanBackTip` | Right-hand rule: a +0.1 rev pitch lowers the front, so the left front tip is higher than the left back tip (single `Fact`). |
| `GivenPositiveYawLean_WhenGetTipPositions_ThenLeftCenterTipIsAheadOfThorax` | Right-hand rule: a +0.1 rev yaw turns the front left, so the left center tip ends up at positive x (single `Fact`). |
| `GivenSameMotion_WhenGetTipPositionsTwice_ThenResultIsIdentical` | Two calls with the same `Motion` return equal results (single `Fact`). |

Test data records nested in the class:

| Record | What it holds |
|---|---|
| `LegInput(Id, LegId)` | One leg for the per-leg theories. |
| `FootprintInput(Id, LegId, ExpectedFootprint)` | One leg and its expected footprint for the azimuth theory. |
| `LeanTipInput(Id, LegId, Rotation, Shift, ExpectedTip)` | One leg, a lean's rotation and shift from standing still, and the tip the trigonometry gives. |

### `ReachBudgetTests`

Checks how `ReachBudget` measures a lean and scales one over budget, with test
limits (R0 = 0.05 rev, T0 = 4 cm, centre 8 cm up), not the measured ones.
File: `ReachBudgetTests.cs`.

| Test | What it checks |
|---|---|
| `GivenLean_WhenClamp_ThenScalesOnlyLeansOverBudget` (theory, 7 rows) | `Clamp` reports the requested lean's budget. A lean within budget, or exactly at it, comes back as the same motion instance; one over budget (rotation only, shift only, both, an oblique axis with a diagonal shift, a rotation stored with W < 0) is scaled by one over its budget about the same axis and in the same direction, keeping twist and stance radius. |
| `GivenLeanOverBudget_WhenClamp_ThenClampedLeanUsesTheWholeBudget` | The clamped lean's budget is 1. |
| `GivenLeanBelowTheShifts_WhenClamp_ThenIsUprightCentredAndNoLowerThanTheLowest` (theory) | Below the shifts' reach a lean is within budget only upright, centred and at `LowestHeight` or above, and is clamped to that. |
| `GivenALowestHeightAboveTheShifts_WhenCreate_ThenThrows` | The lowest height cannot lie above the lowest the shift allows. |
| `GivenNonPositiveLimit_WhenCreate_ThenThrows` (theory, 4 rows) | A zero or negative R0 or T0 throws `ArgumentOutOfRangeException`. |

Test data records nested in the class:

| Record | What it holds |
|---|---|
| `ClampInput(Id, Lean, BudgetExpected, ClampedExpected, LeanExpected)` | A requested lean, its expected budget, whether it is clamped, and the lean expected back. |
| `LimitInput(Id, MaxRotation, MaxShift)` | A pair of limits, one of them not positive. |

Budgets are compared within 1e-5, because `Q` builds rotations in float
precision.

### `WalkingParametersTests`

Checks the default walking parameters and the constructor's validation.
File: `WalkingParametersTests.cs`.

| Test | What it checks |
|---|---|
| `GivenDefault_WhenRead_ThenHoldsTheDesignsValues` | `Default` holds the values of the MAY-121 design's parameter table. |
| `GivenThreeLegsInAirAndARatioJustAboveOne_WhenCreate_ThenIsValid` | With three legs in the air, a swing-to-drift ratio just above 6 / 3 − 1 is accepted. |
| `GivenInvalidValue_WhenCreate_ThenThrows` (theory, 25 rows) | Each invalid value, one per row, throws `ArgumentOutOfRangeException` naming its parameter. |

The nested `Values` record holds the defaults as plain values, so a row
changes one with `with` and builds through the validating constructor.

### `TrackingMaydayMotionPlannerTests`

Checks that the started planner sends tips for its goal, on a mock
`MaydayStructure`, the neutral posture map and test limits (R0 = 0.05 rev,
T0 = 4 cm). File:
`TrackingMaydayMotionPlannerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenGoal_WhenStart_ThenSendsTheStandingTipsToTheStructure` | With the legs commanded to stand on their footprints (arrived) and a standing-still goal, the loop's first tick calls `MoveTipsTo` within 30 s with every tip within 0.1 mm of where it stands, and no error reaches the fatal error handler. Runs the real `PeriodicScheduler` on `TimeProvider.System`. |
| `GivenRegionsSavedForTheCurrentBuild_WhenFirstTickWithAGoal_ThenWalksWithThemWithoutBuilding` | With a repo holding a survey under `LegRegions.BuildKey`, the first tick with a goal takes over and sends the tips once, without asking the map whether it covers a tip, which only a build asks, and without storing anything. |

## Invariants

- The tests build their own `Motion` (`MotionWith`, `StandingStill`) from a
  stance width of 0.15 m and a ground clearance of 0.1 m. They do not use the
  production `Motion.StandingStill`. The lean theory uses the default width.
- The expected footprints are a table written out in the test
  (`TableFootprints`), not read from `Stance` or derived from
  `Thorax.TransformFor`, so a wrong table or mount geometry cannot make the
  tests agree with the same error in `Stance`.
- The expected tips of the lean theory come from `TipByTrigonometry`, which
  undoes yaw, pitch and roll (`Rpy`'s order) with written-out sines and
  cosines, never `Transform` or `Q`, for the same reason.
- Angles are in revolutions, and rotations use the `Rpy(Angle, Angle, Angle)`
  constructor with `Angle.FromRevolutions`. The `Rpy(double, double, double)`
  constructor also takes revolutions, which `new Rpy(0.05, 0, 0)` hides: it
  reads like 0.05 rad.
- Tolerance is 0.1 mm (`Precision`), passed to the `TestObjectFactory` assert
  helpers instead of their 1 cm default, since this is pure geometry rather
  than an actuated pose.
- The mount-offset test guards a real failure: the robot stood at 22 cm when
  15 cm was asked for, because the radius was measured from the mount (comment
  in `GivenMountMovedFurtherFromOrigin_WhenGetFootprint_ThenFootprintIsUnchanged`).

## Side Effects

- None.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Domain.MotionPlanning"`
