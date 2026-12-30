# Mayday walking core unit tests

## Overview

Unit tests of the walking core and its building blocks in
[Mayday.Domain.MotionPlanning.Internal.Gait](../../../../../../Mayday/Domain/MotionPlanning/Internal/Gait/README.md)
(namespace `MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait`). Pure
values in, values out: no clock, legs or real posture map. `WalkingCore`,
`LegRegions` and `PostureMapLegReach` run against fakes of `LegReach` and the
posture map.

## Interface

### `WalkingCoreTests`

On the fake reach `Base/GaitReach` (a box in each leg's frame around its
footprint, whose postures turn the coxa and tibia one revolution per metre the
tip moves sideways and up); one 50 ms tick per call.

| Test | What it checks |
|---|---|
| `GivenStandingAtTheFootprintsWithoutAGoal_WhenNext_ThenIsIdleAndSendsTheTipsWhereTheyStand` | Idle, the targets are the standing tips, every leg grounded and unblocked, six lookups. |
| `GivenStandingWithoutAGoal_WhenNext_ThenNoWidthIsApplied` | Without a goal no stance width is applied or reported clamped. |
| `GivenGoalWidth_WhenTickingAtZeroTwist_ThenTheWidthIsClampedToTheRangeAndTheFeetStepToItsFootprints` (theory: inside, below, above the range) | A width inside `StanceWidthRange` is applied as given; one outside it is applied at the nearest end and reported clamped, every tick; after 10 s every foot stands at the applied width's footprint. |
| `GivenGoal_WhenRampedUp_ThenTheTwistIsCappedKeepingItsDirectionAndCurvature` (theory) | A slow twist is kept; one past `MaxSpeed` or `MaxTurnRate` is scaled down as a whole, keeping its direction and curvature, and reported clamped. |
| `GivenAFootThatCannotLiftNearItsHardRegionsEdge_WhenWalking_ThenTheBodySlowsByItsRoomAndNamesIt` | A foot held down by a swinging neighbour near its edge slows the body to a factor between 0 and 1 and is the limiting leg. |
| `GivenTwoNeighboursAwayFromHome_WhenNext_ThenTheMoreUrgentLiftsAndTheOtherWaits` (theory) | The farther foot lifts first, on a tie the first in ring order; it swings to its footprint and its neighbour reports `Neighbour`. |
| `GivenThreeFeetAwayFromHomeNoTwoNeighbours_WhenNext_ThenTheTwoMostUrgentLiftAndTheThirdWaits` | Two legs lift; the third reports `LegsInAir`. |
| `GivenAFootAwayFromHome_WhenNext_ThenItLiftsOnlyIfTheOthersHoldTheRobotWithTheMargin` (theory) | With a large stability margin a front foot is refused with `Stability`, a centre foot lifts. |
| `GivenEveryFootAwayFromHome_WhenTickingAtZeroTwist_ThenTheyStepHomeAFewAtATimeNeverNeighboursAndStand` | Settling: at most `MaxLegsInAir` in the air, never neighbours, two at once at some tick, and after 10 s every foot grounded on its footprint; not idle while the goal stands. |
| `GivenALegInTheAirAndAnotherAwayFromHome_WhenTheGoalIsCleared_ThenTheSwingLandsNoLegLiftsAndThePlannerTurnsIdle` | Without a goal the swing lands where it was going, no other leg lifts, and idle comes only after the landing. |
| `GivenAFootOutsideItsHardRegion_WhenTickingAtZeroTwist_ThenItIsFlaggedUntilItStepsInAndNeverLeavesAgain` | It lifts, `OutsideHardRegion` is set for that leg only until its swing enters the region, and it lands on its footprint. |
| `GivenAFootAndItsLandingPointOutsideItsHardRegion_WhenNext_ThenItCannotLift` | `SwingReach`. |
| `GivenAFootJustOutsideItsHardRegionWithinTheSettleToleranceOfHome_WhenNext_ThenItStepsIn` | It lifts although it is nearer home than `SettleTolerance`. |
| `GivenStanding_WhenTheGoalIsLowWithATwist_ThenTheFeetStepWiderAndTheBodySinksWithoutWalking` | The feet land at `LowStanceWidth`, the body does not move, the lean arrives. |
| `GivenALeanBelowTheLowWalkingHeight_WhenNext_ThenTheStanceWidensOnlyForAGoalThatMoves` (theory) | At least `LowStanceWidth` to walk or turn, the goal's width to stand still. |
| `GivenALowBody_WhenTheGoalRises_ThenTheFeetStayWideUntilItHasRisenAndThenStepToTheGoalsWidth` | The width follows the applied height, and the feet end on the goal's footprints. |
| `GivenAFootWhereItCannotReachUnderALowGoal_WhenTicking_ThenTheBodyWaitsAtTheLowBodyHeightUntilItHasSteppedIn` | The lean stays at or above `LowBodyHeight` until every foot stands in reach at the goal. |
| `GivenAFootHeldInTheAirOverItsFootprint_WhenTheGoalLeans_ThenItStepsDownBeforeTheLeanMoves` | The lean is held until the foot lifts, and the foot lands on the ground. |
| `GivenJointSpeedLimit_WhenAFootLifts_ThenItsSwingIsLengthenedAsNeeded` (theory) | The nominal swing for fast joints, a longer one up to the longest for slower joints, and no lift (`SwingJointSpeed`) when even the longest is too fast. |
| `GivenRoomAndJointSpeed_WhenAFootLifts_ThenItRisesAsHighAsTheyAllow` (theory) | `LiftHeight` with room and fast joints; lower under a low body, or when a higher swing would take much longer. |
| `GivenLittleRoomBehindAFootprint_WhenTheFootSteps_ThenItLandsMoreThanHalfAStepAheadOfIt` | The whole step fits although the room past the footprint is under half a step. |
| `GivenANeighbouringLegInTheWay_WhenNext_ThenTheStepIsShortenedOrWaits` (theory) | The whole step past a leg far enough away, three quarters of it past a nearer one, and no lift (`LegClearance`) past one nearer still. |
| `GivenAFootRisingAtItsFastest_WhenTheGoalSinksTheBody_ThenTheLeanWaitsIfAJointWouldTurnTooFast` (theory) | The lean is held when the swing alone already needs the joint speed limit, and moves when it needs half. |
| `GivenASwingThatOnlyKeepsInReachBetweenTicks_WhenItIsLengthened_ThenItIsInReachAtEveryTick` | A lengthened swing is checked for reach at its own ticks, not at those of the nominal one. |
| `GivenASwingAimedAwayFromItsLandingPoint_WhenNext_ThenItIsReAimedThere` | Re-aim to the new landing point at the same duration. |
| `GivenALandingPointTooNearAnotherLeg_WhenNext_ThenTheSwingIsNotReAimedThere` | A re-aim that would come within `LegClearance.Least` of a leg on the ground is refused. |
| `GivenEveryFootHomeAndTheBodyAtRest_WhenTheGoalLeans_ThenTheLeanMovesTowardItWithinTheRate` (theory) | The lean steps along its path to arrive in time, at most the shift rate, all the way when it arrives this tick; the tips follow the applied lean. |
| `GivenWalking_WhenTheGoalLeans_ThenTheLeanMovesTowardIt` | While walking, the lean moves toward a 1 cm goal without moving away, past 5 mm within 3 s. |
| `GivenAFootAtTheEdgeOfItsHardRegion_WhenTheGoalLeansItOut_ThenTheLeanIsHeldAndReported` | The lean is held and `LeanHeld` reported. |
| `GivenStanding_WhenNext_ThenEachLegKeepsThePostureTheReachGivesItsTarget` | Each leg's last commanded posture is the lookup of its target. |

