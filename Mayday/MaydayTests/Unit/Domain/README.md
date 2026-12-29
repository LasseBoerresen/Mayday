# Mayday.Domain unit tests

## Overview

Unit tests for the root types of [Mayday.Domain](../../../Mayday/Domain/README.md)
(namespace `MaydayTests.Unit.Domain`): the
structure, legs, leg factory and posture maps. Legs run on echo joints, fakes
or Moq mocks, never on hardware.

## Interface

Subdirectories:

| Directory | What it tests |
|---|---|
| [Components](./Components/README.md) | `Thorax.Origin`, and `ViewedFrom` a leg. |
| [MotionPlanning](./MotionPlanning/README.md) | `Stance` footprint and tip geometry. |

### `DefaultMaydayStructureTests`

Checks how `DefaultMaydayStructure` is assembled, passes postures to its six
legs, and answers the commanded queries.
File: `DefaultMaydayStructureTests.cs`.

| Test | What it checks |
|---|---|
| `GivenSixUniqueLegs_WhenCreateMaydayRobot_ThenSucceeds` | A `DefaultMaydayStructure` can be built from a thorax link and six `MaydayLeg`s. |
| `GivenMaydayRobotWithMockLegs_WhenSetPosture_ThenCallsSetPostureOnAllLegs` | `SetPostureForAllLegs` calls `MaydayLeg.SetPosture` once on each of six mocked legs with the same timed posture. |
| `GivenMaydayStructure_WhenGetTransformsOfCoxaMotors_ThenReturnsCorrectTransformsInThoraxFrame` | On `MaydayStructureFactory.CreateEcho()`, `GetTransformsOf(LinkName.CoxaMotor)` equals `Thorax.TransformFor` for each leg. |
| `GivenLegsLaggingBehindTheirGoals_WhenGetCommandedPostures_ThenAreTheGoalsTimedByTheLatestGoal` | On legs of `FakeJoint`s that measure `Sitting` but were given other goals, `GetCommandedPostures()` returns the goals, timed by the latest arrival and issue times, which belong to neither the first nor the last leg. |
| `GivenLegsLaggingBehindTheirGoals_WhenGetCommandedTipPositions_ThenAreTheTipsOfTheGoalPostures` | On the same legs, `GetCommandedTipPositions()` equals, within 1 µm, the tips of an echo structure in the goal postures, more than 1 cm from the tips of the measured postures, with the latest arrival and issue times. |

| Helper | What it does |
|---|---|
| `RecordingLegPostureByPositionMap` (nested, private) | A `LegPostureByPositionMap` that records every requested tip position and returns the current posture, and covers every position. Lets the stance tests check geometry without a populated map. |
| `CreateStructureOfLegsLaggingAtSittingBehindGoals(goals)` (private static) | Six legs of `FakeJoint`s measuring `MaydayLegPosture.Sitting`, each given its goal from `LaggingLegGoals`. |
| `TipPositionsOfEchoStructureIn(postures)` (private static) | The tip positions of a fresh echo structure set to the postures. |

### `LegPostureByPositionMapDictImplConsoleTests`

Checks what the posture map prints, in the `ConsoleCollection`, which runs alone because its tests capture the
console. File: `LegPostureByPositionMapDictImplConsoleTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMapOfOneCell_WhenGetForItsCentre_ThenPrintsNoMiss` | On the centre of the only mapped cell, `GetFor` prints no `No leg posture` miss: it looks up none of the 26 equally near, unmapped neighbours. |
| `GivenMapOfOneCell_WhenGetForAnUnmappedCell_ThenPrintsAMiss` | For a tip in an unmapped cell, `GetFor` prints the miss, so the capture sees it. |

### `LegPostureByPositionMapDictImplTests`

Checks the neutral posture map, which tip positions a map covers, how a new map is
built, and that the
echo structure can be built.
File: `LegPostureByPositionMapDictImplTests.cs`.

