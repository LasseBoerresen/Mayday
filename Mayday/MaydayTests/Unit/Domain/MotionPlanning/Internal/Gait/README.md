# Mayday walking core building block unit tests

## Overview

Unit tests of the walking core's building blocks in
[Mayday.Domain.MotionPlanning.Internal.Gait](../../../../../../Mayday/Domain/MotionPlanning/Internal/Gait/README.md)
(namespace `MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait`). Pure
values in, values out: no clock, legs or real posture map. `LegRegions` and
`PostureMapLegReach` run against fakes of `LegReach` and the posture map.

## Interface

### `MinimumJerkTests`

| Test | What it checks |
|---|---|
| `GivenMotion_WhenSampleAtItsEnds_ThenMatchesStartAndRestsAtEnd` (theory) | The start state at zero and the end at rest at the duration, from rest and from a moving start. |
| `GivenMotionFromRest_WhenSampleHalfway_ThenSpeedPeaksAt15Over8OfAverage` | The halfway speed. |
| `GivenMotion_WhenRePlannedFromASampledState_ThenStateIsContinuous` | A re-plan from a sampled state starts with that state. |
| `GivenMotion_WhenSampleBeforeStartOrAfterEnd_ThenIsStartOrEndAtRest` | Samples outside the duration. |
| `GivenAtRest_WhenSample_ThenIsThatPositionAtRest` | `AtRest`. |
| `GivenNonPositiveDuration_WhenFrom_ThenThrows` | Zero and negative durations. |

## Invariants

- Tolerances are tight (1e-9 or below) where the result is exact algebra, and
  stated beside the assertion where it is not.

## Side Effects

- None.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait"`
