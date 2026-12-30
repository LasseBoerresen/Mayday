# Mayday.Behaviors internals unit tests

## Overview

Unit tests for `KeyboardMotion`, `KeyboardPanel`, `SwayStep` and `SwayGoals` of
[Mayday.Behaviors.Internal](../../../../Mayday/Behaviors/Internal/README.md)
(namespace `MaydayTests.Unit.Behaviors.Internal`). No planner, scheduler,
clock or robot.

## Interface

### `KeyboardMotionTests`

Pins what each key does. File: `KeyboardMotionTests.cs`.

| Test | What it checks |
|---|---|
| `GivenStandingStill_WhenPress_ThenTheMotionChangesOneStep` (theory: every movement key) | One press changes only its part of `Motion.StandingStill`, by one step in the right direction. |
| `GivenStandingStill_WhenPressATiltKey_ThenTheBodysSideOnThatSideGoesDown` (theory: `I`, `K`, `J`, `L`) | The front, back, left or right side goes down. |
| `GivenKeysHeldDown_WhenPress_ThenTheTwistStopsAtTheFastestMaydayWalksAndTurns` | 20 presses of a key stop at the maximum speed or turn rate. |
| `GivenWalkingForwardAtFullSpeed_WhenPressSideways_ThenTheWalkTurnsThatWayAtTheSameSpeed` | Forward and sideways speed share the maximum speed. |
| `GivenThreeSteps_WhenPressTheOppositeKeyThreeTimes_ThenTheTwistIsExactlyZero` (theory: each pair) | Stepping back down leaves no rounding residue. |
| `GivenWalkingLeanedAndWide_WhenPressSpace_ThenOnlyTheTwistIsCleared` | Lean and stance width are kept. |
| `GivenWalkingLeanedAndWide_WhenPressC_ThenOnlyTheTwistIsKept` | Lean and stance width return to standing. |
| `GivenWalking_WhenPressG_ThenSitsWithoutATwistAndTheNextPressStandsStill` | `G` toggles between sitting and standing; `W` while sitting does nothing. |
| `GivenWalking_WhenLoweringStepByStep_ThenTheBodyGetsDownToSittingAndTheTwistIsClearedOnceLow` | `F` alone gets a tilted, walking body down to sitting. |
| `GivenAnyKeysInAnyOrder_WhenPress_ThenThePlannerNeverHasToClampTheMotion` | 5,000 seeded random presses never leave the reach budget, the stance width range or the speed limits. |
| `GivenAKeyWithoutABinding_WhenPress_ThenNone`, `GivenTheBindings_WhenListed_ThenEachKeyIsBoundOnceAndQuittingHasItsOwnKey` | Unbound keys do nothing, and no key is bound twice. |

### `KeyboardPanelTests`

Pins what a person driving sees. File: `KeyboardPanelTests.cs`; it prints the
picture to the test output.

| Test | What it checks |
|---|---|
| `GivenThePicture_WhenRead_ThenEveryKeyThatDoesSomethingIsInItOnceAndNoOther` | Every bound key and the quit key are drawn, once, and no unbound one. |
| `GivenWalkingSlowerThanAskedFor_WhenDraw_ThenShowsBothSpeedsBesideTheArrowsInUse` | The speeds and height now stand before those asked for, beside the arrows in use only, rounded to 0.001 without a negative zero. |
| `GivenStandingStillWhereAskedTo_WhenDraw_ThenShowsOnlyTheHeightTheStanceAndTheNose` | No other numbers, and each of these a single one. |
| `GivenThePlannerHasNotTakenOver_WhenDraw_ThenShowsNoHeightNow` | The height now is a dash before there is one. |
| `GivenEveryArrowInUse_WhenDraw_ThenTheNumbersCoverNeitherEachOtherNorThePictureAndItFitsATerminal` (walk and lean, each both ways) | The longest numbers fit beside their arrows and apart from each other, in at most 29 ASCII lines of at most 80 characters. |
| `GivenOneKeyPressed_WhenDraw_ThenItsArrowShowsTheChange` (16 keys) | One press of a key that walks, shifts, tilts or twists shows its step beside that key's own arrow. |
| `GivenOneKeyPressed_WhenDrawWithoutTheArrowsInUse_ThenOnlyTheArrowAtThatKeyIsLeftOut` (18 keys), `GivenStandingStillWhereAskedTo_WhenDrawWithoutTheArrowsInUse_ThenNothingIsLeftOut` | While blinked off, the whole arrow in use is blank and nothing else. |
| `GivenWalkingForward_WhenDraw_ThenTheForwardArrowIsColoredOnlyWhileItIsShown` | The arrow in use is highlighted, but not its blanks. |
| `GivenEveryBoundKeyFilled_WhenDraw_ThenEachKeysOwnNameIsFilledAndAnUnboundKeyIsIgnored` | Each key's highlight covers exactly its name. |

