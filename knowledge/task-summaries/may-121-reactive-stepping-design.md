# Task: Design how Mayday walks at the commanded twist (MAY-121)

## Problem

[MAY-121: Need: Mayday walks at the commanded twist with statically stable stepping](https://linear.app/mayday-robot/issue/MAY-121/need-mayday-walks-at-the-commanded-twist-with-statically-stable).
Mayday's vision lists "Mayday cannot step or walk" as its most urgent gap.
`TrackingMaydayMotionPlanner` ignored the twist and only swayed the thorax,
and it was unknown whether today's posture map leaves room to step or whether
analytical inverse kinematics (MAY-74) had to come first.

## Solution

PR #91, three commits on `master`:

- `5faa081` test: `StepRoomTests` measures each leg's largest step disc in its
  share of the map's coverage, behind an outward filter of 6 cm and a femur
  filter of −0.25 rev, and guards at least 3 cm plus one map cell.
- `abf0918` docs: the [step-room finding](../findings/leg-step-room.md):
  discs of 6.4–6.5 cm radius, so stepping can be designed against today's map.
- `c55b262` docs: the
  [MAY-121 design](../../docs/designs/may-121-reactive-stepping.md): a
  reactive, statically stable gait grown inside the tracking planner around a
  pure walking core tested on echo joints, delivered in ten pull requests
  (Steps 1, 2, 3, 4, 5a, 5b, 5c, 6, 7, 8).

The design went through a brainstorm, a section-by-section draft with the
owner, and three Goldfish review rounds, each resolved into fixups.

## Decisions Made

Owner decisions while drafting and reviewing:

- Grow the tracking planner rather than add a new one; walking parameters
  (`WalkingParameters`) separate from the motion goal.
- Swing speed 2.5 times the drift speed, along a straight chord, with a
  saturating step length; no fixed cadence.
- A ground frame beside the thorax frame; the lean is kept while walking.
- A goal timeout (0.5 s); stance width changes by stepping, also at zero
  twist; a swing in the air re-aims when the goal changes, with a settle speed.
- A `MaydayDirectMotionCommander` for direct tip and posture commands, apart
  from the motion planner interfaces.
- Graceful stop is `StopAsync` with a deadline, owned by each behavior
  controller; `MaydayRobot.StopAsync` replaces `Stop()`.
- Round 3: lengthen swings that fail only the joint-speed limit (up to
  0.8 s); delete `SetStance`.

Simplification under the root `CLAUDE.md` decision guidance (commit `d0a74a0`):
a low twist cap and fixed margins replaced the braking forecast
([failed attempt](../failed-attempts/braking-forecast-for-reactive-stepping.md)).

## Tradeoffs

- `MaxTwist` of 5 cm/s and 0.03 rev/s is slow; speed is not a priority, and
  the forecast stays an option if it must rise.
- Reach regions come from the posture map with inward filters until MAY-76
  keeps postures clear of the body.

## Follow-up Work

- Implement the ten pull requests in order; ADR 0019 (graceful stop) and
  ADR 0020 (reactive stepping) land with them.
- A behavior that sends a twist (terminal or gamepad) is a separate issue.
- Move away from cancellation tokens for graceful stopping across the robot
  (owner's note during the design).

## Related ADRs

[ADR 0013](../../docs/adr/0013-right-legs-reverse-coxa-and-mirrored-posture-lookup.md)
(mirrored posture lookup), [ADR 0016](../../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md)
(checked namespaces), [ADR 0018](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md)
(coverage ratchet).

## Related Findings

[Leg step room](../findings/leg-step-room.md),
[lean reach budget](../findings/lean-reach-budget.md),
[posture map accuracy](../findings/posture-map-accuracy.md),
[PeriodicScheduler cannot be stepped under a fake clock](../findings/periodic-scheduler-not-steppable-under-fake-time.md).

## Related Root Causes

[The rear femur motor hit the body](../root-causes/rear-femur-hits-body.md).

## Related Lessons Learned

[A plan re-made from the current state every tick never arrives](../lessons-learned/replan-each-tick-never-arrives.md).
