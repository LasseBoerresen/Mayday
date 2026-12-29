# Mayday motion planning

## Overview

Decides how Mayday executes a motion (namespace
`Mayday.Domain.MotionPlanning`). Behavior chooses what the robot should do, for
example move forward, as a goal `Motion`; motion planning turns that goal into
commands on a `MaydayStructure`. Behaviors that never walk command postures
and tips directly through a `MaydayDirectMotionCommander` instead.

The folder also holds a neural-network approach to inverse leg kinematics. It
is unfinished, and planned as a later step toward learned control (see
Limitations and planned work).

## Responsibility

Plan hexapod movements and evaluate/learn inverse leg kinematics.

## Public APIs

`MaydayMotionPlanner`, `TrackingMaydayMotionPlanner`, `MaydayPlannerStatus`, `LegRegionsRepo`, `LegReachSurvey`, `ReachedCell`, `MaydayDirectMotionCommander`, `DefaultMaydayDirectMotionCommander`, `StepByStepLearningMaydayDirectMotionCommander`, `StandUpSitDown`, `ReachBudget`, `ReachClamp`, `WalkingParameters`, inverse-kinematics input/output/evaluators.

## Interface

All types are in namespace `Mayday.Domain.MotionPlanning`. Each heading below
is one type; the line under it says what the type is for.

The building blocks of the walking core are internal, in
[Internal/Gait](./Internal/Gait/README.md).

### Motion and stance

#### `Motion`

What the robot should do. Record. File: `Motion.cs`.

| Member | Meaning |
|---|---|
| `Twist` | Movement away from the current spot. |
| `Lean` | The pose of the thorax relative to the ground. |
| `StanceRadius` | The stance width: the mean distance of the footprints from the thorax origin. The footprints keep one layout, scaled about the thorax origin to this width. |
| `StandingStill` | A ready-made motion: no twist, the thorax 0.12 m up, and `Stance.DefaultStanceRadius`, 0.215 m. The height keeps the femurs of the narrow stance clear of the edge of the legs' hard regions and nearly unloads the tibias. |

#### `Stance`

Where the tips go for a motion's lean and stance width. Static, pure
geometry; it ignores the twist. File: `Stance.cs`.

The footprints have one layout, for standing and walking, scaled about the
thorax origin to the stance width. At the layout's own width, about 0.2675 m,
each leg stands at the centre of the largest step disc in its share of the
default posture map's coverage, with the ground 0.08 m below the thorax
([leg step room](../../../../knowledge/findings/leg-step-room.md)):

| Legs | Layout footprint (x, y) | At the default 0.215 m |
|---|---|---|
| Front | (0.195, ±0.185) m | (0.157, ±0.149) m |
| Centre | (0, ±0.265) m | (0, ±0.213) m |
| Back | (−0.195, ±0.185) m | (−0.157, ±0.149) m |

