# Behaviors internals

## Overview

The types of `Mayday.Behaviors` that code outside the namespace must not use
(namespace `Mayday.Behaviors.Internal`): the pieces the behavior controllers
are built from. They are taken out of the controllers so they can be tested
without a planner, a scheduler or the robot.

## Interface

### `SwayStep`

How `SwayBehaviorController` picks its next lean goal. Static class.
File: `SwayStep.cs`.

| Member | What it does |
|---|---|
| `RandomTarget(random, budget)` | Draws a lean from `random`, uniform over all leans within `budget` (`budget.Of(lean)` at most 1): a shift from `budget.Center` and a rotation about a random axis. Most targets use more than 0.8 of the budget; the shift alone reaches up to `MaxShift`, the rotation alone up to `MaxRotation`. The same seed gives the same targets. |

`SwayBehaviorController` is the only user; it owns one unseeded `Random` and
passes `ReachBudget.Measured`.

## Invariants

- `RandomTarget` draws only from the given `Random`, never from `Xyz.Random`
  or `Q.Random`, which use their own unseeded generators.
- A lean is drawn as a point in six dimensions, its shift and its rotation
  vector (axis times angle) as shares of `MaxShift` and `MaxRotation`, by
  rejection from the cube around the budget: points outside are drawn again,
  so the rest are uniform within it. About one draw in seventy is kept.
- Every target is within the budget, with a unit-length rotation.

## Side Effects

- None. `RandomTarget` advances the given generator.

## Verification

- Unit tests: [Unit/Behaviors/Internal](../../../MaydayTests/Unit/Behaviors/Internal/README.md),
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Behaviors"`.
