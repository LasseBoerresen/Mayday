# Mayday walks at the commanded twist

*   **Author:** LB
*   **Status:** In Review
*   **Date:** 2026-12-16; revised 2026-12-17
*   **Issue:** [MAY-121: Need: Mayday walks at the commanded twist with statically stable stepping](https://linear.app/mayday-robot/issue/MAY-121/need-mayday-walks-at-the-commanded-twist-with-statically-stable)
*   **Vision:** [Lives in the home like a pet](https://github.com/LasseBoerresen/Mayday/blob/master/Mayday/VISION.md#lives-in-the-home-like-a-pet) (Mayday's gap 1: "Mayday cannot step or walk"), [Moves organically](https://github.com/LasseBoerresen/Mayday/blob/master/Mayday/VISION.md#moves-organically) (minimum-jerk swings and twist changes), [Can be remote controlled](https://github.com/LasseBoerresen/Mayday/blob/master/Mayday/VISION.md#can-be-remote-controlled) (a twist any behavior can set, a gamepad included)

--------------------------------------------------------------------------------

## Overview

A behavior tells Mayday how to move by setting a `Motion` goal: a twist (how
fast to move forward, sideways and turn), a lean (how the thorax sits over the
ground) and a stance width. Today the motion planner ignores the twist: the
feet stay on fixed footprints and only the thorax moves. This design makes the
planner walk.

The planner owns the feet. While the twist is not zero, the body moves and the
feet on the ground stay where they are, so each foot drifts relative to the
body. When a foot is about to run out of room, its leg lifts, swings along a
smooth path and lands on the far side of its footprint, ready to drift back
again. A leg lifts only when the feet left on the ground hold the robot up
with a margin. No gait pattern is scripted: which
legs step when follows from these rules. When the twist goes back to zero, the
feet step home a few at a time, never neighbours together, and the robot
stands still.

### Terms

*   **Foot** means the tip of a leg.
*   **Footprint** is where a foot stands when the robot stands still. The
    footprint layout is scaled by the stance width. **Home** is a foot's
    footprint.
*   **Stance width**: the mean distance from the footprints to the thorax
    origin, the goal's `Motion.StanceRadius`; 26.75 cm by default.
*   **Grounded** and **swinging**: a grounded foot is on the ground and holds
    the robot up; a swinging foot is in the air on its way to a new spot.
*   **step** (lower case): one lift, swing and landing of one leg. A **settle
    step** is a step home at little or no drift speed.
*   **Step** (capitalised): one pull request of the delivery plan. Step 5 is
    three pull requests, 5a to 5c.
*   **Stage**: one of the nine numbered parts of the core's work each tick
    (see "What the core does each tick").
*   **Drift**: the velocity of the ground under a grounded foot, relative to
    the body (stage 2). **Drift speed** is its magnitude.
*   **Support area**: seen from above, the convex shape spanned by the
    grounded feet.
*   **Stability margin**: how far the centre of mass, seen from above, must
    stay inside the edge of the support area: 3 cm, checked whenever a leg
    lifts.
*   **Standing lean**: the lean that holds the thorax at its standing height
    with no tilt or shift (`ReachBudget.Center`). Lean offsets are measured
    from it.
*   **Posture map**: a lookup from a leg-frame tip position to a joint
    posture, on a grid of 1/128 m (about 0.8 cm) cells, accurate to about 3 mm where the feet walk
    ([posture-map accuracy](../../knowledge/findings/posture-map-accuracy.md)).
    **`Covers`** says whether the map holds postures for a tip position.
*   **Coverage**: per leg, the 3D set of leg-frame tip positions the posture
    map holds, kept clear of the body and of the other legs by three filters
    (see "Leg regions").
*   **Hard region**: a leg's coverage eroded by one region cell (1/64 m, two
    map cells) in all three
    axes; no foot leaves it in normal operation. **Soft region**: the part of the hard region at least 1 cm from
    its edge; where feet stay in steady walking.
*   **Remaining travel**: how far a grounded foot can still drift along its
    drift path before it leaves its leg's soft region.
*   **Body-speed factor**: the share (0 to 1) of the commanded twist the body
    is allowed to move at (stage 7).
*   **Braking allowance**: how far a foot can move relative to the body
    while the body brakes from the twist cap: 1.5 cm (see "Parameters").
*   **Dead-reckoned pose**: the body pose found by summing the achieved twist
    over time; for reporting only.
*   **`Timed<T>`**: a value with an issue time and an arrival time; behaviors
    set `Timed<Motion>` goals.
*   **Echo** is the hardware-free joint model: each joint reports back exactly
    the angle it was commanded.
*   **The gate** builds and runs every test not marked manual, physical or
    quarantined; the pre-push gate also runs `PhysicalRobotFact` tests, which
    drive the robot. `Tier=Manual` tests (`[ManualRobotFact]`) are run by hand
    and ask the operator ([TestSupport](../../TestSupport/README.md)).
*   **ADR**: an architecture decision record under `docs/adr/`.
*   **Owner**: the project owner, LB, whose decisions are tagged
    "(owner, date)".

## The Problem

Mayday's vision lists "Mayday cannot step or walk" as its most urgent gap. It
blocks *Lives in the home like a pet*: a pet that cannot walk cannot explore,
roam the home or go back to its nest.

### What is missing

1.  **The twist is ignored.** Behaviors set a `Timed<Motion>` goal.
    `TrackingMaydayMotionPlanner` places all six feet on a 22 cm circle around
    the thorax origin (`Stance`) and moves only the thorax, by the lean. A
    twist other than zero has no effect.
2.  **The planner ticks every 0.2 s and sends only end goals.** The joint
    driver moves linearly in joint space toward each goal. A 0.4 s swing
    would get two samples: no smooth lift or landing, and the straight line
    in joint space can drag the foot along the ground.
3.  **The reach clamp assumes the feet stand on their footprints.** The
    planner clamps every lean to `ReachBudget.Measured` (0.036 rev, 1.5 cm),
    measured with every foot on its footprint against the whole map. Once
    feet drift or swing, the budget says nothing about whether each foot is
    still reachable.
4.  **A foot outside the map freezes silently.** When a tip target is not
    covered by the posture map, the lookup logs and keeps the leg's current
    posture when both cells it uses are missing, and blends the current
    posture with the other cell's otherwise. A walking body would carry on
    while that leg stays put
    ([posture-map silent fallback](../../knowledge/pitfalls/posture-map-silent-fallback.md)).
5.  **Nothing reports what the planner did.** When the planner holds back,
    callers cannot tell; diagnostics are console lines.
6.  **Stopping is abrupt.** Ctrl+C ends the process today; nothing in
    production calls `MaydayRobot.Stop()`, which cancels one token that drives
    the behavior, the planner and the joint driver at once. Mid-swing, either
    would leave a leg in the air.
7.  **No behavior sends a twist.** The terminal behavior sets postures; sway
    sets leans. Adding one is a separate issue: here, tests set the
    planner's goal directly.

### What makes it feasible

1.  **The map has enough room to step.** At the standing lean, each leg's
    share of its coverage holds a disc of 6.4 cm (front, back legs) or 6.5 cm
    (centre legs) radius: room for about 12 cm steps in any direction before
    margins ([leg step room](../../knowledge/findings/leg-step-room.md)).
    Neither a better map nor analytical inverse kinematics has to come first.
2.  **A filter along the leg's outward direction keeps legs apart.** A plain
    distance from the mount keeps a region under the body where every leg's
    coverage overlaps. Requiring the foot to lie at least 6 cm beyond the
    mount along the leg's outward direction removes it (same finding).

## Goals

1.  **Walks the commanded twist.** A caller of the planner (tests now;
    behaviors, a gamepad included, later) sets a planar twist (forward,
    sideways, turn) and a lean; Mayday walks at that twist on flat ground.
    Up to 5 cm/s and 0.03 rev/s, what the gait is expected to sustain.
    Speed is not a priority: the achieved twist may be lower, and is
    reported.
2.  **Statically stable.** A leg lifts only when the centre of mass stays
    at least 3 cm inside the support area of the other feet for its whole
    swing, and no two neighbouring legs are in the air at once.
3.  **Reach and joint speed.** No foot leaves its leg's hard region in
    normal operation, and no planned joint speed exceeds the joint speed
    limit. When the gait cannot keep up, swings lengthen and the body slows;
    it does not loosen a limit.
4.  **Organic.** Swings start and end at rest, with smoothly changing
    acceleration (minimum jerk), lifted to a configurable height. A change in
    commanded twist is followed smoothly, not jumped to.
5.  **Standing and walking blend.** Step size grows with speed; at zero twist
    the feet step home a few at a time. Walking
    starts from wherever the feet are, so wake-up postures need no special
    hand-over.
6.  **Stance width by stepping.** The goal's stance width can change while
    standing or walking; the feet step to the new footprints a few at a time,
    within a measured safe range (owner,
    2026-12-16).
7.  **Lean while walking.** The lean stays available for expression while
    walking, held where a further change would leave no room to lift a leg
    (owner, 2026-12-17).
8.  **Stops gracefully.** A behavior's stop finishes any swing, lands and
    holds before the robot's resources shut down, within a deadline. A
    caller that stops renewing its goal (a gamepad unplugged, a hung
    behavior) brings Mayday to a stop too.
9.  **Reports what it does.** A read-only status each tick: whether idle, the
    commanded and achieved twist and lean, what slowed the body (leg and
    limit), each leg's phase, position and remaining travel, and a
    dead-reckoned pose.
10. **Testable without the robot.** The walking logic is a pure function
    tested under a fake clock and on echo; a `Tier=Manual` test lets the
    operator watch Mayday walk forward, backward, sideways, turn in place and
    change its stance width.

## Non-Goals

*   **A dead or unresponsive actuator.** Handled in the Dynamixel driver,
    outside this design; the planner assumes every leg follows its goals.
*   **A required gait pattern.** No pattern is scripted or tested. The owner
    hopes a ripple gait (legs lift in a wave that travels along each side, a
    few at a time) emerges, and caps the legs in the air at 2 by default
    (owner, 2026-12-14); tests check stability, reach, achieved twist and
    liveness (walking keeps making progress) only.
*   **Speed.** 5 cm/s is a cap, not a requirement.
*   **Recovery machinery.** A foot target outside its hard region can only
    follow a bug; it is flagged and logged, not recovered from, as the root
    `CLAUDE.md` asks for small, slow robots.
*   **Low-energy standing.** The standing stance is chosen for step room,
    not for the low-energy rest pose of *Uses little energy* (femur straight
    up, tibia straight down). Resting in that pose is later work.
*   **Uneven ground, contact sensing and dynamic gaits.** The ground is flat
    and the gait statically stable.
*   **Leg-to-leg collision checks.** Legs keep apart by having regions that
    do not overlap.
*   **Learned gait control.** The pure walking core keeps the option open; a
    learned policy is later work.
*   **Twist z, roll and pitch.** Walking uses x, y and yaw only.
*   **Sway while walking.** Sway does not set a twist; combining sway with
    walking is out of scope. Walking keeps the lean, not the sway.
*   **A behavior that sends a twist.** A terminal or gamepad twist behavior,
    and its hand-over from wake-up, is a separate issue. Here, tests set the
    planner's goal directly, as `LeanManualTests` does.
*   **Graceful stopping across the whole robot.** This design adds a graceful
    stop for behavior controllers; moving the rest of the robot off
    cancellation tokens for graceful stops is its own issue.
*   **Ellie walking.** Ellie, the project's other robot, shares
    `RobotDomain`'s `TerminalBehaviorController`; it gains only the graceful
    stop, its `SleepBehavior` no longer throwing. `Ellie.Stop()` still only
    cancels its token.

## Open Questions

None that block the design. Tuning values to confirm on the robot:

*   `VHalf`;
*   the centre-of-mass offset;
*   the safe width range;
*   the twist cap (`MaxSpeed`, `MaxTurnRate`), and the twists the gait
    sustains (on echo, Step 6: full speed up to 6 cm/s, and about 87% of a
    0.05 rev/s turn);
*   how short a swing can be at a 3 cm lift, measured on echo in Step 4.

## Critical User Journeys (CUJs)

### CUJ 1: A caller walks Mayday forward

*   **Given**: Mayday has woken up and stands on its footprints, on echo
    joints or on the robot.
*   **When**: A caller (a test now, a behavior later) sets a forward twist
    of 5 cm/s on the planner and renews it for several seconds.
*   **Then**:
    *   The body speeds up smoothly.
    *   Legs lift one or two at a time, swing forward and land ahead of
        their footprints.
    *   The status reports an achieved forward twist and a dead-reckoned
        pose moving forward.
    *   Whenever a leg lifts, the centre of mass stays at least 3 cm inside
        the support area of the other feet for its swing.

### CUJ 2: The caller asks for more than the gait can do

*   **Given**: Mayday walking.
*   **When**: A caller sets a twist above what the legs, the stability rule
    or the joint speed limit allow.
*   **Then**:
    *   The body moves slower than commanded.
    *   The status names the leg whose travel held it back.
    *   No foot leaves its hard region, and no joint is planned faster than
        the limit.

### CUJ 3: Mayday stops and settles

*   **Given**: Mayday walking.
*   **When**: The twist goes to zero, or the caller stops renewing its
    goal for longer than the goal timeout.
*   **Then**:
    *   Any swing finishes and lands.
    *   Feet away from their footprints step home, never neighbours
        together.
    *   Then every leg is grounded on its footprint, and the status shows no
        leg swinging.

### CUJ 4: The program shuts down mid-swing

*   **Given**: Mayday walking with a leg in the air.
*   **When**: The operator presses Ctrl+C, so `MaydayRobot.StopAsync` runs.
*   **Then**:
    *   The behavior stops, and its planner finishes the swing and lands.
    *   Only then are the planner and joint loops cancelled.
    *   If the stop takes longer than the deadline (2 s), `StopAsync` logs a
        warning and cancels the loops anyway. That leaves a robot that still
        stands, since the margin is checked at every lift.
    *   A second Ctrl+C during the grace period cancels at once.

### CUJ 5: Mayday leans while walking

*   **Given**: Mayday walking forward.
*   **When**: The caller sets a lean, for example a pitch of 0.02 rev from
    the standing lean.
*   **Then**:
    *   The thorax moves toward the lean smoothly, and holds where a
        further change would leave no room to lift a leg (stage 8).
    *   The status reports the applied lean and whether it is held.
    *   Stepping goes on.

### CUJ 6: The operator watches Mayday walk

*   **Given**: An operator at Mayday, the robot clear to move, and the same
    sequence passed on echo.
*   **When**: The `Tier=Manual` test walks Mayday forward, backward, sideways
    and turns it in place, then narrows and widens its stance.
*   **Then**: The operator confirms, for each move, that Mayday stepped in
    the commanded direction and travelled within 30% of the expected
    distance, without a fall, a foot dragging or a foot under the body.

### CUJ 7: The posture map changes

*   **Given**: A developer regenerates the posture map or changes the leg
    geometry.
*   **When**: The gate runs.
*   **Then**:
    *   `StepRoomTests` fails if any leg's largest step disc at the default
        width drops below 3 cm plus 1/64 m in radius, which is room for
        a full 6 cm step inside its hard region.
    *   The echo walking tests fail if a sent foot target leaves its hard
        region.

### CUJ 8: The caller changes the stance width

*   **Given**: Mayday standing, or walking forward.
*   **When**: The caller sets a narrower, then a wider, stance width inside
    the safe range.
*   **Then**:
    *   The feet step to the new footprints, never neighbours together.
    *   The margin holds at every lift.
    *   A width outside the range is clamped, and the status says so.

## Technical Plan (Architecture)

### Overview of the parts

```mermaid
flowchart LR
  Caller["Caller<br/>(test now, behavior later)"] -- "Goal: twist, lean, width" --> Planner
  subgraph Planner["TrackingMaydayMotionPlanner (50 ms tick)"]
    Core["Walking core: Next(state, goal, dt, ...)<br/>pure function: twist ramp, limits, lifts, swings, lean"]
  end
  Core -- "foot targets, thorax frame,<br/>timed one tick ahead" --> Structure["MaydayStructure.MoveTipsTo"]
  Structure --> Map["Posture map lookup"] --> Joints["Joint driver<br/>(20 ms interpolation)"]
  Core -- "status" --> Status["MaydayPlannerStatus<br/>(immutable, per tick)"]
  Regions["Leg regions<br/>(3D grids, built once)"] --> Core
  Robot["MaydayRobot.StopAsync(deadline)"] -- "StopAsync(deadline)" --> Behavior["BehaviorController"] -- "Goal = None" --> Planner
```

The planner is a thin shell around a pure function. Every 50 ms the shell:

1.  seeds the core's state if it starts from idle;
2.  reads the goal, and passes a zero twist once the goal has timed out;
3.  calls the core with the previous state and the tick duration;
4.  sends the returned foot targets to the structure, timed one tick ahead;
5.  adds the achieved twist to the dead-reckoned pose;
6.  publishes the returned status.

Everything that decides how Mayday walks is in the core, which needs no
clock, scheduler or hardware, so it is tested by calling it in a loop.

### Interfaces

The current `MaydayMotionPlanner` splits into three, in a refactoring before
any walking code:

*   **`MaydayMotionPlanner : MotionPlanner<Motion>`**: `Start`, `Goal`,
    `Plan`, and a read-only `Status`. This is what walking callers get.
    *   `Goal` reads back the instance set when its lean is within the reach
        budget, and the clamped copy otherwise, as today.
    *   `Plan` keeps its meaning: a plan holding the clamped goal, `None`
        exactly when `Goal` is. It is kept for the `MotionPlanner<T>`
        contract, which Ellie also implements; what the planner is doing is
        in `Status`.
*   **`MaydayDirectMotionCommander`**: both `SetPosture` overloads,
    `SetTipPositionsForLegs` and `MoveTipPositions`.
    *   **Shape.** Its own class over the structure and the planner, not a
        `MotionPlanner<T>`.
    *   **Idle guard.** It refuses every command with an
        `InvalidOperationException` unless the planner is idle.
    *   **Users.** Wake-up, the terminal posture and baby-legs behaviors,
        and tests.
    *   **Why a class, not the structure directly**: see Alternative L.
    *   **When the guard matters.** No robot has direct and walking callers
        on different threads today: sway calls `SetPosture` during wake-up
        and then sets goals, in sequence on one thread. The guard first
        matters for a behavior that does both concurrently, such as a
        gamepad with a sit button.
*   **`MaydayStructureView`**, a read-only queries interface (`GetPostures`,
    `GetPostureOf`, `GetPositionsOf`, `GetPositionOf`, `GetOrientationsOf`,
    `GetTransformsOf`, and later `GetCommandedTipPositions` and
    `GetCommandedPostures`), implemented by
    `DefaultMaydayStructure`, not by the planner.

The composition root gives each behavior only the interfaces it uses. Every
robot builds a planner, because the commander's guard needs one; robots
that never walk never build its leg regions.

### Graceful stop

`BehaviorController` (in `RobotDomain.Behavior`) gains
`Task StopAsync(CancellationToken deadline)`, in the style of .NET's
`IHostedService.StopAsync` (owner, 2026-12-16; Alternative N).

*   **Contract.** The call asks the behavior to stop. It completes when the
    behavior has stopped or when the deadline token is cancelled, whichever
    comes first, and never throws for the deadline. Called before `Start`,
    or before the behavior has started its loop, it may complete at once.
*   **Sway, the behavior that walks:**
    1.  under the lock its periodic callback takes to check a stop flag and
        set a goal, raises the flag and sets the planner's goal to `None`;
    2.  cancels its own linked token;
    3.  (from Step 5c) polls every 50 ms until `Status.IsIdle`, and completes,
        without waiting for its
        `PeriodicScheduler` loop, which only notices the token at the end of
        its 2 s period
        ([finding](../../knowledge/findings/periodic-scheduler-wait-ignores-cancellation.md)).

    A stop during wake-up completes at once: `Start` checks the flag after
    wake-up and returns without starting the loop. The planner keeps the
    robot's shared token, so it runs until the hard cancel.
*   **`Goal = None`**: the twist ramps to zero, swings in the air land, no
    new lift starts, and the lean is held. The stop therefore takes the
    longer of the ramp from the twist cap (0.3 s) and the longest swing
    (`MaxSwingDuration`, 0.8 s), plus one tick: at most 0.85 s.
*   **`MaydayRobot.StopAsync(TimeSpan deadline)`** replaces `Stop()`.
    *   It awaits the behavior's `StopAsync` with a token cancelled after the
        deadline.
    *   It logs a warning if the token was cancelled first.
    *   Then it cancels the shared token that still drives the planner and
        joint loops.
    *   `StopNow()` cancels the shared token at once.
*   **Behaviors that do not walk** complete once their loop has ended:
    baby-legs within one loop pass (its learning commander sleeps 1 s per
    move), the terminal posture behavior once its loop has ended and
    `Sleep()` has run (its sit takes 1 s).
*   **`TerminalBehaviorController`** implements it for its subclasses.
    *   The loop checks a stop request before each command and in the
        invalid-input retry. Today the loop does not call `Sleep()` when it
        ends; now, on a stop request or the end of input, it calls
        `Sleep()`, which logs and runs `SleepBehavior`, on the loop's
        thread.
    *   `StopAsync` completes then, or at the deadline if a terminal read
        blocks.
    *   `SleepBehavior` does not run when the loop ends by an exception.
    *   Ellie's `SleepBehavior`, which throws, would now run on every exit.
        It calls its `Brake` and `StraightenUp` commands instead (owner,
        2026-12-17). Both are no-ops in Ellie today, so its stop just does
        not throw.
*   **Ctrl+C** (`Program.cs`): `robot.Start` runs on a `Task.Run`. The main
    thread waits for whichever comes first: the first Ctrl+C
    (`e.Cancel = true`), after which it awaits `StopAsync(2 s)` and exits
    with code 0, or the end of `Start`, whose exception it rethrows. A
    second Ctrl+C during the grace period calls `StopNow()` (owner,
    2026-12-17). Neither is an emergency stop. The deadline is 2 s, not 1 s,
    so baby-legs finishes its 1 s exit; sway's walking stop takes at most
    0.85 s. `Program.cs` starts only sway and baby-legs.

### Where the code lives

**The tracking planner grows into the stepping planner** (owner,
2026-12-15). `TrackingMaydayMotionPlanner` keeps its name and place. At zero
twist it stands as today, so sway keeps working through the same planner.
There is one Mayday motion planner, not two that diverge (Alternative F).
What that costs:

*   **The reach clamp stays, as one limit of several.** `ReachBudget.Clamp`
    still bounds the commanded lean, re-measured at the new footprints
    against the hard region (where it holds: see "Footprints and stance
    width"). Stage 8's check applies after it at every tick.
*   **`StepByStepLearningMaydayMotionPlanner` stops inheriting the planner.**
    *   Its only override is `MoveTipPositions`, which the interface split
        moves to the direct commander, and its only caller is the baby-legs
        behavior.
    *   So in Step 1 it becomes a direct commander that learns
        (`StepByStepLearningMaydayDirectMotionCommander`), and
        `MaydayRobotFactory` pairs it with a plain tracking planner.
    *   Its behavior is unchanged.
*   **Sway runs on the stepping tick.** `SetStance` is deleted in Step 5c
    (owner, 2026-12-17), so the sway and lean echo tests drive the planner
    through `TickOnce`, and `WalkingPropertyTests` runs sway's sequence
    from wake-up.

What goes where:

*   **`Mayday.Domain.MotionPlanning`** root: the planner,
    `WalkingParameters` and `MaydayPlannerStatus`.
*   **`Mayday.Domain.MotionPlanning.Internal.Gait`**: the walking core and
    its rules (state, swing, ground motion, regions, lift rules, stability,
    limits, lean, twist ramp, lean fit). Its types are public, as in
    `Mayday.Behaviors.Internal`; the namespace marks them as internal. Only
    the planner uses them: its public constructor takes root types only.
*   **`RobotDomain.Geometry`**: `Twist` is reused. Convex hull, distance to
    a polygon edge, minimum-jerk polynomials and the planar rigid motion are
    new; they start in `Internal.Gait` and move to `RobotDomain.Geometry`
    only when a second user appears.
*   **`Mayday.Domain`** root: `MirroredInYLegPostureByPositionMap` moves
    here from `Mayday.Domain.Internal` (owner, 2026-12-17), with a static
    `ForLeg(MaydayLegId, LegPostureByPositionMap)` holding the mirroring rule that
    `MaydayLegFactory`, `ReachSweep` and `StepRoomTests` each copy today. The
    walking core then uses root types of `Mayday.Domain` and
    `Mayday.Domain.Components` (`ViewedFrom`) only. `Mayday.Domain.Internal`
    becomes empty and its README is deleted.

`Mayday.Domain.MotionPlanning` may already depend on `Mayday.Domain`, so
nothing new crosses a denied direction in `config.nsdepcop` (the NsDepCop
rules that fail the build on a forbidden namespace dependency).

### Frames

The two frames `Stance` already uses, and no world frame (owner,
2026-12-15; Alternative G):

*   **Thorax frame**: fixed to the thorax, the body; what `MoveTipsTo`
    takes.
*   **Ground frame**: on the ground (z = 0) under the thorax's unleaned
    origin, moving and yawing with the body as it walks, but not tilting or
    shifting with the lean. `Motion.Lean` is the thorax's pose in it.
    Footprints and every foot in the walking state live in it.

Each frame answers its own question:

*   **Where a foot is** is kept in the ground frame, because a grounded
    foot does not move on the floor when the thorax leans or walks.
*   **How much room a foot has** is measured in the leg's frame, because
    reach is a property of the leg, which is fixed to the thorax. So a lean
    uses up remaining travel in its direction, just as walking does: leaning
    forward brings the front feet closer to their mounts and stretches the
    back legs.

The lean is applied in two places only: reach checks, where a ground point
is converted with the applied lean to the thorax frame and then to the leg's
frame, and the targets sent to the structure. Why not everything in the
thorax frame: see Alternative H.

**Ground motion.** Each tick, every grounded foot is moved by the inverse of
the body's motion over the tick: rotated by −ω·dt about the achieved twist's
centre of rotation, or shifted by −v·dt when ω is zero. This is the exact
planar rigid motion of the achieved twist. Nothing in the state grows with
walking time, and footprints need no transform.

*   **Rounding.** `GroundMotion` computes in `double` from `Length` meters
    with `Math.Cos` and `Math.Sin`, not through `Transform` and `Q`, which
    rotate in `float`. All grounded feet get the same rigid motion, so their
    distances to each other stay exact up to rounding: the error accumulated
    over a minute of walking at 20 ticks a second stays below 1 µm.
*   **Dead-reckoned pose.** The planner shell sums the achieved twist into a
    pose for the status; the core never reads it.

### Timing

*   The planner ticks every **50 ms**, on a `PeriodicScheduler` with that
    period, and
    commands the state at the end of the coming tick, timed one tick ahead,
    so the joint driver's 20 ms interpolation draws the path between samples.
    A 0.4 s swing gets 8 samples.
*   Each tick is one call of a public `TickOnce()`, which the scheduler loop
    calls and tests call directly under a fake clock, since
    `PeriodicScheduler` cannot be stepped under one
    ([finding](../../knowledge/findings/periodic-scheduler-not-steppable-under-fake-time.md);
    owner, 2026-12-17). `TickOnce` takes a lock, which the `Goal` setter
    also takes, so a test call cannot overlap the loop and a tick cannot
    publish an idle status over a goal set during it; tests call it only on
    a planner that was not started.
*   The core's tick duration `dt` is the measured time since the previous
    tick, capped at two ticks; the first tick after seeding uses one tick
    (50 ms).

### What the core does each tick

The core runs nine stages in order. Stage 1 uses the body-speed factor that
stage 7 computed on the previous tick (0 on the first tick after seeding).
Every default named below is in [Parameters](#parameters).

The rules are checked on the current state and the planned swings, not on a
forecast of the braking that could follow. Their margins are sized for that
braking instead: at the twist cap, a stop takes one 0.3 s ramp, which moves the
body at most 0.75 cm and turns it at most 0.0045 rev, so a foot moves at most
1.5 cm relative to the body. This **braking allowance** is derived from the
parameters (see [Parameters](#parameters)). A small, slow robot needs no more
(Alternative Q).

#### Stage 1: Ramp the twist

*   **Target.** The commanded twist is scaled down as a whole to `MaxSpeed`
    and `MaxTurnRate`, keeping its direction and curvature (the status says
    when it was clamped), then scaled by the body-speed factor. The result
    is the target of a minimum-jerk ramp.
*   **Ramp.** The ramp keeps a plan: its start time, the twist and its first
    and second time derivatives at the start, its target and its duration.
    It re-plans, from the current twist and derivatives, only when its target
    changes. The duration is the longest of `MinRampDuration` and the linear
    and angular changes divided by their average accelerations. At the end
    of the plan the twist is exactly the target, with zero derivatives. A
    minimum-jerk ramp peaks at 15/8 of its average acceleration, so the
    twist never jumps and its acceleration changes smoothly.
*   **Achieved twist.** The ramp's output is the achieved twist. It moves
    the grounded feet and sets each leg's drift, step length, landing point
    and swing duration. A swing already in the air keeps the duration it was
    given at lift.
*   **Arrival time.** The arrival time of a `Timed<Motion>` goal does not
    apply to its twist, which takes effect when the goal is set. The lean
    uses it (stage 8).
*   **Axes.** The ramp works on x, y and yaw. A goal twist's z, roll and
    pitch are ignored.

#### Stage 2: Compute each leg's drift

*   **Formula.** For a foot at `p` in the ground frame and a twist of
    `(vx, vy, ω)`, with ω in rad/s (2π times rev/s), the drift is
    `−(vx − ω·py, vy + ω·px)`.
*   **Turning.** Every grounded foot circles the twist's centre of rotation
    (at `(−vy/ω, vx/ω)`, or infinitely far away when ω is zero, which is a
    straight line), at a speed of |ω| times its distance from that centre.
*   **Effect.** So a turn gives each leg its own direction and speed: feet
    far from the centre drift fast, feet near it drift slowly, and a foot on
    it does not drift at all.

#### Stage 3: Pick each leg's step length and landing point

*   **Step length.** While a leg drifts, `L = max(MinimumStep, L_max · v /
    (v + VHalf))` of its drift speed `v`, and at most `L_max`. `VHalf` is the
    drift speed at which the curve gives half of `L_max`; `L_max` is defined
    under "Leg regions".
*   **Landing point.** The footprint moved half a step against the drift
    direction along the drift path (the arc, when turning), so the foot
    drifts from half a step on one side of its footprint to half a step on
    the other.
*   **No drift.** At zero drift speed the landing point is the footprint.

#### Stage 4: Decide which legs want to lift

One rule for walking and settling:

*   **Distance rule.** A grounded leg wants to lift when its foot is at
    least `max(L, SettleTolerance)` from its landing point. At zero twist
    that brings feet home; at speed it lifts a foot once it has drifted a
    whole step.
*   **Travel rule.** A leg also wants to lift when its remaining travel is
    less than the distance its foot drifts during one swing. The travel rule
    is the safety trigger and sets the lift order; `L` carries the speed
    dependence (owner, 2026-12-16; Alternative O).
*   **After `Goal = None`**, no leg wants to lift.

#### Stage 5: Allow lifts

Most urgent first. A leg that fails a check is skipped and the next is
tried, so one blocked leg does not hold back the others.

*   **Urgency.** Least remaining travel. Ties, such as every foot at zero
    twist, where none drifts, go to the foot farthest from its landing point
    (owner, 2026-12-16), and then to ring order from the front-left leg. So
    settling after walking or after a stance change moves the farthest feet
    first.
*   **The checks:**
    *   no neighbour in the air (ring: front-left, centre-left, back-left,
        back-right, centre-right, front-right);
    *   fewer than `MaxLegsInAir` legs already in the air;
    *   **stability over the swing**: with that leg out of the support area,
        and the body moving at the ramp's target twist, the centre of mass
        stays at least `StabilityMargin` inside the support area at every
        tick of the planned swing. The support area is convex, so braking
        along that path cannot leave it; a twist change mid-swing moves the
        centre of mass off the checked path, which the margin absorbs (see
        Risks);
    *   the planned swing, sampled at tick resolution, stays inside the hard
        region at the applied lean, and within the joint speed limit (see
        "Joint speed").
*   **Status.** The status records, per leg, the check that blocked it.

#### Stage 6: Move swinging feet

*   **Path.** Each swing follows a minimum-jerk path from its lift point to
    its landing point along the straight chord between them on the ground,
    also when turning (owner, 2026-12-16). When turning in place, the chord
    cuts inside the drift arc by about 0.3 cm (a 7.7 cm chord at 23 cm
    radius), and by under 1 cm for any twist, which is why stage 5 checks
    the whole planned swing for reach before the lift. Following the arc
    instead: see Alternative I.
*   **Duration.** Set at lift. The nominal duration is the swing distance
    divided by the larger of `SwingToDriftRatio` (2.5, owner, 2026-12-14)
    times the leg's drift speed and `SettleSpeed`, clamped between
    `MinSwingDuration` and `MaxSwingDuration`. If the swing fails the
    joint-speed check only, the shortest duration up to `MaxSwingDuration`,
    in steps of one tick, that passes is used instead (owner, 2026-12-17;
    Alternative P). If none passes, the lift waits.
*   **Capacity.** On average, about `6 · T_swing / (T_swing + T_stance)`
    legs are in the air, where `T_swing` is the swing duration and
    `T_stance = L / v`. At the default `L_max` of about 7.7 cm, this stays
    under `MaxLegsInAir = 2` up to a drift speed of about 10 cm/s with
    0.3 s swings, and about 5 cm/s with 0.5 s swings; neighbours and
    clustering make lifts wait earlier. The twist cap is set to what the gait
    sustains (Open Questions).
*   **Peak speed.** A minimum-jerk swing peaks at 15/8 of its average speed,
    so at about 4.7 times the drift speed.
*   **Settle speed.** The floor for swings at little or no drift speed:
    settle steps after walking or a stance change, and swings that lift
    while the twist ramps down. A 6 cm settle step takes 0.6 s.
*   **Lift height.** Each swing rises and falls by a minimum-jerk profile
    peaking at the midpoint, at `LiftHeight`.
*   **Re-aim** (owner, 2026-12-16). The landing point can move mid-flight,
    because the twist changed and with it the step length or drift path.
    *   **When.** Only when the new landing point lies ahead of the foot's
        progress along its chord.
    *   **How.** The remaining horizontal path is re-planned as a
        minimum-jerk path from the foot's current position, velocity and
        acceleration to the new landing point, within the time left of the
        duration set at lift. A re-aim never lengthens a swing, and the lift
        height keeps its original timeline.
    *   **Check.** The new path is checked like a new swing, and refused if
        it would reverse the foot's horizontal velocity along the chord,
        sampled at tick resolution.
    *   **Fallback.** A refused re-aim keeps the previous landing point.
    *   **Result.** When the twist ramps to zero, a swinging foot lands on or
        near its footprint; a settle step follows only when the re-aim was
        refused.

#### Stage 7: Limit the body speed

The body slows when a grounded foot that cannot lift nears the edge of its
hard region. For each grounded leg, with `T` its travel to the hard region's
edge along its drift path at the applied lean, `A` the braking allowance and
`v` its drift speed at the clamped commanded twist:

`factor = min over grounded legs of clamp((T − A) / (v · MaxSwingDuration), 0, 1)`

A leg that does not drift does not limit. The factor scales the next tick's
ramp target (stage 1), so the body slows smoothly, never in one tick. As a
foot's travel shrinks, the body slows in proportion, so the foot approaches
the braking allowance from the edge without crossing it; the ramp's lag uses
at most that allowance. The status names the leg that set the factor.

The soft region is not a limit: it only triggers lifts (stage 4).

#### Stage 8: Track and limit the lean

1.  **Track.** The lean target moves from the applied lean toward the goal's
    lean, straight in position and rotation, so it arrives at the goal's
    arrival time. This is new: today the lean goal is sent whole, and the
    joint driver interpolates joint angles, so the thorax does not move
    straight.
2.  **Step.** The candidate lean is one tick of the rate limit
    (`LeanShiftRate`, `LeanRotationRate`) from the applied lean toward the
    target.
3.  **Check.** The candidate is applied if every grounded foot and every
    swing sample stays in its hard region at the candidate lean, and the
    centre of mass stays at least `StabilityMargin` inside the support area
    with the most urgent grounded leg left out, so a leg can still lift.
    Otherwise the applied lean is held, and the status says so.

At zero twist a lean never triggers a step: the travel rule only fires
against drift, and the reach clamp and this check keep a standing lean
within reach. While walking, a lean toward the drift makes legs step sooner
and shorter, which slows the gait in that direction.

#### Stage 9: Emit

The core emits the thorax-frame foot targets (each foot transformed by the
inverse of the applied lean) and the status. Every target is checked with
`InHard`. A target outside its hard region can only follow a bug: it is sent
anyway, flagged in its leg's status (`OutsideHardRegion`) and logged as a
warning, and the map's own fallback handles the lookup. There is no
recovery machinery: the flag and the echo properties find the bug.

### Leg regions

Regions are where a leg can reach, so they are stored per leg in the leg's
own frame, as its posture map is. They are built on the planner's first
`Start` and cached per map instance, so robots that never walk build none.
A ground point is converted to the thorax frame with the applied lean, then
to the leg's frame, before lookup.

*   **Grid.** Per leg, a box 50 cm on a side in x and y and 25 cm in z
    (from 20 cm below the mount to 5 cm above it), at 1/64 m, twice the
    map's cell size, aligned to the map's cell centres: about 100,000 cells per leg. A
    point is looked up at its nearest cell centre; a point outside the box
    is not covered.
*   **Coverage**: the cells for which `LegReach.Covers` holds and that pass
    three filters:
    *   at least 6 cm beyond the leg's mount along its outward direction;
    *   femur at −0.25 rev or above, for the posture `PostureFor` returns
        when the lookup starts from `MaydayLegPosture.Standing`;
    *   in the leg's overlap share: the leg whose mount is nearer, in the
        thorax frame seen from above.

    [Leg step room](../../knowledge/findings/leg-step-room.md) measured its
    slice at the standing ground plane. `LegRegions` owns these filters, and
    `StepRoomTests` measures through it.
*   **Femur at runtime.** Lookups start from each leg's last commanded
    posture. Where a cell holds a second, folded configuration, that lookup
    could return it, so `PostureMapLegReach.PostureFor` returns the posture
    from `MaydayLegPosture.Standing` instead whenever the first has its femur
    below −0.25 rev. Coverage and runtime then agree.
*   **Hard region**: coverage eroded by one cell in all three axes. No foot
    leaves it in normal operation.
*   **Clearance**: for each hard-region cell, the Euclidean distance to the
    nearest cell outside the hard region, computed once.
*   **Soft region**: points with a clearance of at least `SoftRegionMargin`.
*   **Remaining travel**, each tick: march along the foot's drift path on
    the ground every 0.5 cm (following the arc when turning, by applying the
    tick's rigid motion repeatedly), convert each point to the leg's frame
    with the applied lean, and stop where it leaves the soft region. Stage 7
    marches the same way to the hard region's edge. The lean thus shortens
    remaining travel exactly as walking does. These are grid reads, not
    posture lookups.
*   **`L_max`**: twice the smaller of the soft-region travel forward and
    backward from the footprint along the drift path, at the applied lean,
    capped by `MaxStepLength`. The lean shortens steps in its direction and
    lengthens them against it.

### Footprints and stance width

Footprints move from today's 22 cm circle to the centre of the largest step
disc in each leg's share, for standing and walking alike: (19.5, ±18.5) cm
for the front legs, (0, ±26.5) cm for the centre legs and (−19.5, ±18.5) cm
for the back legs, from the step-room finding on the hole-free map (Step 4;
the 1/64 rev map gave (±17.0, ±16.0) and (0, ±22.5) cm). Their mean distance
from the thorax origin is 26.75 cm ((4 · 26.88 + 2 · 26.5) / 6). The goal's
stance width scales the layout about the thorax origin by `StanceRadius` /
26.75 cm.

**Changing the width by stepping** (owner, 2026-12-16), standing or walking,
needs no rule of its own:

*   **The landing points move.** A new width moves the footprints, and so
    the landing points. At zero twist each foot is then farther than the
    settle tolerance from its landing point and steps there, farthest first,
    through every check. While walking each foot takes the new footprint at
    its next step. No transition logic is needed: the gait catches up a few
    feet at a time.
*   **Regions describe reach, so they do not change.** `L_max`, remaining
    travel and the stage 8 check are computed each tick, so a narrower
    stance gives shorter steps and less lean on its own.
*   **The width does not expire.** Like the lean, it is kept when the goal
    times out.
*   **Meaning of `StanceRadius`.** `Motion.StanceRadius` stays the goal's
    stance width (see Terms): 26.75 cm at scale 1.
*   **Safe range.** Scaling moves footprints off their disc centres, so step
    room shrinks away from scale 1.
    *   **Measurement.** `StepRoomTests` measures each leg's largest step
        disc centred at its scaled footprint, in coverage at the standing
        lean, for stance widths from 0.8 to 1.2 times the default.
    *   **Range.** The safe range is where every disc radius is at least half
        the minimum step, plus the soft-region margin, plus 1/64 m (3.6 cm).
        This is less room than CUJ 7 guards at the default width (3 cm plus
        1/64 m, for a full 6 cm step), because `L_max` shrinks
        with the room, and a step of at least the minimum still fits.
    *   **Clamp.** A goal width outside the range is clamped to it, and the
        status says so.
    *   **Measured** (Step 7, 2026-12-20, the 1/128 m map): every width from
        0.8 to 1.15 times the default keeps the room, the least being the
        front and back legs' 3.80 cm at 0.8 times; at 1.2 times the centre
        legs have only 3.25 cm. So the range is 21.40 to 30.77 cm.
*   **Reach budget.** `ReachBudget.Measured` holds at the default width
    with all feet on their footprints only. At other widths, or with feet
    away from home, stage 8's check holds the lean where needed, and the
    status reports it.

### Stability

*   **Centre of mass**: under the thorax origin plus `CenterOfMassOffset`,
    moved by the full applied lean. The legs (about 1 kg of servos) stay near
    their footprints, so this overstates the centre of mass's shift toward an
    edge by at most 0.6 cm; the 3 cm margin absorbs it.
*   **Support area**: the convex hull of the grounded feet, seen from above.

### Joint speed

The joint speed limit is `JointLimits.Defaults.SpeedMax` (1 rev/s, the
actuators' own top speed; owner, 2026-12-19), in `Mayday.Domain` beside the
joint angle limits, because it is a fact about Mayday (its power supply may
sag on fast moves), not about the actuator model (owner, 2026-12-18). The composition root passes the same value to the
Dynamixel driver, which writes it as `ProfileVelocity`, and to the planner.
Before allowing a lift, the core samples the planned
swing at tick resolution, looks up the postures, and checks that no joint
moves faster than `JointSpeedHeadroom` of the limit between samples.

*   **If a joint would exceed it,** the swing is lengthened (stage 6). A
    lift that fails at `MaxSwingDuration` waits, and the body slows through
    stage 7 as that foot's travel runs out.
*   **Grounded feet** drift at most a few cm/s at the twist cap, far below what
    the joint limit allows, so they are not checked.
*   **The limit is the actuators' top speed**, not a tuning value: it was
    0.5 rev/s, a guess from when the motors reset on fast moves, and is
    lowered again only if resets return on the robot.
*   **How short a swing can be** at a 3 cm lift, measured on echo with the
    default map in Step 5c, as the fastest joint turn between 50 ms samples:
    a 2 cm step peaks at 0.55 rev/s (coxa) in 0.3 s, 0.48 rev/s (femur) in
    0.5 s and 0.32 rev/s in 0.8 s; a 4 cm step at 0.44 rev/s and an 8 cm step
    at 0.47 rev/s in 0.8 s. Every one of these fits within 80% of 1 rev/s,
    the 2 cm step at 0.3 s.

### Goal timeout

The planner times out a twist that is not renewed (owner, 2026-12-15;
Alternative K): the dead-man pattern of remote control, where motion stops
unless the operator keeps confirming it.

*   Setting `Goal` records the planner's own clock in a separate field (not
    the caller's `IssueTime`, which may be `DateTimeOffset.MinValue`).
*   When no goal has been set for the planner's goal timeout (a constructor
    argument, default 0.5 s), the shell passes a zero twist to the core: the
    twist ramps down and the feet settle home, as at any zero twist. From
    the twist cap the body stops within 0.85 s and 3.5 cm of the last renewal
    (0.5 s at 5 cm/s, a 0.3 s ramp, one tick).
*   **Only the twist expires.** The lean and the width are kept: holding a
    lean while standing is safe, and sway, which sets a goal every 2 s with
    zero twist, needs no change.
*   A new goal after a timeout resumes walking from wherever the feet are.
*   The status reports a timeout only when it zeroed a twist other than zero,
    so sway does not show as timed out.
*   Callers that walk renew their goal faster than the timeout, and only
    while their input is fresh: a gamepad behavior on each input event, tests
    through a helper that re-sets the goal between ticks.

### Seeding and settling

Whenever a goal starts after the planner was idle, the shell seeds the
core's state from the latest commanded joint goals
(`GetCommandedTipPositions()` and `GetCommandedPostures()`).

*   **Waiting.** Until the commanded goals' arrival time has passed, the
    planner sends nothing and reports seeding.
*   **Feet.** Every foot is grounded where its commanded tip is; no swing is
    in progress, and the body pose is zero.
*   **Postures.** Each leg's last commanded posture is its commanded goal
    posture.
*   **Lean** (`LeanFit`): a least-squares plane through the six commanded
    tips gives height, roll and pitch; x, y and yaw are zero. The fit is
    always made, and seeding is never refused.

Feet away from their footprints are then brought home by the normal lift
rule at zero twist, and the lean waits for them (stage 8).

*   **Wake-up's hand-over** (found in Step 5c). `StandingWide` puts the
    tips 7.5 to 8.4 cm inside their footprints, in coverage but outside
    every leg's hard region, where no swing may start. So sway's wake-up
    ends by sliding every tip onto its footprint through the direct
    commander (`Stance.GetTipPositionsInThoraxFrameFor`, kept for it), and
    takes 3 s instead of 2 s.
*   **Clearing the goal before take-over.** Setting `Goal = None` while the
    planner is idle or seeding makes it idle at once, so a stop during
    seeding does not wait for a tick that will never come.

### Status

`MaydayPlannerStatus`, one immutable record per tick, swapped by reference.
It starts idle, before the first tick. `LegStatus`, `Phase`, `Limit` and
`BlockedBy` are nested in it.

As built in Step 5c: the commanded values are `Option`s, `None` without a
goal, and `AppliedLean` and `Legs` are `None` before the first tick, since
there is nothing to report then; the enum of `BlockedBy` is named `Block`,
and its `Neighbour` and `Stability` values come with Step 6's checks.

| Member | Type | Meaning |
|---|---|---|
| `IsIdle` | `bool` | No goal, all feet down, the ramp at rest (its plan ended at a zero twist). Setting a goal clears it at once. |
| `IsSeeding` | `bool` | Waiting for the commanded goals' arrival time. |
| `CommandedTwist`, `AchievedTwist` | `Twist` | The goal's twist as set; the ramp's output this tick. |
| `TwistClamped` | `bool` | Stage 1 scaled the commanded twist down to `MaxSpeed` and `MaxTurnRate`. |
| `TimedOut` | `bool` | The goal timeout zeroed a twist other than zero. |
| `CommandedLean`, `AppliedLean` | `Transform` | The goal's lean after the reach clamp; the lean sent this tick. |
| `LeanHeld` | `bool` | Stage 8 held the lean this tick. |
| `CommandedStanceWidth`, `AppliedStanceWidth` | `Length` | The goal's `StanceRadius`; the width after the safe-range clamp. |
| `WidthClamped` | `bool` | The goal's width was outside the safe range. |
| `BodySpeedFactor` | `double` | 0 to 1 (stage 7). |
| `LimitedBy` | `Limit` | `None` or `Reach`: whether stage 7 slowed the body. |
| `LimitingLeg` | `Option<MaydayLegId>` | The leg that set the factor. |
| `Legs` | `MaydayStructureSet<LegStatus>` | Per leg: `Phase` (`Grounded`, `Swinging`), `GroundPosition` (`Xyz`, ground frame), `RemainingTravel` (`Length`), `SwingProgress` (`double`, 0 to 1), `BlockedBy` (`None`, `Neighbour`, `LegsInAir`, `Stability`, `SwingReach`, `SwingJointSpeed`), `OutsideHardRegion` (`bool`). |
| `Pose` | `Transform` | Dead-reckoned. It accumulates error from foot slip and is for reporting only. |
| `TickDuration` | `TimeSpan` | How long the tick's computation took. |
| `PostureLookups` | `int` | Posture lookups made this tick. |

### Parameters

One validated `WalkingParameters` record holds how Mayday walks, with
`WalkingParameters.Default`. It is the source of truth for every default
named in this document.

| Member | Type | Default | Meaning |
|---|---|---|---|
| `StanceWidthRange` | `(Length Min, Length Max)` | 0.8 to 1.15 times the default (21.40 to 30.77 cm), measured in Step 7 | Stance widths allowed. |
| `LiftHeight` | `Length` | 3 cm | Swing peak height. |
| `VHalf` | `Speed` | 3 cm/s | Drift speed at which the step-length curve gives half of `L_max`. |
| `MinimumStep` | `Length` | 2 cm | Shortest step while drifting; twice the map's accuracy. |
| `MaxStepLength` | `Length` | 8 cm | Cap on `L_max`. |
| `SettleTolerance` | `Length` | 1 cm | How far from home a foot may stay. |
| `SwingToDriftRatio` | `double` | 2.5 | Swing speed over drift speed. |
| `SettleSpeed` | `Speed` | 10 cm/s | Floor of the swing speed. |
| `MinSwingDuration` | `TimeSpan` | 0.3 s | Floor of the nominal swing duration, 6 ticks. |
| `MaxSwingDuration` | `TimeSpan` | 0.8 s | Longest swing; bounds the stop and stage 7. |
| `MaxLegsInAir` | `int` | 2 | Legs swinging at once. |
| `StabilityMargin` | `Length` | 3 cm | See Terms. |
| `CenterOfMassOffset` | `Xyz` | zero | Measured once by hand. |
| `SoftRegionMargin` | `Length` | 1 cm | Clearance that defines the soft region. |
| `AverageLinearAcceleration` | `Acceleration` | 20 cm/s² | Twist ramp. |
| `AverageAngularAcceleration` | `RotationalAcceleration` | 0.2 rev/s² | Twist ramp. |
| `MinRampDuration` | `TimeSpan` | 0.3 s | Twist ramp. |
| `MaxSpeed` | `Speed` | 5 cm/s | Cap on the ramp's target's linear speed. |
| `MaxTurnRate` | `RotationalSpeed` | 0.03 rev/s | Cap on the ramp's target's turn rate. |
| `LeanShiftRate` | `Speed` | 2 cm/s | Lean rate limit. |
| `LeanRotationRate` | `RotationalSpeed` | 0.05 rev/s | Lean rate limit. |
| `JointSpeedHeadroom` | `Ratio` | 80% | Share of the joint speed limit planned. |

**Braking allowance**, derived, not a member: half of `MaxSpeed` times the
ramp duration from the twist cap, plus half of `MaxTurnRate` times
that duration times the farthest footprint's distance. At the defaults:
0.75 cm + 0.65 cm, rounded up to 1.5 cm.

Invalid values fail at construction with `ArgumentOutOfRangeException`:

*   a margin, rate, speed, duration or `VHalf` of zero or less;
*   `LiftHeight` below 3 cm, three times the map's accuracy;
*   `MaxLegsInAir` outside 1 to 3;
*   `JointSpeedHeadroom` of 0% or less, or above 100%;
*   `MinSwingDuration` above `MaxSwingDuration`;
*   `SwingToDriftRatio` of at most `(6 / MaxLegsInAir) − 1`. This is
    necessary for the gait to keep up, not sufficient: longer swings lower
    the capacity (stage 6).

Four values live elsewhere, with the component that owns each:

*   **Joint speed limit** (1 rev/s): `JointLimits.Defaults.SpeedMax`; the
    composition root passes it to the driver and to the planner's
    constructor.
*   **Tick** (50 ms): the planner shell's.
*   **Goal timeout** (0.5 s): a planner constructor argument, a policy about
    callers rather than about walking.
*   **Stop deadline** (2 s): `Program.cs`'s, passed to
    `MaydayRobot.StopAsync`.

## Alternatives Considered

### Gait

#### Alternative A: Scripted gait patterns (tripod or wave), modulated by the twist

A tripod lifts three legs at once; a wave lifts one leg at a time.

*   **Pros**: Well known and predictable. A wave gait keeps five feet down,
    so it is stable by construction except at lift and landing. A clear
    first phase for proving the swing, timing and frames.
*   **Cons**: A pattern runs on a phase clock with a fixed swing-to-stance
    split, while each leg here swings at 2.5 times its own drift speed and
    steps a length from its own drift speed, so under a turn legs need
    different paces. Walking from a wake-up posture or after a stance change
    needs a hand-over into the pattern's phase. Standing and walking do not
    blend.
*   **Reason for Rejection**: The owner's swing-speed and step-length rules
    (per leg, no constant cadence) do not fit one phase clock, and the
    reactive rules already give the pattern's safety (neighbour ring, at
    most 2 legs in the air, the stability margin). No gait pattern is
    required (owner, 2026-12-14).

#### Alternative B: A phase-based gait whose duty factor changes with speed (wave, then ripple, then tripod)

The duty factor is the share of a cycle each foot spends on the ground.

*   **Pros**: Continuous and deterministic; a middle ground between scripted
    and reactive.
*   **Cons**: Still one phase clock for all legs, with the same mismatch with
    per-leg drift under a turn and the same hand-over problem from arbitrary
    foot positions.
*   **Reason for Rejection**: As for A. The reactive rules give the same
    behavior, short, slow steps at low speed and longer, quicker ones at
    high speed, through the step-length curve and the swing ratio.

#### Alternative C: Cruse/Walknet coordination rules, adopted whole

*   **Pros**: Published, tested rules for hexapods, where gaits emerge from
    neighbour inhibition and excitation. They lower the risk that no useful
    pattern emerges.
*   **Cons**: Several rules (excitation at a neighbour's touchdown,
    coactivation) exist to shape a pattern, which is not required here, and
    add parameters to tune.
*   **Reason for Rejection**: Adopted in part, not whole. The neighbour ring
    is Cruse's first rule (a swinging leg inhibits its neighbours' lift),
    and lifting by urgency plays the role of his position-dependent rules.
    The others are a later option if walking on the robot shows legs
    waiting on each other so often that the liveness property fails.

#### Alternative D: Coupled oscillators (central pattern generators)

*   **Pros**: Smooth, natural-looking rhythms.
*   **Cons**: Static stability is hard to reason about and to guarantee each
    tick; stopping and settling from any posture is not natural to them.
*   **Reason for Rejection**: The 3 cm stability margin is checked directly
    before each lift in the chosen design, and is only an emergent property
    in an oscillator.

#### Alternative E: A neural network controlling feet or joints

*   **Pros**: Fits the vision's direction toward learned control.
*   **Cons**: Needs far more data than exists, and gives no stability or
    reach guarantee to test against.
*   **Reason for Rejection**: Too early. Revisit later by imitating this
    rule-based gait first.

### Architecture and interfaces

#### Alternative F: A new `SteppingMaydayMotionPlanner` beside the tracking planner

*   **Pros**: Sway stays untouched; rollback is one line in the factory; the
    learning planner keeps inheriting.
*   **Cons**: Two planners with their own footprints, ticks and lean
    handling diverge; sway never steps or times out; the old planner
    becomes dead code once stepping works.
*   **Reason for Rejection**: One planner (owner, 2026-12-15): standing and
    walking blend in the same code, and sway on the robot exercises the
    stepping planner, as do its echo tests from Step 5c.

#### Alternative G: Grounded feet in a world (odometry) frame

*   **Pros**: "Grounded feet never move" is true by construction; ready for
    mapping or a nest later.
*   **Cons**: Unbounded integrated state; two transforms per foot per tick.
*   **Reason for Rejection**: The ground frame moving with the body keeps no
    state that grows with walking time, and footprints need no transform
    (owner, 2026-12-15). The dead-reckoned pose is kept separately, for
    reporting.

#### Alternative H: Everything in the thorax frame

*   **Pros**: One frame; reach lookups need no conversion.
*   **Cons**: Only reach is a thorax-frame question. Twist, drift, footprints,
    landing points, swing lift and stability concern the floor, so each
    would need the lean. Every lean change would also move every stored
    foot, and rounding would lift grounded feet off the floor or push them
    into it.
*   **Reason for Rejection**: Rejected (owner, 2026-12-16). In the ground
    frame grounded feet are 2D with z = 0 by construction.

#### Alternative I: Swing along the arc of the turn

*   **Pros**: Stays on the path already checked for reach; mirrors the
    stance path.
*   **Cons**: More maths, and a fallback for near-zero turn rates.
*   **Reason for Rejection**: The chord differs by about 0.3 cm turning in
    place, and by under 1 cm for any twist, and each planned swing is checked for reach before it starts (owner,
    2026-12-16). Kept as a later option if tight turns are blocked.

#### Alternative J: Constant cadence, or full-length steps at every speed

*   **Pros**: Simplest timing; step length follows from speed alone.
*   **Cons**: Constant cadence makes short, fast swings at low speed;
    full-length steps (about 7.7 cm inside the soft region) would take
    about 8 s of drift each at 1 cm/s.
*   **Reason for Rejection**: Swings at 2.5 times the drift speed and a
    saturating step-length curve (owner, 2026-12-14), so slow twists give
    short, slow steps.

#### Alternative K: Leave the input timeout to the behavior

*   **Pros**: A goal means "keep doing this", so tests and sway never resend.
*   **Cons**: A hung behavior leaves Mayday walking.
*   **Reason for Rejection**: The dead-man pattern in the planner (owner,
    2026-12-15). Only the twist expires, so sway needs no change.

#### Alternative L: Behaviors call the structure directly for postures

*   **Pros**: One class fewer; the structure already has the methods.
*   **Cons**: The structure cannot hold the idle guard without depending on
    the planner, so nothing stops a direct command reaching a leg mid-walk;
    and there is no class for the learning variant to override
    `MoveTipPositions` in.
*   **Reason for Rejection**: `MaydayDirectMotionCommander` is kept for the
    idle guard and the learning override (owner, 2026-12-16).

#### Alternative M: Stream trajectories to the joint driver, or interpolate minimum jerk in the driver

*   **Pros**: Smoother motion between samples; the planner could tick less
    often.
*   **Cons**: Changes the shared joint driver and its 20 ms batching for one
    robot's gait, and moves gait timing into a hardware adapter.
*   **Reason for Rejection**: A 50 ms tick timed one tick ahead gives a
    0.4 s swing 8 samples with no driver change; the driver keeps
    interpolating linearly between them.

#### Alternative N: The planner lands on token cancel, or gets its own stop token

*   **Pros**: No change to the `BehaviorController` contract.
*   **Cons**: In .NET a cancelled token means "stop now", and a token cannot
    say "you have until the deadline"; a second token per loop spreads the
    stop order over every component.
*   **Reason for Rejection**: `StopAsync` with a deadline token, as
    `IHostedService` does, with the robot owning the order: graceful first,
    then hard (owner, 2026-12-16).

#### Alternative O: Lift at a remaining-travel threshold that grows with speed

*   **Pros**: One rule sets both when to lift and how long the step is.
*   **Cons**: Step length and safety trigger are tied together, so a slow
    twist gives either long steps or a trigger too close to the edge.
*   **Reason for Rejection**: The step-length curve carries the speed
    dependence and remaining travel stays the safety trigger and the lift
    order (owner, 2026-12-16).

#### Alternative P: Lengthen swings before slowing the body

*   **Pros**: A swing that fails the joint speed limit can still happen;
    without it, a short settle step that fails would never fit.
*   **Cons**: Uses up the slack the 2.5 ratio leaves for lifts that must
    wait, so legs run out of travel sooner.
*   **Reason for Rejection**: Adopted in part (owner, 2026-12-17, revising
    2026-12-16): a swing lengthens, up to `MaxSwingDuration`, only when it
    fails the joint speed limit, not to keep the body at speed. A review
    estimated that short swings at a 3 cm lift exceed the limit, and slowing
    the body only shortens them.

#### Alternative Q: Forecast the braking and bisect the body-speed factor

An earlier revision of this design forecast, each tick, the braking that
could follow, and bisected the body speed and lean share so that every limit
held over that forecast.

*   **Pros**: A margin argument that holds by induction, at any speed.
*   **Cons**: Three reviews found it leaking (goal changes between ticks,
    lifts on the same tick, feet landing during the forecast, seeding, fault
    recovery), and each fix added machinery. Its ramp never came to rest.
*   **Reason for Rejection**: Simplified (2026-12-17) under the root
    `CLAUDE.md`: the simplest solution that meets the need, no elaborate
    safeguards for small, slow robots. A low twist cap bounds the braking,
    and fixed margins absorb it. A later option if a faster twist cap makes
    the margins too small.

### Prerequisites considered

*   **Analytical inverse kinematics first**
    ([MAY-74](https://linear.app/mayday-robot/issue/MAY-74/need-mayday-has-analytical-inverse-kinematics-with-sub-mm-accuracy)):
    it would remove the map's lookup error, but the step-room measurement
    shows the map has room enough, so it is not a prerequisite.
*   **A separate kinematic simulator**: the pure core run on echo joints,
    with the dead-reckoned pose and the stability check in the status, is
    that simulator for this design; a standalone one is not built.

--------------------------------------------------------------------------------

## Non-Functional Requirements

### Performance

*   **Tick budget.** A tick's computation must finish within 25 ms, half a
    tick. The costly part is posture lookups, needed only for joint speed:
    *   the swing checks of candidate lifts, at most one per leg, each trying
        up to 11 durations (0.3 s to 0.8 s by ticks) of up to 16 samples;
    *   re-aims of swings in the air;
    *   the swing samples of stage 8's check.

    Region checks and remaining travel are grid reads. A gated test counts
    posture lookups per tick and requires at most 1,000; the status reports
    each tick's duration and lookup count, and `PeriodicScheduler` logs
    overruns.
*   **Memory and build time.** The region grids hold about 6 × 100,000
    cells, under 10 MB. Building them makes one `Covers` and one femur
    lookup per cell, once per map instance on the first `Start`;
    `LegRegionsTests` prints the build time.

### Rollout and rollback

*   Each Step is its own pull request and reverts on its own.
*   Step 2 changes what Ctrl+C does. Step 5a is the first that moves the
    robot differently (where sway's feet stand), Step 5b changes lookups on
    the robot, and Step 5c makes it step. Until a revert lands, the operator
    runs the robot from the previous `master` build.
*   Sway is the default behavior; terminal posture and baby-legs do not walk.

### Risks and mitigations

| Risk | Effect | Mitigation | Verified by |
|---|---|---|---|
| A bug sends a foot target outside its hard region | The map falls back for that leg; it lags or holds | Flagged per leg in the status and logged; no recovery machinery | Echo P5, P7 |
| A twist change during a swing moves the centre of mass off the path stage 5 checked | Less margin than 3 cm while that swing lasts | The 3 cm margin; the twist cap keeps the change small | Echo P3 (at least 1.5 cm at every tick, with direction changes) |
| Short swings fail the joint speed limit | Lifts wait; the gait slows | Swings lengthen up to `MaxSwingDuration`; measured in Step 4 | Echo P6, P8 |
| The gait stalls: a needed lift is blocked and the body stops | No progress at a twist other than zero | The status names the leg; no recovery rule yet | Echo P8 |
| The twist cap is above what the gait sustains on the robot | The body moves slower than commanded | Stage 7 slows the body; the manual test tunes the twist cap | Echo P8, manual test |
| A 50 ms tick overruns | Targets arrive late | Lookup budget test; status reports tick duration; `PeriodicScheduler` logs overruns | Echo P13 |
| The leg configuration flips between samples | A joint jumps | Lookups start from the commanded posture (Step 5b), with the femur fallback | Echo P6 |
| Grounded feet scrub up to about 1 cm as lookups cross map cells | Real support area slightly smaller; feet slide | The 3 cm margin | Echo P2 |
| Echo hides servo lag, leg sag, slip and the real centre of mass | The robot does worse than echo | The manual test; the 3 cm margin | Manual test |
| The centre of mass is modelled as moving with the full lean | Its shift is overstated by up to 0.6 cm | The 3 cm margin | n/a |
| A walking bug breaks sway, which uses the same planner | Sway misbehaves on the robot | Sway's sequence through the planner, from wake-up | Echo P1–P7, P10 |
| A direct command and a goal are set from different threads | The idle guard checks, then the planner starts, then the command runs | Accepted: no robot has such callers today | n/a |
| The graceful stop delays the hard cancel by up to 2 s | The robot keeps moving after Ctrl+C | A second Ctrl+C cancels at once | Manual check of `Program.cs`; `StopNow` test |
| The dead-reckoned pose accumulates error from foot slip | The reported pose is wrong | Reporting only | P14 on echo |

### Future Improvements

*   A behavior that sends a twist (terminal or gamepad), with its hand-over
    from wake-up: a separate issue.
*   Moving the rest of the robot off cancellation tokens for graceful stops:
    a separate issue.
*   Resting in the low-energy pose of *Uses little energy*.
*   A learned gait policy, first by imitating this one.
*   Cruse's other coordination rules, if legs wait on each other so often
    that liveness (P8) fails on the robot (Alternative C).
*   Swings along the arc of a turn, if tight turns are blocked
    (Alternative I).
*   A braking forecast, if a faster twist cap makes the fixed margins too
    small (Alternative Q).

--------------------------------------------------------------------------------

## Detailed Implementation Plan

The plan is grouped by pull request rather than by file: ten pull requests,
in delivery order, each on its own branch from `master`, with its own tests,
gate run and review.

| Step | Pull request | Risk |
|---|---|---|
| [1](#step-1-split-the-planner-interfaces) | Split the planner interfaces | Medium (refactoring) |
| [2](#step-2-graceful-stop) | Graceful stop | High (changes a RobotDomain root type) |
| [3](#step-3-one-joint-speed-limit) | One joint speed limit | Medium (adds a test) |
| [4](#step-4-the-walking-cores-building-blocks) | The walking core's building blocks | Medium |
| [5a](#step-5a-coverage-centred-footprints) | Coverage-centred footprints | High (changes existing expectations) |
| [5b](#step-5b-commanded-tip-positions-and-lookups) | Commanded tip positions and lookups | Medium |
| [5c](#step-5c-the-tracking-planner-steps) | The tracking planner steps | High (feet leave their footprints) |
| [6](#step-6-the-full-lift-checks-and-limits) | The full lift checks and limits | High (the gait's rules) |
| [7](#step-7-stance-width-by-stepping) | Stance width by stepping | High (changes how the robot walks) |
| [8](#step-8-manual-walking-test) | Manual walking test | Medium |

Step 5 is three pull requests (owner, 2026-12-17). Paths are from the
repository root. Every commit follows the root `CLAUDE.md` format, and
refactorings come before the behavior they enable. "Fails first" means the
new test is written first and fails against the old behavior. The pre-push
coverage ratchet counts moved code as changed: code that moves without tests
gets them first, in a `test:` commit.

### Step 1: Split the planner interfaces

No behavior changes and no test expectations change: the existing tests
prove it.

| File | Change | Why |
|---|---|---|
| `Mayday/Mayday/Domain/MotionPlanning/MaydayMotionPlanner.cs` | Shrink to `MotionPlanner<Motion>` (`Start`, `Goal`, `Plan`); drop the posture, tip and query members. | Walking callers get only the motion contract. |
| `Mayday/Mayday/Domain/MotionPlanning/MaydayDirectMotionCommander.cs` (new) | Interface: `SetPosture(Timed<MaydayStructurePosture>)`, `SetPosture(Timed<MaydayLegPosture>)`, `SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>>)`, `MoveTipPositions(Timed<MaydayStructureSet<Xyz>>)`, with XML docs. | The direct-command contract, separate from the planner. |
| `Mayday/Mayday/Domain/MotionPlanning/DefaultMaydayDirectMotionCommander.cs` (new) | Pass-through to the structure, held as `protected readonly MaydayStructure Structure`; `SetPosture(Timed<MaydayLegPosture>)` uses `MaydayStructure.SetPostureForAllLegs`; `MoveTipPositions` throws `NotSupportedException`, as the tracking planner does today. | Today's behavior, moved. The idle guard comes in Step 5c. |
| `Mayday/Mayday/Domain/MotionPlanning/StepByStepLearningMaydayMotionPlanner.cs` → `Mayday/Mayday/Domain/MotionPlanning/StepByStepLearningMaydayDirectMotionCommander.cs` (renamed) | `StepByStepLearningMaydayDirectMotionCommander(MaydayStructure, InverseLegKinematicsNeuralNetwork)`: a `DefaultMaydayDirectMotionCommander` subclass overriding `MoveTipPositions`, querying through `Structure`, keeping its 1 s settle sleep; no longer inherits the planner, and takes no clock, error handler or `ReachBudget`. | Its only override is a direct command; baby-legs is its only user. |
| `Mayday/Mayday/Domain/MaydayStructureView.cs` (new) | Read-only interface: `GetPostures`, `GetPostureOf`, `GetPositionsOf`, `GetPositionOf`, `GetOrientationsOf`, `GetTransformsOf`. | The queries interface, implemented by the structure. |
| `Mayday/Mayday/Domain/MaydayStructure.cs` | Extends `MaydayStructureView`. | `DefaultMaydayStructure` implements both, unchanged. |
| `Mayday/Mayday/Domain/MotionPlanning/TrackingMaydayMotionPlanner.cs` | Remove the moved members and the leftover `GetPosture(legId)`. | The planner holds only planning. |
| `Mayday/Mayday/Behaviors/SwayBehaviorController.cs` | Take a `MaydayMotionPlanner` and, right after it, a `MaydayDirectMotionCommander` (wake-up postures); other parameters keep their order. | Uses both. |
| `Mayday/Mayday/Behaviors/TerminalPostureBehaviorController.cs` | Take a `MaydayDirectMotionCommander` and a `MaydayStructureView` (prints tip positions) where it took the planner. | Never walks. |
| `Mayday/Mayday/Behaviors/BabyLegsBehaviorController.cs` | Take a `MaydayDirectMotionCommander` where it took the planner. | Never walks. |
| `Mayday/Mayday/Robots/MaydayRobotFactory.cs` | Build the commander (the learning one for baby-legs) beside a planner for every robot; pass each behavior only what it uses. | The composition root wires the split. |
| `Mayday/MaydayTests/Integration/MaydayLegTests.cs`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/LeanManualTests.cs` | Call postures and tips through a commander; assertions unchanged. `SwayBehaviorManualTests` needs no change. | Compile against the split. |
| `Mayday/Mayday/README.md`, `Mayday/Mayday/Domain/README.md`, `Mayday/Mayday/Domain/MotionPlanning/README.md`, `Mayday/Mayday/Behaviors/README.md`, `Mayday/Mayday/Robots/README.md`, `Mayday/MaydayTests/Integration/README.md` | Describe the three interfaces and who gets which. | READMEs follow API changes. |

### Step 2: Graceful stop

| File | Change | Why |
|---|---|---|
| `RobotDomain/Behavior/BehaviorController.cs` | Add `Task StopAsync(CancellationToken deadline)`, with the contract of "Graceful stop" in its XML docs. | The graceful-stop contract. |
| `RobotDomain/Behavior/TerminalBehaviorController.cs` | A stop request the loop checks before each command and in the invalid-input retry. Today the loop does not call `Sleep()` when it ends; now, on a stop request or the end of input, it calls `Sleep()` on its own thread and completes a `TaskCompletionSource` that `StopAsync` awaits together with the deadline. Before `Start`, `StopAsync` completes at once. | Mayday's terminal posture behavior and Ellie inherit it. |
| `Ellie/EllieMain/Behaviors/TerminalMovementBehaviorController.cs` | `SleepBehavior` calls `ExecuteCommand(Brake)` then `ExecuteCommand(StraightenUp)` instead of throwing. | Ellie's stop must not throw (owner, 2026-12-17). |
| `Mayday/Mayday/Behaviors/SwayBehaviorController.cs` | A stop flag and a lock: the periodic callback checks the flag and sets a goal under the lock, and `Start` checks the flag after wake-up. A `CancellationTokenSource` linked to `ct` for its own loop. `StopAsync` takes the lock to raise the flag and set the planner's goal to `None`, then cancels its source and completes without awaiting the loop (Step 5c adds waiting for idle). The planner keeps the shared token. | A walking-capable behavior stops its planner first. |
| `Mayday/Mayday/Behaviors/BabyLegsBehaviorController.cs` | Own a linked `CancellationTokenSource` for its loop; `StopAsync` cancels it and completes when the loop has exited or at the deadline. | Implements the contract. |
| `Mayday/Mayday/Robots/Base/MaydayRobot.cs` | Replace `Stop()` with `Task StopAsync(TimeSpan deadline)`: await the behavior's `StopAsync` with a token cancelled after the deadline, log a warning when that token was cancelled, then cancel the shared token. Add `StopNow()`, which cancels the shared token at once. | The robot owns the order: graceful first, then hard. |
| `Mayday/Mayday/Program.cs` | Keep the robot in a variable and run `robot.Start` on `Task.Run`. The first `Console.CancelKeyPress` sets `e.Cancel = true` and completes a `TaskCompletionSource`. The main thread awaits `Task.WhenAny` of the start task and that source: after a Ctrl+C it awaits `StopAsync(TimeSpan.FromSeconds(2))` and returns 0; if `Start` faulted it rethrows (non-zero exit); if `Start` returned it returns 0. A second press calls `StopNow()`. | CUJ 4 (owner, 2026-12-17), without hiding a failing start. |
| `RobotDomainTests/Unit/Behavior/TerminalBehaviorControllerTests.cs`, `RobotDomainTests/Unit/Behavior/TestBehaviorController.cs`, `RobotDomainTests/Unit/Behavior/BlockingTestTerminal.cs`, `RobotDomainTests/Unit/Behavior/README.md` (all new) | `TestBehaviorController` is a concrete subclass that counts commands and `SleepBehavior` calls; `BlockingTestTerminal.ReadLine` blocks until released, since `TestTerminal.ReadLine` returns at once. Given a running loop, when `StopAsync`, then the loop exits after the current command and `SleepBehavior` ran; given a blocked read, then `StopAsync` completes at the deadline (a `CancellationTokenSource` on a `FakeTimeProvider`); given no `Start`, then it completes at once. | New behavior; the tests fail first. |
| `Ellie/EllieMainTests/Unit/Behaviors/TerminalMovementBehaviorControllerTests.cs`, `Ellie/EllieMainTests/Unit/Behaviors/README.md` (both new) | Given the controller with an empty `TestTerminal` and a `Mock<EllieMotionPlanner>`, when `Start` runs to its end, then it returns without throwing. Commit order keeps every commit green: first the Ellie `SleepBehavior` fix, a refactoring while the base loop never calls `Sleep()`; then the `TerminalBehaviorController` change with its tests and this one, which fails if the Ellie fix is reverted. | Guards Ellie against the new base loop. |
| `Mayday/MaydayTests/Integration/MaydayRobotTests.cs` | Existing tests become `async Task` and call `await StopAsync(…)` instead of `Stop()`. New tests build a `MaydayRobot` by hand from `Integration.Domain.Base.TestObjectMother.CreateEchoStructureWithDefaultMap()`, a planner the test keeps and sway: when `StopAsync(2 s)` after wake-up, then it completes within 1 s on the real clock and the planner has no goal; when `StopNow()`, then the shared token is cancelled at once. | Tests the robot's stop. |
| `docs/adr/0019-behaviors-stop-gracefully.md` (new), `docs/adr/README.md`, `knowledge/INDEX.md` | The `StopAsync` contract, the stop order and the second Ctrl+C, with Alternative N. | The behavior change ships with its ADR. |
| `RobotDomain/Behavior/README.md`, `RobotDomainTests/README.md`, `Mayday/Mayday/README.md`, `Mayday/Mayday/Behaviors/README.md`, `Mayday/Mayday/Robots/README.md`, `Mayday/MaydayTests/Integration/README.md`, `Ellie/EllieMain/README.md`, `Ellie/EllieMainTests/README.md` | Document `StopAsync`, the stop order, the second Ctrl+C and Ellie's sleep. | API change. |

### Step 3: One joint speed limit

One value, owned by Mayday's joint limits, given to the driver now and to
the planner later. The robots drive as before.

| File | Change | Why |
|---|---|---|
| `Mayday/Mayday/Domain/JointLimits.cs` | Gains `RotationalSpeed SpeedMax`; `Defaults` sets 1 rev/s, the actuators' top speed, with the comment on why (the motors reset on big movements with an infinite limit, probably from the power supply's voltage drop). | The limit is a property of Mayday, beside its angle limits (owner, 2026-12-18). |
| `Dynamixel/Driver.cs` | The private static `VelocityLimitSlow` goes; `Driver` takes the limit as a constructor argument, writes it as `ProfileVelocity`, and rejects a limit that is not positive, which the actuator would read as no limit. `DynamixelRotationalSpeed.Infinite` goes with the fallback that used it. | The driver applies the robot's limit instead of owning it. |
| `Dynamixel/DynamixelJointFactory.cs` | `Create` takes the limit and passes it to the `Driver`. | Wiring. |
| `Mayday/Mayday/Robots/MaydayRobotFactory.cs`, the manual tests that call `DynamixelJointFactory.Create` | Pass `JointLimits.Defaults.SpeedMax`. | Wiring. |
| `Ellie/EllieMain/Program.cs` | Passes its own 0.5 rev/s, the value it had through the shared driver. | Ellie's limit is Ellie's. |
| `DynamixelTests/Unit/DriverTests.cs`, `DynamixelTests/Unit/PeriodicallyBatchedJointDriverTests.cs` | New in `DriverTests`: `GivenDriver_WhenInitialize_ThenWritesVelocityLimitAsProfileVelocity` (0.3 rev/s is written as 79 velocity steps) and `GivenZeroVelocityLimit_WhenConstruct_ThenThrows`. Both classes pass a limit to the `Driver` they build; the existing `Given_WhenInitialize_ThenCallsCommunicationBusWriteVelocityLimit` keeps its assertion. | Pins that the driver writes the limit it is given. |
| `Dynamixel/README.md`, `Mayday/Mayday/Domain/README.md`, `Mayday/Mayday/Robots/README.md`, `DynamixelTests/Unit/README.md` | Describe the limit and the constructor. | API change. |

### Step 4: The walking core's building blocks

Pure, clock-free public types in `Mayday.Domain.MotionPlanning.Internal.Gait`
(folder `Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/`), each with unit
tests in `Mayday/MaydayTests/Unit/Domain/MotionPlanning/Internal/Gait/` (one
`<Type>Tests.cs` per type, `TheoryData<TestInput>` for cases). Only what
Step 5c calls arrives here; the stability and limit types come in Step 6.
The mirror promotion is a refactoring commit before them.

| File | Change | Why |
|---|---|---|
| `Mayday/Mayday/Domain/Internal/MirroredInYLegPostureByPositionMap.cs` → `Mayday/Mayday/Domain/MirroredInYLegPostureByPositionMap.cs`; delete `Mayday/Mayday/Domain/Internal/README.md` | Promoted to the `Mayday.Domain` root (owner, 2026-12-17) with a static `ForLeg(MaydayLegId, LegPostureByPositionMap)` holding the mirroring rule of [ADR 0013](../adr/0013-right-legs-reverse-coxa-and-mirrored-posture-lookup.md). `Mayday/Mayday/Domain/MaydayLegFactory.cs`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Base/ReachSweep.cs` and `Mayday/MaydayTests/Integration/Domain/MotionPlanning/StepRoomTests.cs` call it instead of their own copies. `Mayday/MaydayTests/Unit/Domain/MirroredInYLegPostureByPositionMapTests.cs` moves to the root namespace and gains `ForLeg` cases (left leg unwrapped, right leg mirrored); `Mayday/MaydayTests/Unit/Domain/README.md` follows. | One mirroring rule, on a root type. Refactoring: existing tests prove it. |
| `Mayday/Mayday/Domain/MotionPlanning/WalkingParameters.cs` (new, namespace root) | The record of [Parameters](#parameters), with `Default`, without `MaxSpeed` and `MaxTurnRate` (Step 6) and `StanceWidthRange` (Step 7), with validation. Tests: `Mayday/MaydayTests/Unit/Domain/MotionPlanning/WalkingParametersTests.cs`, one row per invalid value. | Validated parameters. |
| `…/Internal/Gait/WalkingState.cs` | Immutable state: per leg, a grounded ground-frame position or a swing (its path, duration and progress), with the leg's last commanded posture; the ramp plan; the applied lean. | Every rule below reads it. |
| `…/Internal/Gait/MinimumJerk.cs` | Quintic from a start position, velocity and acceleration to an end at rest over a duration; sample position, velocity and acceleration. Tests: rest at both ends; peak speed 15/8 of the average from rest; acceleration continuous when re-planned from a sampled state. | Swings and the ramp. |
| `…/Internal/Gait/TwistRamp.cs` | A plan over x, y and yaw (each a `double` in SI units): `Start(state, target, parameters)` and `Sample(plan, time)`; `Next` re-plans only when the target changes. Tests: the 0.3 s floor; a fixed target is reached exactly, with zero derivatives; from 5 cm/s to 0 the twist is exactly at rest within 0.3 s plus one tick; from rest the ramp never passes its target; retargeting mid-ramp keeps acceleration continuous. | Stage 1. |
| `…/Internal/Gait/SwingPath.cs` | Straight chord, minimum-jerk along it; lift height as a minimum-jerk rise and fall peaking at the midpoint; nominal duration from the swing distance, the ratio and settle speed, clamped to `MinSwingDuration`..`MaxSwingDuration`; `Lengthened(duration)`; re-aim only toward a point ahead along the chord, within the remaining time, refused if the horizontal velocity would reverse. Tests: a re-aim never lengthens a swing; zero drift speed gives the settle speed; the duration clamps; a re-aim that would reverse is refused. | Stage 6. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Internal/Gait/SwingJointSpeedTests.cs` (new) | On the default map, a 3 cm-lift swing of a full step at each footprint, at 0.3, 0.4, 0.5 and 0.8 s: prints each leg's peak joint speed per duration and asserts the 0.8 s swing stays within 80% of `JointLimits.Defaults.SpeedMax`. | Measures how short a swing can be (owner, 2026-12-17). |
| `…/Internal/Gait/GroundMotion.cs` | The planar rigid motion of a `Twist` over a tick duration, in `double` with `Math.Cos` and `Math.Sin`; the drift of a point; the centre of rotation; marching a point along its drift path. Tests: a pure turn keeps the radius; zero yaw gives a line; one 1 s motion equals twenty 50 ms motions; distances between 6 points stay within 1 µm over 1,200 ticks. | Stages 1–2. |
| `…/Internal/Gait/StepLength.cs` | `For(driftSpeed, lMax, parameters)`: the curve, at least `MinimumStep` while drifting, at most `lMax`. Tests: zero drift speed gives zero; `VHalf` gives half of `lMax` when that is above the minimum; low drift speed gives `MinimumStep`. | Stage 3. |
| `…/Internal/Gait/LeanFit.cs` | The least-squares plane through six tips: height, roll and pitch; x, y and yaw zero. Tests: tips on a known plane give it back. | Seeding. |
| `…/Internal/Gait/LegReach.cs`, `…/Internal/Gait/PostureMapLegReach.cs` | Port: `Covers(MaydayLegId, legFrameTip)` and `PostureFor(MaydayLegId, legFrameTip, startingPosture)`, so the core can be tested with a fake. `PostureMapLegReach` wraps the left `LegPostureByPositionMap` through `MirroredInYLegPostureByPositionMap.ForLeg` and `ViewedFrom(legId)`; when the posture from the starting posture has its femur below −0.25 rev, it returns the one from `MaydayLegPosture.Standing`. Tests: a right-leg tip gives the mirrored left posture; with a fake map holding a folded and a standing configuration, the folded one is never returned. | The core's only view of the map. |
| `…/Internal/Gait/LegRegions.cs` | Built from a `LegReach` and cached per map instance: per leg the grid of "Leg regions" (box, cell size, nearest-centre lookup, outside not covered), coverage with the three filters (moved here from `StepRoomTests`), the hard region (eroded by one cell in all three axes) and each cell's clearance. API: `InCoverage(MaydayLegId, legFramePoint)`, `InHard(…)`, `Clearance(…)`, `RemainingTravel(MaydayLegId, groundPoint, twist, lean)`, `HardTravel(…)`, `MaxStep(MaydayLegId, footprint, twist, lean)`. Unit tests with a fake `LegReach`. Integration test with the default map, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Internal/Gait/LegRegionsTests.cs`: at the step-room disc centres and the standing lean, soft-region travel is at least 3 cm forward and backward along each of 8 headings; prints the build time. | Leg regions. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/StepRoomTests.cs` | Measures through `LegRegions` instead of its own filters; expectations unchanged. | One definition of coverage. |
| `Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/README.md` (new), `Mayday/MaydayTests/Unit/Domain/MotionPlanning/Internal/Gait/README.md` (new), `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Internal/Gait/README.md` (new), `Mayday/Mayday/Domain/README.md`, `Mayday/Mayday/Domain/MotionPlanning/README.md`, `Mayday/MaydayTests/Unit/Domain/MotionPlanning/README.md`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md` | Describe the internal namespace, the moved mirror and the tests. | Documentation follows the code. |

### Step 5a: Coverage-centred footprints

Sway keeps standing still; only where its feet stand changes.

| File | Change | Why |
|---|---|---|
| `Mayday/Mayday/Domain/MotionPlanning/Stance.cs` | Footprints become the constant table of "Footprints and stance width", scaled by `StanceRadius` / 26.75 cm, the table's computed mean. | One layout for standing and walking. |
| `Mayday/Mayday/Domain/MotionPlanning/Motion.cs` | `StanceRadius` documented as the stance width; `StandingStill` uses the table's mean, 26.75 cm. | Its meaning changes with the layout. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Base/ReachSweep.cs` | The criterion becomes `LegRegions.InHard` instead of `Covers`. | The budget must keep feet in their hard regions. |
| `Mayday/Mayday/Domain/MotionPlanning/ReachBudget.cs` | `Measured` re-measured at the new footprints (values from `ReachSweepTests`). Sway's lean range may shrink. | The old budget was measured on the circle and against the whole map. |
| `Mayday/MaydayTests/Unit/Domain/MotionPlanning/StanceTests.cs` | Replaced, because they assert the circle: `GivenStanceRadius_WhenGetFootprint_ThenIsThatRadiusFromThoraxOrigin`, `GivenStanceRadius_WhenGetFootprint_ThenLiesAtItsOwnLegsAzimuthOnTheStanceCircle`, `GivenStanceRadius_WhenGetFootprints_ThenAllLegsAreEquallyFarFromThoraxOrigin`, `GivenLargerStanceRadius_WhenGetTipPositions_ThenTipsAreThatRadiusFromThoraxOrigin`, `GivenMountMovedFurtherFromOrigin_WhenGetFootprint_ThenStanceRadiusIsUnchanged`. New: `GivenDefaultWidth_WhenGetFootprints_ThenAreTheTableValues`, `GivenScaledWidth_WhenGetFootprints_ThenAreTheTableScaledAboutTheOrigin`, `GivenAnyWidth_WhenGetFootprints_ThenMeanDistanceIsStanceRadius` (within 1 µm), `GivenMountMovedFurtherFromOrigin_WhenGetFootprint_ThenFootprintIsUnchanged`, `GivenScaledWidth_WhenGetTipPositions_ThenTipsStandOnTheScaledTable` (the tips follow `Motion.StanceRadius`). `GivenLean_WhenGetTipPosition_ThenMatchesTrigonometry` keeps its name, re-expected at the table footprint. | Changed expectations, listed with reasons in the pull request's Test changes. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/ReachSweepTests.cs` | Expectations follow the new budget. | Changed expectation. |
| `Mayday/MaydayTests/Integration/Behaviors/SwayBehaviorManualTests.cs`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/LeanManualTests.cs` | The lean values in the operator prompts follow the new budget. | The prompts quote the budget. |
| `Mayday/Mayday/Domain/MotionPlanning/README.md`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md` | The footprint layout, the meaning of `StanceRadius` and the budget's criterion. | Behavior change. |

The echo sway tests pass unchanged at the new footprints.

### Step 5b: Commanded tip positions and lookups

| File | Change | Why |
|---|---|---|
| `Mayday/Mayday/Domain/MaydayLeg.cs` | Add `Timed<MaydayLegPosture> GetGoalPosture()`, from its joints' `State.AngleGoal`. A `feat:` commit with the structure queries below. | Seeding and lookups need the commanded posture. |
| `Mayday/Mayday/Domain/MaydayStructureView.cs`, `Mayday/Mayday/Domain/MaydayStructure.cs`, `Mayday/Mayday/Domain/DefaultMaydayStructure.cs` | Add `GetCommandedPostures()` (each leg's `GetGoalPosture()`) and `Timed<MaydayStructureSet<Xyz>> GetCommandedTipPositions()`: the structure holds an echo twin built once with `MaydayStructureFactory.CreateEcho()`, sets the goal postures on it and returns its `GetPositionsOf(LinkName.Tip)`, in the thorax frame; the arrival time is the latest joint goal's. `GetPositionsOf` keeps its measured meaning. | Seeding needs the commanded pose without a RobotDomain change. |
| `Mayday/Mayday/Domain/MaydayLeg.cs` | `MoveTipPositionTo`, which `MoveTipsTo` uses, starts its lookup from `GetGoalPosture()` instead of the measured posture, as joint interpolation already does ([measured-angle interpolation](../../knowledge/failed-attempts/measured-angle-interpolation.md)). A `fix:` commit. | The leg configuration does not flip with servo lag. Identical on echo; a behavior change on the robot. |
| `Mayday/MaydayTests/Unit/Base/FakeJoint.cs` | Can record goals: `SetAngleGoal` stores the goal, `State.AngleGoal` reports it, `State.Angle` stays fixed. | Echo cannot show lag. |
| `Mayday/MaydayTests/Unit/Domain/MaydayLegTests.cs` | Given a goal posture and a different measured posture, when `MoveTipPositionTo`, then a `Mock<LegPostureByPositionMap>`'s `GetFor` receives the goal posture. `GetGoalPosture` returns the goals. | Fails first. |
| `Mayday/MaydayTests/Unit/Domain/DefaultMaydayStructureTests.cs` | With recording `FakeJoint`s whose goals differ from their measured angles: `GetCommandedTipPositions` equals the tips of the goal postures, not the measured ones, with the latest arrival time; `GetCommandedPostures` equals the goals. | Tests the new queries. |
| `Mayday/Mayday/Domain/README.md`, `Mayday/MaydayTests/Unit/Base/README.md`, `Mayday/MaydayTests/Unit/Domain/README.md` | Commanded versus measured. | API change. |

### Step 5c: The tracking planner steps

This changes the planner's main assumption, that feet stay on their
footprints while the body moves. Lifts use the rule of stages 4 and 5 with
`MaxLegsInAir = 1`, so the neighbour check cannot fail and five feet hold
the robot; the stability check, stage 7 and stage 8 come in Step 6 (owner,
2026-12-17).

**Why the foot-drift cap keeps up.** Step 5c caps foot drift: the planner
scales the twist so that no grounded foot drifts faster than 1 cm/s. At that
drift speed, `L` is the 2 cm minimum step, a stance lasts 2 s and a swing the
0.3 s minimum, so at most 6 · 0.3 / 2.3 = 0.78 legs want to be in the air.
When walking starts, all six legs reach their trigger together. Each lift
waits for the tick after the previous landing, so the last lifts
5 × 0.35 s ≈ 1.8 s later, 1.8 cm past its trigger and 2.8 cm behind its
footprint. `LegRegionsTests` guards at least 3 cm of soft travel each way,
so it stays inside the soft region. Step 6 removes the cap.

**Lean in 5c.** Without stage 8, the lean takes one rate-limited step along
its straight path to the goal, clamped by `ReachBudget.Clamp`, only while
every foot is within `SettleTolerance` of home and the ramp is at rest;
otherwise it holds. The reach budget holds only then. Walking tests in 5c
use the standing lean.

| File | Change | Why |
|---|---|---|
| `Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/WalkingGoal.cs`, `…/Internal/Gait/CoreStatus.cs`, `…/Internal/Gait/WalkingTickResult.cs`, `…/Internal/Gait/WalkingCore.cs` (new) | `WalkingGoal`: twist, lean, how long until the lean arrives (`LeanArrivesIn`, since the core has no clock), stance width. `CoreStatus`: `IsIdle`, `AchievedTwist`, `TwistClamped`, `AppliedLean`, `Legs` and `PostureLookups`; the shell adds the rest, including the commanded values it holds. `WalkingCore.Next(WalkingState, Option<WalkingGoal>, TimeSpan dt, WalkingParameters, LegRegions, LegReach, RotationalSpeed jointSpeedLimit)` returns `WalkingTickResult(WalkingState State, MaydayStructureSet<Xyz> ThoraxFrameTargets, CoreStatus Status)`. In this Step it runs stages 1–6 and 9 with `MaxLegsInAir = 1`, the foot-drift cap as a `WalkingCore` constant in place of stage 7, the 5c lean, and in stage 5 only the legs-in-air and swing checks. | The pure core. |
| `Mayday/Mayday/Domain/MotionPlanning/MaydayPlannerStatus.cs` (new, namespace root) | The record of [Status](#status), with its nested types, without `LeanHeld`, `BodySpeedFactor`, `LimitedBy`, `LimitingLeg` and `LegStatus.BlockedBy = Stability` (Step 6), and without `AppliedStanceWidth` and `WidthClamped` (Step 7). | Read-only report. |
| `Mayday/Mayday/Domain/MotionPlanning/MaydayMotionPlanner.cs` | Add `MaydayPlannerStatus Status { get; }`. | Callers can see idle. |
| `Mayday/Mayday/Domain/MotionPlanning/TrackingMaydayMotionPlanner.cs` | Constructor `(MaydayStructure, TimeProvider, FatalErrorHandler, ReachBudget, WalkingParameters, LegPostureByPositionMap, RotationalSpeed jointSpeedLimit, TimeSpan goalTimeout)`; it builds `PostureMapLegReach` itself, and `LegRegions` in the background from `Start` (or the first tick with a goal), since they take about 12 s; a tick waits for them outside its lock, and sway starts the planner before its wake-up so the build overlaps it. 50 ms tick; a public `TickOnce()` under a lock (owner, 2026-12-17), which the `Goal` setter also takes. The `Goal` setter records the planner's clock, clears `IsIdle` at once and keeps the reach clamp; `Plan` is unchanged. Each tick: seed if starting from idle, apply the goal timeout, call the core with the measured time since the previous tick (capped at two ticks; one tick after seeding), send targets with `MoveTipsTo` timed one tick ahead, log any `OutsideHardRegion` leg, add the achieved twist to the pose, swap in the status. Class XML docs rewritten for stepping. | The planner walks. |
| `Mayday/Mayday/Domain/MaydayStructure.cs`, `Mayday/Mayday/Domain/DefaultMaydayStructure.cs` | Delete `SetStance`, and the lean estimate `LeanFit` replaces (`GetCurrentLean`, `CalculateGroundPlane`) together with `MoveThoraxTo`, which nothing calls; delete their tests in `Mayday/MaydayTests/Unit/Domain/DefaultMaydayStructureTests.cs` and `Mayday/MaydayTests/Integration/Domain/DefaultMaydayStructureTests.cs`. `Stance.GetTipPositionsInThoraxFrameFor` stays, for wake-up's hand-over (see "Seeding and settling"). | The planner sends tips through `MoveTipsTo`; one lean estimate (owner, 2026-12-17). Tests removed with the behavior they cover. |
| `Mayday/Mayday/Domain/MotionPlanning/DefaultMaydayDirectMotionCommander.cs`, `Mayday/Mayday/Domain/MotionPlanning/StepByStepLearningMaydayDirectMotionCommander.cs` | Constructor gains the `MaydayMotionPlanner`; refuse every command with `InvalidOperationException` unless `planner.Status.IsIdle`. | The idle guard. |
| `Mayday/Mayday/Behaviors/SwayBehaviorController.cs` | `StopAsync` waits for `Status.IsIdle` after setting `Goal = None`, polling every 50 ms with `Task.Delay(TimeSpan, timeProvider, deadline)`. `Start` starts the planner before wake-up, which ends on the footprints. | The graceful stop now covers swings. |
| `Mayday/Mayday/Robots/MaydayRobotFactory.cs` | Pass `WalkingParameters.Default`, the posture map, `JointLimits.Defaults.SpeedMax` and a 0.5 s goal timeout to the planner; give every commander the robot's planner. | Wiring. |
| `Mayday/MaydayTests/Integration/Behaviors/SwayBehaviorManualTests.cs`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/LeanManualTests.cs` | Drive the planner through `TickOnce()` under a `FakeTimeProvider` instead of calling `SetStance`; assertions unchanged. | They now test the path sway runs. |
| `Mayday/MaydayTests/Integration/MaydayLegTests.cs`, `Mayday/MaydayTests/Integration/MaydayRobotTests.cs` | Construct the planner with the new arguments and every commander with its planner; assertions unchanged. | Compile. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/TrackingMaydayMotionPlannerTests.cs` | Existing assertions unchanged. New cases: the goal's set time is recorded; the twist is zeroed after 0.5 s and the lean kept; the status is idle before `Start` and not idle right after a goal is set; seeding waits for the arrival time; seeding fits the plane of the commanded tips. | Tests the shell. |
| `Mayday/MaydayTests/Unit/Domain/MotionPlanning/Internal/Gait/WalkingCoreTests.cs` (new) | Lifts by urgency and tie-break with one leg in the air; the foot-drift cap; swing lengthening for joint speed and the waiting lift; re-aim; settling at zero twist; `Goal = None`; the `OutsideHardRegion` flag; status contents. | Tests the core. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Base/RecordingMaydayStructure.cs`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Base/WalkingGoalRenewer.cs` (new) | A decorator that records the targets sent to `MoveTipsTo`; a helper that re-sets the goal between ticks. | The property tests observe what was sent, and renew within the timeout. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/WalkingPropertyTests.cs` (new) | On echo under `FakeTimeProvider`, `TickOnce()` between `Advance(50 ms)` calls. A simulated minute each of forward, backward, sideways, turn in place and a mix, at the cap: P1, P2, P4–P7, P9–P14. Sway's sequence: Sitting, then `StandingWide` and the footprints through the commander, then a random `SwayStep` lean every 2 s at zero twist for a simulated minute: P1, P2, P4–P7, P10. | The first walking tests, and the gated guard of sway. |
| `docs/adr/0022-mayday-walks-by-reactive-stepping.md` (new; 0020 and 0021 were taken meanwhile), `docs/adr/README.md`, `knowledge/INDEX.md` | The twist-only contract, the planner owning the feet, the reactive gait with its lift checks, the body-speed formula and the braking allowance instead of a forecast, hard and soft regions, the ground frame, the goal timeout, where the walking geometry lives, `Plan` kept for the `MotionPlanner<T>` contract, and this design's alternatives. | The behavior change ships with its ADR. |
| `Mayday/Mayday/Domain/MotionPlanning/README.md`, `Mayday/Mayday/Domain/README.md`, `Mayday/Mayday/Behaviors/README.md`, `Mayday/MaydayTests/Unit/Domain/MotionPlanning/README.md`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/Base/README.md` | The planner steps; status; timeout; deleted members; new tests. | Behavior change. |

The commit that changes the tick states its timing and safety reasoning, as
`RobotDomain/CLAUDE.md` asks of periodic loops.

### Step 6: The full lift checks and limits

As built (2026-12-19):

*   **Twist cap.** `MaxSpeed` and `MaxTurnRate` replace `MaxTwist`: a
    `Twist` cannot say how a twist past both is scaled. The core scales it
    down as a whole, so it keeps its direction and curvature. The 5 cm/s
    default is measured: on echo, with the 1/128 m posture map and the
    1 rev/s joint speed limit, the gait keeps full speed in 8 directions up
    to 6 cm/s, and at 8 cm/s reaches 5.3 to 6.6 cm/s. A much higher cap
    stalls the body, because the braking allowance grows with it until it
    exceeds every foot's travel.
*   **Stage 5.** The stability check holds the centre of mass at the lean,
    the grounded feet riding the ground at the ramp's target twist,
    `StabilityMargin` inside them at every 50 ms sample of the swing.
*   **Stage 8.** The lean's check makes no posture lookups: every grounded
    foot and every remaining swing sample in its hard region, and the
    stability margin without the most urgent grounded leg. A lean already
    short of the margin, as it can be once a leg has lifted, may still move
    away from the edge.

| File | Change | Why |
|---|---|---|
| `…/Internal/Gait/SupportArea.cs`, `…/Internal/Gait/Stability.cs` (new) | `SupportArea.Of(groundedFeet)`: the convex hull seen from above, `SignedDistance(point)` to its edge, positive inside. `Stability.CenterOfMass(lean, parameters)`; `Stability.MarginOverSwing(groundedFeet, duration, twist, lean, parameters, sampleInterval)`. Tests: two feet; collinear feet; inside, on and outside the edge; the smallest margin along a walk; a lean shift toward an edge. | Stage 5's stability check. |
| `…/Internal/Gait/BodySpeedLimit.cs` (new) | The stage 7 formula over the grounded legs, with the leg that set it, and the braking allowance from the parameters. Tests: no drifting leg gives 1; travel of the allowance gives 0; in between it is linear; the leg is named. | Stage 7. |
| `…/Internal/Gait/LeanLimiter.cs` (new) | Stage 8: the straight path by the arrival time, the rate-limited step, the check with the most urgent grounded leg out of support, and the hold. Tests: no limit follows the path; a reach or stability failure holds; a lean short of the margin may move away from the edge; arrival by the goal's arrival time when unlimited. | Stage 8. |
| `Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/WalkingCore.cs` | The full stage 5 (neighbour ring, `MaxLegsInAir` from the parameters, stability over the swing), stage 7 through `BodySpeedLimit`, stage 8 through `LeanLimiter`; clamp to `MaxSpeed` and `MaxTurnRate`; remove the foot-drift cap and the 5c lean. | The reactive gait. |
| `Mayday/Mayday/Domain/MotionPlanning/WalkingParameters.cs` | Add `MaxSpeed` and `MaxTurnRate`. | Twist cap. |
| `Mayday/Mayday/Domain/MotionPlanning/MaydayPlannerStatus.cs` | Add `LeanHeld`, `BodySpeedFactor`, `LimitedBy`, `LimitingLeg` and `BlockedBy = Stability`. | Report what slowed the body. |
| `Mayday/MaydayTests/Unit/Domain/MotionPlanning/Internal/Gait/WalkingCoreTests.cs` | Lift checks and skipping a blocked leg; a lift refused on stability over the swing; the factor and its one-tick lag; the lean hold; the twist clamp. | Tests the rules. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/WalkingPropertyTests.cs` | P1–P14 at twists up to the twist cap, including a run that changes direction every second; a stop with a leg in the air (CUJ 4) lands before idle; a lean while walking (CUJ 5) keeps P1–P7. | The full tests. |
| `Mayday/Mayday/Domain/MotionPlanning/README.md`, `Mayday/MaydayTests/Unit/Domain/MotionPlanning/README.md`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md` | The rules and their tests. | Behavior change. |

### Step 7: Stance width by stepping

As built (2026-12-20):

*   **Range.** On the 1/128 m posture map the widths from 0.8 to 1.15 times
    the default leave each leg at least 3.56 cm of room at its footprint, so
    `StanceWidthRange` is that span; the front and back legs at 0.8 times are
    closest, at 3.80 cm, and at 1.2 times the centre legs have only 3.25 cm.
    The room is not a disc's radius on a grid: `StepRoomTests` marches rays
    every 1/360 rev from the footprint to the last covered point, within
    0.5 mm, since the 5 mm grid's nearest uncovered point overstated the room
    by up to 0.45 cm and made 1.2 times look safe. It prints the room per
    width and the widest run around the default that holds, and asserts every
    width in the range. `Stance.DefaultStanceRadius` times 0.8 and 1.15 gives
    the range, so the test's widths fall exactly on its ends. The range is
    validated: its least width above zero and at most its greatest.
*   **Clamp and status.** `WalkingCore` clamps the goal's width before it
    sets the footprints. `CoreStatus` and `MaydayPlannerStatus` gain
    `AppliedStanceWidth` (`Option<Length>`, `None` without a goal, as the
    commanded values are) and `WidthClamped`.
*   **Echo.** On the 1/128 m map with the Step 6 limits, a change of width
    standing settles within 8 s, and walking forward at 5 cm/s through both
    ends of the range keeps P1–P7 and P13.

| File | Change | Why |
|---|---|---|
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/StepRoomTests.cs` | New test method beside the existing one, which stays unchanged: for every stance width in `WalkingParameters.Default.StanceWidthRange`, in increments of 0.05 times the default, every leg's step disc centred at its scaled footprint, in coverage at the standing lean, has a radius of at least 3.6 cm; it also prints the widest range from 0.8 to 1.2 times the default where that holds. | Guards the range against map changes. |
| `Mayday/Mayday/Domain/MotionPlanning/WalkingParameters.cs` | `StanceWidthRange`, copied from that measurement. | Validated range. |
| `Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/WalkingCore.cs`, `Mayday/Mayday/Domain/MotionPlanning/MaydayPlannerStatus.cs` | Clamp the goal's width to the range and report `AppliedStanceWidth` and `WidthClamped`. Until this Step the goal's width is used as given. | Contract. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/WalkingPropertyTests.cs` | CUJ 8 on echo: standing, widen and narrow to each end of the range; walking, change width mid-walk; P1–P7 hold, the feet end on the new footprints, and a width outside the range is clamped. | Tests width changes. |
| `knowledge/findings/leg-step-room.md` | Add the per-width results, in a separate `docs:` commit. | Keeps the finding current. |
| `Mayday/Mayday/Domain/MotionPlanning/README.md`, `Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md` | Width range and clamp. | Behavior change. |

### Step 8: Manual walking test

| File | Change | Why |
|---|---|---|
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/WalkingManualTests.cs` (new) | `[ManualRobotFact]`, never `PhysicalRobotFact`. Setup: build the robot's structure, planner and commander, start the planner, stand up through `StandUpSitDown` (the planner must tick for the body to rise), and sit down through it in a `finally`. A goal renewer re-sets the goal every 0.2 s on the real clock. With Mayday standing on the floor, walk forward, backward and to the left at 0.03 m/s and turn left in place at 0.02 rev/s for 10 s each, each followed by 8 s standing still, then change the stance width to 1.2 times the default and back, asking the operator per move: the direction, the distance against the expected one (nominally 0.300 m forward: 10 s at 0.03 m/s; the ramp down after the move returns the 0.0045 m the ramp up lost; the body-speed limit can shorten it), within 30%; no fall, no dragging foot, no foot under the body. The moves live in `Base/WalkingSequence.cs`, shared with the echo twin. | The robot-level acceptance (CUJ 6). |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/WalkingPropertyTests.cs` | The same sequence on echo as a `[Fact]`: P1–P7 hold, and each move's `Pose` change, by the end of its settling, is within 10% of the expected distance or angle (at least 0.001 m and 0.001 rev, for a width change, which moves the body neither way). | Its echo version passes first. |
| `Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md` | List them. | Test inventory. |

Run by hand only after the operator confirms the robot, port and operating
conditions.

### Verification Plan

**Commands.**

*   Build: `dotnet build Mayday.sln`. `TreatWarningsAsErrors` and NsDepCop
    (`Mayday/Mayday/config.nsdepcop`) fail the build on a warning or a
    denied namespace dependency.
*   Smallest relevant test run first: `dotnet test
    Mayday\MaydayTests\MaydayTests.csproj`; for Step 2 also
    `RobotDomainTests\RobotDomainTests.csproj` and
    `Ellie\EllieMainTests\EllieMainTests.csproj`; for Step 3
    `DynamixelTests\DynamixelTests.csproj`.
*   The gate: `scripts\gate.ps1`, run in Debug by the end-of-turn gate hook.
    The pre-push gate runs it in Release with `-Physical`, drives the robot
    and enforces the coverage ratchet; this design adds no physical tests.
*   `Tier=Manual` tests (Step 8) are excluded from both gates and run by
    hand.
*   Test coverage: none required beyond the listed tests and the ratchet.

**Unit tests of the core**, under plain loops with no clock: the rows of
Steps 4 and 6, and `WalkingCoreTests` (Steps 5c and 6).

**Echo properties.** `WalkingPropertyTests`, driven tick by tick through
`TickOnce()`, with a `RecordingMaydayStructure` for the sent targets and the
status for the ground-frame feet:

| ID | Property |
|---|---|
| P1 | Grounded feet keep their distances to each other within 1 µm, from the status's ground positions. |
| P2 | The echo tip of every grounded foot stays within 1.2 cm of its ground position: the map's 1 cm accuracy plus rounding across cells. |
| P3 | The centre of mass stays at least 1.5 cm inside the support area of the grounded feet at every tick: the 3 cm checked at lift, less what a twist change mid-swing can take. |
| P4 | No two neighbours swing at once. |
| P5 | Every sent foot target is in its hard region (`InHard`). |
| P6 | No joint moves faster than the joint speed limit, or more than 0.05 rev (1 rev/s × 50 ms) between consecutive samples. |
| P7 | No leg is flagged `OutsideHardRegion`. |
| P8 | Liveness: at twists up to the twist cap, the achieved twist averages at least 50% of the commanded twist over every 2 s window after the first second. |
| P9 | At constant commanded twist, no leg lifts again within one swing duration of landing. |
| P10 | At zero twist all feet end within `SettleTolerance` of home. |
| P11 | After `Goal = None`, the planner is idle within 1 s. |
| P12 | When goals stop being renewed, the twist is zero within the timeout plus 0.3 s, and the lean is kept. |
| P13 | No tick makes more than 1,000 posture lookups. |
| P14 | After 10 s at a constant forward twist, `Pose.X` equals the summed achieved twist within 1%, and its yaw stays zero. |

Step 5c, without the stability check, asserts every property except P3 and
P8; Step 6 adds them. P10 is asserted at the end of the walks' settling and
of sway's minute, P9 only while walking at a constant twist.

**Map guards.** `StepRoomTests` keeps guarding the map's room through
`LegRegions`, at the default width (CUJ 7) and across the safe width range;
`LegRegionsTests` guards the soft travel the foot-drift cap relies on;
`ReachSweepTests` guards the budget against the hard region.

**Manual.** The Step 8 test, after its echo version passes. What it cannot
show: the real centre of mass, leg sag, slip and touchdown on real ground.

### After the Steps

*   A task summary through the `record-knowledge` skill.
*   The follow-up issues of "Future Improvements".

--------------------------------------------------------------------------------

*Drafted with EGM*