### `LegClearanceTests`

| Test | What it checks |
|---|---|
| `GivenTwoLegs_WhenBetween_ThenIsTheLeastDistanceBetweenTheirLines` (theory) | Side by side, a foot beside the other leg, crossing, a raised foot, and mounts moved by the lean; the same either way round. |

### `LeanLimiterTests`

On `Base/GaitReach`'s regions, every foot on its footprint.

| Test | What it checks |
|---|---|
| `GivenStandingOnTheFootprints_WhenNext_ThenTakesTheStepTowardTheGoal` | Nothing holds the step. |
| `GivenNothingLimits_WhenTickedUntilTheGoalIsDue_ThenArrivesAtTheGoalAtItsArrivalTime` | Arrival on time. |
| `GivenAGoalDueAlready_WhenStepping_ThenEndsExactlyAtTheGoal` | From a tilted lean at 60 heights above and below, the lean ends equal to the goal, without a rounding error that would leave it below the low body height. |
| `GivenTheLeanAtItsGoal_WhenNext_ThenStaysAndIsNotHeld` | No step is not a hold. |
| `GivenFootAtTheEdgeOfItsHardRegion_WhenTheLeanMovesItOut_ThenTheLeanIsHeld` (theory) | Held when a step takes a grounded foot or a swing sample out of its hard region; a step inward is applied. |
| `GivenMarginJustMetWithoutNextLegToLift_WhenLeanShifts_ThenOnlyAShiftTowardItsGapIsHeld` (theory) | The stability hold, without the next leg to lift. |
| `GivenMarginAlreadyShortWithoutNextLegToLift_WhenLeanShifts_ThenOnlyAShiftTowardItsGapIsHeld` (theory) | A lean already short of the margin may still move away from the edge. |
| `GivenTheMarginJustMetWithAllFeet_WhenTheLeanShiftsAndNoLegIsNextToLift_ThenItIsApplied` | Without a next leg every foot counts. |

