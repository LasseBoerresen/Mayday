# Behaviors internals

## Overview

The types of `Mayday.Behaviors` that code outside the namespace must not use
(namespace `Mayday.Behaviors.Internal`): the pieces the behavior controllers
are built from. Tests use them too, to drive the planner with the sway's
goals. They are taken out of the controllers so they can be tested
without a planner, a scheduler or the robot.

## Interface

### `PlannerGoalLoop`

The loop of a behavior that moves the robot only by setting the planner's
goal. Sealed class, constructed with the planner, the robot's token, the clock
and the `FatalErrorHandler`. File: `PlannerGoalLoop.cs`.

| Member | What it does |
|---|---|
| `Run(setNextGoal, interval)` | Starts the planner, then blocks while it calls `setNextGoal` every `interval` on a `PeriodicScheduler`, until `End`, a stop or the robot's token ends the loop. |
| `End()` | Ends the loop after the current call and leaves the goal as it is. |
| `StopAsync(deadline)` | Clears the planner's goal, under the lock each call of `setNextGoal` takes, so no goal is set after it; ends the loop with the loop's own token; and polls the planner's status every 50 ms until it is idle or `deadline` is cancelled, without failing. |

### `PlannerStatusExtensions`

`HasReachedHeightOf(motion)`: whether the planner's applied lean is within
0.001 m of the motion's height. File: `PlannerStatusExtensions.cs`.

### `KeyboardMotion`

What each key press does to the motion Mayday is driven at. Static class. File:
`KeyboardMotion.cs`; `KeyBinding.cs` holds the record of one key and the change it
makes.

| Member | What it does |
|---|---|
| `Bindings` | Every key that changes the motion. |
| `Press(key, motion)` | The motion after the press; none for an unbound key. Speeds are kept within `WalkingParameters.Default`, the stance width within its range, and the lean within 98% of `ReachBudget.Measured`, so rounding never takes a goal over the budget. A body below `LowBodyHeight` gets no twist, as the planner would not walk it. |
| `SpeedStep`, `TurnStep`, `HeightStep`, `ShiftStep`, `TiltStep`, `StanceStep` | What one press changes: 0.01 m/s, 0.01 rev/s, 0.01 m, 0.004 m, 0.005 rev, 0.01 m. |

### `KeyboardPanel`

The picture a person drives by, as at most 29 lines of plain ASCII of at
most 80 characters, so it fits a terminal of 80 by 30; with 31 lines or more, other text scrolls by
below it instead of moving it. Static class. File: `KeyboardPanel.cs`.

| Member | What it does |
|---|---|
| `Picture` | The picture without numbers: Mayday walking and its body over the feet, both from above, its height, tilt and stance from behind, and its nose from the side. Each way it can move has an arrow with its key at the tip. A test checks that the keys are the bound ones. |
| `Draw(heading, wanted, twist, lean, showsArrowsInUse, filledKeys)` | A `Drawing`: its `Lines` and the `Highlights` in them, which are the arrows in use and the names of `filledKeys`. The lines are the picture with, beside each arrow in use, the speed or place given as Mayday's now and the one asked for, then the heading. Height and nose always have a number, a single one once Mayday is where it is asked to be; stance width shows only the one asked for. Without `showsArrowsInUse`, the arrows of the ways Mayday moves, leans or is asked to are left out, which makes them blink; the height's arrow counts while the body rises or sinks. |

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

- `PlannerGoalLoop.Run` starts the planner and keeps the calling thread busy
  (`PeriodicScheduler`); it and `StopAsync` set the planner's goal.
- The random draws advance the given generator; `SwayGoals.Next` replaces its
  current target when it draws a new one.

## Verification

- `PlannerGoalLoop` is tested through the controllers that use it, in
  [Integration/Behaviors](../../../MaydayTests/Integration/Behaviors/README.md).
- Unit tests: [Unit/Behaviors/Internal](../../../MaydayTests/Unit/Behaviors/Internal/README.md),
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Behaviors"`.
