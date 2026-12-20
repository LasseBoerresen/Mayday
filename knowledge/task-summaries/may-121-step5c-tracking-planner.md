# Task: The tracking planner steps (MAY-121 Step 5c)

## Problem

[MAY-121: Need: Mayday walks at the commanded twist with statically stable stepping](https://linear.app/mayday-robot/issue/MAY-121/need-mayday-walks-at-the-commanded-twist-with-statically-stable).
`TrackingMaydayMotionPlanner` held every foot on its footprint and ignored `Motion.Twist`, so Mayday could not leave its spot. Step 5c of the [MAY-121 design](../../docs/designs/may-121-reactive-stepping.md) makes the planner step: it runs the walking core every tick, with a foot-drift cap in place of the stability check that Step 6 adds.

## Solution

PR #101, seven commits on `master`:

- `b5bd90b` test: covers `Triangle3D`, `Ray3D` and `Combinations` in their own projects, since only the lean estimate deleted next had covered them and the coverage ratchet counted the loss as dropped lines.
- `a934681` refactor: deletes the unused lean estimate and `MoveThoraxTo`.
- `a38b755` feat: the tracking planner steps. A pure `WalkingCore` runs stages 1–6 and 9 with one leg in the air and caps foot drift at 1 cm/s. The planner shell ticks every 50 ms, seeds from the legs' commanded goals, times a twist out after 0.5 s and publishes `MaydayPlannerStatus`. It builds `LegRegions` in the background, and sway starts it before the wake-up, which now ends by sliding the feet onto their footprints. ADR 0022 records the decisions.
- `e9d177d` refactor: deletes `SetStance`, which nothing calls any more.
- `8039f7e` feat: direct motion commands refuse with `InvalidOperationException` unless the planner is idle; every robot (Mayday, terminal, baby legs) builds a planner.
- `8dab4cb` feat: sway's `StopAsync` waits until the planner is idle. Clearing the goal while idle or seeding makes the planner idle at once. `MaydayRobotTests` runs in a new `WallClockCollection`.
- `f9be65d` docs: updates the design to Step 5c as built.

**Verification:**

- **Tests:** `WalkingCoreTests` and `WalkingPropertyTests` are new. `WalkingPropertyTests` walks echo joints for a simulated minute each of forward, backward, sideways, turn, a mix, and sway's sequence, and checks every design property except P3 and P8. The shell tests are in `TrackingMaydayMotionPlannerTests`.
- **Gates:** the Debug gate, and the physical pre-push gate in Release with the coverage ratchet, both passed.
- **On the robot:** the manual sway test passed on 2026-12-19 (operator confirmed).

## Decisions Made

- Where the merged code and the measurements disagreed with the design, they won; the design was updated after the code.
- Direct commands are refused while the planner moves, not queued.
- `StandingWide` is not a valid hand-over pose, because its tips lie outside the hard regions ([finding](../findings/standing-wide-outside-hard-regions.md)). Sway's wake-up ends on the footprints and takes 3 s.
- The leg regions are a `Lazy` task started from `Start`, and each tick waits for it outside the lock, because the build takes about 12 s ([finding](../findings/leg-regions-build-time.md)).

## Tradeoffs

- 1 cm/s of foot drift is very slow. It stands in for the stability check until Step 6.
- On the robot the first sway goal waited about 7.5 s for the leg regions.
- Echo cannot show centre of mass, sag, slip or timing. Stepping at a commanded twist, and a stop in the middle of a swing, have not been run on the robot.
- Known test gaps: the core's rules are exercised mainly at zero twist; dt is always exactly 50 ms in the property tests; the idle guard is tested only on a planner that was never started; P2's tolerance applies per axis.

## Follow-up Work

- MAY-121 Steps 6, 7 and 8, as in the design.
- Done in [PR #107](https://github.com/LasseBoerresen/Mayday/pull/107): the `No leg posture for cell position` lines during sway all came from the leg regions build, not from ticks ([finding](../findings/leg-regions-build-time.md)).
- Shorten the first-goal wait: build the regions earlier, or faster.
- Run the lean manual tests and a stepping run on the robot.

## Related ADRs

[ADR 0022: Mayday walks by reactive stepping](../../docs/adr/0022-mayday-walks-by-reactive-stepping.md), [ADR 0018: A C# coverage ratchet against the merge-base](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md), [ADR 0019: Behaviors stop gracefully](../../docs/adr/0019-behaviors-stop-gracefully.md).

## Related Findings

[StandingWide puts the tips outside the hard regions](../findings/standing-wide-outside-hard-regions.md), [Building the leg regions takes about 12 s](../findings/leg-regions-build-time.md), [The coverage ratchet pairs lines by diff alignment](../findings/coverage-ratchet-pairs-lines-by-diff-alignment.md), [posture map accuracy](../findings/posture-map-accuracy.md).

## Related Root Causes

[Parallel tests stalled the real-clock cadence test](../root-causes/real-clock-test-stalled-by-parallel-tests.md) (recurred in MaydayTests).

## Related Lessons Learned

[A plan re-made from the current state every tick never arrives](../lessons-learned/replan-each-tick-never-arrives.md).
