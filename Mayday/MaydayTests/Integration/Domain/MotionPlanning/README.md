# Mayday.Domain motion planning integration tests

## Overview

Measures and guards `ReachBudget.Measured` of
[Mayday.Domain.MotionPlanning](../../../../Mayday/Domain/MotionPlanning/README.md)
against the robot's default posture map, measures and guards each leg's room
to step at the standing lean, checks that the planner clamps goals
to a reach budget, seeds, times out and reports its status, walks the planner
on echo joints and checks the properties every walk keeps, checks that the direct motion commanders pass posture and
tip commands on and that the learning one moves tips with its network's
postures, stands an echo robot up and sits it down without moving a loaded
foot sideways, tilts and turns the body on the robot and on echo, and walks
the robot at a commanded twist and changes its stance width, on the robot and
on echo
(namespace `MaydayTests.Integration.Domain.MotionPlanning`). The sweeps compute
each leg's tip target with `Stance` and ask whether it lies in the leg's hard
region of `LegRegions` (the reach sweep) or whether the leg's posture map
covers it (the echo twins); no joint moves. Four manual tests move the real Mayday and ask the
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
| `GivenDefaultMap_WhenSearchingTheLargestRotationAndShiftAlone_ThenMeasuredBudgetKeepsAMarginBelowThem` | Scans outward along 26 rotation axes (steps of 0.0003 rev) and 26 shift directions (steps of 0.5 mm) to the first lean that puts a tip outside its hard region, prints every result, and asserts R0 and T0 are at most the smallest found less 1/64 m, above the map's lookup error (or about 0.0101 rev at the farthest tip). |
| `GivenMeasuredBudget_WhenLeaningAnywhereWithinIt_ThenEveryLegIsInItsHardRegion` | Every rotation axis paired with every shift direction at five splits of the whole budget (3,380 leans on its edge), and 500 seeded random leans on and inside it, leave every tip in its hard region. Names the legs, rotation and shift of the first failures, and prints the lowest leg mount height. |

The 26 directions run from the centre of a 3×3×3 grid to its other cells: the
6 axes, the 12 edge diagonals (which include the leg-mount directions and axes
mixing in yaw) and the 8 corner diagonals. They serve as both rotation axes and
shift directions.

### `StanceLeverTests`

Guards how hard the femurs and tibias work while Mayday stands still at the
default stance. File: `StanceLeverTests.cs`.

| Test | What it checks |
|---|---|
| `GivenDefaultStance_WhenStandingStill_ThenNoFemurOrTibiaHoldsTheWeightOnALeverOver0_09Meters` (theory: each leg) | Poses an echo leg with the default map at its tip under `Motion.StandingStill`, and finds each joint's lever by virtual work: how far the tip rises per radian the joint turns, which is the torque per newton of weight on the tip. Prints the posture and both levers, and asserts neither is over 0.09 m. At the old 0.2675 m stance, 0.08 m tall, the femur levers were about 0.13 m. |

### `StepRoomTests`

Measures and guards how much room each leg has to step on flat ground at the
standing lean (ground 0.12 m below the thorax), against the default posture map,
at the default stance width and across `WalkingParameters.StanceWidthRange`.
File: `StepRoomTests.cs`.

| Test | What it checks |
|---|---|
| `GivenDefaultMap_WhenStandingStill_ThenEveryLegsShareHoldsA6CmStep` | On a 5 mm ground-plane grid, finds each leg's coverage as [`LegRegions`](../../../../Mayday/Domain/MotionPlanning/Internal/Gait/README.md) filters it: tips the map covers, at least 6 cm beyond the coxa mount along the leg's outward direction, with the femur at −0.25 rev or above, and overlaps between legs split by the nearer mount. Prints each leg's area, its largest disc and a coverage map, and asserts every leg's largest disc has a radius of at least 3 cm plus 1/64 m (a 6 cm step in any direction, with margin). |
| `GivenDefaultMap_WhenStandingStillAtEveryWidthInTheRange_ThenEveryLegHasRoomForTheMinimumStepAtItsFootprint` | On the same coverage, each leg's room at its footprint scaled to a stance width: how far its coverage reaches from the footprint along the heading where it reaches least, on rays every 1/360 rev, to the last covered point within 0.5 mm. Prints the room from 0.19 m to 0.34 m, every 0.005 m, and the widest run of those widths around the default where every leg has room; asserts that every width in `WalkingParameters.StanceWidthRange`, every 0.005 m from its least and its greatest, leaves every leg at least half the minimum step, plus the soft-region margin, plus one region cell (0.0356 m). |

