# Behaviors internals

## Overview

The types of `Mayday.Behaviors` that code outside the namespace must not use
(namespace `Mayday.Behaviors.Internal`): the pieces the behavior controllers
are built from. Tests use them too, to drive the planner with the sway's
goals. They are taken out of the controllers so they can be tested
without a planner, a scheduler or the robot.

## Interface

### `SwayStep`

How the sway picks each part of its goal. Static class. File: `SwayStep.cs`.

| Member | What it does |
|---|---|
| `RandomTarget(random, budget)` | Draws a lean from `random`, uniform over all leans whose shares of `budget`'s shift and rotation add up to at most 1, never down to a sitting height: a shift from `budget.Center` and a rotation about a random axis. Most targets use more than 0.8 of the budget; the shift alone reaches up to `MaxShift`, the rotation alone up to `MaxRotation`. The same seed gives the same targets. |
| `RandomBodyPose(random)` | Draws a body pose on the ground, relative to where the sway started: a shift along the ground and a turn about the vertical, uniform over all poses whose shift's share of `MaxBodyShift` (3 cm) and turn's share of `MaxBodyTurn` (0.02 rev) add up to at most 1, so on average they use 0.75 of it. Height, roll and pitch are zero. |
| `RandomStanceRadius(random)` | Draws a stance width uniform within `MaxStanceWidthShare` (5%) of `Stance.DefaultStanceRadius` either way, about ±0.011 m: 0.204 m to 0.226 m, of which the planner clamps those below `WalkingParameters.StanceWidthRange`'s 0.21 m to it. |
| `TurnOf(pose)` | The signed turn about the vertical of a pose on the ground, positive to the left, from −0.5 to 0.5 rev. |
| `TwistToward(pose, target)` | The twist that walks a body at `pose` toward `target`: the gap, in the body's own frame, divided by `BodyTimeConstant` (1 s), scaled down as a whole, keeping its direction, to at most `MaxSpeed` (2 cm/s) and `MaxTurnRate` (0.01 rev/s). Zero at the target. |

### `SwayGoals`

The sway's goals over time. Sealed class, constructed with the `Random` every
target is drawn from and the reach budget its leans are drawn within. File:
`SwayGoals.cs`.

| Member | What it does |
|---|---|
| `Period` | 5 s: how long a sway target lasts. |
| `RenewalInterval` | 0.25 s: how often the sway sets its goal again, well within the planner's 0.5 s goal timeout. |
| `Next(now, pose)` | On the first call, and from half a renewal before the current target's arrival on, draws a new `SwayTarget` (lean, body pose, stance width) arriving one `Period` from `now`. Returns a `SwayGoal`: the `Timed<Motion>` with the target's lean, stance width and arrival time and the twist from `pose` toward the target's body pose, the target, and whether this call drew it. |

`SwayTarget(Lean, BodyPose, StanceRadius)` is where one period takes the robot;
`SwayGoal(Goal, Target, IsNewTarget)` is what `Next` returns.

`SwayBehaviorController` is the only production user; it owns one unseeded
`Random`, passes `ReachBudget.Measured` and the planner's dead-reckoned pose.

## Invariants

- `RandomTarget` draws only from the given `Random`, never from `Xyz.Random`
  or `Q.Random`, which use their own unseeded generators.
- A lean is drawn as a point in six dimensions, its shift and its rotation
  vector (axis times angle) as shares of `MaxShift` and `MaxRotation`, by
  rejection from the cube around the budget: points outside are drawn again,
  so the rest are uniform within it. About one draw in seventy is kept.
- Every target is within the budget, with a unit-length rotation.
- Every body pose is within its range and every stance width within 5% of the
  default; `TwistToward` heads straight at its target and is zero there, so a
  body that follows it exactly never leaves the range of body poses.
- `SwayGoals` draws from its own `Random` only, so a seeded one gives the same
  goals for the same times and poses.

## Side Effects

- None. The random draws advance the given generator; `SwayGoals.Next`
  replaces its current target when it draws a new one.

## Verification

- Unit tests: [Unit/Behaviors/Internal](../../../MaydayTests/Unit/Behaviors/Internal/README.md),
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Behaviors"`.
