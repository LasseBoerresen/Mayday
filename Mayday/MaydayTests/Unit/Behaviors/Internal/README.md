# Mayday.Behaviors internals unit tests

## Overview

Unit tests for `SwayStep` of
[Mayday.Behaviors.Internal](../../../../Mayday/Behaviors/Internal/README.md)
(namespace `MaydayTests.Unit.Behaviors.Internal`). Pure functions: no planner,
scheduler or robot.

## Interface

### `SwayStepTests`

Pins how the sway draws its random targets. File: `SwayStepTests.cs`. The
tests use their own budget (R0 = 0.05 rev, T0 = 4 cm, centre off the origin),
not the measured one, to show the targets follow the budget they are given.

| Test | What it checks |
|---|---|
| `GivenSeededRandom_WhenRandomTarget_ThenTargetsStayWithinTheBudgetAndFillItToItsEdge` | 1,000 targets with seed 8: none uses more than the budget, every rotation is unit length, on average they use more than 0.8 of it, and some shift alone or rotation alone goes beyond 0.75 of its limit. |
| `GivenTwoGeneratorsWithTheSameSeed_WhenRandomTarget_ThenTheyDrawTheSameTargets` | Two generators seeded alike draw the same ten targets. |

## Invariants

- Seeded generators only, so the tests are deterministic.

## Side Effects

- None.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Behaviors"`.