### `SwayStepTests`

Pins how the sway draws its random targets. File: `SwayStepTests.cs`. The
tests use their own budget (R0 = 0.05 rev, T0 = 4 cm, centre off the origin),
not the measured one, to show the targets follow the budget they are given.

| Test | What it checks |
|---|---|
| `GivenSeededRandom_WhenRandomTarget_ThenTargetsStayWithinTheBudgetAndFillItToItsEdge` | 1,000 targets with seed 8: none uses more than the budget, every rotation is unit length, on average they use more than 0.8 of it, and some shift alone or rotation alone goes beyond 0.75 of its limit. |
| `GivenTwoGeneratorsWithTheSameSeed_WhenRandomTarget_ThenTheyDrawTheSameTargets` | Two generators seeded alike draw the same ten targets. |
| `GivenSeededRandom_WhenRandomBodyPose_ThenPosesStayOnTheGroundWithinTheSwayRangeAndFillItToItsEdge` | 1,000 body poses with seed 8: none uses more than the range of 3 cm and 0.02 rev, each is on the ground and turns about the vertical only, on average they use more than 0.7 of the range, some shift alone or turn alone goes beyond 0.75 of its limit, and some turn right. |
| `GivenSeededRandom_WhenRandomStanceRadius_ThenWidthsStayWithinTheirShareOfTheDefaultAndSpanIt` | 1,000 widths with seed 8 stay within 5% of the default and reach beyond 90% of that either way. |
| `GivenTwoGeneratorsWithTheSameSeed_WhenRandomBodyPoseAndStanceRadius_ThenTheyDrawTheSameValues` | Two generators seeded alike draw the same ten poses and widths. |
| `GivenPoseAndTarget_WhenTwistToward_ThenWalksTowardTheTargetInTheBodysFrame` (theory: at the target, ahead, to the right, ahead of a body turned a quarter left, turned left, turned right, scaled to the speed cap, scaled to the turn cap) | The twist is the gap in the body's frame over 1 s, scaled down as a whole to 2 cm/s and 0.01 rev/s, with no z, roll or pitch. |

### `SwayGoalsTests`

Pins when the sway draws a new target and what each goal holds. File:
`SwayGoalsTests.cs`. Uses `ReachBudget.Measured` and fixed times, no clock.

| Test | What it checks |
|---|---|
| `GivenNoTargetYet_WhenNext_ThenDrawsATargetArrivingOnePeriodLaterAndWalksTowardItsBodyPose` | The first call draws a target, and its goal arrives 5 s later with the target's lean and width, the twist toward its body pose, and a lean within the budget. |
| `GivenATarget_WhenNextWithinItsPeriod_ThenKeepsItsLeanWidthAndArrivalAndRenewsTheTwistFromTheNewPose` | Three renewals later, the target, lean, width and arrival are kept, the goal is issued now, and the twist is recomputed from the new pose. |
| `GivenATarget_WhenNextNearItsArrival_ThenDrawsTheNextTarget` (theory: at the arrival, half a renewal before) | A new, different target is drawn, arriving 5 s later. |
| `GivenATarget_WhenNextJustBeforeHalfARenewalBeforeItsArrival_ThenKeepsIt` | One tick of time earlier, the target is kept. |
| `GivenABodyThatFollowsTheTwistExactly_WhenSwayingAnHour_ThenItsPoseNeverLeavesTheSwayRange` | A body that moves at each goal's twist until the next renewal, for an hour of renewals with seed 166, stays within 3 cm and 0.02 rev of where it started, give or take rounding (1 µm, 1e-6 rev). |

## Invariants

- Seeded generators and fixed times only, so the tests are deterministic.

## Side Effects

- None.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Behaviors"`.