### `SupportAreaTests`, `StabilityTests`

| Test | What it checks |
|---|---|
| `GivenFeet_WhenSignedDistance_ThenIsPositiveInsideAndNegativeOutside` (theory) | Inside, on the edge and outside a hull; fewer than three feet and feet in a line. |
| `GivenNoFeet_WhenSignedDistance_ThenIsNegativeInfinity` | No feet. |
| `GivenLeanAndCentreOfMassOffset_WhenCenterOfMass_ThenIsTheOffsetCarriedByTheLean` | The offset moves with the lean's shift and rotation. |
| `GivenBodyWalkingForward_WhenMarginOverSwing_ThenIsTheSmallestAlongIt` (theory) | The margin over a swing is its smallest sample. |
| `GivenLeanShiftedTowardAnEdge_WhenMarginOverSwing_ThenTheMarginShrinksByTheShift` | The lean moves the centre of mass. |

### `BodySpeedLimitTests`

| Test | What it checks |
|---|---|
| `GivenGroundedLegs_WhenFor_ThenTheLegWithTheLeastRoomSetsTheFactor` (theory) | The factor formula, its clamps, non-drifting legs and the limiting leg. |
| `GivenAFootNearItsEdge_WhenForAFasterTwist_ThenTheBodyStillStopsJustInTimeAndMovesNoSlower` (theory: 0.05, 0.2 and 1 m/s near the edge, and 0.08 m/s with room to walk so fast that braking takes longer than the shortest ramp) | The longest swing and the ramp to rest use up the foot's room but for the margin, whatever twist is commanded. |

### `MinimumJerkTests`

| Test | What it checks |
|---|---|
| `GivenMotion_WhenSampleAtItsEnds_ThenMatchesStartAndRestsAtEnd` (theory) | The start state at zero and the end at rest at the duration, from rest and from a moving start. |
| `GivenMotionFromRest_WhenSampleHalfway_ThenSpeedPeaksAt15Over8OfAverage` | The halfway speed. |
| `GivenMotion_WhenRePlannedFromASampledState_ThenStateIsContinuous` | A re-plan from a sampled state starts with that state. |
| `GivenMotion_WhenSampleBeforeStartOrAfterEnd_ThenIsStartOrEndAtRest` | Samples outside the duration. |
| `GivenAtRest_WhenSample_ThenIsThatPositionAtRest` | `AtRest`. |
| `GivenNonPositiveDuration_WhenFrom_ThenThrows` | Zero and negative durations. |

### `TwistRampTests`

