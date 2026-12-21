# Mayday walking core integration tests

## Overview

Integration tests of the walking core's building blocks in
[Mayday.Domain.MotionPlanning.Internal.Gait](../../../../../../Mayday/Domain/MotionPlanning/Internal/Gait/README.md)
on the robot's default posture map (namespace
`MaydayTests.Integration.Domain.MotionPlanning.Internal.Gait`). No hardware.

## Interface

### `LegRegionsTests`

| Test | What it checks |
|---|---|
| `GivenDefaultMap_WhenStandingAtTheDiscCentres_ThenEveryLegHas3CmOfSoftTravelAlongEveryHeading` | At the centre of each leg's largest step disc on the default map, as `StepRoomTests` measures it ((±19.5, ±18.5) and (0, ±26.5) cm), and the standing lean, the soft travel walking toward and away from each of 8 headings is at least 3 cm, the room the foot-drift cap of Step 5c relies on. Prints the travel per leg and heading and the build time. |
| `GivenDefaultMapsRegionsSavedToAFile_WhenLoadedBack_ThenEveryLegsRegionsEqualAFreshBuild` | The default map's survey, from the regions the tests share, stored with `LegRegionsFileRepo` in a temporary directory, loaded back and worked out with `LegRegions.From`, gives regions equal to the fresh build in every leg's coverage, hard region and clearance. Prints the file size (about 1.4 MB) and the load time. |
| `GivenDefaultMap_WhenBuild_ThenAsksForNoPostureTheMapDoesNotCover` | Building the regions on the default map asks for no posture at a tip the map does not cover: before the fix, 2,370 such lookups per build each printed a "No leg posture for cell position" miss. Builds the regions afresh, about 12 s. |

### `SwingJointSpeedTests`

| Test | What it checks |
|---|---|
| `GivenFullStepAtEachFootprint_WhenSwungFor0_3To0_8Seconds_ThenTheLongestSwingTurnsSlowerThanTheShortest` | Swings each leg through a full step (`MaxStepLength` along x, centred on today's footprint, `LiftHeight` lift) in 0.3, 0.4, 0.5 and 0.8 s, looks the tips up every 50 ms through `PostureMapLegReach`, and prints each leg's fastest joint per duration beside the headroom of `JointLimits.Defaults.SpeedMax`, marking swings that leave coverage. Asserts only that the 0.8 s swing turns slower than the 0.3 s one. |
| `GivenFullStepAtEachFootprint_WhenSwungForTheLongestSwing_ThenNoJointTurnsFasterThanTheHeadroomOfTheLimit` | The same full step of each leg, swung for `MaxSwingDuration`: no joint turns faster than `JointSpeedHeadroom` of `JointLimits.Defaults.SpeedMax` between samples, so a full step from today's footprint has a swing within the limit. |

On the default map the 0.8 s swings peak at about 0.47 rev/s, against a
headroom of 0.8 rev/s: lookups move the posture in small jumps between the
postures kept per cell, and front and rear swings rise past the top of their
coverage (remarks in the class).

## Side Effects

- Loads the default posture map; prints to the test output; writes and
  deletes a temporary directory under the system's temporary path.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain.MotionPlanning.Internal.Gait"`