The default width is narrower than the layout's, because at 0.2675 m, 0.08 m
tall, the body's weight held each femur on a lever of about 0.13 m and the
servos failed while standing still
([MAY-167](https://linear.app/mayday-robot/issue/MAY-167/need-mayday-stance-is-not-as-wide-by-default)).
At 0.215 m, 0.12 m tall, the femur levers are at most about 0.08 m and the
tibia levers about 0.01 m. Narrower stances bring the feet near the inner edge
of the legs' hard regions, where the walking tests fail.

| Member | What it returns |
|---|---|
| `DefaultStanceRadius` | The stance width Mayday stands and walks at, 0.215 m. |
| `GetFootprintInGroundFrameFor(legId, stanceRadius)` | Where the leg stands on the ground: its footprint in the layout, scaled about the thorax origin so the footprints' mean distance from the origin is `stanceRadius`, with Z zero. |
| `GetTipPositionInThoraxFrameFor(legId, motion)` | That footprint seen from the leaned thorax: the footprint minus `motion.Lean`. |
| `GetTipPositionsInThoraxFrameFor(motion)` | The same for all six legs. |

Production code calls `GetFootprintInGroundFrameFor` (the walking core's
footprints, and `StandUpSitDown`'s check that the feet are home) and
`GetTipPositionsInThoraxFrameFor` (`StandUpSitDown`'s hover points over the
footprints at its rise width).

Rotation follows the right-hand rule about the thorax axes (x forward, y left,
z up): a positive roll lifts the left side, a positive pitch lowers the front,
and a positive yaw turns the front to the left.

### Reach budget

#### `ReachBudget`

How far the thorax may lean from standing still while every leg can still
reach its footprint. A lean's rotation angle and its shift share one budget:
b = rotation angle / `MaxRotation` + distance from `Center` / `MaxShift`, and
b ≤ 1 is within budget. More than `MaxShift` below `Center`, down to
`LowestHeight`, only an upright, centred lean is within budget, so the body can
sink to the floor. Record, immutable. File: `ReachBudget.cs`.

| Member | What it does |
|---|---|
| Constructor `(maxRotation, maxShift, center, lowestHeight = null)` | Without a lowest height the thorax goes no lower than `MaxShift` below `Center`. Throws `ArgumentOutOfRangeException` for a limit that is zero or negative, or a lowest height above that. |
| `MaxRotation` | R0: the largest rotation angle of a lean with no shift. |
| `MaxShift` | T0: the largest shift from `Center` of a lean with no rotation. |
| `Center` | The lean position shifts are measured from. |
| `LowestHeight` | The lowest an upright, centred thorax may go. |
| `Of(lean)` | The lean's b. More than `MaxShift` below `Center`: 1, plus the shares of its rotation, its sideways shift and its depth below `LowestHeight`. |
| `Clamp(motion)` | A `ReachClamp`. A motion within budget (b ≤ 1, within 1e-5 for float rounding) comes back as the same instance. One over budget gets its rotation angle and its shift from `Center` both scaled by 1/b, keeping the rotation axis, shift direction, twist and stance radius, so b = 1. One more than `MaxShift` below `Center` becomes upright and centred, no lower than `LowestHeight`. |
| `Measured` | The budget measured for the default posture map, centred on `Motion.StandingStill`'s lean at its stance width: R0 = 0.025 rev, T0 = 0.016 m, down to `Motion.Sitting`'s 0.03 m. Within it every leg's tip stays in its hard region of `LegRegions`, on the wider stance the planner takes for a low body. How it was measured is in the comment beside it. |

#### `ReachClamp`

The result of `ReachBudget.Clamp`. Record. File: `ReachBudget.cs`.

| Member | Meaning |
|---|---|
| `Motion` | The motion, scaled into the budget when needed. |
| `Budget` | The b of the requested motion's lean, before any scaling. |
| `WasClamped` | Whether the lean was over budget and scaled down. |

### Walking

#### `WalkingParameters`

How Mayday walks: step sizes, swing timing, margins and rates, in one
validated record, which `TrackingMaydayMotionPlanner` walks by
([MAY-121](../../../../docs/designs/may-121-reactive-stepping.md#parameters)).
Its properties have no setters, so a `with` expression cannot skip the
validation: build a variation with the constructor.
File: `WalkingParameters.cs`.

| Member | Default | Meaning |
|---|---|---|
| `StanceWidthRange` | 0.21 m to 0.315 m | Stance widths the planner walks with, where every leg has room for the minimum step around its footprint at the standing lean, as `StepRoomTests` measures; lengths, not shares of `Stance.DefaultStanceRadius`, because the legs' coverage does not move with the default. Its least width must be above zero and at most its greatest. |
| `LowBodyHeight` | 0.09 m | Thorax height over the ground below which the body is low: the feet stand at least `LowStanceWidth` wide and the body does not walk. |
| `LowStanceWidth` | 0.25 m | Least stance width while the body is low, where every foot reaches the ground at every height from 0.03 m to standing. Must lie in `StanceWidthRange`. |
| `LiftHeight` | 3 cm | Swing peak height. |
| `VHalf` | 3 cm/s | Drift speed at which a step is half the longest step the leg has room for. |
| `MinimumStep` | 2 cm | Shortest step while drifting. |
| `MaxStepLength` | 8 cm | Cap on the longest step. |
| `SettleTolerance` | 1 cm | How far from its landing point a foot may stay. |
| `SwingToDriftRatio` | 2.5 | Swing speed over drift speed. |
| `SettleSpeed` | 10 cm/s | Floor of the swing speed. |
| `MinSwingDuration`, `MaxSwingDuration` | 0.3 s, 0.8 s | Range of the nominal swing duration; the longest swing. |
| `MaxLegsInAir` | 2 | Legs swinging at once. |
| `StabilityMargin` | 3 cm | How far inside the support area the centre of mass stays when a leg lifts. |
| `CenterOfMassOffset` | zero | The centre of mass, seen from the thorax origin. |
| `SoftRegionMargin` | 1 cm | Clearance that defines a leg's soft region. |
| `AverageLinearAcceleration`, `AverageAngularAcceleration` | 20 cm/s², 0.2 rev/s² | Average accelerations of a twist change. |
| `MinRampDuration` | 0.3 s | Shortest twist change. |
| `MaxSpeed`, `MaxTurnRate` | 5 cm/s, 0.03 rev/s | Fastest walk and turn; a faster goal is scaled down as a whole, keeping its direction and curvature. |
| `LeanShiftRate`, `LeanRotationRate` | 2 cm/s, 0.05 rev/s | Lean rate limits. |
| `JointSpeedHeadroom` | 80% | Share of the joint speed limit a planned swing may use. |
| `Default` | | The values above. |

The constructor throws `ArgumentOutOfRangeException` for a length, speed,
acceleration, rate or duration of zero or less; a `LiftHeight` below 3 cm
(three times the posture map's accuracy); a `MaxLegsInAir` outside 1 to 3; a
`JointSpeedHeadroom` of 0% or less, or above 100%; a `MinSwingDuration` above
`MaxSwingDuration`; and a `SwingToDriftRatio` of at most
6 / `MaxLegsInAir` − 1, below which six legs cannot keep `MaxLegsInAir` in the
air.

### Leg regions

The planner walks within each leg's regions (`LegRegions` in
[Internal/Gait](./Internal/Gait/README.md)), which take about 2 s to build
from the posture map and about 0.3 s to load.

#### `LegRegionsRepo`

Where the legs' regions worked out from one posture map are saved, as their
`LegReachSurvey`, so a planner started again on the same map and the same
build loads them instead of building them. Each implementation is for one
posture map, the one its planner is given. Interface. File:
`LegRegionsRepo.cs`. Implemented by `LegRegionsFileRepo` in
[DataAccess](../../DataAccess/README.md).

| Member | What it does |
|---|---|
| `Load(buildKey)` | The survey saved under `buildKey` for the repo's map as it is now; none when nothing is saved, or it was saved under another key or for other map contents. |
| `Store(buildKey, survey)` | Saves the survey under `buildKey` for the repo's map as it is now, replacing what was saved. |

#### `LegReachSurvey`

Where each leg reaches, as the slow part of working out the legs' regions
(`LegRegions.Survey`) finds it by asking the posture map. The regions are
worked out from it without asking the map, so it is what a `LegRegionsRepo`
saves. Record, immutable. File: `LegReachSurvey.cs`.

| Member | Meaning |
|---|---|
| `Legs` | Per leg, the `ReachedCell`s of the regions' 1/64 m grid that the leg reaches, in no particular order. |

#### `ReachedCell`

One grid cell a leg reaches. Record struct. File: `LegReachSurvey.cs`.

| Member | Meaning |
|---|---|
| `Centre` | The cell's centre in the leg's own frame. |
| `TowardNeighbours` | One bit per neighbour cell, set when the leg reaches the cell's points toward it: bit n for the n-th of the 26 offsets of −1, 0 or 1 cells along x, y and z, the cell itself left out, x varying slowest and z fastest. Never zero. |

### Planners

#### `MaydayMotionPlanner`

The interface walking behaviors use to move Mayday toward a goal `Motion`. It
is `RobotDomain.Motion.MotionPlanner<Motion>` (`Start`, `Goal` and `Plan`) and
adds a read-only `Status`, a `MaydayPlannerStatus`. Direct posture and tip commands are on
`MaydayDirectMotionCommander`, and link and posture queries on
`MaydayStructureView` ([Domain](../README.md)). File: `MaydayMotionPlanner.cs`.

#### `TrackingMaydayMotionPlanner`

The working planner: it walks Mayday at the goal's twist, by stepping, and
holds the goal's lean, within a `ReachBudget`, and stance width, within
`WalkingParameters.StanceWidthRange`. The planner
owns the feet: every 50 ms it moves the grounded feet with the ground, lifts a
leg whose foot has drifted a whole step or runs short of room, swings it along
a smooth path, and sends every tip's target to the structure with `MoveTipsTo`,
arriving one tick later. At zero twist the feet step home and stand, so a goal
that only leans sways the body in place. The walking itself is the pure
`WalkingCore` in [Internal/Gait](./Internal/Gait/README.md); the planner is
the shell around it ([ADR 0022](../../../../docs/adr/0022-mayday-walks-by-reactive-stepping.md)).
Constructed from a `MaydayStructure`, a `TimeProvider`, a `FatalErrorHandler`,
a `ReachBudget`, `WalkingParameters`, the left-leg `LegPostureByPositionMap`
the structure's legs look up in, the `LegRegionsRepo` the regions of that map
are saved in, the joint speed limit and the goal timeout.
File: `TrackingMaydayMotionPlanner.cs`.

| Member | What it does |
|---|---|
| `Tick` | 50 ms: how often it ticks, and how far ahead each tick's targets arrive. |
| `Goal` | The motion to walk toward, as clamped to the reach budget. Setting it clamps the goal's lean with `ReachBudget.Clamp`, keeping its times, twist and stance radius, writes one console line with b and the requested and clamped rotation (rev) and shift (cm) when it was clamped, records the clock's time for the goal timeout, replaces `Plan` with a `LinearStepsMotionPlan<Motion>` holding the clamped goal, or with `None`, and clears `Status.IsIdle` at once when the goal is not `None`, and `Status.AppliedLean` too when the planner has not taken over, as it takes over afresh. Setting `None` before the planner has taken over (idle or seeding) makes it idle at once; otherwise it turns idle once swings have landed and the body is at rest. A goal within budget reads back as the same instance; one over budget reads back scaled down. |
| `Plan` | A plan holding `Goal`, kept for the `MotionPlanner<T>` contract; `None` exactly when `Goal` is. |
| `Status` | What the latest tick did, a `MaydayPlannerStatus`; `MaydayPlannerStatus.Idle` before the first tick. |
| `Start(cancellationToken)` | Starts working out the legs' regions in the background (`LegRegions.For` with the planner's repo: loaded when saved for the current build and map, under a second, else built, about 2 s, and saved), and calls `TickOnce` every 50 ms on a `PeriodicScheduler` until cancelled. The first tick with a goal waits for the regions, outside the lock, so the goal can still be set or cleared meanwhile. |
| `TickOnce()` | One tick, under a lock the `Goal` setter also takes. Idle without a goal: does nothing. Idle with a goal: while the legs' commanded goals (`GetCommandedTipPositions`) have not arrived, reports `IsSeeding` and sends nothing; then takes over with every foot grounded where its commanded tip is, under the lean `LeanFit` finds for the tips, and the pose at zero; tips that fit a body lower than `Motion.Sitting` are taken to be in the air, the body on its belly at that lean, and step down first. Each tick then replaces a twist other than zero with zero once the goal was last set longer ago than the goal timeout, calls `WalkingCore.Next` with the time since the previous tick (at most two ticks; one tick after taking over), sends the targets with `MoveTipsTo` timed one tick ahead, writes a console line naming any leg whose target is outside its hard region and was not on the tick before, so once for a foot that is outside when the planner takes over, adds the achieved twist to the pose and replaces `Status`. It turns idle when the core reports idle. Tests call it directly on a planner that was not started, advancing a fake clock between calls. |

#### `MaydayPlannerStatus`

What the planner did on its latest tick: a read-only record, replaced whole
each tick. The planner never reads it to decide how to walk; callers may wait
for `IsIdle` and steer by `Pose`. File: `MaydayPlannerStatus.cs`.

| Member | Meaning |
|---|---|
| `IsIdle` | No goal, every foot down and the body at rest: the planner sends nothing. |
| `IsSeeding` | A goal is set, and the planner waits for the legs' commanded goals to arrive before it takes over. |
| `CommandedTwist`, `CommandedLean`, `CommandedStanceWidth` | The goal's values, the lean after the reach clamp; `None` without a goal. |
| `AppliedStanceWidth`, `WidthClamped` | The stance width the feet step to, the goal's clamped to `WalkingParameters.StanceWidthRange` and, while the body is low or going there, at least `LowStanceWidth`, `None` without a goal; whether the goal's width lay outside the range. |
| `AchievedTwist`, `TwistClamped` | How fast the body moved this tick; whether the goal's twist was scaled down to `MaxSpeed` and `MaxTurnRate`, or to zero because the body is low. |
| `TimedOut` | The goal was not set again within the goal timeout, so its twist was replaced by zero. |
| `AppliedLean`, `LeanHeld` | The lean sent this tick, `None` until the planner takes over, and again from when a goal is set on a planner that turned idle until it takes over afresh; whether the lean was kept where it was this tick, because the step toward the goal would take a foot out of reach or crowd the next leg to lift. |
| `Legs` | Per leg, a `LegStatus`: `Phase` (`Grounded` or `Swinging`), `GroundPosition`, `RemainingTravel` in its soft region, `SwingProgress` (0 to 1), `BlockedBy` (`None`, `Neighbour`, `LegsInAir`, `SwingReach`, `SwingJointSpeed` or `Stability`: why a leg that wanted to lift did not) and `OutsideHardRegion`. `None` before the first tick. |
| `BodySpeedFactor`, `LimitedBy`, `LimitingLeg` | The share of the commanded twist, 0 to 1, the feet allow next tick; `Reach` when a leg's room to its hard region's edge set it, else `None`; that leg. |
| `Pose` | The body's pose summed from the achieved twist since the planner last took over from idle, relative to where it was then. It drifts with foot slip, so it suits reporting, and steering that only has to stay near where the body was: sway walks back toward its start by it. |
| `TickDuration`, `PostureLookups` | How long the tick's computation took, and how many posture lookups it made. |
| `Idle` | The status before the first tick. |

### Direct motion commanders

#### `MaydayDirectMotionCommander`

The interface behaviors that never walk (terminal postures, baby-legs),
`StandUpSitDown`'s moves while the belly carries the body, and tests use to command the legs directly, by posture or tip
position. It plans nothing and checks no reach budget. An implementation may
refuse a command with `InvalidOperationException` while the planner owns the
legs. File: `MaydayDirectMotionCommander.cs`.

| Member | What it does |
|---|---|
| `SetPosture(posture)` | Sets a posture per leg, or one posture for all legs. |
| `SetTipPositionsForLegs(tipPositions)` | Moves each tip to a position. |
| `MoveTipPositions(tipDeltas)` | Moves each tip by an offset. An implementation may throw `NotSupportedException`. |

#### `DefaultMaydayDirectMotionCommander`

Passes each command straight to a `MaydayStructure`, which it holds as the
protected `Structure`, while the robot's planner is idle: every command first
calls the protected `EnsurePlannerIsIdle`, which throws
`InvalidOperationException` unless `planner.Status.IsIdle`, and then leaves the
legs alone. Constructed from the structure and the robot's
`MaydayMotionPlanner`. File: `DefaultMaydayDirectMotionCommander.cs`.

| Member | What it does |
|---|---|
| `SetPosture(structurePosture)` | Calls `Structure.SetPosture`. |
| `SetPosture(legPosture)` | Calls `Structure.SetPostureForAllLegs`: the same posture on all six legs. |
| `SetTipPositionsForLegs` | Calls `Structure.MoveTipsTo`. |
| `MoveTipPositions` | Throws `NotSupportedException`. Virtual. A gap to fill, not a design choice. |

#### `StepByStepLearningMaydayDirectMotionCommander`

An experiment: a `DefaultMaydayDirectMotionCommander` that moves tips with
postures predicted by a neural network. Constructed from a `MaydayStructure`,
the robot's `MaydayMotionPlanner` and an `InverseLegKinematicsNeuralNetwork`.
File:
`StepByStepLearningMaydayDirectMotionCommander.cs`.

`MoveTipPositions` is its one override. Unless the planner is idle it throws
`InvalidOperationException`; otherwise, for each leg it:

1. Builds an `InverseLegKinematicsInput` from the current tip position, the
   requested offset and the current posture.
2. Asks the network to `Predict` a posture.
3. Sets the predicted postures on the structure and sleeps 1 s.
4. Reads the tip positions back and computes the errors.

The errors and data points are then discarded: the call to `Train` is
commented out.

### Standing up and sitting down

#### `StandUpSitDown`

Stands Mayday up from sitting on its belly, and sits it down again, without
dragging a loaded foot over the floor: the feet move only while the belly
carries the body, and the body rises and lowers straight up and down over feet
that stay where they are. The moves through the air go through the
`MaydayDirectMotionCommander`; the rise and the lowering go through the
planner, which keeps grounded feet in place
([MAY-169](https://linear.app/mayday-robot/issue/MAY-169)). The body rises and
lowers at a stance wider than the default, `RiseStanceRadius`, and the planner
steps the feet between it and the default width while the body stands: with
the body as low as the hover height, the legs' hard regions hold the
footprints only from about 0.245 m wide, and the default 0.215 m footprints
only from a body about 0.09 m up. Constructed from
the robot's `MaydayDirectMotionCommander`, its `MaydayMotionPlanner`, which
must have been started, and a `TimeProvider` that times the moves and waits.
Sway stands up through it. File: `StandUpSitDown.cs`.

| Member | What it does |
|---|---|
| `MoveDuration` | 2 s: each move of the legs through the air, and the standing goal's arrival when sitting down. |
| `RiseDuration` | 4 s: the body's rise from the hover height to standing, counted from when the planner takes over. |
| `LowerDuration` | 3 s: the planner's lowering of the body. |
| `LandDuration` | 7.5 s: the commander's last part of the lowering, from the planner's lowest height of 0.105 m to the hover, which lands the belly; 0.01 m/s. |
| `HoverDepth` | 0.030 m: how far below the coxa mounts the tips hover before the body rises and after it sits. `Sitting` holds the tips 0.034 m below the mounts with the belly on the floor, so these tips are in the air. |
| `RiseStanceRadius` | 0.25 m: the stance width the body rises and lowers at. Its footprints lie at least 0.0055 m inside every leg's hard region at every body height from `HoverDepth` to the standing 0.12 m, so feet the planner seeds within the posture map's error of them are in reach. |
| `StandUp(ct)` | Blocks until Mayday stands on its footprints at `Motion.StandingStill`. Sets `MaydayLegPosture.Sitting` over `MoveDuration`; moves every tip through the air to `HoverDepth` below the mounts, over its footprint at `RiseStanceRadius`, over `MoveDuration`; then sets the standing goal at that width, arriving `RiseDuration` later, and again every tick until the planner takes over (its first tick waits for the legs' regions, up to about 2 s); waits until the planner holds the standing lean; then sets the standing goal, arriving in `MoveDuration`, and waits until the planner has stepped every foot to within `WalkingParameters.SettleTolerance` of its default footprint. The feet touch down wherever the floor is on the way up. The standing goal stays set. Throws `OperationCanceledException` when `ct` is cancelled, after clearing the goal if it set one; `TimeoutException`, naming the step and the planner's status, when the planner does not take over or the body does not reach the lean within a minute each, or the feet do not settle within 15 s; `InvalidOperationException` from the commander when the planner is not idle. |
| `SitDown(ct)` | Blocks until every leg is at `Sitting` and the planner is idle. Sets the standing goal at `RiseStanceRadius`, arriving in `MoveDuration`, and waits until every foot is grounded within `WalkingParameters.SettleTolerance` of its footprint at that width and the body is at the standing lean; sets a goal at that width that lowers the lean to 0.105 m (the standing height less `ReachBudget.Measured.MaxShift`, plus 0.001 m), arriving in `LowerDuration`, and waits for it; clears the goal and waits for idle; raises every tip straight up, keeping x and y, to `HoverDepth` below the mounts, in one command per 50 ms tick over `LandDuration`, so the belly lands and the feet lift; then sets `Sitting` over `MoveDuration`. If the planner never took over (no applied lean), as after a stand-up stopped before the body rose, it clears any goal, waits for idle and sets `Sitting`. Mayday must be standing, or sitting after a stand-up that failed or was stopped; not sitting down a second time since it last stood. Throws `OperationCanceledException` when `ct` is cancelled; `TimeoutException`, naming the step, when the feet do not settle or the body does not lower within 15 s, or the planner does not turn idle within 5 s. |

### Inverse leg kinematics data

The data types of the neural-network approach.

#### `InverseLegKinematicsInput`

What the network is given: 12 `float`s. Record.
File: `InverseLegKinematicsInput.cs`.

| Fields | Content |
|---|---|
| `EndX`, `EndY`, `EndZ` | Where the tip should end up. |
| `StartX`, `StartY`, `StartZ` | Where the tip is. |
| `StartCoxaSin`, `StartFemurSin`, `StartTibiaSin` | Sines of the current joint angles. |
| `StartCoxaCos`, `StartFemurCos`, `StartTibiaCos` | Cosines of the current joint angles. |

| Member | What it does |
|---|---|
| `Create(endXyz, startXyz, startPosture)` | Builds an input: positions in meters, angles as sine and cosine. |
| `EndXyz`, `StartPosture` | The end position and start posture back as domain types. |
| `ToNdArray` | A 1 × 12 array (a batch of one), in `InputColumnNames` order. |
| `InputColumnNames`, `Shape` | The field names in order, and the shape (12). |

#### `InverseLegKinematicsOutput`

What the network returns: a posture as six `float`s. Class.
File: `InverseLegKinematicsOutput.cs`.

| Member | What it does |
|---|---|
| `CoxaSin`, `CoxaCos`, `FemurSin`, `FemurCos`, `TibiaSin`, `TibiaCos` | Sine and cosine of each joint angle. |
| `Create(posture)` | An output from a posture. |
| `ToPosture()` | The posture back, through `MaydayLegPosture.FromSines`. |
| `FromArray(values)` | An output from elements 0 to 5 of an array, in `OutputColumnNames` order. |
| `OutputColumnNames`, `Length` | The property names in order, and their count (6). |

#### Small records and interfaces

| Type | What it is | File |
|---|---|---|
| `InverseLegKinematicsError(double Value)` | How far a tip ended from where it should be. `From(expected, actual)` gives the distance in meters. | `InverseLegKinematicsError.cs` |
| `InverseLegKinematicsDataPoint(Input, Output, Error)` | One prediction with its error. | `InverseLegKinematicsDataPoint.cs` |
| `PositionLoss(double Value)` | A loss value. For the planned training. | `PositionLoss.cs` |
| `InverseLegKinematicsEvaluator` | Interface: `Evaluate(output)` returns an `InverseLegKinematicsError`. No implementation yet; for the planned training. | `InverseLegKinematicsEvaluator.cs` |
| `LegLossEvaluator` | Interface: `Evaluate(dataPoint)` returns a `PositionLoss`. No implementation yet; for the planned training. | `LegLossEvaluator.cs` |

### Neural network

#### `InverseLegKinematicsNeuralNetwork`

The interface to a network that predicts a posture.
File: `InverseLegKinematicsNeuralNetwork.cs`.

| Member | What it does |
|---|---|
| `Predict(input)` | Returns an `InverseLegKinematicsOutput`. |
| `Train(inputs, evaluator)` | Trains the network on inputs, scored by the evaluator. |

#### `InverseLegKinematicsNeuralNetwortTensorflowNetImpl`

The TensorFlow.NET implementation.
File: `InverseLegKinematicsNeuralNetwortTensorflowNetImpl.cs`.

| Member | What it does |
|---|---|
| Constructor, `Create()` | Builds and compiles a Keras model: 12 inputs, a dense layer of 32 with ReLU, dropout 0.5, a dense output of 6. Adam with learning rate 1e-3, mean squared error. |
| `Predict(input)` | Runs the model on `input.ToNdArray` and converts the first result row with `InverseLegKinematicsOutput.FromArray`. |
| `Train(inputs, evaluator)` | Throws `NotImplementedException`. |

## Key Concepts

Timed motion, stance, position loss, leg targets, learned kinematics.

## Dependencies

Mayday leg/structure types, `RobotDomain` motion/time, ML packages via `Mayday.Domain`.

## Dependency Rules

Behavior chooses goals; planning transforms them without owning native port access.

## Invariants

Goals must respect leg reachability, joint limits, and units. Ensuring this is a core responsibility of motion planning, not of the behavior layer: behavior decides the desired motion, planning decides how to execute it. Today `TrackingMaydayMotionPlanner` enforces the reach budget for the lean of goals set through `Goal`, keeps every swing inside its leg's hard region and plans swings within the joint speed limit; direct commands (`MaydayDirectMotionCommander`'s `SetPosture`, `SetTipPositionsForLegs`) are refused while the planner is not idle but otherwise not checked, and neither are joint limits (see Limitations and planned work).

`Stance` assumes flat ground at z = 0 in the ground frame and fixes the
footprint layout in the thorax frame, not relative to the coxa mounts, so
re-measuring the mounts does not move the feet.
Flat ground is a long-standing assumption, not a permanent one; there is no
plan to handle other ground soon.

`TrackingMaydayMotionPlanner` owns the feet while it is not idle: at most
`MaxLegsInAir` legs are in the air, never two neighbours, and a leg lifts only
when the other feet keep the centre of mass `StabilityMargin` inside their
support for its whole swing. A foot that stands outside its hard region when
the planner takes over steps into it, and the lean waits until every foot is
in. The body slows as a foot nears the edge of its
hard region. Its lean moves while walking too, held only where a step would
take a foot out of reach or crowd the next leg to lift. A goal's twist lasts
for the goal timeout (0.5 s in `MaydayRobotFactory`) unless the goal is set
again; its lean and stance width are kept. A goal's stance width outside
`WalkingParameters.StanceWidthRange` is clamped to it, and the status says so.
A new width moves the footprints, and so the landing points: standing, the
feet step to them a few at a time, farthest first; walking, each foot takes
its new footprint at its next step.

Below `WalkingParameters.LowBodyHeight` the legs reach the ground only on a
wide stance, so a goal below it, or a body still below it, widens the stance
to `LowStanceWidth` and zeroes the twist. The body sinks past that height only
once every foot stands where it reaches at the goal's lean, and the feet step
in to the goal's width once it has risen past it again.

`StandUpSitDown` moves a loaded foot only through the planner, which keeps
grounded feet in place; the commander moves the feet only while the belly
carries the body, or, in the sit-down's landing, straight up. On echo joints
the feet move at most 0.0020 m sideways while the body rises and 0.0014 m while
it lowers. It
needs a started planner: it waits on `Status`, which only ticks change.

`InverseLegKinematicsInput.ToNdArray` and `InputColumnNames` list the fields in
the same order, and `InverseLegKinematicsOutput.FromArray` reads in
`OutputColumnNames` order. Keep each pair in step.

## Limitations and planned work

Nothing in this section is implemented. Each item is a known limitation, with
the fix that is planned or under consideration. The reach budget of a goal's
lean is done (see Reach budget).

### Planning

| Limitation today | Planned |
|---|---|
| Mayday rests and walks at one stance width, 0.215 m, where standing still loads the femurs. | Under consideration: rest narrower, near 0.13 m, with the femur straight up and the tibia straight down, where the weight puts almost no torque on them, and walk wider. The resting footprints lie outside the legs' hard regions, so the planner would have to step the feet in and out of them. |
| `DefaultMaydayDirectMotionCommander.MoveTipPositions` throws. | Implement it. |
| From `MaydayLegPosture.Standing`, with the feet only 0.13 m out, no foot can step: each swing would need a joint faster than its limit, so the planner holds still. | Under consideration, with the narrow resting stance above. |
| Only the lean of a goal is checked, against a reach budget measured once; joint limits and the reach of other movements are not checked. | Planning checks the reach of every goal, and joint limits. |
| Planning reports little back: a clamped goal reads back scaled down, and the clamp is only logged. | Planning tells behavior what it found, for example that a motion was impossible, so behavior can decide better. |

### Naming of stance and lean

To be clarified. The `Stance` type may be doing too much. A stance, read
plainly, is where the tips are placed in the ground plane. Today `Stance` also
places the tips for a lean, which the walking core does for itself.

### Neural-network inverse kinematics

Planned as a later step. Mayday's goal is organic movement, and learned control
is the expected way there. The planned order for leg inverse kinematics is the
posture map (today), then analytical inverse kinematics, then learned inverse
kinematics, each answering the same question: which joint posture places the
tip at a given position (`LegPostureByPositionMap.GetFor`). Today the
neural-network types use their own interface instead. `Train` throws, the
learning commander only predicts, and the evaluator and loss types wait for the
training to be written.

Under consideration: a sub-namespace of its own, for example
`NeuralNetworkInverseKinematics`, holding the `InverseLegKinematics*` types,
`LegLossEvaluator`, `PositionLoss` and
`StepByStepLearningMaydayDirectMotionCommander`.

## Side Effects

- `TrackingMaydayMotionPlanner.Start` starts a periodic task that calls
  `TickOnce` every 50 ms, and a background task that works out the legs'
  regions, which loads them from the planner's `LegRegionsRepo` or builds
  them and stores them there (a file write with `LegRegionsFileRepo`). A tick
  with a goal on a planner that was not started does the same. Each tick that is not idle calls `MaydayStructure.MoveTipsTo`; with
  hardware joints this moves the robot. A tick on which a target is
  newly outside its hard region writes a line to the console.
- `Start` constructs a `PeriodicScheduler`
  ([RobotDomain time](../../../../RobotDomain/Time/README.md)). The first one
  constructed in a process sets the process priority to High and turns on the
  high-resolution Windows timer. If the tracking action throws, the exception
  goes to the `FatalErrorHandler`; a handler used on a real robot ends the
  process.
- The direct commanders' `SetTipPositionsForLegs`, both `SetPosture`
  overloads and `StepByStepLearningMaydayDirectMotionCommander.MoveTipPositions`
  set joint goals on the structure.
- `StepByStepLearningMaydayDirectMotionCommander.MoveTipPositions` blocks the calling
  thread for 1 s (`Thread.Sleep`).
- `StandUpSitDown.StandUp` and `SitDown` block the calling thread for seconds
  (a stand-up about 20 s, most of it waiting for the legs' regions) and move
  every leg, through the commander and by setting the planner's `Goal`.
  `StandUp` leaves the standing goal set; `SitDown` leaves the planner idle.
- Constructing `InverseLegKinematicsNeuralNetwortTensorflowNetImpl` builds a
  TensorFlow model and calls its `summary()`.

## Architectural Constraints

Motion planning must not use `Dynamixel`, although `Mayday/Mayday` references it for its composition root ([finding](../../../../knowledge/findings/mayday-domain-hardware-reference.md)).

## Common Pitfalls

Do not train or drive a real leg as an ordinary unit test.

- Bump `LegRegions.BuildVersion` with any change that can change the survey of
  an unchanged map; see
  [Stale saved leg regions](../../../../knowledge/pitfalls/stale-saved-leg-regions.md).
- The input lists all sines before all cosines (`StartCoxaSin`,
  `StartFemurSin`, `StartTibiaSin`, then the cosines); the output interleaves
  them per joint (`CoxaSin`, `CoxaCos`, ...).
- `Start` constructs its own `PeriodicScheduler`; see
  [Scheduler construction](../../../../knowledge/findings/scheduler-constructed-inside-domain-classes.md).

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Domain.MotionPlanning"`
  (covers `Stance` and `ReachBudget`).
- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain.MotionPlanning"`
  (measures and guards `ReachBudget.Measured` against the default posture map,
  walks the planner on echo joints for a simulated minute per twist, and
  stands up and sits down on echo joints, checking the feet stay put while the
  body rises and lowers).

## Related ADRs

[Stable abstractions](../../../../docs/adr/0001-stable-robot-abstractions.md), [Mayday walks by reactive stepping](../../../../docs/adr/0022-mayday-walks-by-reactive-stepping.md).

## Related Findings

[Lean reach budget](../../../../knowledge/findings/lean-reach-budget.md), [Leg step room](../../../../knowledge/findings/leg-step-room.md), [Hardware reference](../../../../knowledge/findings/mayday-domain-hardware-reference.md), [Scheduler construction](../../../../knowledge/findings/scheduler-constructed-inside-domain-classes.md), [StandingWide outside the hard regions](../../../../knowledge/findings/standing-wide-outside-hard-regions.md), [Leg regions build time](../../../../knowledge/findings/leg-regions-build-time.md), [Slowest tests take most test time](../../../../knowledge/findings/slowest-tests-take-most-test-time.md).

## Related Root Causes

[Parallel tests each built the leg regions](../../../../knowledge/root-causes/concurrent-leg-regions-builds.md).

## Related Lessons Learned

[A plan re-made every tick never arrives](../../../../knowledge/lessons-learned/replan-each-tick-never-arrives.md).

## Related Failed Attempts

[Braking forecast for reactive stepping](../../../../knowledge/failed-attempts/braking-forecast-for-reactive-stepping.md).
