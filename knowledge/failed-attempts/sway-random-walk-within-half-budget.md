# Goal

Let Mayday sway with rotation as well as shift, using as much of the
[lean reach budget](../findings/lean-reach-budget.md) as it can without the
planner having to clamp its goals.

## Attempt

Keep the existing sway walk and only change its limits: each 2 s, add a random
amount to the previous goal's lean, then move the lean halfway back to
standing still. The amount's shift was drawn within a ball of half T0
(0.75 cm) and its rotation up to half R0 (0.018 rev) about a random axis. An
amount then uses at most the whole budget, and the halfway pull keeps every
goal that starts within the budget inside it, so the planner never clamps.

## Why It Failed

It was safe but swayed visibly little. Averaging each goal with the previous
one shrinks the motion: the goals used about 0.36 of the budget on average,
moving the body a few millimetres and about 0.006 rev. The operator watching
it on the robot said it moved very little while it clearly had room to move.

Composing rotations step after step also made the goal's quaternion drift from
unit length: `Next` multiplied the previous goal's float quaternion each step
without renormalizing, and after 948 seeded steps its length was off by more
than 1e-5. Rebuilding the rotation from axis and angle each step fixed it.

## Evidence

- The first version of the commit `feat: let Mayday sway with random
  rotations` on the MAY-111 branch (`SwayStep.Next`, `RandomAmount`,
  `MaxShift`, `MaxRotation`), replaced by an `amend!` before the branch was
  merged, so it is not in `master`'s history.
- The manual sway test passed on the robot with this version (29 goals, none
  clamped), but the operator reported too little motion.
- A small-angle simulation of the walk gave an average budget use of 0.36;
  uniform targets within the budget give 0.86.
- `GivenTheSwayLimits_WhenSwayingAThousandStepsFromStandingStill_ThenEveryGoalIsUnitLengthAndWithinTheMeasuredBudget`
  failed at step 948 (not unit length) before `Next` renormalized.

## Lessons Learned

A worst-case guarantee on a random walk can cost most of the range: the bound
holds for the rare extreme, while the typical goal stays near the centre. Look
at the typical motion, not only the bound, and watch it on the robot.

## Preferred Alternative

Draw each goal's lean uniformly within the budget (`SwayStep.RandomTarget`)
and let it arrive over the whole 2 s period. Every goal is within the budget
by construction, cannot drift, and uses about 0.86 of it on average.

## Related Components

[Mayday.Behaviors](../../Mayday/Mayday/Behaviors/README.md),
[Mayday.Behaviors.Internal](../../Mayday/Mayday/Behaviors/Internal/README.md).

## Related Decisions

[MAY-111 design](../../docs/designs/may-111-thorax-tilt.md) (its commit 9
planned this attempt).
