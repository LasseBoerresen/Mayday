# Finding: Mayday's lean reach budget is 0.033 rev and 3.1 cm, set by the posture map

## Description

On the hole-free map (1/192 rev joint steps; the 1/128 m, 1/384 rev map gives
the same values), with the feet at each leg's
coverage centre (`Stance`, 26.75 cm stance width) and the tips required to
stay in their `LegRegions` hard region (coverage less its outer layer of
cells), measured 2026-12-19:

| Limit | Smallest found | Direction | Budget (less 1/64 m, rounded down) |
|---|---|---|---|
| Rotation | 0.0426 rev | about the yaw axis | R0 = 0.033 rev |
| Shift | 4.70 cm | along (±1, ±1, −1)/√3 | T0 = 3.1 cm |

The 1/64 m margin is about 0.0089 rev at the farthest tip now. The lowest leg mount
sits 4.90 cm above the ground within the budget. On the same map
with the old 22 cm circle, the hard-region criterion left only 1.35 cm of
shift (along (±1, 0, −1)/√2, the back legs first), less than one cell of
margin: moving the feet out is what makes room to lean.

The rest of this section describes the first measurement (2026-12-01): the
1/64 rev map, the 22 cm circle, and plain map coverage as the criterion.

How far Mayday's thorax can lean from standing still is limited by what the
default posture map covers, not by the joints. Leaning the body moves each
leg's tip target in the leg's frame; once a target falls into a cell the map
has no posture for (or one without its neighbours), the leg can no longer
follow. Measured on echo with the default map, with rotation and shift alone:

| Limit | Smallest found | Direction | Budget (less 1/64 m, rounded down) |
|---|---|---|---|
| Rotation | 0.0468 rev | about (0, −1, −1)/√2 | R0 = 0.036 rev |
| Shift | 3.10 cm | along (0, −1, −1)/√2 | T0 = 1.5 cm |

One map cell was 1/64 m, or about 0.0106 rev at the farthest tip (cells are 1/128 m since 2026-12-19; the margin stays 1/64 m). T0 less one
cell would be about 1.5 cm; the operator chose to keep 1.5 cm. Rotation and
shift share one budget, `ReachBudget.Of(lean) = θ/R0 + |shift|/T0 ≤ 1`, and
no extra shrink factor was needed for the whole budget to be covered. The
lowest leg mount sat 5.46 cm above the ground in the swept leans.

The 1/64 rev map (rebuilt without holes on 2026-12-18) had holes: coverage along a ray could stop and start again. About
(0, −1, −1)/√2 the rotation stops being covered at 0.047 rev and is covered
again from about 0.049 to 0.051 rev. A binary search for the edge can step
over such a hole, so the measurement scans outward in steps of 0.0003 rev and
0.5 mm instead.

## Why It Matters

- Any motion that leans the thorax (sway, tilt tests, future gaits) must stay
  within this budget, or some leg silently keeps its old posture
  ([posture-map-silent-fallback](../pitfalls/posture-map-silent-fallback.md)).
  `TrackingMaydayMotionPlanner` clamps every goal to `ReachBudget.Measured`
  and logs each clamp.
- The budget belongs to the map, the leg geometry and the default stance:
  changing any of them can shrink it. `ReachSweepTests` fails when the
  measured budget is no longer covered.
- Rotation is limited about the yaw axis and shift along (±1, ±1, −1)/√3
  (down and toward a corner leg), where a hard region ends first; that is
  where more reach would help. On the 1/64 rev map with the 22 cm circle both
  limits were set along (0, −1, −1)/√2.

## Evidence

- Re-measured 2026-12-19 by the same test, its criterion changed to the hard
  region (MAY-121 Step 5a); values in `ReachBudget.Measured`'s comment.
- Measured 2026-12-01 by
  `GivenDefaultMap_WhenSearchingTheLargestRotationAndShiftAlone_ThenMeasuredBudgetKeepsAMarginBelowThem`
  in [ReachSweepTests](../../Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md):
  26 rotation axes and 26 shift directions (from the centre of a 3×3×3 grid to
  its other cells), scanned to the first uncovered lean. Values recorded in
  `ReachBudget.Measured`'s comment (commit `7e199ab`).
- `GivenMeasuredBudget_WhenLeaningAnywhereWithinIt_ThenEveryLegIsCovered`:
  every axis paired with every direction at five splits of the budget
  (3,380 leans on its edge) and 500 random leans (seed 111) on and inside it
  leave every leg covered.
- The clamp's tolerance is 1e-5 of the budget: `Q` builds rotations in float
  precision, which puts a rotation's share off by up to about 1e-6, and a goal
  already on the edge must not be clamped again.
- On the robot (2026-12-02/03), roll, pitch and yaw stepped to ±0.03 rev
  through the clamping planner (`LeanManualTests`), and the sway drawing
  targets anywhere within the budget for 60 s
  (`SwayBehaviorManualTests`), passed with the operator confirming each move;
  the planner clamped none of the sway's 29 goals.

## Recommendation

Lean only through a planner that clamps to `ReachBudget.Measured`. When the
map, the leg geometry or the default stance changes, rerun the sweeps with
detailed console output and lower R0 and T0 to what they print. For more
reach, extend the posture map, starting along (0, −1, −1)/√2.

## Related Components

[Mayday.Domain.MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md),
[Mayday.Behaviors](../../Mayday/Mayday/Behaviors/README.md),
[motion planning integration tests](../../Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md).

## Related Decisions

[MAY-111 design](../../docs/designs/may-111-thorax-tilt.md);
[posture map accuracy](posture-map-accuracy.md);
[MAY-111: Need: Mayday tilts its thorax in place within a limit its legs can reach](https://linear.app/mayday-robot/issue/MAY-111/need-mayday-tilts-its-thorax-in-place-within-a-limit-its-legs-can).