| Test | What it checks |
|---|---|
| `GivenRestingRamp_WhenTargetSet_ThenPlanTakesTheLongestOfTheFloorAndEachAxis` (theory) | The duration: the 0.3 s floor, the linear change over 20 cm/s², the yaw change over 0.2 rev/s². |
| `GivenFixedTarget_WhenTickedPastTheDuration_ThenIsExactlyTheTargetWithZeroAcceleration` | No rounding leaves it short of the target. |
| `GivenWalkingAt5CmPerSecond_WhenTargetIsZero_ThenIsAtRestWithinTheRampPlusOneTick` | Stopping. |
| `GivenRestingRamp_WhenRampingToATarget_ThenNeverPassesIt` | No overshoot. |
| `GivenRampMidway_WhenTargetChanges_ThenTwistAccelerationAndJerkAreContinuous` | A changed target re-plans without a jump in twist, acceleration or jerk. |
| `GivenRampAtItsTarget_WhenNextWithTheSameTarget_ThenKeepsThePlan` | An unchanged target keeps the ramp. |
| `GivenRestingRamp_WhenRead_ThenIsAtRestAtZeroTwist` | `AtRest`. |

### `GroundMotionTests`

| Test | What it checks |
|---|---|
| `GivenPureTurn_WhenMoved_ThenKeepsTheDistanceFromTheOriginAndTurnsTheOtherWay` | A turn in place. |
| `GivenZeroYaw_WhenMoved_ThenMovesStraightBackAgainstTheTwist` | A straight walk. |
| `GivenTwist_WhenMovedOnceForOneSecond_ThenEqualsTwentyMovesOf50Ms` | One move equals many. |
| `GivenSixFeet_WhenMoved1200Ticks_ThenTheirDistancesStayWithin1Micrometre` | No drift of the feet's shape over a minute of ticks. |
| `GivenPointAndTwist_WhenDrift_ThenIsMinusVxMinusOmegaYAndVyPlusOmegaX` (theory) | The drift formula. |
| `GivenTurningTwist_WhenCentreOfRotation_ThenIsTheOnePointThatDoesNotDrift` | The centre of rotation. |
| `GivenStraightTwist_WhenMarch_ThenStepsAlongTheDriftEveryStep`, `GivenTurn_WhenMarch_ThenStaysOnItsCircleAtEqualSteps`, `GivenNoDrift_WhenMarch_ThenIsEmpty` | Marching. |
| `GivenTwist_WhenReversed_ThenMovingForwardThenReversedReturnsToTheStart` | `Reversed`. |

### `StepLengthTests`

| Test | What it checks |
|---|---|
| `GivenDriftSpeed_WhenFor_ThenFollowsTheCurveBetweenMinimumAndLongest` (theory) | No drift, the minimum, the curve, and the cap. |

### `SwingPathTests`

| Test | What it checks |
|---|---|
| `GivenSwing_WhenPositionAtItsEnds_ThenIsTheLiftAndLandingPointsOnTheGround` | The ends. |
| `GivenALiftAboveTheGround_WhenPositionAt_ThenItStartsThereRisesToTheHigherOfItAndTheLiftHeightAndLands` (theory: 0.01 m, 0.05 m) | A swing from above the ground starts at its height and lands on the ground, without a jump. |
| `GivenSwingInFlight_WhenPositionsFrom_ThenAreItsPositionsEveryIntervalThenItsLanding` | `PositionsFrom`. |
| `GivenSwing_WhenPositionHalfway_ThenIsAtTheChordsMiddleAtTheLiftHeight` | The peak. |
| `GivenDistanceAndDrift_WhenNominalDuration_ThenIsDistanceOverSwingSpeedClamped` (theory) | The nominal duration and its clamps. |
| `GivenSwing_WhenLengthened_ThenKeepsItsPointsOverTheLongerDuration` | `Lengthened`. |
| `GivenSwingInFlight_WhenReAimedAhead_ThenLandsThereAtTheSameDurationWithoutAJump` | A re-aim. |
| `GivenSwingInFlight_WhenReAimedBadly_ThenIsRefused` (theory), `GivenSwingInPlace_WhenReAimed_ThenIsRefused` | Refused re-aims. |

### `LeanFitTests`

| Test | What it checks |
|---|---|
| `GivenTipsOnAKnownPlane_WhenOf_ThenGivesItsLeanBack` (theory) | Height, roll and pitch of a lean are recovered from the tips it gives. |

### `WalkingStateTests`

| Test | What it checks |
|---|---|
| `GivenPositionsPosturesAndLean_WhenAllGrounded_ThenEveryLegIsGroundedThereAndTheRampIsAtRest` | `AllGrounded`. |
| `GivenState_WhenWithLeg_ThenReplacesOnlyThatLeg` | `WithLeg`. |
| `GivenSwingingLeg_WhenRead_ThenItsPositionAndProgressFollowItsSwing` | A swinging leg follows its swing. |

