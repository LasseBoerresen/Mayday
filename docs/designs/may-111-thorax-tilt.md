# Mayday tilts its thorax in place

*   **Author:** LB
*   **Status:** Proposed
*   **Date:** 2026-11-30
*   **Issue:** [MAY-111: Need: Mayday tilts its thorax in place within a limit its legs can reach](https://linear.app/mayday-robot/issue/MAY-111/need-mayday-tilts-its-thorax-in-place-within-a-limit-its-legs-can)

--------------------------------------------------------------------------------

## Overview

Mayday's motion goal (`Motion`) has a lean: the pose of the thorax relative to
the ground. Today only the translation part of the lean is used. This design
makes the rotation part usable too: the thorax rolls, pitches or yaws in place
while all six feet stay where they are on flat ground. At the end, sway uses
it: the thorax sways with random tilts as well as random shifts.

The geometry already handles rotation. The work is to prove it with tests, to
find how far the legs can follow, and to stop planning from sending a lean
beyond that. Planning gives each lean a shared reach budget: the rotation
angle as a share of the largest reachable rotation, plus the shift away from
standing still as a share of the largest reachable shift, must not exceed one.
A lean over budget is scaled down as a whole. The budget is measured from the
leg posture map so that every lean within it is reachable, and checked on the
echo model and then on the robot.

## The Problem

Mayday cannot tilt its body, so sway only shifts it. Tilting is the next step
for sway, and later for walking. It is also a basic check that the kinematics
hold up when the body is not level.

Five facts make this more than switching rotation on:

1.  **Rotation is untested.** `Stance.GetTipPositionInThoraxFrameFor`
    (`Mayday/Mayday/Domain/MotionPlanning/Stance.cs:47`) subtracts the whole
    lean, rotation included, with the thorax origin, 8 cm above the ground, as
    pivot. Nothing produces a rotated lean: `SwayBehaviorController.cs:95` sets
    `maxRotation = Angle.Zero` as a precaution. The only rotation test
    (`StanceTests.cs:214`) checks the sign of an 18° roll and no tip position.
    `new Rpy(0.05, 0, 0)` is in revolutions, not radians.
2.  **There is no limit, for rotation or translation.** Planning checks no
    reachability and no joint limits
    (`Mayday/Mayday/Domain/MotionPlanning/README.md:215`). Any lean goes
    straight to the legs.
3.  **Going too far fails silently.** When the posture map has no cell for a
    target, `LegPostureByPositionMapDictImpl.cs:72` logs "using current" and
    keeps the leg where it is. Some legs freeze while others move, so the feet
    drag and no error is raised. That behavior stays as it is in this design;
    the limits keep goals in the range where it does not happen.
4.  **The movement is large, and shift and tilt add up.** At the default stance
    (radius 0.22 m, height 0.08 m), a 15° roll moves the left centre tip 5.4 cm
    down and the right centre tip 6.0 cm up. A combined 15° roll and pitch
    moves a corner tip about 8 cm. Sway adds up to 7 cm of random shift on top
    ([SwayBehaviorController.cs:76-77](Mayday/Mayday/Behaviors/SwayBehaviorController.cs:76)),
    so a rotation limit measured with the body centred does not hold during
    sway.
5.  **Sway is untested.** No test covers `SwayBehaviorController`. Its pull back
    to centre uses `Transform.InDirectionTo`
    (`RobotDomain/Geometry/Transform.cs:79`), which scales translation and
    rotation separately; its result for a rotated lean is unchecked.

The proposed solution has four parts: tests that pin rotated tip positions, an
echo test that measures the reach budget, a clamp in the planner that keeps
every goal within the budget, and sway rotation switched on with tests.

## Goals

*   **Lean is tested comprehensively.** A set of `Stance` tests covers roll,
    pitch and yaw in both directions, combined rotations, translation on each
    axis, and translation combined with rotation, all within the budget. Each
    test compares tip positions with expected values computed independently of
    the code under test: plain trigonometry written out in the test, for
    example a centre tip at y = r·cos θ − h·sin θ and z = −r·sin θ − h·cos θ for
    a roll θ, rather than values produced by `Transform` or `Q`. That way a bug
    in the rotation code cannot make its own test pass. The existing roll test
    (`StanceTests.cs:214`) is changed to fit this set. Changing its expectation
    makes the PR High risk, which the user has accepted.
*   **Rotation follows the right-hand rule.** A positive angle rotates the
    thorax about its own axis by the right-hand rule: positive roll about +x
    lifts the left (+y) side, positive pitch about +y lowers the front (+x), and
    positive yaw about +z turns the front to the left. One test per axis pins
    this, and the `MotionPlanning` README states it.
*   **A measured reach budget.** The budget of a lean is
    b = rotation angle / R0 + shift distance / T0, where the shift is measured
    from the `StandingStill` lean. R0 is the largest rotation every leg reaches
    with no shift, and T0 the largest shift every leg reaches with no rotation,
    both at the `StandingStill` stance radius and each reduced by one map cell
    (1/64 m of tip travel). An echo test then checks leans on the edge of the
    budget (b = 1), sampled across rotation axes and shift directions. If a leg
    misses any of them, because the real reach curves inward between the two
    extremes, R0 and T0 shrink by a common factor until every sampled edge
    point is reached. The values, margin and method sit next to the constants.
*   **The budget stays true.** The same test stays in the gate and fails if a
    change to the map or the geometry means a leg can no longer reach some
    sampled lean within the budget.
*   **Planning keeps every goal within the budget.** The `Goal` setter of
    `TrackingMaydayMotionPlanner` computes b for the goal's lean. If b > 1, it
    scales the rotation angle and the shift both by 1/b, keeping the rotation
    axis and the shift direction. `Goal` then returns the clamped motion. A lean
    with b ≤ 1 is stored unchanged. A tilt below R0 can still be reduced when
    the shift uses up part of the budget.
*   **Every clamp is visible.** Each clamp writes one log line with b and the
    requested and clamped values, angles in degrees and lengths in
    centimetres, to the console. No test checks the log line.
*   **Shown on the robot.** A manual test per rotation axis settles the robot at
    standing still, gets the operator's confirmation, steps through 0, +5°, …
    +R0, 0, −5°, … −R0, 0 with no shift, and asks the operator what they saw. It always
    ends standing still and then sitting.
*   **Sway tilts, as the last step.** `SwayBehaviorController` adds random
    rotation as well as random translation. Tests show that its goals with
    rotation pull back toward standing still, and that `InDirectionTo` moves a
    rotated lean toward its target. The planner's clamp keeps sway inside the
    budget, because sway reads the clamped goal back. A manual test runs sway
    on the robot for a minute and asks the operator whether the body shifts and
    tilts in changing directions, keeps returning toward the centre, and keeps
    every foot in place.

## Non-Goals

*   **Turning or walking.** `Motion.Twist` stays ignored.
*   **Separate limits per rotation axis.** Yaw shares the limit with roll and
    pitch, although yaw is limited by the coxa joints and not by how far a leg
    reaches down. The sweep includes yaw, so the shared limit is whichever axis
    gives out first. Tilting may lose some range as a result.
*   **Limiting stance radius.** The budget is measured at the `StandingStill`
    stance radius only, the one sway uses.
*   **Covering direct structure calls.** `MaydayStructure.SetStance` and
    `MoveThoraxTo` are not clamped. Only goals set through the planner are.
*   **A general reachability check, body collision (MAY-76) and analytical IK
    (MAY-74).** The sweep checks that a posture-map cell exists, not that the
    posture is free of collisions.
*   **Fixing the posture map's silent fallback.**

## Open Questions

*   **Shape of the translation limit** (decided 2026-11-30): one distance from
    the standing-still lean in any direction. A longer shift is scaled down to
    that distance, keeping its direction. Accepted cost: the limit is set by the
    weakest direction, probably vertical, so sideways range is lost.
*   **Splitting the reach between tilt and shift** (decided 2026-11-30): a
    shared budget, rotation/R0 + shift/T0 ≤ 1, instead of two independent
    limits. Accepted cost: a more complex clamp and test, the sweep must check
    the budget's edge, and sway's behavior near the edge is harder to predict.
*   **Log destination and volume** (decided 2026-11-30): `Console.WriteLine`,
    one line per clamp, as nearby code logs. Accepted cost: noisy under sway.
    The log line is not tested in this scope.

## Critical User Journeys (CUJs)

### CUJ 1: A developer tilts the body within the budget

*   **Given**: the planner is tracking `Motion.StandingStill` on the echo
    structure.
*   **When**: the developer sets a goal whose lean has a roll below R0 and no
    shift.
*   **Then**: `Goal` returns the same motion, nothing is logged, and each leg's
    tip is at the position given by the trigonometry for that roll.

### CUJ 2: A goal asks for too much

*   **Given**: the planner is tracking `Motion.StandingStill`.
*   **When**: a goal arrives whose lean is over budget (b > 1), for example a
    tilt of 0.8·R0 with a shift of 0.5·T0 (b = 1.3).
*   **Then**: `Goal` returns a motion with the rotation angle and the shift
    both scaled by 1/b, about the same axis and in the same direction, with the
    same stance radius, so b = 1. One log line gives b and the requested and
    clamped values.

### CUJ 3: A map or geometry change shrinks what the legs reach

*   **Given**: the budget constants R0 and T0 and the gated echo sweep test.
*   **When**: a change to the posture map, leg geometry or default stance means
    some leg falls back for a sampled lean within the budget.
*   **Then**: the gate fails and names the leg, rotation and shift.

### CUJ 4: The operator checks the tilt on the robot

*   **Given**: the robot is connected, clear to move, and the operator has
    confirmed it is settled at standing still.
*   **When**: the operator runs the manual test for one axis.
*   **Then**: the body tilts in the expected direction in steps of 5°, the feet
    neither slide nor lift, the operator answers one question per direction,
    and the robot ends standing still and then sitting, even if the test fails.

### CUJ 5: Mayday sways with tilts

*   **Given**: Mayday runs the sway behavior with rotation switched on.
*   **When**: sway's random walk asks for a lean over budget.
*   **Then**: the planner clamps it, sway continues from the clamped goal, and
    every leg keeps reaching its target. On the robot, the operator sees the
    body shift and tilt in changing directions around the centre with every
    foot in place.

## Technical Plan (Architecture)

### Where each part lives

```mermaid
flowchart LR
  Sway["SwayBehaviorController<br/>(Behaviors)"] -- "Goal = next lean" --> Planner
  Sway -- "reads Goal back (clamped)" --> Planner
  Factory["MaydayRobotFactory<br/>(Robots, composition root)"] -- "ReachBudget.Default" --> Planner
  Planner["TrackingMaydayMotionPlanner<br/>Goal setter clamps"] -- uses --> Budget["ReachBudget (new)<br/>Domain.MotionPlanning"]
  Planner -- "every 0.2 s: SetStance(goal)" --> Structure["DefaultMaydayStructure"]
  Structure --> Stance["Stance (unchanged)<br/>tip positions from lean"]
  Structure --> Map["Posture map lookup per leg"]
```

*   **`ReachBudget` (new record in `Mayday.Domain.MotionPlanning`).** It holds
    R0 (`Angle`), T0 (`Length`) and the centre the shift is measured from
    (`Motion.StandingStill.Lean.Xyz`). It has two operations:
    *   *Budget of a lean*: b = rotation angle / R0 + shift distance / T0.
    *   *Clamp a motion*: if b ≤ 1, return the same motion instance. If b > 1,
        return a motion whose lean has the rotation angle divided by b about the
        same axis, and the shift divided by b in the same direction. Twist and
        stance radius are unchanged.

    `ReachBudget.Default` holds the measured R0 and T0, with a comment giving
    the values, margin, method and date. It is a namespace root type because the
    planner, the composition root and sway all use it. It holds no state.
*   **`TrackingMaydayMotionPlanner`.** Its constructor takes a `ReachBudget`, as
    the repository passes dependencies through constructors. The `Goal` setter
    clamps the incoming motion with it, writes one `Console.WriteLine` line when
    b > 1, stores the clamped goal and builds the plan from it. `Goal` therefore
    returns the clamped goal. `TrackGoalOnce` and `Stance` do not change.
*   **Callers of the constructor.** `MaydayRobotFactory` (two places) passes
    `ReachBudget.Default`. `StepByStepLearningMaydayMotionPlanner` takes it and
    passes it on. The `MaydayLegTests` fixture passes `ReachBudget.Default`.
*   **`SwayBehaviorController`.** First, as a refactoring with no behavior
    change, the step that turns the previous goal and a sway amount into the
    next goal moves into a pure function that tests can call without the random
    generator. Then sway's `maxRotation` changes from zero to R0/2 as a
    starting value, to be tuned on the robot. The planner's clamp catches the
    steps that go over budget.
*   **`Stance` and the structure do not change.** The geometry already applies
    the rotation. Direct calls to `SetStance` or `MoveThoraxTo` stay unclamped.

### How the budget is computed from a lean

*   **Shift**: the distance between the lean's position and the standing-still
    position, both in the ground frame.
*   **Rotation angle**: taken from the lean's quaternion. A quaternion q and −q
    are the same orientation, so the code first flips q to have W ≥ 0, then
    limits W to at most 1 (float rounding can push it slightly above), then
    takes 2·acos(W). The result is between 0° and 180°.
*   This logic sits inside `ReachBudget`. `Q.Angle` (`Q.cs:52`) does neither
    step: it reports more than 180° when W < 0, and gives NaN when float
    rounding makes W slightly above 1. `Q * double` (`Q.cs:99`) is built on
    `Q.Angle`, so the clamp builds the scaled rotation with `Q.FromAxisAngle`
    from its own angle instead. Fixing `Q.Angle` is not part of this design;
    see the risk below.

### How R0 and T0 are measured

Two tests in `MaydayTests/Integration`, both on the echo structure with the
default posture map, both in the gate:

1.  **Single extremes.** For each sampled rotation axis, it increases the
    rotation in 0.5° steps until some leg misses its target. For each sampled
    shift direction, it increases the shift in 1 mm steps the same way. It
    prints the largest values reached and asserts that `ReachBudget.Default`'s
    R0 and T0 are at most those values minus the margin. The first run gives
    the values for `Default`.
2.  **Edge of the budget.** For each pair of sampled rotation axis and shift
    direction, and each split of the budget between them (rotation share 0,
    0.25, 0.5, 0.75 and 1, with the shift taking the rest so b = 1), it asserts
    that every leg reaches its target. On failure it names the leg, axis,
    direction and split. If this test fails for the measured values, R0 and T0
    shrink by a common factor until it passes, and the factor is recorded
    beside the constants.

Details shared by both:

*   **Samples.** Rotation axes: ±x, ±y, ±z and the four roll-pitch diagonals
    (10 axes). Shift directions: ±x, ±y, ±z and the eight cube diagonals
    (14 directions).
*   **"Reaches its target".** After `SetStance`, each leg's tip position from
    the structure's forward kinematics is within one map cell (1/64 m) of the
    position `Stance` asked for. A posture-map fallback leaves the leg where it
    was, which fails this check.
*   **Fixed start path.** The posture lookup depends on the current posture, so
    every sample starts from a fresh echo structure set to `StandingWide`, then
    `StandingStill`, then the sample's lean.
*   **Margin.** One map cell. For translation that is 1/64 m off T0. For
    rotation it is the angle that moves the farthest tip by 1/64 m, about 3.8°
    at the default stance, which is a large share of a limit in the 10–20°
    range.

### Verification on the robot

Three `[ManualRobotFact]` tests (roll, pitch, yaw) in
`MaydayTests/Integration/Domain/MotionPlanning`, modelled on
`MaydayStructureManualTests`. They drive the robot through the planner's `Goal`
so the clamp is part of what they run. Each one: the operator confirms the
robot is settled at standing still; the test steps 0, +5°, … +R0, 0, −5°, …
−R0, 0 with no shift, 2 s per step; it asks one question per direction naming
the body part, the direction and that no foot slid or lifted; and in a
`finally` block it returns to standing still and then sitting. The same
sequence runs first on echo as a gated test.

### Risks this plan carries

*   **`Q.Angle` and `Q * double` may be what "maybe rotation is buggy" meant.**
    Sway's pull back to centre uses `Transform.InDirectionTo`, which scales a
    rotation with `Q * double` and so with `Q.Angle`. With rotation switched on,
    a W slightly above 1 can throw from the `Q` constructor, and a W below 0 can
    turn the long way round. The `InDirectionTo` tests will show whether this
    happens. If it does, the fix is a separate `fix:` commit in
    `RobotDomain.Geometry` with its own tests, before sway rotation is switched
    on.
*   **The sweep samples; it does not prove.** A lean between samples can still
    miss. Finer samples cost run time in the gate.
*   **Body collision is not checked** (MAY-76). A reachable posture can still
    hit the body. The manual test is the only check of that.

## Alternatives Considered

### Alternative A: A hand-picked rotation limit (15°)

*   **Pros**: No sweep test; one number chosen up front.
*   **Cons**: Nothing shows the legs reach it, and a miss fails silently
    (posture-map fallback). Under the repository's risk rules, raising or
    removing a motion limit later is Critical, so a guess that is too low makes
    every tuning step a Critical pull request.
*   **Reason for Rejection**: The limit has to come from evidence. The echo
    sweep provides it.

### Alternative B: A separate clamp on each rotation axis

*   **Pros**: Roll, pitch and yaw each get their own range; yaw, which the coxa
    limits, would not cost tilt range.
*   **Cons**: The lean stores rotation as a quaternion, and nothing converts it
    back to roll, pitch and yaw. The conversion would be new `RobotDomain` code
    with rotation-order, wrap-around (350° is −10°) and gimbal edge cases.
    Separate limits also do not bound combined tilts: 15° of roll plus 15° of
    pitch moves a corner tip about 8 cm, against about 5.7 cm for one axis.
*   **Reason for Rejection**: More code and risk, and it still misses the
    combined case. The total rotation angle is one number, and on a circle of
    feet the vertical tip travel is about r·sin θ whatever the tilt axis.

### Alternative C: Store the rotation as roll, pitch and yaw in `Motion`

*   **Pros**: A per-axis clamp would need no conversion.
*   **Cons**: Changes a central record used across planning, behavior and
    tests.
*   **Reason for Rejection**: Too invasive for what it buys, once per-axis
    limits were rejected.

### Alternative D: Limit rotation only, measured with the body centred

*   **Pros**: The smallest change: one limit, no translation clamp. It was the
    first plan, when sway rotation was out of scope.
*   **Cons**: Sway adds up to 7 cm of random shift. A tilt near the limit plus
    a large shift can leave the posture map.
*   **Reason for Rejection**: Switching sway rotation on brought shift and tilt
    together, so both have to be limited together.

### Alternative E: Sway keeps inside its own range

*   **Pros**: The planner limit stays a simple rotation limit; sway caps its own
    rotation and shift below it.
*   **Cons**: Two sets of limits to keep in step, and any other behavior that
    combines shift and tilt is unprotected.
*   **Reason for Rejection**: Limits belong to planning
    (`MotionPlanning/README.md:188`), so every caller of the planner is covered.

### Alternative F: Measure the rotation limit at sway's largest shift

*   **Pros**: One rotation limit, safe for sway as it is.
*   **Cons**: The limit shrinks to what fits with a 7 cm shift, which may leave
    little tilt. Translation would still be unlimited for other callers.
*   **Reason for Rejection**: Clamping translation in the planner too covers
    every caller and keeps as much tilt as the budget allows.

### Alternative G: Other shapes for the translation limit

*   **Separate range per axis**: each direction gets its full range, but a
    diagonal shift is up to √3 times one axis, clamping one axis changes the
    shift's direction, and there are three or four numbers to measure.
*   **Horizontal radius plus a vertical range**: matches the circle of feet, but
    needs two or three numbers, and the horizontal reach is not exactly round.
*   **Reason for Rejection**: One distance in any direction is one number and
    keeps the shift's direction when clamped. Accepted cost: the weakest
    direction, probably vertical, sets the distance.

### Alternative H: Other ways to split reach between tilt and shift

*   **The owner sets one limit, the sweep finds the other**: the priority is
    explicit, but a rotation limit set too high leaves almost no shift, and
    every change needs a new sweep.
*   **Both limits shrink by one factor (k·R0, k·T0)**: no hand-picked number,
    but each part is held well below its own extreme even when the other is
    unused.
*   **Reason for Rejection**: The shared budget allows full tilt with no shift
    and full shift with no tilt. Accepted cost: a more complex clamp and test,
    and the sweep must check the budget's edge.

### Alternative I: Clamp in `Stance` instead of the planner

*   **Pros**: Every path goes through `Stance`, including direct calls to
    `SetStance` and `MoveThoraxTo`.
*   **Cons**: `Stance` is pure geometry; a limit there mixes policy into it.
    Sway, which reads `Goal` back, would see the unclamped goal and could walk
    off beyond the budget.
*   **Reason for Rejection**: The planner owns limits, and storing the clamped
    goal keeps sway inside the budget. Direct structure calls stay unclamped
    and are documented as such.

### Alternative J: Reject an over-budget goal instead of clamping

*   **Pros**: Nothing is changed silently; the caller learns the goal was too
    much.
*   **Cons**: Sway's random walk would hit errors routinely and need handling
    for them.
*   **Reason for Rejection**: The user chose clamping. Each clamp writes a
    console line, so it is not silent.

### Alternative K: Other ways to log a clamp

*   **Inject a log callback into the planner**: the log can be tested, but it
    would be the project's only injected logger and adds wiring.
*   **Log only when clamping starts and stops**: less noise under sway, but the
    values for each step are lost and the planner needs extra state.
*   **Reason for Rejection**: `Console.WriteLine` on each clamp matches nearby
    code and is enough for now. The log line is not tested.

### Alternative L: No runtime clamp until sway rotation returns

*   **Pros**: Ships the tests and the sweep sooner; the only rotation source
    would be the manual test, which picks its own angles.
*   **Cons**: Sway rotation is now part of this feature, so it would ship
    without protection.
*   **Reason for Rejection**: Sway rotation is in scope, so the clamp is too.

--------------------------------------------------------------------------------

## Non-Functional Requirements

*   **Safety**: the budget is a new motion limit. Adding it is Medium risk;
    raising or removing it later is Critical. The PR is High risk because it
    changes the existing roll test's expectation and may change `RobotDomain`
    (`Q`).
*   **Gate run time**: the edge test runs 10 × 14 × 5 = 700 samples, each a
    fresh echo structure and three `SetStance` calls. The single-extremes test
    runs up to about 2,000 more. If the gate slows down noticeably, sample less
    densely rather than drop the test.
*   **Rollback**: nothing persisted changes. Reverting the commits restores the
    old behavior.

## Detailed Implementation Plan

The work lands as one branch and one pull request that fixes MAY-111. Commits
in this order, each with its tests and docs; refactorings come before the
behavior they enable.

1.  `test:` pin `Stance` tip positions for rotation and translation (existing
    behavior). Changes the existing roll test.
2.  `test:` pin `Transform.InDirectionTo` for a rotated lean (existing
    behavior). If a test fails, the next commit is the `fix:` below; otherwise
    it is skipped.
3.  *(only if commit 2 finds the bug)* `fix: give Q.Angle the shortest
    rotation and guard against float rounding`.
4.  `feat: measure how far Mayday's legs reach when the thorax leans` (the two
    echo sweep tests and `ReachBudget` with measured constants).
5.  `feat: clamp the planner's goal to the reach budget`.
6.  `test:` manual per-axis tilt tests and their echo twin.
7.  `refactor: move sway's next-goal step into a pure function`.
8.  `feat: let Mayday sway with random tilts`.
9.  `docs:` knowledge record of the measured budget.

### Target Files to Create/Modify

#### 1. `Mayday/MaydayTests/Unit/Domain/MotionPlanning/StanceTests.cs` (Modify)

*   **Type / Scope**: Unit test (commit 1).
*   **Proposed Changes**: Add theories that compare `GetTipPositionInThoraxFrameFor`
    with tip positions written out by trigonometry in the test:
    *   roll, pitch and yaw at ±10°, every leg;
    *   a combined roll and pitch;
    *   a shift on each axis (some exist already: forward, up);
    *   a shift combined with a roll.

    Add one sign test per axis for the right-hand rule: positive roll lifts the
    left side, positive pitch lowers the front, positive yaw turns the front
    left. Change `GivenPositiveRollLean_…` (line 214) to use
    `new Rpy(Angle.FromDegrees(10), Angle.Zero, Angle.Zero)`. Use the
    `Rpy(Angle, Angle, Angle)` constructor everywhere. Compare tips with
    `Xyz.IsAlmostEqual` and a 0.1 mm tolerance (float precision in `Q.Rotate`),
    never `Transform.IsAlmostEqual` (MAY-91).

#### 2. `RobotDomainTests/Unit/Geometry/TransformTests.cs` (Modify)

*   **Type / Scope**: Unit test (commit 2).
*   **Proposed Changes**:
    *   `InDirectionTo` with factor 0.5 from a rotated transform toward the
        identity halves the rotation angle about the same axis, and moves the
        position halfway.
    *   Rotations near 0° (W rounding just above 1) do not throw.
    *   A rotation stored with W < 0 turns the short way.

#### 3. `RobotDomain/Geometry/Q.cs` and `RobotDomainTests/Unit/Geometry/QTests.cs` (Modify, only if commit 2 fails)

*   **Type / Scope**: Library fix and its tests (commit 3).
*   **Proposed Changes**: `Angle` flips the sign when W < 0 and limits W to at
    most 1 before `acos`, so it returns 0°–180°. Correct the comment at line 51:
    the value is the full rotation angle. Tests for W just above 1, W < 0 and
    the identity. Update `RobotDomain/Geometry/README.md` if `Angle`'s contract
    text changes. Build the solution and run every dependent test project (see
    `RobotDomain/CLAUDE.md`).

#### 4. `Mayday/Mayday/Domain/MotionPlanning/ReachBudget.cs` (Create)

*   **Type / Scope**: Domain record (commit 4).
*   **Proposed Changes**:

    ```text
    public record ReachBudget(Angle MaxRotation, Length MaxShift, Xyz Centre)
        double Of(Transform lean)          // b = angle/R0 + |xyz - Centre|/T0
        Motion Clamp(Motion motion)        // same instance if b <= 1
        static ReachBudget Default         // measured R0, T0; Centre = StandingStill.Lean.Xyz
    ```

    The constructor rejects a non-positive limit. The rotation angle uses the
    sign flip and the W ≤ 1 limit described in the Technical Plan. Scaled
    rotation: `Q.FromAxisAngle(q.Axis, angle / b)`. Scaled shift:
    `Centre + (xyz − Centre) / b`. XML docs state the contract only. A comment
    beside `Default` gives the measured values, the margin, the shrink factor
    (if any), the method and the date.

#### 5. `Mayday/MaydayTests/Unit/Domain/MotionPlanning/ReachBudgetTests.cs` (Create)

*   **Type / Scope**: Unit test (commit 4), with test limits independent of
    `Default`.
*   **Proposed Changes**: Cases:
    *   within budget returns the same instance;
    *   exactly b = 1 is unchanged;
    *   rotation only, shift only, and both over budget scale by 1/b;
    *   the rotation axis and shift direction are kept;
    *   twist and stance radius are kept;
    *   W < 0 is treated as the short rotation;
    *   identity rotation with a shift;
    *   non-positive limits throw.

#### 6. `Mayday/MaydayTests/Integration/Domain/MotionPlanning/ReachSweepTests.cs` and `ReachSweep.cs` (Create)

*   **Type / Scope**: Integration tests on echo, in the gate (commit 4).
*   **Proposed Changes**: `ReachSweep` is the test helper: it creates a fresh
    structure with `TestObjectMother.CreateEchoStructureWithDefaultMap`, sets
    `StandingWide`, `SetStance(StandingStill)`, then `SetStance` of the sample.
    It then compares each leg's tip (`GetPositionsOf(LinkName.Tip)`) with
    `Stance.GetTipPositionsInThoraxFrameFor` within 1/64 m. Two tests:
    *   *single extremes*: prints the largest reachable values and asserts
        `ReachBudget.Default` is within them minus the margin;
    *   *edge of the budget*: 10 axes × 14 directions × 5 splits at b = 1; it
        fails naming the leg, axis, direction and split.

    The sample axes and directions are the ones listed in the Technical Plan.

#### 7. `Mayday/Mayday/Domain/MotionPlanning/TrackingMaydayMotionPlanner.cs` (Modify)

*   **Type / Scope**: Domain planner (commit 5).
*   **Proposed Changes**: The constructor takes `ReachBudget reachBudget`. The
    `Goal` setter maps the incoming `Timed<Motion>` through
    `reachBudget.Clamp`. When the motion changed, it writes one
    `Console.WriteLine` with b, and the requested and clamped angle (degrees)
    and shift (cm). It stores the clamped goal and builds the plan from it.
    Update the class XML doc: goals are kept within the reach budget, and
    `Goal` returns the clamped motion.

#### 8. `Mayday/Mayday/Domain/MotionPlanning/StepByStepLearningMaydayMotionPlanner.cs` (Modify)

*   **Type / Scope**: Domain planner subclass (commit 5).
*   **Proposed Changes**: Its constructor takes a `ReachBudget` and passes it to
    the base constructor.

#### 9. `Mayday/Mayday/Robots/MaydayRobotFactory.cs` (Modify)

*   **Type / Scope**: Composition root (commit 5).
*   **Proposed Changes**: Pass `ReachBudget.Default` in both
    `TrackingMaydayMotionPlanner` constructions (lines 24 and 54), and to the
    `StepByStepLearningMaydayMotionPlanner` construction (line 37).

#### 10. `Mayday/MaydayTests/Integration/MaydayLegTests.cs` (Modify)

*   **Type / Scope**: Test fixture (commit 5).
*   **Proposed Changes**: Pass `ReachBudget.Default` to the planner constructor
    at line 46. No assertion changes.

#### 11. `Mayday/MaydayTests/Integration/Domain/MotionPlanning/TrackingMaydayMotionPlannerTests.cs` (Create)

*   **Type / Scope**: Integration test on echo (commit 5).
*   **Proposed Changes**:
    *   A goal within budget is returned unchanged by `Goal`.
    *   A goal over budget is returned clamped (b = 1, same axis and
        direction), and `Plan`'s target is the clamped motion.
    *   Setting `Goal` to `None` gives no plan.

    No log assertion.

#### 12. `Mayday/MaydayTests/Integration/Domain/MotionPlanning/LeanManualTests.cs` (Create)

*   **Type / Scope**: Manual robot test and echo twin (commit 6).
*   **Proposed Changes**: Three `[ManualRobotFact]` methods (roll, pitch, yaw),
    modelled on `MaydayStructureManualTests`:
    *   the human verifier confirms the robot is standing still first;
    *   steps 0, +5°, … +R0, 0, −5°, … −R0, 0 through the planner's `Goal`,
        2 s per step;
    *   one question per direction: body part, direction, no foot slid or
        lifted;
    *   in a `finally` block: standing still, sitting, cancel and dispose.

    A gated `[Fact]` runs the same sequence on echo and asserts every leg
    reaches every step. Not `PhysicalRobotFact`, so the pre-push gate never
    runs it unattended.

#### 13. `Mayday/Mayday/Behaviors/Internal/SwayStep.cs` (Create) and `Mayday/Mayday/Behaviors/SwayBehaviorController.cs` (Modify)

*   **Type / Scope**: Behavior refactoring (commit 7), then behavior change
    (commit 8).
*   **Proposed Changes**:
    *   Commit 7: move the body of `CreateGoalTowardsCenterWithSway` into
        `SwayStep.Next(Motion previousGoal, Transform swayAmount)`. It adds the
        sway amount, then `InDirectionTo(Motion.StandingStill.Lean, 0.5)`. The
        controller calls it with the random amount. No behavior change.
    *   Commit 8: `SwayAmount` uses `maxRotation = ReachBudget.Default.MaxRotation / 2`,
        and the TODO is removed.

#### 14. `Mayday/MaydayTests/Unit/Behaviors/SwayStepTests.cs` (Create)

*   **Type / Scope**: Unit test (commits 7 and 8).
*   **Proposed Changes**:
    *   Commit 7, translation only: `Next` from a shifted goal with zero sway
        lands halfway to standing still. This pins the existing behavior.
    *   Commit 8, rotation: from a tilted goal with zero sway, the rotation
        angle halves about the same axis.
    *   Commit 8: repeated `Next` with zero sway converges to standing still.

#### 14a. `Mayday/MaydayTests/Integration/Behaviors/SwayBehaviorManualTests.cs` (Create)

*   **Type / Scope**: Manual robot test and echo twin (commit 8).
*   **Proposed Changes**: One `[ManualRobotFact]` that runs the real sway
    behavior and asks the operator whether it sways as expected. Modelled on
    `MaydayStructureManualTests`, with the real `DynamixelJointFactory`, the
    default posture map, a `TrackingMaydayMotionPlanner` with
    `ReachBudget.Default`, and a `SwayBehaviorController`.
    *   **Two cancellation sources.** One stops sway and the planner after the
        sway period; a separate one releases the joints only at the very end.
        If one token did both, cancelling sway would release the joints before
        the robot sits down.
    *   **Given**: the operator confirms Mayday is sitting with room around it
        to stand and sway.
    *   **When**: sway starts (it wakes up through sitting and `StandingWide`)
        and runs for 60 s on a background task, then its source is cancelled.
    *   **Then**, one question each:
        *   "Did the body both shift and tilt, in changing directions?"
        *   "Did it keep returning toward the centre, never staying leaned to
            one side?"
        *   "Did every foot stay where it was, with no sliding, lifting or leg
            stopping while the others moved?"
    *   **Finally**: set standing still through the structure, settle, sit,
        then cancel the joints' source.

    The echo twin is a gated `[Fact]` with no robot and no scheduler (the
    periodic scheduler cannot be stepped under fake time, see
    `knowledge/findings/periodic-scheduler-not-steppable-under-fake-time.md`).
    It runs 200 steps of `SwayStep.Next` with sway amounts from a seeded
    generator in the test, clamps each goal with `ReachBudget.Default` as the
    planner does, applies it to an echo structure, and asserts every leg
    reaches every goal.

#### 15. `Mayday/Mayday/Domain/MotionPlanning/README.md` (Modify)

*   **Type / Scope**: Documentation (commits 4, 5).
*   **Proposed Changes**:
    *   Public APIs: add `ReachBudget`.
    *   Interface: the planner's constructor takes it, and `Goal` returns the
        clamped motion.
    *   Invariants (line 188): planning now enforces the reach budget for goals
        set through the planner. Direct structure calls are not clamped.
    *   Sign convention: the right-hand rule about x forward, y left, z up.
    *   Limitations table (line 215): split the row. The reach budget is done;
        a general reachability check and joint limits stay planned.

#### 16. `Mayday/Mayday/Behaviors/README.md` (Modify)

*   **Type / Scope**: Documentation (commit 8).
*   **Proposed Changes**: Sway adds random rotation up to half the budget's
    rotation, and relies on the planner's clamp.

#### 17. `Mayday/Mayday/Robots/README.md` (Modify)

*   **Type / Scope**: Documentation (commit 5).
*   **Proposed Changes**: The factory passes `ReachBudget.Default` to the
    planner.

#### 18. Test READMEs (Modify/Create)

*   **Type / Scope**: Documentation (commits 1, 4–8).
*   **Proposed Changes**:
    *   `Mayday/MaydayTests/Unit/Domain/MotionPlanning/README.md`: list the new
        `Stance` and `ReachBudget` tests, and state that `Rpy`'s double
        constructor takes revolutions.
    *   `Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md`
        (create): the sweep, planner and manual tests, and how to run the
        manual ones.
    *   `Mayday/MaydayTests/Integration/Domain/README.md`,
        `Mayday/MaydayTests/Integration/README.md`, `Mayday/MaydayTests/README.md`:
        add the new folder.
    *   `Mayday/MaydayTests/Unit/Behaviors/README.md` (create if missing):
        `SwayStepTests`.
    *   `Mayday/MaydayTests/Integration/Behaviors/README.md` (create): the sway
        manual test, its echo twin, and how to run the manual one.

#### 19. `knowledge/findings/lean-reach-budget.md` and `knowledge/INDEX.md` (Create/Modify)

*   **Type / Scope**: Knowledge record (commit 9, own `docs:` commit, through
    the `record-knowledge` skill).
*   **Proposed Changes**: The measured R0 and T0, the margin, any shrink factor,
    the sample sets, the date, and which axis or direction set each limit.

### Verification Plan

*   **Compilation/Build**: `dotnet build Mayday.sln`. `TreatWarningsAsErrors`
    and NsDepCop must pass. `Mayday.Behaviors` depends on
    `Mayday.Domain.MotionPlanning`, which the config allows.
*   **Unit Tests**:
    *   `dotnet test Mayday\MaydayTests\MaydayTests.csproj` (Stance, ReachBudget,
        SwayStep and the planner).
    *   `dotnet test RobotDomainTests\RobotDomainTests.csproj` (`InDirectionTo`,
        and `Q` if fixed).
    *   If `Q` changes, every test project in the gate.
*   **Red then green**: each `feat:`/`fix:` commit's new test fails against the
    previous commit and passes with it. Commit 1 and 2's tests are shown able
    to fail by breaking an expected value once.
*   **E2E/Integration**: the echo sweep, the planner tests and the echo twin of
    the manual test, all in the gate (`scripts\gate.ps1`).
*   **On the robot**: the three manual tilt tests, then the sway manual test,
    run by the operator after confirming the robot, port and conditions in the
    conversation.

--------------------------------------------------------------------------------

*Drafted with EGM*
