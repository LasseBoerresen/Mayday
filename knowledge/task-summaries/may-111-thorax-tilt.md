# Task: Mayday tilts its thorax within a reach budget (MAY-111)

## Problem

[MAY-111: Need: Mayday tilts its thorax in place within a limit its legs can reach](https://linear.app/mayday-robot/issue/MAY-111/need-mayday-tilts-its-thorax-in-place-within-a-limit-its-legs-can).
Mayday's sway only shifted its body: rotation was off because it was doubted
to work, and nothing limited a lean to what the legs' posture map covers, so a
too-large lean left some legs silently in their old posture.

## Solution

Following the [MAY-111 design](../../docs/designs/may-111-thorax-tilt.md):

- `Q.Random` normalizes its axis; `Q`'s angle and axis follow the shorter
  rotation (two `fix:` commits). `Stance` tip positions are pinned for rotated
  and shifted leans.
- A posture map tells whether it covers a tip position (`Covers`).
- `ReachBudget` measures a lean's share of a rotation and shift budget and
  clamps a goal into it; `ReachBudget.Measured` (R0 = 0.036 rev,
  T0 = 1.5 cm) was measured by sweeps against the default map, which also
  guard it ([finding](../findings/lean-reach-budget.md)).
- `TrackingMaydayMotionPlanner` clamps every goal to its budget and logs each
  clamp.
- Manual tests roll, pitch and yaw the body to ±0.03 rev on the robot, each
  with an echo twin in the gate.
- `ConsoleWindowHumanPrompt` keeps one window open through a manual test and
  shows what the robot is doing between questions.
- The sway draws each goal uniformly within the measured budget, shifting,
  tilting and turning the body, reached over its 2 s period; a manual test and
  an echo twin cover it.

## Decisions Made

- One shared budget for rotation and shift (`θ/R0 + |shift|/T0 ≤ 1`), clamped
  in the planner, not per axis or in `Stance` (design, alternatives B, H, I).
- Measured by a linear scan, not bisection, because the map has holes.
- The sway picks random targets within the budget instead of a random walk
  with half-budget amounts ([failed attempt](../failed-attempts/sway-random-walk-within-half-budget.md)).
- T0 kept at 1.5 cm, below the measured 3.10 cm less one cell, by the
  operator's choice.

## Tradeoffs

- The budget is sampled, not proven: a lean between samples could still be
  uncovered.
- The budget is conservative where the map reaches farther, because the
  smallest direction sets it for all.
- Sway targets lie mostly near the budget's edge, so the body is usually leaned
  well away from standing still.

## Follow-up Work

- [MAY-112: Need: Mayday's manual tips-down-and-up test moves every tip straight down and back up](https://linear.app/mayday-robot/issue/MAY-112/need-maydays-manual-tips-down-and-up-test-moves-every-tip-straight):
  it failed on the robot during this work, because it uses the one-posture
  neutral map.
- More reach needs a larger posture map, starting along (0, −1, −1)/√2.

## Related ADRs

[ADR 0009: Manual robot tests confirmed by a human](../../docs/adr/0009-manual-robot-tests-confirmed-by-a-human.md).

## Related Findings

[Lean reach budget](../findings/lean-reach-budget.md),
[posture map accuracy](../findings/posture-map-accuracy.md),
[PeriodicScheduler cannot be stepped under a fake clock](../findings/periodic-scheduler-not-steppable-under-fake-time.md).

## Related Root Causes

None recorded.

## Related Lessons Learned

[Predict on the echo model before a physical run](../lessons-learned/predict-on-echo-before-hardware.md),
[Make tests able to fail on the bug they guard](../lessons-learned/tests-must-discriminate.md).