### `TrackingMaydayMotionPlannerTests`

Checks the planner shell: the reach clamp, the status, seeding and the goal
timeout, on an echo structure with the default map and test limits
(R0 = 0.05 rev, T0 = 4 cm). The planner is not started: tests call `TickOnce`
under a `FakeTimeProvider`. File: `TrackingMaydayMotionPlannerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenGoalWithinBudget_WhenSetGoal_ThenGoalReadsBackAsTheSameInstance` | A goal within budget is stored untouched. |
| `GivenGoalOverBudget_WhenSetGoal_ThenGoalAndPlanHoldTheClampedMotion` | A goal at 1.3 times the budget reads back scaled by 1/1.3 about the same axis and direction, with its times kept and b = 1, and the plan tracks the clamped goal. |
| `GivenGoal_WhenSetGoalToNone_ThenNoGoalAndNoPlan` | Setting `None` clears goal and plan. |
| `GivenNewPlanner_WhenReadStatus_ThenIsIdle` | Idle, with no leg statuses, before the first tick. |
| `GivenIdlePlanner_WhenSetGoal_ThenStatusIsNotIdleAtOnce` | Setting a goal clears `IsIdle` before any tick. |
| `GivenPlannerThatTurnedIdleAfterStanding_WhenSetGoal_ThenHasNoAppliedLeanUntilItTakesOverAgain` | After standing, clearing the goal and ticking until idle, the status still holds the last applied lean; setting a new goal clears it before any tick, and the next tick, which takes over again, reports one. |
| `GivenLegsStillOnTheirWay_WhenTick_ThenSendsNothingAndReportsSeedingUntilTheyArrive` | While the legs' commanded goals have not arrived, a tick sends nothing and reports `IsSeeding`; once they have, it sends one set of tips. |
| `GivenFeetAtTheirFootprints_WhenTickStandingStill_ThenStatusReportsTheGoalAndEveryLegGrounded` | After one tick standing still, the status holds the commanded twist and stance width, an applied lean, a tick duration, and every leg grounded with no swing progress and travel left. |
| `GivenFeetStandingOutsideTheirHardRegions_WhenTick_ThenSendsThemAnywayAndFlagsThem` | With every tip at `StandingWide`, outside its hard region, the first tick still sends the tips where they are and flags every leg `OutsideHardRegion`. |
| `GivenPlannerWaitingForTheLegs_WhenGoalCleared_ThenIsIdleAtOnce` | Clearing the goal while the planner waits for the legs' commanded goals turns it idle before any tick. |
| `GivenFeetStandingOutsideTheirHardRegions_WhenWalkingAndLeaning_ThenTheBodyStopsAndTheLeanIsHeld` | Standing 0.16 m wide at the standing height, nearer the body than the hard regions, a walking, leaning goal gives a body-speed factor of 0, `LimitedBy` `Reach` with a limiting leg, and `LeanHeld`. |
| `GivenFeetAtTheirFootprintsStandingStill_WhenTick_ThenNothingLimitsTheBodyOrHoldsTheLean` | Standing still on the footprints: factor 1, `LimitedBy` `None`, no limiting leg, lean not held. |
| `GivenLegsCommandedToStandTilted_WhenFirstTick_ThenTheAppliedLeanFitsTheirTips` | Seeding fits the lean to the commanded tips of a tilted stance, within 3 mm and 0.005 rev. |
| `GivenGoalSetAgainBeforeTheTimeout_WhenTicking_ThenTheTimeoutCountsFromTheLastSet` | A walking goal set again just before 0.5 s is not timed out; 0.5 s after the last set it is. |

### `SitDownStandUpByGoalTests`

Sits an echo robot down and stands it up by the planner's goal alone, ticking
the planner under a `FakeTimeProvider`. File: `SitDownStandUpByGoalTests.cs`.

