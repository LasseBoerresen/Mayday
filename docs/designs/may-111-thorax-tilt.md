# Mayday tilts its thorax in place

*   **Author:** LB
*   **Status:** Implemented (see [Implementation Notes](#implementation-notes))
*   **Date:** 2026-11-30
*   **Issue:** [MAY-111: Need: Mayday tilts its thorax in place within a limit its legs can reach](https://linear.app/mayday-robot/issue/MAY-111/need-mayday-tilts-its-thorax-in-place-within-a-limit-its-legs-can)
*   **Reviewed:** EGM review 2026-11-30 (consolidated report, all rubrics); findings resolved in this revision.

--------------------------------------------------------------------------------

## Overview

Mayday's motion goal (`Motion`) has a lean: the pose of the thorax relative to
the ground. Today only the translation part of the lean is used. This design
makes the rotation part usable too: the thorax rotates in place while all six
feet stay where they are on flat ground. At the end, sway uses it: the thorax
sways with random rotations as well as random shifts.

Terms used throughout:

*   **Tilt** is rotation about a horizontal axis (roll, pitch). **Turn** is
    rotation about the vertical axis (yaw). **Rotation** means any mix of the
    three.
*   **Echo** is the hardware-free joint model: each joint reports back exactly
    the angle it was commanded. A test "on echo" therefore checks what the
    posture map and the leg geometry produce, not what the real servos do.
*   **Covered**: a tip position is covered when the leg's posture map has a
    posture for the map cell the tip falls in and for the neighbouring cell
    the lookup blends with. An uncovered tip makes the leg silently keep its
    current posture (see The Problem, fact 3).

Planning gives each lean a shared reach budget: the rotation angle as a share
of the largest coverable rotation, plus the shift away from standing still as a
share of the largest coverable shift, must not exceed one. A lean over budget
is scaled down as a whole. The budget is measured on echo, and a gated test
checks that every sampled lean within it is covered for all six legs. It is
then checked on the robot.

## The Problem

Mayday cannot rotate its body, so sway only shifts it. Rotation is the next
step for sway, and later for walking. It is also a basic check that the
kinematics hold up when the body is not level.

Six facts make this more than switching rotation on:

1.  **Rotation is untested.** `Stance` (`Mayday/Mayday/Domain/MotionPlanning/Stance.cs:47`)
    subtracts the whole lean, rotation included, with the thorax origin, 8 cm
    above the ground, as pivot. Nothing produces a rotated lean:
    `SwayBehaviorController.cs:95` sets the sway rotation to zero, with the
    TODO "Maybe rotation is buggy". The only rotation test
    (`StanceTests.cs:214`) checks the sign of a roll and no tip position. Its
    roll is 0.05 rev, not 0.05 rad as it reads: `new Rpy(0.05, 0, 0)` takes
    revolutions.
2.  **There is no limit, for rotation or translation.** Planning checks no
    reachability and no joint limits
    (`Mayday/Mayday/Domain/MotionPlanning/README.md:215`). Any lean goes
    straight to the legs.
3.  **An uncovered tip fails silently.** When the posture map has no posture
    for a tip's cell, the leg keeps its current posture and only a console line
    says so (`LegPostureByPositionMapDictImpl.cs:65-73`). When only the
    neighbouring cell is missing, the leg moves part of the way. Some legs
    freeze while others move, so feet drag and the caller is not told. See the
    pitfall record [posture-map-silent-fallback](../../knowledge/pitfalls/posture-map-silent-fallback.md).
    That behavior stays as it is in this design; the budget keeps goals where
    it does not happen.
4.  **The movement is large, and shift and rotation add up.** At the default
    stance (radius 0.22 m, thorax 0.08 m up), a 0.04 rev roll moves the left
    centre tip 5.2 cm down and the right centre tip 5.7 cm up (about 5.5 cm on
    average). A combined 0.04 rev roll and pitch moves a corner tip about 8 cm.
    Sway's random shift is drawn from a cube of ±7 cm per axis
    ([SwayBehaviorController.cs:94](../../Mayday/Mayday/Behaviors/SwayBehaviorController.cs#L94),
    `Xyz.Random`), so one step can shift up to about 12 cm. A rotation limit
    measured with the body centred does not hold during sway.
5.  **Random rotations are not valid rotations.** `Q.Random`
    (`RobotDomain/Geometry/Q.cs:184`) builds a rotation from an axis drawn as
    three independent values in ±1 and never normalized. The resulting
    quaternion is not unit length. Harmless today, because sway's rotation is
    zero. Once switched on, the error builds up in the lean with every step.
6.  **Rotation angles are read the long way round.** `Q.Angle` (`Q.cs:52`) is
    2·acos(W): it reports more than half a revolution when W < 0, and is NaN when W is
    above 1, which a non-unit quaternion produces. `Q.Axis` (`Q.cs:55`) takes
    the axis from the same unflipped quaternion. `Q * double` scales a rotation
    with both, so it can scale the wrong way; sway's pull back to centre uses
    it through `Transform.InDirectionTo`. A NaN angle passes through
    `Q.FromAxisAngle` into the `Q` constructor, which throws; inside the
    periodic scheduler that exits the process (fail-fast).

The proposed solution has five parts: fix the two `Q` defects, pin rotated tip
positions with tests, measure the reach budget against posture-map coverage,
clamp every planner goal to the budget, and switch sway rotation on with tests.

## Goals

*   **Valid rotations.** `Q.Random` returns unit quaternions. `Q.Angle` returns
    the shorter rotation (0 to 0.5 rev) and `Q.Axis` the matching axis, so
    `Q * double` scales a rotation along its shorter path, and a rotation
    rounded slightly past unit length gives 0, not NaN.
*   **Lean is tested comprehensively.** `Stance` tests cover roll, pitch and
    yaw in both directions, combined rotations, a shift on each axis, and a
    shift combined with rotation. Expected tip positions are computed by plain
    trigonometry written out in the test, for example the left centre tip at
    y = r·cos θ − h·sin θ and z = −r·sin θ − h·cos θ for a roll θ, not by
    `Transform` or `Q`. A bug in the rotation code then cannot make its own
    test pass. The existing roll test (`StanceTests.cs:214`) changes to an
    angle in revolutions within this set.
*   **Rotation follows the right-hand rule.** Positive roll about +x lifts the
    left (+y) side, positive pitch about +y lowers the front (+x), positive yaw
    about +z turns the front to the left (x forward, y left, z up, as in
    `Thorax.cs:7-12`). One test per axis pins this; the `MotionPlanning`
    README states it.
*   **Posture maps report coverage.** A posture map can say whether it covers
    a tip position, so tests check reachability directly instead of by tip
    distance.
*   **A measured reach budget.** The budget of a lean is
    b = rotation angle / R0 + shift distance / T0, with the shift measured
    from the standing-still lean. R0 is the largest rotation, and T0 the
    largest shift, at which every leg's tip stays covered, each found alone at
    the standing-still stance radius, then reduced by one map cell. If the
    coverage test (next goal) fails for these values, the developer shrinks R0
    and T0 by a common factor until it passes. Values, margin, factor and
    method sit next to the constants.
*   **The budget stays true.** A gated echo test checks coverage for leans
    within the budget: fixed weak directions on the budget's edge, plus a
    seeded random sample over the whole budget, edge and inside. It fails if a
    change to the map, the geometry or the default stance uncovers any of them.
*   **Planning keeps every goal within the budget.** The planner computes b for
    each goal. If b > 1, it scales the rotation angle and the shift both by
    1/b, keeping the rotation axis and the shift direction. Its `Goal` property
    then returns the clamped motion. A goal with b ≤ 1 is stored unchanged.
    A rotation below R0 can still be reduced when the shift uses up part of the
    budget.
*   **Clamps are logged, not reported.** Each clamp writes one console line with
    b and the requested and clamped values (revolutions, centimetres). The caller
    is not told. No test checks the line.
*   **Shown on the robot, one axis at a time.** A manual test per axis settles
    the robot at standing still, gets the operator's confirmation, steps the
    rotation out and back in both directions in 0.01 rev steps, and asks what the
    operator saw. It always ends sitting.
*   **Sway rotates, as the last step.** Sway draws a random rotation up to R0/2
    and a random shift within T0/2 in any direction. With its pull halfway back
    to centre, every goal it produces stays within the budget, so the clamp is
    a safety net, not the normal path. Tests show sway's goals stay unit
    length, within budget and covered over many steps. A manual test runs sway
    on the robot for a minute.

## Non-Goals

*   **Turning or walking away from the spot.** `Motion.Twist` stays ignored.
*   **Separate limits per rotation axis.** Yaw shares the budget with roll and
    pitch, although the coxa joints, not reach, limit it. The sweep includes
    yaw, so the shared limit is whichever gives out first. Tilt may lose some
    range as a result.
*   **Limiting stance radius.** The budget is measured at the standing-still
    stance radius only, the one sway uses.
*   **Covering direct structure calls.** `MaydayStructure.SetStance` and
    `MoveThoraxTo` are not clamped. Only goals set through the planner are.
*   **Body collision.** A covered posture can still hit the body:
    [MAY-76: Need: Mayday never commands a leg posture that hits its own body](https://linear.app/mayday-robot/issue/MAY-76).
*   **Changing the silent fallback.** The lookup keeps falling back to the
    current posture. The pitfall record says a lookup that reports unreachable
    targets is planned under MAY-76, while MAY-76's title covers body
    collision only; that is for MAY-76 to settle.
*   **Analytical inverse kinematics:**
    [MAY-74: Need: Mayday has analytical inverse kinematics with sub-mm accuracy](https://linear.app/mayday-robot/issue/MAY-74).
*   **Smooth movement between goals.** Joints move to each goal in joint space,
    so a tip does not follow a straight path between two goals (see Risks).

## Decisions

Settled with the owner (the repository owner, who approves pull requests)
during design on 2026-11-30:

*   **Sway rotation stays in this issue**, after the review recommended
    splitting it out. The owner wants the feature to end with sway rotating.
*   **One distance for translation** in any direction from the standing-still
    lean. A longer shift is scaled down to it, keeping its direction. Cost: the
    weakest direction, probably vertical, sets the distance.
*   **A shared budget**, rotation/R0 + shift/T0 ≤ 1, instead of two independent
    limits. Cost: a more complex clamp, and the coverage test must check the
    budget's edge.
*   **The clamp lives in the planner's `Goal` setter** and `Goal` returns the
    clamped goal, so sway, which reads its previous goal back, stays inside the
    budget. `Stance` stays pure geometry.
*   **A margin of one map cell** below the measured extremes.
*   **Console logging, untested**, as nearby code logs.

Knowledge records this design relies on:
[posture-map-silent-fallback](../../knowledge/pitfalls/posture-map-silent-fallback.md),
[posture-map-accuracy](../../knowledge/findings/posture-map-accuracy.md),
[predict-on-echo-before-hardware](../../knowledge/lessons-learned/predict-on-echo-before-hardware.md),
[periodic-scheduler-not-steppable-under-fake-time](../../knowledge/findings/periodic-scheduler-not-steppable-under-fake-time.md),
[periodic-scheduler-wait-ignores-cancellation](../../knowledge/findings/periodic-scheduler-wait-ignores-cancellation.md).

## Critical User Journeys (CUJs)

### CUJ 1: A developer tilts the body within the budget

*   **Given**: the planner tracks the standing-still motion on echo.
*   **When**: the developer sets a goal whose lean has a 0.02 rev roll and no
    shift (assuming R0 > 0.02 rev).
*   **Then**: `Goal` returns the same motion, nothing is logged, every tip is
    covered, and each tip is at the position the trigonometry gives.

### CUJ 2: A goal asks for too much

*   **Given**: the planner tracks the standing-still motion.
*   **When**: a goal arrives with b > 1, for example a rotation of 0.8·R0 and a
    shift of 0.5·T0 (b = 1.3).
*   **Then**: `Goal` returns the motion with the rotation angle and shift both
    scaled by 1/b, about the same axis and in the same direction, with the same
    stance radius, so b = 1. One console line gives b and the values.

### CUJ 3: A change shrinks what the legs cover

*   **Given**: the measured R0 and T0 and the gated coverage test.
*   **When**: a change to the posture map, the leg geometry or the default
    stance uncovers some leg for a sampled lean within the budget.
*   **Then**: the gate fails and names the leg, rotation and shift.

### CUJ 4: The operator checks each axis on the robot

*   **Given**: the robot is connected and clear to move, and the operator has
    confirmed it is standing still.
*   **When**: the operator runs the manual test for one axis.
*   **Then**: the body rotates the expected way in 0.01 rev steps, each foot is at
    rest in the same place after each step, the operator answers one question
    per direction, and the robot ends sitting even if the test fails.

### CUJ 5: Mayday sways with rotation

*   **Given**: Mayday runs the sway behavior with rotation switched on.
*   **When**: it sways for a minute.
*   **Then**: the body shifts, tilts and turns in changing directions around
    the centre, every goal is within budget and covered, and no foot slides or
    lifts while at rest between moves.

## Technical Plan (Architecture)

### Where each part lives

```mermaid
flowchart LR
  Sway["SwayBehaviorController<br/>uses SwayStep (Behaviors.Internal)"] -- "Goal = next lean" --> Planner
  Sway -- "reads Goal back (clamped)" --> Planner
  Factory["MaydayRobotFactory<br/>(composition root)"] -- "ReachBudget.Measured" --> Planner
  Planner["TrackingMaydayMotionPlanner<br/>Goal setter clamps"] -- uses --> Budget["ReachBudget (new)<br/>Domain.MotionPlanning"]
  Budget -- "Angle, Axis, *" --> Q["Q (fixed)<br/>RobotDomain.Geometry"]
  Planner -- "every 0.2 s: SetStance(goal)" --> Structure["DefaultMaydayStructure"]
  Structure --> Stance["Stance (unchanged)"]
  Structure --> Map["LegPostureByPositionMap<br/>+ Covers (new)"]
```

*   **`Q` (`RobotDomain.Geometry`), two fixes.** `Random` normalizes its axis.
    `Angle` and `Axis` are computed from the quaternion flipped to W ≥ 0, with
    W limited to at most 1. `Q * double` needs no change of its own: it is
    built on `Angle` and `Axis`. `Q` is a `RobotDomain` root type, so the whole
    solution's tests run.
*   **`LegPostureByPositionMap.Covers(Xyz tipPosition)` (new member).** True
    when the tip's cell and the neighbouring cell `GetFor` blends with both
    have postures. `LegPostureByPositionMapDictImpl` implements it with the
    same cell functions `GetFor` uses; `MirroredInYLegPostureByPositionMap`
    forwards it with Y mirrored. It reads the map only, so the answer does not
    depend on the leg's current posture or the path it came by.
*   **`ReachBudget` (new record in `Mayday.Domain.MotionPlanning`).** Holds
    `MaxRotation` (R0), `MaxShift` (T0) and `Center` (the standing-still lean
    position). `Clamp(Motion)` returns a `ReachClamp(Motion, double Budget,
    bool WasClamped)`; the motion is the same instance when b ≤ 1 (within
    1e-9). `ReachBudget.Measured` holds the measured values. It is a namespace
    root type because the planner, the composition root and sway use it. It
    holds no mutable state.
*   **`TrackingMaydayMotionPlanner`.** Its constructor takes a `ReachBudget`,
    because the repository passes dependencies through constructors. The `Goal`
    setter clamps, logs when `WasClamped`, stores the clamped goal and builds
    the plan from it. The tracking loop and `Stance` do not change.
*   **Callers of the planner constructor.** `MaydayRobotFactory` (three places,
    one of them `StepByStepLearningMaydayMotionPlanner`, which passes it on)
    and the `MaydayLegTests` fixture pass `ReachBudget.Measured`. The
    `MaydayLegTests` tests set leg postures and tip positions directly, never a
    lean goal, so the clamp never touches them.
*   **`SwayStep` (new, `Mayday.Behaviors.Internal`).** Two pure functions taken
    out of `SwayBehaviorController`: `Next(previousGoal, swayAmount)` adds the
    amount and moves halfway back to standing still, and
    `RandomAmount(Random, maxShift, maxRotation)` draws a sway amount from the
    given generator. Tests call both with a seeded `Random`; the controller
    calls them with its own.

### How the clamp scales a lean

*   **Shift**: s = |lean position − `Center`|, in the ground frame.
*   **Rotation**: θ = `Q.Angle` of the lean's rotation, 0 to 0.5 rev after the fix.
*   **Budget**: b = θ/R0 + s/T0.
*   **If b > 1**: new rotation = lean rotation `* (1/b)`, which keeps
    `Q.Axis`; new position = `Center` + (position − `Center`)·(1/b). Twist and
    stance radius stay. The result has b = 1 within float precision.

### How R0 and T0 are measured and guarded

Both tests run on echo with the default posture map, in the gate, under a
combined budget of 10 s on the development machine:

1.  **Single extremes.** For each sampled rotation axis, a binary search to
    0.0003 rev finds the largest rotation at which every tip is covered; for each
    sampled shift direction, a binary search to 0.5 mm does the same for the
    shift. The test prints the smallest values found and asserts that
    `ReachBudget.Measured`'s R0 and T0 are at most those minus the margin. The
    first run supplies the values.
2.  **Coverage within the budget.** For fixed edge points and a seeded random
    sample, it asserts that every leg's tip is covered, and on failure names
    the leg, rotation and shift.
    *   **Fixed edge points**: each sampled rotation axis paired with each
        sampled shift direction, with rotation shares 0, 0.25, 0.5, 0.75 and 1
        of the budget (b = 1).
    *   **Random sample**: 500 leans from a seeded generator, with a random
        rotation axis (uniform on the sphere), a random shift direction and a
        random b in (0, 1] split randomly between rotation and shift.

Samples: rotation axes ±x, ±y, ±z, the four roll–pitch diagonals, and the six
horizontal leg-mount directions (12 axes after removing duplicates of ±x, ±y);
shift directions ±x, ±y, ±z, the eight cube diagonals, and the six leg-mount
directions (20 directions). Each sample computes the target tips with
`Stance`, converts each into its leg's frame, and asks that leg's map
(`Covers`). No joints move, so the result does not depend on where the legs
were before.

Margin: 1/64 m, one map cell when this was designed. For translation that is 1/64 m off T0. For rotation it is
the angle that moves the farthest tip by 1/64 m, about 0.011 rev at the
default stance, a large share of a limit in the 0.03–0.06 rev range.

### Verification on the robot

*   **Tilt and turn tests**: three manual tests (roll, pitch, yaw), described in
    file 12. They set goals through the planner, so the clamp is part of the
    run.
*   **Sway test**: one manual test, described in file 15. It runs the real sway
    behavior.
*   **Echo first**: each has a gated echo twin that sets the same goals,
    applies each with `SetStance` directly (the periodic scheduler cannot be
    stepped under fake time) and asserts coverage.

## Risks

| Risk | Mitigation |
|---|---|
| Tips move in joint space between goals, so a foot can slide or lift while moving even when every goal is covered. | Steps of 0.01 rev in the manual tests; questions ask about feet at rest after each step; sway's goals are a fraction of the budget. Smooth movement stays a planner limitation in the README. |
| A covered posture can hit the body (MAY-76). | The manual tests are the only check; the operator watches and the test always sits the robot down. |
| Coverage is sampled, not proven; a lean between samples can be uncovered. | Fixed weak directions plus a seeded random sample over the whole budget; the gated test fails on any uncovered sample. |
| The map is accurate to about 13 mm, so a covered tip can still be off its target by that much. | Coverage, not tip accuracy, is what the budget guarantees. The manual tests check accuracy by eye. |
| The thorax gets closer to the ground when tilted: at a 0.04 rev roll the lower mount is about 0.08 − 0.10·sin(0.04 rev) ≈ 5.5 cm up, less with a downward shift. | The single-extremes test prints the lowest mount height inside the budget; a value below 2 cm is raised with the owner before merging. |
| The `Q` fixes change a `RobotDomain` root type used by every robot. | Separate `fix:` commits with their own tests; the solution is built and every dependent test project runs. |
| Raising the measured budget later is a Critical change. | The budget comes from measurement with a stated margin, not a guess. |
| Gate run time grows. | 10 s budget for the two sweeps; sample less densely rather than drop a test. |
| Security and privacy. | None: no network, no secrets, no personal data. |

## Alternatives Considered

### Alternative A: A hand-picked rotation limit (0.04 rev)

*   **Pros**: No sweep test; one number chosen up front.
*   **Cons**: Nothing shows the legs reach it, and a miss fails silently.
    Raising or removing a motion limit later is Critical, so a guess that is
    too low makes every tuning step a Critical pull request.
*   **Reason for Rejection**: The limit has to come from evidence.

### Alternative B: A separate limit per rotation axis

*   **Pros**: Roll, pitch and yaw each get their own range.
*   **Cons**: The lean stores rotation as a quaternion and nothing converts it
    back to roll, pitch and yaw: new `RobotDomain` code with rotation-order,
    wrap-around and gimbal edge cases. Per-axis limits also do not bound
    combined tilts: a 0.04 rev roll plus a 0.04 rev pitch moves a corner tip
    about 8 cm, against 5.2–5.7 cm for one axis.
*   **Reason for Rejection**: More code and risk, and it misses the combined
    case. On a circle of feet the vertical tip travel is about r·sin θ whatever
    the tilt axis, so one angle is the meaningful bound.

### Alternative C: Store the rotation as roll, pitch and yaw in `Motion`

*   **Pros**: A per-axis limit would need no conversion.
*   **Cons**: Changes a central record across planning, behavior and tests.
*   **Reason for Rejection**: Too invasive once per-axis limits were rejected.

### Alternative D: Limit rotation only, measured with the body centred

*   **Pros**: The smallest change: one limit, no translation clamp.
*   **Cons**: Sway shifts the body by up to about 12 cm; a tilt near the limit
    plus a large shift can be uncovered.
*   **Reason for Rejection**: With sway rotation in scope (an owner decision),
    shift and rotation have to be limited together.

### Alternative E: Sway keeps inside its own range, planner limits rotation only

*   **Pros**: The planner limit stays simple.
*   **Cons**: Two sets of limits to keep in step; other callers that combine
    shift and rotation are unprotected.
*   **Reason for Rejection**: Limits belong to planning
    (`MotionPlanning/README.md:188`). Sway still draws within half the budget
    (Goals), but the planner's clamp is what guarantees it.

### Alternative F: Measure the rotation limit at sway's largest shift

*   **Pros**: One rotation limit, safe for sway as it is.
*   **Cons**: The limit shrinks to what fits with a 12 cm shift; translation
    stays unlimited for other callers.
*   **Reason for Rejection**: A shared budget covers every caller and keeps as
    much rotation as the shift leaves.

### Alternative G: Other shapes for the translation limit

*   **Separate range per axis**: full range per direction, but a diagonal shift
    is up to √3 times one axis and clamping one axis changes the shift's
    direction; three or four numbers to measure.
*   **Horizontal radius plus a vertical range**: matches the circle of feet,
    but two or three numbers, and the horizontal reach is not round.
*   **Reason for Rejection**: One distance is one number and keeps the shift's
    direction when clamped.

### Alternative H: Other ways to split reach between rotation and shift

*   **The owner sets one limit, the sweep finds the other**: explicit priority,
    but a rotation limit set too high leaves almost no shift.
*   **Both limits shrink by one factor**: no hand-picked number, but each part
    stays well below its own extreme even when the other is unused.
*   **Reason for Rejection**: The shared budget allows full rotation with no
    shift and full shift with no rotation.

### Alternative I: Clamp in `Stance` instead of the planner

*   **Pros**: Every path goes through `Stance`, direct structure calls included.
*   **Cons**: Mixes policy into pure geometry, and sway, which reads `Goal`
    back, would see the unclamped goal and could walk past the budget.
*   **Reason for Rejection**: The planner owns limits, and storing the clamped
    goal keeps sway inside the budget.

### Alternative J: Reject an over-budget goal instead of clamping

*   **Pros**: The caller learns the goal was too much.
*   **Cons**: Sway would need to handle rejections.
*   **Reason for Rejection**: The owner chose clamping; each clamp is logged.

### Alternative K: Other ways to log a clamp

*   **Inject a log callback**: testable, but the project's only injected logger.
*   **Log only when clamping starts and stops**: less noise, loses per-step
    values and needs planner state.
*   **Reason for Rejection**: Console logging matches nearby code; with sway
    drawing inside the budget, clamps are rare.

### Alternative L: Split sway rotation into its own issue

*   **Pros**: MAY-111 shrinks to tilting in place with a rotation-only limit;
    the `Q.Random` fix, the translation limit and the sway work move out.
*   **Cons**: The feature would end without sway using rotation, which is what
    the owner wants from it.
*   **Reason for Rejection**: Owner decision (2026-11-30), made after the
    review recommended the split.

### Alternative M: Search for a covered lean at runtime instead of a measured budget

*   **Pros**: With `Covers`, the planner could scale an uncovered goal toward
    standing still until all six tips are covered: exact, no measured
    constants, nothing to re-measure when the map changes.
*   **Cons**: The limit would vary by direction and goal, which makes sway's
    behavior and the manual tests less predictable; the planner would need
    each leg's map; a map hole inside the range would cut a single direction
    short without warning.
*   **Reason for Rejection**: The owner chose a predictable, measured budget.
    `Covers` makes a runtime check possible later, for example as part of
    MAY-76.

--------------------------------------------------------------------------------

## Non-Functional Requirements

*   **Safety**: the budget is a new motion limit. Adding it is Medium risk;
    raising or removing it later is Critical. The pull request is **High**
    risk: it changes `RobotDomain.Geometry.Q`, a `RobotDomain` root type, and
    changes an existing test (`StanceTests.cs:214`).
*   **Gate run time**: the two sweeps, the echo twins and the new unit tests
    stay within 10 s together on the development machine.
*   **Rollback**: nothing persisted changes. Reverting the commits restores the
    old behavior.

## Implementation Notes

Where the implementation differs from this design. The rest of the design
describes the plan as reviewed; the component READMEs describe what was built.

*   **Measuring R0 and T0**: the sweep scans outward in steps of 0.0003 rev and
    0.5 mm instead of a binary search, because the map has holes and bisection
    can step over one. It samples 26 directions, from the centre of a 3×3×3
    grid to its other cells, both as rotation axes and as shift directions,
    instead of 12 axes and 20 directions. They include the leg-mount
    directions. Results: [lean reach budget](../../knowledge/findings/lean-reach-budget.md).
*   **Clamp tolerance**: `ReachBudget.Clamp` leaves a lean up to 1e-5 over the
    budget unchanged, so a goal already on the edge is not clamped again by
    float rounding in `Q`.
*   **Planner construction**: `TrackingMaydayMotionPlanner` and
    `StepByStepLearningMaydayMotionPlanner` take the `ReachBudget` as a
    constructor parameter; the factories and tests pass `ReachBudget.Measured`.
*   **Manual tilt and turn tests (file 12)**: they step to 0.03 rev, not R0,
    and move three times faster than planned: each step takes 2/3 s plus
    1/3 s to settle; standing up takes 2 s plus 1 s. The operator dropped the
    feet-at-rest questions, here and in the sway test. One prompt window stays
    open through each test and shows what the robot is doing between
    questions. This came in its own commit, `feat: keep the manual test
    prompt window open while the robot moves`.
*   **Sway (files 13 to 15, commit 9)**: the planned random walk was built and
    run on the robot first: half-budget amounts, pulled halfway back each step.
    It stayed within the budget but used only about 0.36 of it on average, and
    the operator saw too little motion
    ([failed attempt](../../knowledge/failed-attempts/sway-random-walk-within-half-budget.md)).
    Commit 9 instead draws each goal's lean uniformly within the budget
    (`SwayStep.RandomTarget`, about 0.86 of it on average). Each goal arrives
    at the end of its 2 s period rather than after 0.2 s. `SwayStep.Next` and
    `RandomAmount` were removed. The draws use only the caller's seeded
    `Random`, never `Q.Random` or `Xyz.Random`, which have their own unseeded
    generators. The echo twin sets 200 such targets.
*   **Commit 10** also records the abandoned sway and a task summary
    ([MAY-111 task summary](../../knowledge/task-summaries/may-111-thorax-tilt.md)).

## Detailed Implementation Plan

One branch and one pull request that fixes MAY-111. Commits in this order, each
with its tests and docs. Each `fix:` and `feat:` commit names a test that fails
against the commit before it and passes with it.

| # | Commit subject | Red against the previous commit |
|---|---|---|
| 1 | `fix: normalize the random rotation axis in Q.Random` | A test that 1,000 `Q.Random` draws are unit length. |
| 2 | `fix: measure Q angle and axis along the shorter rotation` | Tests that a W < 0 rotation reads under half a revolution and `q * 0.5` halves it the same way; W slightly above 1 reads 0, not NaN. |
| 3 | `test: pin Stance tip positions for rotated and shifted leans` | Existing behavior; each new test shown able to fail by breaking its expected value once. |
| 4 | `feat: let a posture map tell whether it covers a tip position` | `Covers` tests for a missing cell and a missing neighbour. |
| 5 | `feat: measure the reach budget of Mayday's thorax lean` | `ReachBudget` clamp tests against a stub that returns the motion unchanged; the sweeps. |
| 6 | `feat: clamp the planner's goal to the reach budget` | Planner tests: an over-budget goal reads back clamped. |
| 7 | `test: rotate Mayday on each axis by hand and on echo` | New tests on commit 6's behavior; the echo twin shown able to fail with an over-budget step. |
| 8 | `refactor: move sway's next-goal step into SwayStep` | None: existing behavior, pinned by translation-only `SwayStep` tests. |
| 9 | `feat: let Mayday sway with random rotations` | `SwayStep` tests that draws include rotation and stay within half the budget. |
| 10 | `docs: record the measured reach budget of Mayday's lean` | Not run: documentation only. |

Between commits 6 and 9, sway still draws shifts from the ±7 cm cube, so the
planner may clamp some of its goals; commit 9 replaces that draw.

### Target Files to Create/Modify

#### 1. `RobotDomain/Geometry/Q.cs` (Modify)

*   **Type / Scope**: Library fix (commits 1, 2).
*   **Proposed Changes**:
    *   Commit 1: `Random(maxRotation)` normalizes the drawn axis before
        `FromAxisAngle`.
    *   Commit 2: `Angle` and `Axis` work on the quaternion flipped to W ≥ 0 when
        W < 0, with W limited to at most 1 before `acos`. `Angle` returns
        0 to 0.5 rev. Replace the comment at line 51, which wrongly says the value is
        half a rotation.
    *   XML docs state the contract: the shorter rotation and its axis.

#### 2. `RobotDomainTests/Unit/Geometry/QTests.cs` and `TransformTests.cs` (Modify)

*   **Type / Scope**: Unit tests (commits 1, 2).
*   **Proposed Changes**:
    *   `QTests`, commit 1: `Q.Random` draws are unit length (|q| within 1e-6).
    *   `QTests`, commit 2: `Angle` and `Axis` of a W < 0 rotation; `q * 0.5`
        of a W < 0 rotation; W just above 1 gives 0 and no throw; identity.
    *   `TransformTests`, commit 2: `InDirectionTo(identity, 0.5)` from a
        transform whose rotation has W < 0 halves the shorter rotation. The
        existing `InDirectionTo` tests (lines 78–97) stay as they are.
*   Update `RobotDomain/Geometry/README.md` where it describes `Q.Angle`. Build
    the solution and run every test project that depends on `RobotDomain`.

#### 3. `Mayday/MaydayTests/Unit/Domain/MotionPlanning/StanceTests.cs` (Modify)

*   **Type / Scope**: Unit test (commit 3).
*   **Proposed Changes**: A `[Theory]` with `TheoryData<TestInput>` rows per
    leg for:
    *   roll, pitch and yaw at ±0.1 rev;
    *   a combined roll and pitch;
    *   a shift of 2 cm on each axis;
    *   a shift combined with a roll.

    Expected tips are written as trigonometry in the rows. One sign test per
    axis for the right-hand rule. `GivenPositiveRollLean_…` (line 214) uses
    `new Rpy(Angle.FromRevolutions(0.1), Angle.Zero, Angle.Zero)`. All rotations
    use the `Rpy(Angle, Angle, Angle)` constructor with `Angle.FromRevolutions`. Tips are compared with
    `Xyz.IsAlmostEqual` and a 0.1 mm tolerance (float precision in
    `Q.Rotate`), not `Transform.IsAlmostEqual`, whose rotation tolerance is not
    an angle
    ([MAY-91: Need: Transform.IsAlmostEqual compares rotations within the given angle](https://linear.app/mayday-robot/issue/MAY-91)).

#### 4. `Mayday/Mayday/Domain/LegPostureByPositionMap.cs`, `LegPostureByPositionMapDictImpl.cs`, `Internal/MirroredInYLegPostureByPositionMap.cs` (Modify)

*   **Type / Scope**: Domain interface and implementations (commit 4).
*   **Proposed Changes**:
    *   Add `bool Covers(Xyz tipPosition)` to the interface, with an XML doc
        stating the contract: true when `GetFor` would find postures for the
        tip's cell and the cell it blends with, so it would not fall back to
        the current posture.
    *   `DictImpl` implements it with `GetCellCenterPositionFor`,
        `GetNeighborCellCenterPositionFor` and `Map.LookFor`.
    *   The mirrored map forwards it with Y negated.
    *   Update `Mayday/Mayday/Domain/README.md` (the map's interface).

#### 5. `Mayday/MaydayTests/Unit/Domain/LegPostureByPositionMapDictImplTests.cs` and `Unit/Domain/Internal/MirroredInYLegPostureByPositionMapTests.cs` (Modify, or Create if absent)

*   **Type / Scope**: Unit tests (commit 4).
*   **Proposed Changes**:
    *   A tip in a mapped cell whose neighbour is mapped: covered.
    *   Missing cell: not covered.
    *   Missing neighbour only: not covered.
    *   Mirrored: covers the mirrored tip.

#### 6. `Mayday/Mayday/Domain/MotionPlanning/ReachBudget.cs` (Create)

*   **Type / Scope**: Domain record (commit 5).
*   **Proposed Changes**:

    ```text
    public record ReachBudget(Angle MaxRotation, Length MaxShift, Xyz Center)   // MaxRotation = R0, MaxShift = T0
        double Of(Transform lean)            // b = lean.Q.Angle / R0 + |lean.Xyz - Center| / T0
        ReachClamp Clamp(Motion motion)      // same instance when b <= 1 + 1e-9
        static ReachBudget Measured          // measured R0, T0; Center = Motion.StandingStill.Lean.Xyz
    public record ReachClamp(Motion Motion, double Budget, bool WasClamped)
    ```

    *   The constructor rejects a non-positive limit.
    *   Scaling as in the Technical Plan: rotation `* (1/b)`, shift
        `(xyz − Center) * (1/b)`.
    *   XML docs state the contract only. A comment beside `Measured` gives the
        values, margin, shrink factor (if any), method and date.

#### 7. `Mayday/MaydayTests/Unit/Domain/MotionPlanning/ReachBudgetTests.cs` (Create)

*   **Type / Scope**: Unit test (commit 5). Uses test limits, not `Measured`.
*   **Proposed Changes**: Rows for:
    *   within budget: same instance, `WasClamped` false;
    *   b exactly 1: unchanged;
    *   rotation only, shift only, and both over budget: scaled by 1/b, b = 1
        within 1e-6;
    *   axis and direction kept;
    *   twist and stance radius kept;
    *   a rotation with W < 0;
    *   identity rotation with a shift;
    *   non-positive limits throw.

#### 8. `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Base/ReachSweep.cs` and `Integration/Domain/MotionPlanning/ReachSweepTests.cs` (Create)

*   **Type / Scope**: Test helper and gated integration tests on echo (commit 5).
*   **Proposed Changes**:
    *   `ReachSweep.UncoveredLegs(Motion)` computes `Stance` tips, converts each
        into its leg's frame with the thorax mount transform, and returns the
        legs whose map (default map for left legs, mirrored for right legs)
        does not cover the tip.
    *   `ReachSweepTests` holds the single-extremes test and the coverage test
        described in the Technical Plan, with the sample sets listed there and a
        fixed seed. The single-extremes test also prints the lowest mount
        height within the budget.

#### 9. `Mayday/Mayday/Domain/MotionPlanning/TrackingMaydayMotionPlanner.cs` and `StepByStepLearningMaydayMotionPlanner.cs` (Modify)

*   **Type / Scope**: Domain planner (commit 6).
*   **Proposed Changes**:
    *   The constructor takes `ReachBudget reachBudget`, and the subclass
        passes it on.
    *   The `Goal` setter maps the incoming `Timed<Motion>` through
        `reachBudget.Clamp`. When `WasClamped`, it writes one `Console.WriteLine`
        with b and the requested and clamped angle (revolutions) and shift (cm).
        It stores the clamped goal and builds the plan from it.
    *   The `Goal` XML doc says it returns the goal as clamped to the reach
        budget, which may differ from the value set. The class doc says goals
        are kept within the budget.

#### 10. `Mayday/Mayday/Robots/MaydayRobotFactory.cs` and `Mayday/MaydayTests/Integration/MaydayLegTests.cs` (Modify)

*   **Type / Scope**: Composition root and test fixture (commit 6).
*   **Proposed Changes**: Pass `ReachBudget.Measured` at `MaydayRobotFactory.cs`
    lines 24, 37 and 54, and at `MaydayLegTests.cs` line 46. No assertion
    changes in `MaydayLegTests`.

#### 11. `Mayday/MaydayTests/Integration/Domain/MotionPlanning/TrackingMaydayMotionPlannerTests.cs` (Create)

*   **Type / Scope**: Integration test on echo (commit 6).
*   **Proposed Changes**:
    *   A goal within budget reads back as the same instance.
    *   A goal over budget reads back clamped (b = 1, same axis and direction),
        and `Plan`'s target is the clamped motion.
    *   `Goal = None` gives no plan.
    *   No log assertion.

#### 12. `Mayday/MaydayTests/Integration/Domain/MotionPlanning/LeanManualTests.cs` (Create)

*   **Type / Scope**: Manual robot tests and echo twins (commit 7).
*   **Proposed Changes**: Three `[ManualRobotFact]` methods (roll, pitch, yaw),
    modelled on `MaydayStructureManualTests`. Each runs this sequence:
    1.  **Set up.** Create the `DynamixelJointFactory` with a joints
        cancellation source, the structure with the default map, and a
        `TrackingMaydayMotionPlanner` with `ReachBudget.Measured`.
    2.  **Stand.** Set the `StandingWide` leg posture (the fixed standing joint
        angles sway also wakes up into) through the planner and settle 3 s. Set
        `Goal` to the standing-still motion, start tracking with a separate
        tracking cancellation source, and settle 3 s.
    3.  **Confirm.** The operator confirms: "Is Mayday standing still on all six
        feet, body level, about 8 cm above the floor?"
    4.  **Step.** Rotation angles 0.01 rev, 0.02 rev, … up to the largest
        multiple of 0.01 rev below R0, then R0 exactly; back through the same angles to 0; the same
        in the negative direction; 0. Each step sets `Goal` and waits 2 s plus
        1 s to settle.
    5.  **Ask**, one question per direction, giving R0 in revolutions:
        *   Roll +: "Did the left side of the body rise, up to about N rev?"
        *   Roll −: "Did the right side of the body rise, up to about N rev?"
        *   Pitch +: "Did the front of the body dip, up to about N rev?"
        *   Pitch −: "Did the front of the body rise, up to about N rev?"
        *   Yaw +: "Did the body turn left (anticlockwise seen from above), up
            to about N rev?"
        *   Yaw −: "Did the body turn right, up to about N rev?"
        *   After each direction, also: "After each step, were all six feet at
            rest in the same place, none lifted?"
    6.  **Tear down**, in `finally`: cancel the tracking source and wait 1 s
        for the loop to stop; set the `Sitting` posture through the structure
        and settle; cancel the joints source.

    A gated `[Fact]` echo twin per axis runs steps 1–4 on echo without tracking.
    For each step it sets `Goal`, reads it back, calls
    `structure.SetStance(goal)` directly and asserts
    `ReachSweep.UncoveredLegs` is empty. Not `PhysicalRobotFact`, so the
    pre-push gate never runs the manual tests unattended.

#### 13. `Mayday/Mayday/Behaviors/Internal/SwayStep.cs` (Create) and `Mayday/Mayday/Behaviors/SwayBehaviorController.cs` (Modify)

*   **Type / Scope**: Behavior refactoring (commit 8), then behavior change
    (commit 9).
*   **Proposed Changes**:
    *   **Commit 8, refactoring:**
        *   `Next(Motion previousGoal, Transform swayAmount)` holds the body of
            `CreateGoalTowardsCenterWithSway`.
        *   `RandomAmount(Random random, Length maxShift, Angle maxRotation)`
            draws as today: a shift from the ±`maxShift` cube, and a rotation
            of up to `maxRotation` about a normalized random axis.
        *   The controller owns one `Random` and calls both. No behavior change:
            rotation stays zero.
    *   **Commit 9, behavior change:**
        *   `RandomAmount` draws its shift uniformly within a ball of radius
            `maxShift`.
        *   The controller passes `maxShift = ReachBudget.Measured.MaxShift / 2`
            and `maxRotation = ReachBudget.Measured.MaxRotation / 2`, and the
            TODO is removed.
        *   A goal within budget plus a draw within half the budget, pulled
            halfway back to centre, stays within budget, so the clamp seldom
            fires.

#### 14. `Mayday/MaydayTests/Unit/Behaviors/Internal/SwayStepTests.cs` (Create)

*   **Type / Scope**: Unit test (commits 8, 9). Placed to mirror
    `Mayday.Behaviors.Internal`.
*   **Proposed Changes**:
    *   **Commit 8:**
        *   `Next` from a shifted goal with zero sway lands halfway to standing
            still.
        *   `RandomAmount` with a seeded `Random` and zero rotation gives a
            shift inside the cube.
    *   **Commit 9:**
        *   Draws include rotation, stay within `maxShift` and `maxRotation`,
            and are unit length.
        *   `Next` from a rotated goal with zero sway halves the rotation about
            the same axis.
        *   1,000 steps of `Next` with seeded draws keep every goal unit length
            and within `ReachBudget.Measured` (b ≤ 1).

#### 15. `Mayday/MaydayTests/Integration/Behaviors/SwayBehaviorManualTests.cs` (Create)

*   **Type / Scope**: Manual robot test and echo twin (commit 9).
*   **Proposed Changes**: One `[ManualRobotFact]`, modelled on
    `MaydayStructureManualTests`:
    1.  **Set up.** Use two cancellation sources: one for sway and the planner,
        one for the joints. If one token did both, stopping sway would release
        the joints before the robot sits down.
    2.  **Confirm.** The operator confirms: "Is Mayday sitting, with at least
        30 cm of clear space around it?"
    3.  **Run.** Start the `SwayBehaviorController` on a background task (it
        wakes up through `Sitting` and `StandingWide`, then sways every 2 s).
        After 60 s, cancel the sway source and wait for the task to finish. The
        scheduler may finish its current 2 s wait first.
    4.  **Ask**, one question each:
        *   "Did the body shift, tilt and turn, in changing directions?"
        *   "Did it keep returning toward the centre, never staying leaned to
            one side?"
        *   "Between moves, while at rest, was every foot in the same place,
            none sliding, lifted or left behind?"
    5.  **Tear down**, in `finally`: wait 1 s, set the `Sitting` posture through
        the structure, settle, cancel the joints source.

    The echo twin, a gated `[Fact]`, runs 200 steps of `SwayStep.Next` with
    `SwayStep.RandomAmount` from a seeded `Random` and the commit 9 limits.
    For each step it sets the planner's `Goal`, reads it back, applies it with
    `SetStance` on an echo structure, and asserts the goal was not clamped and
    `ReachSweep.UncoveredLegs` is empty.

#### 16. `Mayday/Mayday/Domain/MotionPlanning/README.md` (Modify)

*   **Type / Scope**: Documentation (commits 5, 6).
*   **Proposed Changes**:
    *   Public APIs: `ReachBudget`, `ReachClamp`.
    *   Interface: the planner's constructor, and `Goal` returning the clamped
        goal.
    *   Invariants (line 188): planning enforces the reach budget for goals set
        through the planner; direct structure calls are not clamped.
    *   The sign convention.
    *   Limitations (line 215): the reach budget is done; a general
        reachability check, joint limits and smooth movement between goals stay
        planned.

#### 17. `Mayday/Mayday/Behaviors/README.md`, `Mayday/Mayday/Robots/README.md` (Modify)

*   **Type / Scope**: Documentation (commits 6, 9).
*   **Proposed Changes**:
    *   Behaviors: sway draws within half the budget and relies on the
        planner's clamp as a safety net. `SwayStep` lives in `Internal`.
    *   Robots: the factory passes `ReachBudget.Measured` to the planners.

#### 18. Test READMEs (Modify/Create)

*   **Type / Scope**: Documentation (commits 3–9).
*   **Proposed Changes**:
    *   `Mayday/MaydayTests/Unit/Domain/MotionPlanning/README.md`: the new
        `Stance` and `ReachBudget` tests; `Rpy`'s double constructor takes
        revolutions.
    *   `Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md`
        (create): the sweeps, the planner tests, the manual tests and their
        twins, and how to run the manual ones.
    *   `Mayday/MaydayTests/Integration/Behaviors/README.md` and
        `Mayday/MaydayTests/Unit/Behaviors/Internal/README.md` (create): the
        sway tests.
    *   `Mayday/MaydayTests/Integration/Domain/README.md`,
        `Mayday/MaydayTests/Integration/README.md`,
        `Mayday/MaydayTests/Unit/Domain/README.md`,
        `Mayday/MaydayTests/README.md`: list the new folders and tests.

#### 19. `knowledge/findings/lean-reach-budget.md` and `knowledge/INDEX.md` (Create/Modify)

*   **Type / Scope**: Knowledge record (commit 10, its own `docs:` commit,
    written through the `record-knowledge` skill).
*   **Proposed Changes**: The measured R0 and T0, the margin, any shrink
    factor, the sample sets and seed, the date, which axis or direction set
    each limit, and the lowest mount height.

### Verification Plan

*   **Compilation/Build**: `dotnet build Mayday.sln`, with
    `TreatWarningsAsErrors` and NsDepCop passing. `Mayday.Behaviors` depending
    on `Mayday.Domain.MotionPlanning` is allowed by `config.nsdepcop`.
*   **Unit and integration tests**:
    *   `dotnet test RobotDomainTests\RobotDomainTests.csproj` (commits 1–2),
        then every test project in `scripts\test-projects.ps1`, because `Q`
        changed.
    *   `dotnet test Mayday\MaydayTests\MaydayTests.csproj` (commits 3–9).
*   **Red then green**: as listed in the commit table.
*   **Gate**: `scripts\gate.ps1` in Debug, including the sweeps and echo twins,
    within the 10 s budget for the new tests.
*   **On the robot**: the three manual rotation tests, then the sway manual
    test. The operator runs them after confirming the robot, port and
    conditions in the conversation.

--------------------------------------------------------------------------------

*Drafted with EGM*
