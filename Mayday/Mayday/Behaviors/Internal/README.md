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
| `Next(previousGoal, swayAmount)` | Adds `swayAmount` to the previous goal's lean, then moves the lean halfway (`InDirectionTo`, factor 0.5) back to `Motion.StandingStill.Lean`. Twist and stance radius stay. |
| `RandomAmount(random, maxShift, maxRotation)` | Draws a sway amount from `random`: a shift with each coordinate between −`maxShift` and +`maxShift`, and a rotation about a random unit axis by an angle between −`maxRotation` and +`maxRotation`. The same seed gives the same draws. |

`SwayBehaviorController` is the only user; it owns one unseeded `Random`.

## Invariants

- `RandomAmount` draws only from the given `Random`, never from
  `Xyz.Random` or `Q.Random`, which use their own unseeded generators. Its
  axis draw repeats the rejection sampling in `Q.Random`, so the direction is
  uniform.
- Pulling back halfway after adding the sway keeps the goals around standing
  still: the sway never adds up without bound.

## Side Effects

- None. `RandomAmount` advances the given generator.

## Verification

- Unit tests: [Unit/Behaviors/Internal](../../../MaydayTests/Unit/Behaviors/Internal/README.md),
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Behaviors"`.