| Test | What it checks |
|---|---|
| `GivenStandingAtTheDefaultWidth_WhenTheGoalSitsAndThenStands_ThenTheFeetStepOutAndHomeAndNoGroundedFootSlides` | A goal 0.03 m up brings the feet to `LowStanceWidth` and the body down; the standing goal brings both back. No grounded foot moves over 0.003 m along the ground. |
| `GivenSitting_WhenATwistIsSet_ThenTheBodyDoesNotWalk` | The pose and the feet stay put, and `TwistClamped` says why. |
| `GivenLegsInAStartPosture_WhenTheGoalSitsOrStands_ThenTheFeetStepIntoReachAndTheBodyGetsThere` (theory: `Sitting`, `SittingTall`, `StandingWide`, `Neutral`, each to sitting and to standing) | From legs on the ground or in the air, the feet end on their footprints, the body at the goal, and no foot on the ground slides over 0.003 m. |
| `GivenStandingAtTheEdgeOfTheReachBudget_WhenTheGoalSits_ThenTheBodyStraightensAndSits` | From the largest tilt, the body gets to `Motion.Sitting` too. |
| `GivenDefaultMap_WhenStandingAtTheLowWidthAtEveryHeightFromSittingToStanding_ThenEveryFootIsInItsHardRegion` | At `LowStanceWidth`, 21 heights from 0.03 m to 0.12 m, each foot up to 0.003 m off its footprint, stay in the hard regions. |

### The walking property tests