### `PostureMapLegReachTests`

| Test | What it checks |
|---|---|
| `GivenLeftLegMap_WhenPostureForARightLegsTip_ThenIsTheMapsPostureForTheMirroredTip` | A right leg looks up the mirrored tip, and `Covers` does too. |
| `GivenMapWithAFoldedAndAnUprightConfiguration_WhenPostureForFromAFoldedStart_ThenIsTheUprightOne` | A folded femur is never returned where an upright posture exists. |
| `GivenMapWithAnUprightConfiguration_WhenPostureFor_ThenIsTheOneClosestToTheStart` | Otherwise the lookup from the starting posture. |

### `LegRegionsTests`

On a fake reach covering a box in each leg's frame, with its femur folded
beyond x = 0.22 m (comment in the class).

| Test | What it checks |
|---|---|
| `GivenBoxReach_WhenAskedAboutAPoint_ThenAppliesTheFiltersAndErosion` (theory) | The outward filter at the cell and at the point, the femur filter, erosion, nearest-cell rounding, a cell the box ends inside (the half beyond the box is not covered), a cell the box covers only toward the cell above (in coverage though its centre is not covered), the grid's bounds and the per-leg grids. |
| `GivenBoxReach_WhenClearance_ThenIsTheDistanceToTheNearestCellOutside` (theory) | Clearance. |
| `GivenAHoleAtADiagonalNeighbour_WhenInHard_ThenTheCellIsCoveredButNotHard` | A cell whose points toward a missing diagonal neighbour are not covered stays in coverage but leaves the hard region. |
| `GivenReachOverlappingForEveryLeg_WhenBuild_ThenBothLegsCoverThePoint` | Coverages overlap. |
| `GivenFootInTheBox_WhenTravel_ThenIsHowFarItDriftsInsideTheRegion` (theory) | Soft and hard travel toward and away from the mount, without drift, and from outside the soft region. |
| `GivenThoraxShiftedTowardOrAwayFromTheLeg_WhenRemainingTravelTowardTheMount_ThenIsShorterOrLonger` | The lean moves the region. |
| `GivenFootprint_WhenMaxStep_ThenIsTheTravelBothWaysCapped` (theory) | `MaxStep`. |
| `GivenPostureMapReach_WhenForTwice_ThenBuildsOnceForThatMap` | The cache per map. |
| `GivenPostureMapReach_WhenForFromSeveralThreadsAtOnce_ThenBuildsOnceForThatMap` | Eight threads asking for one map's regions at once share one build: the map is asked exactly the questions of one build. |
| `GivenSurveySavedUnderTheBuildKey_WhenFor_ThenWorksTheRegionsOutOfItWithoutAskingTheMap` | `For` with a repo holding a box reach's survey under `BuildKey` gives the box's regions, asks the map nothing and stores nothing. |
| `GivenSurveySavedUnderAnotherKey_WhenFor_ThenBuildsAndSavesTheSurveyUnderTheBuildKey` | A survey saved under another key is ignored: `For` builds from the map, equal to a fresh `Build`, and stores the new survey under `BuildKey` once. |
| `GivenReachesThatDifferByAHole_WhenHasSameRegionsAs_ThenFalse` | `HasSameRegionsAs` tells the regions of different reaches apart. |
| `GivenCultureWithAnotherMinusSign_WhenBuildKey_ThenIsTheInvariantCulturesKey` | `BuildKey` is the same under every culture. |
| `GivenSurveyWithACellCentreOffTheGrid_WhenFrom_ThenThrowsArgumentException` (theory) | A cell centre between grid cells, or outside the box in x or z. |
| `GivenBoxReachWithCellsCoveredOnlyInPart_WhenBuild_ThenAsksForPosturesOnlyWhereTheReachCovers` | The build asks the reach for no posture at a tip it does not cover, such as the centres of the bottom cells the box ends 0.4 cells into. |

## Invariants

- Tolerances are tight (1e-9 or below) where the result is exact algebra, and
  stated beside the assertion where it is not.

## Side Effects

- None.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait"`