| Test | What it checks |
|---|---|
| `GivenNeutralMap_WhenGetForOrigin_ThenReturnsNeutralPosture` | `LegPostureByPositionMapDictImpl.CreateNeutral()` returns `MaydayLegPosture.Neutral` for `Xyz.Zero`. |
| `GivenTwoMapsOfTheSameDictionary_WhenCompared_ThenAreEqual` | Two maps built from one dictionary are equal, with the same hash code, and differ from the neutral map. |
| `GivenNeutralMap_WhenGetForUnmappedPosition_ThenFallsBackToCurrentPosture` | For an unmapped position the map returns the current posture. |
| `GivenMappedCells_WhenCovers_ThenTrueOnlyWhenCellAndBlendNeighbourAreMapped` | Theory, 6 rows: for a tip 0.3 cells along +x from the origin cell, `Covers` is true only when both the origin cell and the +x cell it blends with are mapped; false with the cell missing, the neighbour missing, or only the −x cell mapped. For a tip on the origin cell's centre, true with only that cell mapped, false with it unmapped. |
| `GivenCoarseStep_WhenBuildNew_ThenNoCellHoldsTwoPosturesThatReachItTheSameWay` | `BuildNew` at 1/16 rev keeps no two postures in a cell within 0.05 rev in every joint. |
| `GivenHalfTheStep_WhenBuildNew_ThenKeepsEveryCellOfTheCoarserMapAndFillsMore` | `BuildNew` at 1/32 rev holds every cell of the 1/16 rev map, and more. |
| `GivenEchoLegFactory_WhenCreateEchoStructure_ThenSucceeds` | `MaydayStructureFactory.CreateEcho()` does not throw. |

### `MaydayStructureSetTests`

Checks how `MaydayStructureSet<T>` finds and lists its six values. File:
`MaydayStructureSetTests.cs`.

| Test | What it checks |
|---|---|
| `GivenAValuePerLeg_WhenIndexedByEachLegId_ThenIsThatLegsValue` | The indexer gives each of the six legs its own value. |
| `GivenAnIdOfNoLeg_WhenIndexed_ThenThrowsKeyNotFoundException` | An id with a side that does not exist throws. |
| `GivenAValuePerLeg_WhenEnumeratedAndMapped_ThenKeepsTheOrderOfToLegDictAndEveryLegsValue` | Enumerating lists the values in the order of `ToLegDict`, and `Map` keeps each leg's value. |

### `MaydayLegTests`

Checks `MaydayLeg` postures and link transforms, and the joint ids
`MaydayLegFactory` assigns.
File: `MaydayLegTests.cs`.

| Test | What it checks |
|---|---|
| `GivenLegWithFakeJointsOfAngle_WhenGetPosture_ThenReturnPostureWithThose` | Theory, 3 rows: `GetPosture()` returns the angles of the leg's `FakeJoint`s. |
| `GivenJointGoalsAwayFromMeasuredAngles_WhenGetGoalPosture_ThenReturnsGoalsTimedByTheLatestGoal` | With `FakeJoint`s measuring `Sitting` and given goals with different times, `GetGoalPosture()` returns the goals, timed by the latest arrival and the latest issue time. |
| `GivenGoalPostureAwayFromMeasured_WhenMoveTipPositionTo_ThenLooksUpClosestToTheGoalPosture` | With `FakeJoint`s measuring `Sitting` and given another goal, `MoveTipPositionTo` asks a `Mock<LegPostureByPositionMap>`'s `GetFor` for the target with the goal posture as the current one. |
| `GivenLeg_WhenSetPosture_ThenSetsJointsWithAngleGoals` | Theory, 3 rows: `SetPosture` calls `Joint.SetAngleGoal` once per joint with the posture's goal angles. |
| `GivenLegIdLeftFront_WhenCreateLegWithId_ThenCallsJointFactoryWithIds1And2And3` | `MaydayLegFactory.CreateLeg(LeftFront)` asks the `JointFactory` for joint ids 1, 2 and 3. |
| `GivenLegIdRightBack_WhenCreateLegWithId_ThenCallsJointFactoryWithIds16And17And18` | `CreateLeg(RightBack)` asks for joint ids 16, 17 and 18. |
| `GivenMockJointFactory_WhenCreateAll_ThenReturns6Legs` | `CreateAll()` returns six legs. |
| `GivenQuarterRevolutionStep_WhenApplyForJointAngleRanges_ThenVisitsGridInsideDefaultJointLimits` | With a 0.25 rev step, `ApplyForJointAngleRanges` visits 16 postures, starting at the minimum of each joint in `JointLimits.Defaults` and staying inside the limits. |
| `GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected` | Theory, 7 links: the left center echo leg's link transforms at zero joints, data from `TestObjectFactory`. |
| `GivenLegWithJointsAtZeroButFirstAt0_25_WhenGetLinkTransform_ThenReturnsExpected` | Theory, 7 links: transforms with the coxa at 0.25 revolutions. |
| `GivenStraightLeg__WhenGetLinkTransform__ThenReturnsExpected` | Theory, 7 links: transforms in `MaydayLegPosture.Straight`. |
| `GivenLegWithJointsAtZeroButFemurAt0_0625_WhenGetLinkTransform_ThenReturnsExpected` | Theory, 4 links (coxa motor to femur): transforms with the femur at 0.0625 revolutions. The later links are commented out. |