Five classes, which xUnit runs in parallel because a walk is deterministic and
shares nothing that changes with another. Through
[`EchoWalk`](Base/README.md) each walks the planner on an echo structure with the default map, recording what
it sends (`RecordingMaydayStructure`), tick by tick under a `FakeTimeProvider`
(`WalkingGoalRenewer`), from every tip on its footprint, and checks these
properties of the
[design's verification plan](../../../../../docs/designs/may-121-reactive-stepping.md):
P1 (the grounded feet keep their distances to 1 µm), P2 (every tip within
1.2 cm of its target), P3 (the centre of mass at least 1.5 cm inside the
grounded feet), P4 (no neighbours swing together), P5 and P7 (every target in its hard region, none
flagged), P6 (no joint turns faster than the joint speed limit between ticks),
P8 (the body keeps at least half the capped twist over every 2 s window after
the first second), P9 (no leg lifts again within one swing of landing), P10 (feet home after
settling), P11 (idle after the goal is cleared), P12 (the goal timeout), P13
(at most 1,000 lookups a tick) and P14 (the pose).

#### `WalkingAtTheCapPropertyTests`

Walks for a minute in each direction at the fastest twist. File: `WalkingAtTheCapPropertyTests.cs`.

| Test | What it checks |
|---|---|
| `GivenStandingRobot_WhenWalkingAMinuteAtTheCap_ThenEveryPropertyHolds` (theory: forward, backward, sideways, turn in place, a mix) | A simulated minute at the twist (5 cm/s or 0.03 rev/s, the cap), then 8 s at zero twist and 1 s without a goal: P1–P7 and P13 every tick, P8 and P9 while walking, P10 at the end of the settling, P11, and that some leg lifted. Prints lifts, distance and the most lookups. |

#### `WalkingPropertyTests`

Shorter walks: stopping, turning around and leaning. File: `WalkingPropertyTests.cs`.

| Test | What it checks |
|---|---|
| `GivenWalkingRobot_WhenTheGoalIsNoLongerRenewed_ThenTheTwistIsZeroWithinTheTimeoutAndARampAndTheLeanIsKept` | P12: walking forward, once the goal stops being renewed the twist is zero after 0.5 s, a ramp and a tick, the status reports the timeout and keeps the goal's lean. |
| `GivenStandingRobot_WhenWalkingForwardTenSeconds_ThenThePoseIsTheSummedAchievedTwist` | P14: the pose is the summed achieved twist within 1%, without yaw. |
| `GivenStandingRobot_WhenTheTwistChangesDirectionEverySecond_ThenEveryPropertyHoldsAndTheFeetSettleHome` | Thirty seconds of a twist that changes direction every second, then settling: every per-tick property, and the feet home. |
| `GivenWalkingRobotWithALegInTheAir_WhenTheGoalIsCleared_ThenItLandsBeforeThePlannerTurnsIdle` | Cleared mid-swing, every tip is on the ground when the planner turns idle, and every per-tick property holds until then. |
| `GivenWalkingRobot_WhenTheGoalLeansEveryTwoSeconds_ThenTheBodyLeansAndEveryPropertyHolds` | Walking forward at 5 cm/s with a seeded random `SwayStep` lean every 2 s for a minute: every per-tick property, and the body shifts more than 1 cm. |

#### `WidthWalkingPropertyTests`

Changes of the stance width. File: `WidthWalkingPropertyTests.cs`.

| Test | What it checks |
|---|---|
| `GivenStandingRobot_WhenTheWidthChangesToEachEndOfTheRange_ThenTheFeetStepToItsFootprintsAndEveryPropertyHolds` | CUJ 8 standing: widened to the greatest width of `StanceWidthRange`, then narrowed to the least, 8 s each: every per-tick property, the feet home at each width's footprints (P10), and no clamp reported. |
| `GivenWalkingRobot_WhenTheWidthChangesMidWalk_ThenEveryPropertyHoldsAndTheFeetSettleOnTheNewFootprints` | CUJ 8 walking: 5 s forward at 5 cm/s, then 10 s at the least width and 10 s at the greatest, then settling at the greatest: every per-tick property, and the feet home at the greatest width's footprints. |
| `GivenStandingRobot_WhenTheGoalsWidthIsOutsideTheRange_ThenItIsClampedReportedAndTheFeetStepToTheNearestEnd` | A width 1.5 times the greatest: every tick reports it commanded, clamped and applied at the greatest width; every per-tick property, and the feet home there. |

#### `SwayWalkingPropertyTests`

Sway, from its stand-up. File: `SwayWalkingPropertyTests.cs`.

| Test | What it checks |
|---|---|
| `GivenSwaysWakeUp_WhenSwayingAMinuteAtZeroTwist_ThenTheBodyLeansAndEveryPropertyHolds` | Sway's stand-up as `StandUpSitDown` does it: `Sitting`, every tip `HoverDepth` (0.030 m) below the coxa mounts over its footprint at `RiseStanceRadius` (0.25 m), then the standing goal at that width arriving in `RiseDuration` (4 s), observed through the rise and 1 s more, then `Motion.StandingStill`, observed for 8 s while the feet step in to the default width; then a seeded random `SwayStep` lean every 2 s for a simulated minute: P1–P7 and P13 every tick, P10 at the end, and the body shifts more than 0.01 m from the standing lean during the sway, the rise left out. |
| `GivenSwaysWakeUp_WhenSwayingThreeMinutesWithTwistAndWidth_ThenItStepsEveryPropertyHoldsAndThePoseStaysNear` | Sway's stand-up, as above, then three simulated minutes of seeded (166) `SwayGoals`, renewed every 0.25 s from the planner's pose as the controller renews them, then 8 s standing still: P1–P7 and P13 every tick, P10 at the end, no goal times out, the body turns, legs lift, counted from the end of the stand-up's step-in, at least 18 and at most 234 times (13 per leg per minute; 218 at the 0.215 m stance, 201 at 0.2675 m), and the dead-reckoned pose stays within the sway's range, 0.03 m and 0.02 rev of where the sway started, at every tick. Prints the lifts, the farthest pose and the widths. |

#### `WalkingSequencePropertyTests`

The echo twin of the manual walking test. File: `WalkingSequencePropertyTests.cs`.

| Test | What it checks |
|---|---|
| `GivenSittingRobot_WhenWalkingTheManualWalkingSequence_ThenEveryPropertyHoldsAndEachMoveGoesItsExpectedWay` | The echo twin of `WalkingManualTests`: the stand-up, then each move of `WalkingSequence` held for 10 s and settled for 8 s. Every per-tick property; after each move's settling, the feet home at its stance width (P10), and its pose change within 10% of the expected move and turn (at least 0.001 m and 0.001 rev, for a move expected not to move or turn). Prints each move's change. |

### `StandUpSitDownTests`

Stands an echo Mayday up from sitting on its belly and sits it down again
through `StandUpSitDown`, and checks, from where the looked-up postures put the
tips (`RecordingMaydayStructure.ReachedTips`), that no foot moves sideways
while it may carry weight. The first test starts the planner on an
[`AcceleratedClock`](Base/README.md), five times as fast as the real one, so the class runs in `WallClockCollection`, without parallel tests; the others
that stand up or sit down run on a `SimulatedClock` that ticks the planner,
except the one whose planner never ticks. A foot
counts as still if its thorax-frame x and y stay within 0.003 m of where it
started, and a tip is at its target within 0.003 m: the map's lookup error at
the footprints, about 0.002 m, with margin. File: `StandUpSitDownTests.cs`.

| Test | What it checks |
|---|---|
| `GivenSittingEchoRobot_WhenStandUp_ThenTheFeetHoverOverTheirRiseFootprintsStayThereWhileTheBodyRisesAndStepHome` | On an `AcceleratedClock`, with the planner running its own loop beside the thread that stands up. From `Sitting`, the first tips sent hover `HoverDepth` below the mounts over the footprints at `RiseStanceRadius` (0.25 m), no foot moves sideways from there to the last tips sent at the rise width, the last tips stand on the default footprints at `Motion.StandingStill`, the standing goal stays set, and the applied lean is within 0.001 m of the standing lean. |
| `GivenDefaultMap_WhenStandingAtTheRiseWidthAtEveryHeightFromHoverToStanding_ThenEveryFootIsInItsHardRegion` | At 21 body heights from `HoverDepth` to the standing lean's 0.12 m, every footprint at `RiseStanceRadius`, and every point 0.003 m from it along each axis, is in its leg's hard region on the default map, so the planner never holds the rise. |
| `GivenDefaultWalkingParameters_WhenReadingTheRiseWidth_ThenItLiesInsideTheStanceWidthRange` | `RiseStanceRadius` lies inside `WalkingParameters.StanceWidthRange`, so the planner walks it unclamped. |
| `GivenAPlannerThatTakesOverLongAfterTheStandingGoalIsSet_WhenStandUp_ThenTheBodyRisesOverRiseDuration` | The planner's first tick is held back 12 s after the standing goal is set, longer than the legs' regions take to build. The goal is then still due `RiseDuration` ahead, within a tick, because the stand-up renews it until the planner takes over, and the body reaches the standing lean in at least nine tenths of `RiseDuration`'s ticks (90 seen: the lean shift rate of 0.02 m/s sets the pace of the 0.09 m rise, so a goal already due rises just as slowly). |
| `GivenSittingEchoRobot_WhenTheFeetMoveToTheirHoverPointsInJointSpace_ThenNoTipDipsBelowItsSittingHeight` | Without the planner: from `Sitting`, 101 postures evenly between `Sitting` and the looked-up hover postures, as the joint driver turns each joint at a steady rate, keep every tip at or above its sitting height (within 0.0001 m), so the feet stay in the air while the belly carries the body. Prints each leg's lowest tip. |
| `GivenEchoRobotStandingWiderThanTheRiseWidth_WhenSitDown_ThenTheFeetStepToTheRiseWidthAndTheBodyLowersOverThemAndTheLegsSit` | Standing at 0.28 m, as after walking wide, with the tips checked on those footprints: the feet start off their rise footprints and first step to them, then no foot moves sideways while the body lowers and lands, the last tips hover `HoverDepth` below the mounts over the rise footprints, every leg ends at `Sitting`, and the planner is idle with no goal. |
| `GivenAStandUpStoppedBeforeThePlannerTookOver_WhenSitDown_ThenTheLegsSitAndNoGoalIsLeft` | With the tips still on their way to hover and the planner started and holding the standing goal, but still seeding while the tips are on their way, sitting down sets `Sitting` on every leg and leaves the planner idle with no goal. |
| `GivenEchoRobotThatStoodUpAndSatDown_WhenStandUp_ThenItStandsAgain` | After standing up and sitting down on the same planner, a second `StandUp` reaches the rise width and then the standing lean with every tip on its footprint, and no foot moves sideways while the body rises. |
| `GivenStandingUp_WhenCancelledWhileTheBodyRises_ThenStopsClearsTheGoalAndCanSitDown` | Cancelled once the planner has taken over and the body is more than 0.01 m below the standing lean, `StandUp` throws `OperationCanceledException` and clears the goal, the planner turns idle, and `SitDown` then sets `Sitting` on every leg. |
| `GivenAPlannerThatNeverTicks_WhenStandUp_ThenTimesOutWithTheStatus` | With the planner not started and a `FakeTimeProvider` advanced 1 s at a time, `StandUp` throws, within 10 simulated minutes, a `TimeoutException` naming the step the planner did not do (`take over`) and its applied lean. |

### `DefaultMaydayDirectMotionCommanderTests`

Checks that the default commander passes direct posture and tip commands to
an echo structure with the default map while its planner is idle, and refuses
them while it is not. File:
`DefaultMaydayDirectMotionCommanderTests.cs`.

| Test | What it checks |
|---|---|
| `GivenEchoStructure_WhenSetOnePostureForAllLegs_ThenEveryLegTakesIt` | `SetPosture` with one leg posture sets it on all six legs. |
| `GivenEchoStructure_WhenSetAPosturePerLeg_ThenEachLegTakesItsOwn` | `SetPosture` with a structure posture sets each leg's own posture. |
| `GivenTipPositionsOfAnotherPosture_WhenSetTipPositionsForLegs_ThenEveryTipMovesThere` | From `Standing`, `SetTipPositionsForLegs` with the tip positions of `StandingWide` moves every tip there, within 1 cm (the default map's resolution). |
| `GivenEchoStructure_WhenMoveTipPositions_ThenThrowsNotSupported` | `MoveTipPositions` throws `NotSupportedException`. |
| `GivenPlannerWithAGoal_WhenCommand_ThenRefusesAndLeavesTheLegs` (theory: one posture, a posture per leg, tip positions, tip offsets) | With a goal set on the planner, each command throws `InvalidOperationException` and every leg keeps `Standing`. |

### `StepByStepLearningMaydayDirectMotionCommanderTests`

Checks that the learning commander moves tips with the postures its network
predicts, on an echo structure with a stand-in network that always predicts
one posture. File: `StepByStepLearningMaydayDirectMotionCommanderTests.cs`.

| Test | What it checks |
|---|---|
| `GivenNetworkPredictingOnePosture_WhenMoveTipPositions_ThenEveryLegTakesThePrediction` | `MoveTipPositions` asks the network once per leg and sets the predicted posture on every leg, within float rounding; it blocks 1 s. |
| `GivenPlannerWithAGoal_WhenMoveTipPositions_ThenRefusesWithoutAskingTheNetwork` | With a goal set on the planner, `MoveTipPositions` throws `InvalidOperationException` before asking the network. |

### `LeanManualTests`

Tilts and turns Mayday's body about one axis at a time through
`TrackingMaydayMotionPlanner` with `ReachBudget.Measured`, in steps of 0.01 rev
up to 0.02 rev, within R0 (0.025 rev), and back: 0.01, 0.02, back through
the same angles to 0, then the same in the negative direction. File:
`LeanManualTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMeasuredBudget_WhenSteppingTheLeanAboutAnAxisOnEcho_ThenEveryGoalIsKeptAndCovered` (theory: roll, pitch, yaw) | The echo twin of the manual tests: from every tip on its footprint on an echo structure with the default map, for each step the planner keeps the goal unclamped (same instance), is ticked under a fake clock through the step's move and settle time, and every leg's tip target is covered by its map. It fails if the target ever exceeds the measured budget. |
| `GivenStandingRobot_WhenRollingStepByStep_ThenBodyRollsBothWays` (`[ManualRobotFact]`) | Rolling about X: the human confirms the left side rose for positive angles and the right side for negative ones. |
| `GivenStandingRobot_WhenPitchingStepByStep_ThenBodyPitchesBothWays` (`[ManualRobotFact]`) | Pitching about Y: the front dipped for positive angles and rose for negative ones. |
| `GivenStandingRobot_WhenYawingStepByStep_ThenBodyTurnsBothWays` (`[ManualRobotFact]`) | Yawing about Z: the body turned left (anticlockwise seen from above) for positive angles and right for negative ones. |

Each lean manual test starts the planner's tracking and stands Mayday up through
`StandUpSitDown`, as sway does: every foot through the air over its footprint,
then the planner raises the body over feet that stay put, after first working
out where each leg can reach (about 2 s, once per process). It then asks the
human to confirm Mayday stands still and level about 0.12 m above the floor.
It sets each step's goal over 2/3 s and waits 1/3 s more, a third of the other manual
tests' 2 s move and 1 s settle, and after each direction asks what the body
did, up to about 0.02 rev. It sits down through `StandUpSitDown`: the body
lowers over feet that stay put, the belly lands and the legs move through the
air to `Sitting`. The prompt window stays open throughout and shows each move
as it starts (`Standing up. …`, `Rolling to +0.01 rev.`, …,
`Done. Sitting down.`).

`AxisInput(Id, Axis)` is the twin's theory row.

### `WalkingManualTests`

Walks the real Mayday at a commanded twist through `TrackingMaydayMotionPlanner`
(MAY-121 Step 8, CUJ 6), through the moves of `WalkingSequence`: forward,
backward and to the left at 0.03 m/s and turning left in place at 0.02 rev/s,
10 s each, then stepping out to 1.2 times the default stance width and back. Its echo
twin is in `WalkingSequencePropertyTests`. File: `WalkingManualTests.cs`.

| Test | What it checks |
|---|---|
| `GivenStandingRobot_WhenWalkingEachWayAndChangingTheStanceWidth_ThenItMovesAsCommanded` (`[ManualRobotFact]`) | Stands up through `StandUpSitDown` as the lean manual tests do, and asks the human to confirm Mayday stands still and level, at the standing height, with 0.5 m of clear floor around it. Then for each move it sets the move's goal again every 0.2 s for 10 s, then the standing-still goal at the move's width for 8 s, tells the human the pose change the planner reckons, and asks whether Mayday went the expected way, about the expected distance (0.300 m) or angle (0.200 rev) within 30%, or to the new width without the body moving, without falling, dragging a foot or putting a foot under its body. It sits down through `StandUpSitDown`, also after a failure: the feet step to the rise width, then the body lowers and the belly lands. |

Helper: [Base](./Base/README.md).

## Invariants

- The extremes are found by a scan, not a binary search: a hard region need not
  be convex, so a ray can leave it and enter it again, and bisection can step
  over the gap. (On the 1/64 rev map, which had holes, coverage about
  (0, −1, −1)/√2 stopped at 0.047 rev and resumed from about 0.049 to
  0.051 rev.)
- Sampling is not proof: a lean between samples can still leave a hard region.
- The echo twins and the walking tests call `TickOnce` themselves: the
  planner's periodic scheduler cannot be stepped under fake time. The lean
  twins share the step sequence with the manual tests, and the walking twin
  shares `WalkingSequence` with the walking manual test, so a change to one
  changes both.
- The manual tests skip unless both `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` and
  `MAYDAY_HUMAN_IS_PRESENT` are `True` (`TestConfiguration`). They are not
  `[PhysicalRobotFact]`, so the pre-push gate never runs them unattended.
- In a `finally`, even after a failed assertion or a missing answer, a manual
  test first sits down through `StandUpSitDown` while the planner still ticks,
  then cancels tracking, waits 1 s for the loop to stop and cancels the joints'
  token; `using` disposes the `DynamixelJointFactory`. A sit-down that times
  out or is refused is written to the console, not thrown, so it does not hide
  the test's own failure, and the robot stays where it is.
- The stand-up that runs the planner's own loop on an `AcceleratedClock` asserts only
  that conditions are eventually met, with a 1 minute guard against a hung
  test.
- The run at the coverage-centred footprints (2026-12-19) gave the values
  `ReachBudget.Measured` holds: smallest rotation 0.0426 rev about the yaw
  axis, smallest shift 4.70 cm along (±1, ±1, −1)/√3, each less 1/64 m;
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
  robot: standing up through `StandUpSitDown` (about 8 s), 12 steps of 1 s
  each, then sitting down (about 10 s), about half a minute per axis for the
  lean tests; the walking test walks six moves of 18 s each, about three minutes
  with the questions. The first test in a process waits about 2 s more while
  the planner works out where each leg can reach. The planner logs a console
  line for any clamped goal. Each question opens a PowerShell prompt window (`ConsoleWindowHumanPrompt`, Windows only,
  10 minute timeout).

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain.MotionPlanning" --logger "console;verbosity=detailed"`.
  Together the walking tests take about 20 s in Debug, side by side, and the
  stand-up and sit-down tests after them about 4 s. This includes the `Tier=Manual` tests,
  which move the robot and need a person at it: run them only after the
  operator confirms the robot, port and conditions.
