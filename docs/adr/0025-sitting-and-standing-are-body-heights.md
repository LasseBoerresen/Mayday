# Sitting and standing are body heights of the walking planner

## Status

Accepted. Amends [ADR 0022](0022-mayday-walks-by-reactive-stepping.md): **Seeding**, and which feet may lift.

## Context

`StandUpSitDown` stood Mayday up and sat it down in a fixed sequence that mixed direct commands and planner goals, about 300 lines beside the planner. It existed because the planner could not do it: a foot outside its hard region could not lift, the reach budget kept the body within 0.016 m of standing, and at the default 0.215 m stance the legs do not reach the ground from a low body. Every behavior that wants to sit or stand, such as control from a keyboard ([MAY-164](https://linear.app/mayday-robot/issue/MAY-164)), would have had to run the sequence and handle its waits, stops and failures ([MAY-180](https://linear.app/mayday-robot/issue/MAY-180)).

The owner's assumption: Mayday always starts with its legs in the air or already standing.

## Decision

- **A goal's height sits Mayday down or stands it up.** `Motion.Sitting` (0.03 m) and `Motion.StandingStill` (0.12 m) are goals like any other. `StandUpSitDown` is gone, and `MaydayMotionPlanner` has no new members.
- **A foot outside its hard region steps in.** Its swing may start outside, enters the hard region once and lands inside. The neighbour, legs in the air, stability and joint speed rules are unchanged, a swing that starts inside must stay inside, and the lean waits until every foot is in.
- **Legs in the air step down.** Tips that fit a body lower than sitting cannot carry it, so the planner takes the body to lie on its belly at the sitting height with the feet held above the ground. They step down before the lean moves.
- **A low body stands wide and does not walk.** While the lean or its goal is below `WalkingParameters.LowBodyHeight` (0.09 m), the stance is at least `LowStanceWidth` (0.25 m) and the twist is zero, reported as `TwistClamped`. The body passes below that height only once every foot stands in reach at the goal, because a foot cannot step out from under a low body.
- **The reach budget reaches the floor.** Below the measured leans around standing, only an upright, centred lean is allowed, down to 0.03 m.
- **The lean rate sets the pace.** A caller sets the goal due now; the planner moves the body at most at 0.02 m/s.

## Alternatives Considered

- Keep the procedure and call it from each behavior: no planner change, but every caller handles its waits and stops, and a stop halfway needs a way back that a goal has by nature.
- Move the procedure into the planner as a mode: one caller interface, but a second script beside the reactive rules ADR 0022 chose over scripts.
- Let the caller widen the stance before it lowers the body: the planner stays simpler, but each caller must know what the legs reach.
- A wider default stance: no widening needed, but the servos overload ([MAY-167](https://linear.app/mayday-robot/issue/MAY-167)).

## Why

The planner already kept grounded feet still while the body moved, and already stepped feet to new footprints. Sitting and standing need only those two, once the limits that stopped them know about a low body. A stop, a new goal or a failure on the way is then an ordinary change of goal.

## Consequences

- Benefits: a behavior sits, stands and stops by setting goals; sway no longer needs the direct commander; the feet follow the same rules at every height.
- Costs: motion limits are loosened, the reach budget's height from 0.104 m to 0.03 m and the rule for lifting feet outside reach.
- Limitations: from `MaydayLegPosture.Standing`, with the feet about 0.13 m out, no foot can step within the joint speed limit, so the planner holds still. After sitting down the feet rest on the floor at 0.25 m, not in the air as in `MaydayLegPosture.Sitting`. The planner cannot tell legs in the air from feet on uneven ground; it assumes the first when the tips fit a body below 0.03 m.

## Related Components

- `Mayday/Mayday/Domain/MotionPlanning` (`TrackingMaydayMotionPlanner`, `ReachBudget`, `Motion`, `WalkingParameters`) and its `Internal/Gait`
- `Mayday/Mayday/Behaviors/SwayBehaviorController.cs`
- `SitDownStandUpByGoalTests` and `SitDownStandUpManualTests` in `Mayday/MaydayTests`