| Helper | What it does |
|---|---|
| `CreateEchoMaydayLegFactoryWithJointsAt(jointState)` (internal static) | A `MaydayLegFactory` of `EchoJointFactory` joints and the neutral map. Ignores `jointState`. |

### `MirroredInYLegPostureByPositionMapTests`

Checks that the mirrored map looks up, and checks coverage of, the mirror
image of a tip position.
File: `MirroredInYLegPostureByPositionMapTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMap_WhenGetForTipPosition_ThenReturnsMapsPostureForPositionMirroredInY` | `MirroredInYLegPostureByPositionMap.GetFor` asks the wrapped (mocked) map for the position with Y negated and the same current posture, and returns its answer. |
| `GivenMapCoveringAPosition_WhenCoversItsMirrorInY_ThenTrue` | `Covers` asks the wrapped (mocked) map about the position with Y negated: an unmirrored lookup would get the mock's default, false. |
| `GivenLeftLegMap_WhenForLeg_ThenLeftLegsGetItAndRightLegsItsMirror` | Theory, 6 legs: `ForLeg` returns the left-leg map itself for a left leg, and for a right leg a map that looks up the mirror in Y. |

## Invariants

- Apart from the two stance tests, which use `RecordingLegPostureByPositionMap`,
  legs built here use `MaydayTests.Integration.Domain.Base.TestObjectMother.LegPostureByPositionMap`,
  which is `LegPostureByPositionMapDictImpl.CreateNeutral()`: one mapping at the
  origin, because an empty map throws `EmptyMapException`. Other positions fall
  back to the current posture, so these tests must not rely on a posture looked
  up away from the origin.
- `MaydayStructureFactory.CreateEcho()` also uses the neutral map
  (`MaydayLegFactory.NewEchoLegFactory`). The default map from
  `DefaultLegPostureByPositionMap.json` is not loaded here.
- Hardware-free: joints come from `EchoJointFactory`, `FakeJoint`
  (`MaydayTests.Unit.Base`), `TestObjectFactory.CreateMockJoint()` or
  `Mock<JointFactory>`. No physical, manual or quarantined tests.
- Postures are passed as `Timed<…>.Passed(…)`, so no clock is involved.
- Transforms are compared with `TestObjectFactory.AssertTransformEqual`
  (0.01 m, 0.01 revolution tolerance) unless a test passes its own precision.
- `MaydayLegTests` theories use positional `TheoryData<string, …>` rows with a
  string test id, not the nested `TestInput` record the test guidance asks for.

## Side Effects

- Console: a lookup of an unmapped cell in `LegPostureByPositionMapDictImpl`
  writes `No leg posture for cell position …, using current` to standard
  output (for example in
  `GivenNeutralMap_WhenGetForUnmappedPosition_ThenFallsBackToCurrentPosture`).
- `MaydayLegTests` writes each theory's test id to `ITestOutputHelper`.
- No files, hardware or user secrets.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Domain"`
  (includes the `Components` and `MotionPlanning` subdirectories).
