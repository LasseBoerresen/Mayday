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

## Side Effects

- Loads the default posture map; prints to the test output.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain.MotionPlanning.Internal.Gait"`
