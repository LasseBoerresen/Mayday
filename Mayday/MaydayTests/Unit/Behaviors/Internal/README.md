# Mayday.Behaviors internals unit tests

## Overview

Unit tests for `SwayStep` of
[Mayday.Behaviors.Internal](../../../../Mayday/Behaviors/Internal/README.md)
(namespace `MaydayTests.Unit.Behaviors.Internal`). Pure functions: no planner,
scheduler or robot.

## Interface

### `SwayStepTests`

Pins how the sway picks its next goal, translation only. File:
`SwayStepTests.cs`.

| Test | What it checks |
|---|---|
| `GivenShiftedGoal_WhenNext_ThenAddsTheSwayAndMovesHalfwayToStandingStill` (theory, 3 rows) | From a shifted goal, `Next` adds the sway shift and then moves halfway back to standing still: with no sway, with a sway added before the pull, and from standing still. Rotation stays none; twist and stance radius stay. |
| `GivenSeededRandomAndNoRotation_WhenRandomAmount_ThenShiftsFillTheCubeWithoutRotation` | 1,000 draws with seed 8 and a 7 cm limit: every coordinate within ±7 cm, some draws near a corner of the cube (both X and Y beyond 6.5 cm), and no rotation. |
| `GivenTwoGeneratorsWithTheSameSeed_WhenRandomAmount_ThenTheyDrawTheSameAmounts` | Two generators seeded alike draw the same ten amounts. |

`NextInput(Id, PreviousShift, SwayShift, ExpectedShift)` is the theory row;
shifts are from `Motion.StandingStill`'s lean.

## Invariants

- Seeded generators only, so the tests are deterministic.

## Side Effects

- None.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Behaviors"`.
