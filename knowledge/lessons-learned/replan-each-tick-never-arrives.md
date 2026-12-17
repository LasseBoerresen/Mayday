# A plan re-made from the current state every tick never arrives

## Situation

The MAY-121 design ramped the commanded twist with a minimum-jerk profile.
Its first version re-planned the ramp each tick from the current twist to the
target, with duration max(0.3 s, change / acceleration).

## Observation

The round 3 design review (Blocker B1, 2026-12-17; the report is not kept in
the repository, so its numbers are given here) worked it through: braking
from 10 cm/s, after 50 ms the twist is 9.914 cm/s and the new plan is 0.496 s
long, longer than what remained of the first. Once the duration hits its 0.3 s
floor, re-planning every tick is a fixed-horizon controller: each tick covers
only the start of a fresh profile, so the twist decays toward the target and
never reaches it. The planner would never report idle, the stop would wait out
its deadline, and the braking distance the design relied on had no bound.

## Recommendation

Store the plan (start time, start state, target, duration), follow it, and
re-plan only when the target changes; end exactly at the target when the plan
ends. Test that a ramp to rest is exactly at rest within its duration plus one
tick. The same holds for any smooth profile re-planned from measured or
current state: re-plan on new input, not on every tick.

## Related Components

[Mayday.Domain.MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md),
[RobotDomain/Motion](../../RobotDomain/Motion/README.md).

## Related Tasks

[MAY-121 reactive stepping design](../task-summaries/may-121-reactive-stepping-design.md);
[braking forecast failed attempt](../failed-attempts/braking-forecast-for-reactive-stepping.md).
