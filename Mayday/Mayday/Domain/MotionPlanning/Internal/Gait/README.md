# Mayday walking core

## Overview

The walking core of [Mayday.Domain.MotionPlanning](../../README.md) and the
pure, clock-free pieces it is built from (namespace
`Mayday.Domain.MotionPlanning.Internal.Gait`), following Steps 4, 5c and 6 of the
[MAY-121 reactive stepping design](../../../../../../docs/designs/may-121-reactive-stepping.md).
Each takes its inputs and returns values: none reads a clock, holds a
schedule or touches a leg. Time arrives as a `TimeSpan` (or seconds), and the
caller owns the ticking: `TrackingMaydayMotionPlanner` calls `WalkingCore.Next`
every tick. Nothing outside `Mayday.Domain.MotionPlanning` uses them.

## Responsibility

How Mayday walks, one tick at a time; and the smooth motion profiles, the
ground's motion under a twist, swing paths, step lengths, lean fitting, where
each leg can put its foot, and the walking state it uses.

## Interface

Each heading below is one type; the line under it says what it is for.
Lengths and positions are in the ground frame unless a member says leg frame
or thorax frame.

### `WalkingCore`

One tick of walking, as a pure function. File: `WalkingCore.cs`.

| Member | What it does |
|---|---|
| `Next(state, goal, dt, parameters, regions, reach, jointSpeedLimit)` | Returns a `WalkingTickResult`: the `WalkingState` at the end of the tick, each tip's target in the thorax frame for that moment, and a `CoreStatus`. In order: sets the footprints at the goal's stance width, clamped to `StanceWidthRange` and at least `LowStanceWidth` for a low body or one that walks below `LowWalkingHeight`; ramps the twist toward the goal's planar twist (x, y, yaw), scaled down as a whole to `MaxSpeed` and `MaxTurnRate` and then by the body-speed factor the last tick left, or to zero for a low body; moves grounded feet with the ground, swinging feet along their paths, landing those whose swing ends; plans each leg's step length for the drift at its footprint and its landing point back along its drift path (the footprint at zero drift): half a step, or less or more where the leg has more room on the other side of its footprint; re-aims swings in the air at a landing point that moved; lifts the legs that want to, most urgent first; sets the body-speed factor for the next tick; steps the lean; emits the targets. Without a goal the twist ramps to zero, swings land, no leg lifts and the lean is held. |
| `SampleInterval` | 50 ms: the instants a swing is checked at before a lift, which are the planner's ticks. |

The lift rules:

- **Wanting to lift.** A grounded foot at least a step (or `SettleTolerance`,
  whichever is longer) from its landing point, or with less remaining travel
  in its soft region than it drifts during one nominal swing, or outside its
  hard region with its landing point inside, at the applied lean or at the lean
  of a low goal, or more than `SettleTolerance` above the ground, as the feet
  of a robot taken over with its legs in the air are.
- **Urgency.** Least remaining travel first, then farthest from the landing
  point, then in ring order from the front-left, counter-clockwise seen from
  above.
- **Checks**, in order, each giving the `MaydayPlannerStatus.Block` a refused
  leg reports: neither ring neighbour in the air (`Neighbour`); fewer than
  `WalkingParameters.MaxLegsInAir` legs in the air (`LegsInAir`); every
  sample of the swing, every 50 ms and at its landing, in the leg's hard
  region at the applied lean, or, for a foot that starts outside it, every
  sample from the first one inside, the landing included (`SwingReach`); and no
  joint turning more than
  `JointSpeedHeadroom` of the joint speed limit between samples, looked up
  from the leg's last commanded posture, at the nominal duration or lengthened
  by ticks up to `MaxSwingDuration` (`SwingJointSpeed`); the leg at least
  `LegClearance.Least` from every leg on the ground at every sample, those legs
  drifting at the ramp's target twist, or no nearer than it is already
  (`LegClearance`); and the centre of
  mass at least `StabilityMargin` inside the other grounded feet at every
  sample of that swing, the body moving at the ramp's target twist
  (`Stability`). A re-aim passes the same reach, joint speed and clearance checks, and
  is skipped for a landing point that moved less than 0.1 mm.
- **Lift height.** The swing rises to `LiftHeight`, or to the highest height, by
  steps of 0.005 m down to `LowestLiftHeight`, at which it stays in reach and
  lasts at most 0.1 s longer than the quickest one: a narrow stance leaves less
  room above the ground, and a foot long in the air slows the walk.
- **Shorter steps.** When another leg is in the way, the leg tries 3/4, 1/2 and
  1/4 of the way from its footprint to its landing point, then the footprint
  itself, before it waits.
- **Body speed.** The grounded leg with the least hard-region travel for its
  drift at the commanded twist sets the factor the next tick ramps toward
  (`BodySpeedLimit`), and is reported as the limiting leg. One tick lags:
  after seeding the factor is 0, so the first tick ramps toward rest.
- **Lean.** With a goal, the lean takes one step along the straight path to
  the goal's lean that arrives when the goal does, limited by
  `LeanShiftRate` and `LeanRotationRate`, unless `LeanLimiter.Next` holds it, or
  it would turn a swinging leg's joint past the joint speed limit this tick;
  without a goal it is held. A goal below `LowBodyHeight` is approached only
  down to that height, or to where the body already is, until every foot is
  grounded in its hard region at the goal's lean: a foot cannot step out from
  under a low body, because its swing would leave the hard region.
- **Emit.** Each target is the foot's ground position seen from the leaned
  thorax. A target outside its hard region is flagged, not changed. Each leg
  keeps the posture the reach gives its target, which its next lookup starts
  from.
- **Idle.** No goal, every foot grounded and the ramp at rest.

### `WalkingGoal`, `WalkingTickResult`, `CoreStatus`

The core's input and output records. Files: `WalkingGoal.cs`,
`WalkingTickResult.cs`, `CoreStatus.cs`.

| Type | Members |
|---|---|
| `WalkingGoal` | `Twist`, `Lean`, `LeanArrivesIn` (how long until the lean should be reached), `StanceWidth`. |
| `WalkingTickResult` | `State`, `ThoraxFrameTargets`, `Status`. |
| `CoreStatus` | `IsIdle`, `AchievedTwist`, `TwistClamped`, `AppliedLean`, `LeanHeld`, `AppliedStanceWidth` (the goal's width clamped to `StanceWidthRange`, `None` without a goal), `WidthClamped`, `BodySpeedFactor`, `LimitingLeg`, `Legs` (`MaydayPlannerStatus.LegStatus` per leg) and `PostureLookups`; the planner adds the rest of `MaydayPlannerStatus`. |

### `MinimumJerk`, `AxisState`

A minimum-jerk motion along one axis: from a start position, velocity and
acceleration (`AxisState`) to an end position at rest, over a duration. Its
acceleration changes continuously, so a motion re-planned from a sampled state
has no jump in position, velocity or acceleration. Started from rest it peaks
at 15/8 of its average speed, halfway. Plain doubles, in whatever unit the
caller uses. File: `MinimumJerk.cs`.

| Member | What it does |
|---|---|
| `AxisState.RestingAt(position)` | A state at rest. |
| `AtRest(position)` | Already at rest: every sample is that position at rest, duration zero. |
| `From(start, end, durationSeconds)` | The motion from `start` to `end`. Throws `ArgumentOutOfRangeException` for a duration of zero or less. |
| `End`, `DurationSeconds` | Where and when it ends. |
| `Sample(timeSeconds)` | The state at that time; before zero, the start; at or after the duration, the end at rest. |

### `TwistRamp`, `TwistAcceleration`

Ramps the commanded twist toward its target with a minimum-jerk profile per
axis, so the body accelerates smoothly. Immutable: each tick returns the next
ramp. File: `TwistRamp.cs`. It keeps its per-axis state (x, y in m/s, yaw in
rad/s, with two derivatives each) private as plain doubles, because
re-planning needs the jerk and UnitsNet has no rotational jerk; it exposes only
typed values.

| Member | What it does |
|---|---|
| `AtRest` | At rest at a zero twist. |
| `Next(target, tick, parameters)` | The ramp one tick later. An unchanged target keeps the plan; a changed one re-plans from the current state, so twist, acceleration and jerk stay continuous. A new plan lasts the longest of `MinRampDuration`, the linear change over `AverageLinearAcceleration` and the yaw change over `AverageAngularAcceleration`. |
| `Twist`, `Acceleration` | The twist now and how fast it changes (`TwistAcceleration`: x and y as `Acceleration`, yaw as `RotationalAcceleration`); past the duration, exactly the target with zero acceleration. |
| `Target`, `Duration`, `Elapsed`, `IsAtRest` | Where it heads, how long the ramp lasts and has run (`Elapsed` stops at `Duration`), and whether it rests at a zero target. |

### `GroundMotion`

How a ground point moves as seen from the body walking at a twist: the body
moves by the twist, so a fixed floor point moves by its inverse, along a
circle when turning. File: `GroundMotion.cs`.

| Member | What it does |
|---|---|
| `Moved(groundPoint, twist, duration)` | The point after the body walked at `twist` for `duration`, in closed form. One move equals many short ones. |
| `Drift(groundPoint, twist)`, `DriftSpeed(…)` | The point's velocity, (−vx + ωy, −vy − ωx), and its size. |
| `CentreOfRotation(twist)` | The one point that does not drift, (−vy/ω, vx/ω); none without a turn. |
| `March(start, twist, step)` | The points along the drift path every `step` of arc, lazily and without end; empty when the point does not drift. |
| `Reversed(twist)` | The opposite twist, whose drift path runs backward. |

### `LegFrame`

Ground points seen from a leg, the frame `LegRegions` and `LegReach` are asked
in. File: `LegFrame.cs`.

| Member | What it does |
|---|---|
| `ViewOf(legId, lean)` | A function from ground-frame points to the leg's frame, the thorax at `lean`. Make one for all the points seen from the same leg and lean. |

### `StepLength`

The step length for a drift speed: growing toward the longest step the leg
has room for along L·v / (v + `VHalf`), raised to `MinimumStep` when the room
allows, and never above the room, even below the minimum; zero when the foot
does not drift. File: `StepLength.cs`.

### `SwingPath`

One swing from a lift point to a landing point: minimum-jerk along the chord,
rising to the lift height, or staying at the lift point's height if that is higher, over the first half and back down over the second,
so it leaves and touches the ground at rest. File: `SwingPath.cs`.

| Member | What it does |
|---|---|
| `Between(lift, landing, duration, parameters)`, `Between(…, liftHeight)` | A swing of `LiftHeight`, or of the given height. |
| `Height` | How high the foot rises, halfway through. |
| `NominalDuration(distance, driftSpeed, parameters)` | `distance` over the swing speed, the larger of `SwingToDriftRatio` times the drift speed and `SettleSpeed`, clamped to `MinSwingDuration`..`MaxSwingDuration`. |
| `PositionAt(sinceLift)`, `ProgressAt(sinceLift)` | Where the foot is, and the share of the duration passed, 0 to 1. |
| `PositionsFrom(sinceLift, interval)` | Where the foot is from `sinceLift` on, every `interval` while in the air, then its landing point: the samples a swing is checked at. |
| `Lengthened(duration)` | The same points over a longer duration. |
| `ReAimed(landing, sinceLift, tick)` | The swing re-planned in flight from its current state to a new landing, keeping the duration; none when no time is left, the new landing is not ahead along the chord, or the foot would turn back along it. |

### `LegClearance`

How far apart two legs are, seen from above: each leg is the line from its
mount to its foot, whatever its posture. File: `LegClearance.cs`.

| Member | What it does |
|---|---|
| `Least` | 0.06 m, the least distance the walking core keeps between two legs' lines: a leg's width, at most 0.047 m across an actuator, and the posture map's error of about 0.01 m. |
| `Between(a, footA, b, footB, lean)` | The distance between two legs' lines, zero when they cross. |

### `LeanLimiter`

How the applied lean moves toward the goal's lean. File: `LeanLimiter.cs`.

| Member | What it does |
|---|---|
| `Next(applied, goal, arrivesIn, dt, legs, nextToLift, regions, parameters, sampleInterval)` | The lean after one tick and whether it was held: `Step`'s lean, applied only if no grounded foot is still held above the ground, and at it every grounded foot and every remaining swing sample lies in its leg's hard region, and the centre of mass stays `StabilityMargin` inside the grounded feet less `nextToLift` (the most urgent grounded leg), or moves farther inside it than now. Makes no posture lookups. |
| `Step(applied, goal, arrivesIn, dt, parameters)` | One tick along the straight path, in position and rotation, that reaches the goal when it is due, at most `LeanShiftRate` and `LeanRotationRate` allow; the goal itself once it is due. |

### `SupportArea`, `Stability`

Whether the grounded feet hold the robot up. Files: `SupportArea.cs`,
`Stability.cs`. `SupportArea` keeps its hull private as plain doubles,
because it is built on every lift check.

| Member | What it does |
|---|---|
| `SupportArea.Of(groundedFeet)` | The convex hull of the feet seen from above. |
| `SupportArea.SignedDistance(point)` | How far the point lies inside the hull's edge: positive inside, negative outside. Fewer than three feet, or feet in a line, put every point outside; no feet give negative infinity. |
| `Stability.CenterOfMass(lean, parameters)` | `CenterOfMassOffset` from the thorax origin, carried by the whole lean. |
| `Stability.MarginOverSwing(groundedFeet, duration, twist, lean, parameters, sampleInterval)` | The smallest signed distance of the centre of mass inside the feet's hull while they ride the ground at the twist for the duration, checked every interval and at the end. |

### `BodySpeedLimit`

How fast the body may move for its grounded feet to stay in their hard
regions. File: `BodySpeedLimit.cs`.

| Member | What it does |
|---|---|
| `Factor`, `LimitingLeg`, `None` | The share of the commanded twist, 0 to 1, and the leg that set it; `None` is 1, set by no leg. |
| `Margin` | 0.005 m: what a foot keeps to its hard region's edge. |
| `For(groundedLegs, commanded, parameters)` | Per drifting leg, the largest share of the commanded twist, 0 to 1, at which its travel to its hard region's edge, less `Margin`, lasts for `MaxSwingDuration` and then the ramp to rest from that share; the smallest, with its leg, or `None`. Braking counts from the speed the body moves at, so commanding a faster twist never slows it. |

### `LeanFit`

The lean that best fits a set of tip positions in the thorax frame: the
least-squares plane through them, as a height and a roll and pitch (no yaw,
no horizontal shift). File: `LeanFit.cs`.

### `WalkingState`, `LegState`, `GroundedLeg`, `SwingingLeg`

What the walking core carries from tick to tick: each leg's state, the twist
ramp and the applied lean. A leg is grounded at a ground point, or swinging
along a `SwingPath` for some time since lift; both remember the posture last
commanded, which the next lookup starts from; and the body-speed factor.
File: `WalkingState.cs`.

| Member | What it does |
|---|---|
| `AllGrounded(groundPositions, postures, lean)` | Every leg grounded at its position with its posture, the ramp at rest, and a body-speed factor of 0 until the first tick sets one. |
| `BodySpeedFactor` | The share of the commanded twist the next tick ramps toward. |
| `WithLeg(legId, leg)` | The same state with one leg replaced. |
| `SwingingLeg.Position`, `.Progress` | Where the swing has the foot now, and how far through it is. |

### `LegReach`, `PostureMapLegReach`

`LegReach` is the walking core's only view of the posture map: whether a tip
position in the leg's own frame is covered, and the posture for it, starting
from a given posture. `LowestSafeFemurAngle` (−0.25 rev) is the lowest femur
a posture may have, since a femur folded further down can hit the body
([rear femur hits body](../../../../../../knowledge/root-causes/rear-femur-hits-body.md)).
`PostureMapLegReach` is the one implementation, over a posture map built for a
left leg: right legs look up the map mirrored in Y
(`MirroredInYLegPostureByPositionMap.ForLeg`), and a posture whose femur is
below `LowestSafeFemurAngle` is replaced by the one looked up from
`MaydayLegPosture.Standing`, so coverage and walking agree. Files:
`LegReach.cs`, `PostureMapLegReach.cs`.

### `LegRegions`

Where each leg can put its foot, per leg on a grid of 1/64 m cells (twice the posture map's) in the
leg's own frame, built once from a `LegReach` (`Build`) or taken from a cache
per posture map instance (`For`), where callers that ask at the same time wait
for one. Building the default map's regions takes about 2 s; working them out
of a saved survey (`For` with a `LegRegionsRepo` that holds one), about 0.3 s.
File: `LegRegions.cs`.

A posture map covers a point when it holds the point's cell and, off the
cell's centre, the neighbour cell nearest the point. So the reach is asked once per cell and neighbour, at
a point inside the cell toward that neighbour, and each cell remembers toward
which of its 26 neighbours it is covered.

- **Coverage**: cells whose centre lies at least 6 cm beyond the mount along
  the leg's outward direction, that the reach covers toward some neighbour,
  with a femur at `LowestSafeFemurAngle` or above at the centre where it
  covers the centre (the build asks for no posture it does not cover). Legs'
  coverages overlap: `LegClearance`, checked at every lift, keeps the legs
  apart ([ADR 0027](../../../../../../docs/adr/0027-walking-legs-share-their-reach-and-keep-apart.md)). `InCoverage` of a point also needs the point itself 6 cm beyond
  the mount and the reach covering it toward its nearest neighbour. Since a
  region cell spans two map cells, it answers as the reach would at that
  point only to within one map cell (about 0.8 cm) at the edge of the reach.
- **Hard region**: coverage cells covered toward all 26 neighbours, so every
  point in them is covered, whose six face neighbours are in coverage.
- **Clearance**: from a hard cell's centre to the nearest edge of a non-hard
  cell.
- **Soft region**: hard cells with a clearance of at least `SoftRegionMargin`.

The grid spans 50 cm in x and y around the mount and from 20 cm below it to
5 cm above; a point is looked up at its nearest cell centre, and one outside
the grid is in no region.

| Member | What it does |
|---|---|
| `BuildVersion` | The version of `Survey`, 1. Bump it whenever the survey of an unchanged posture map can change: the grid, the conditions, the probing, or how `PostureMapLegReach` and the posture map answer. |
| `BuildKey` | Names everything a survey depends on besides the map's contents: `BuildVersion`, `CellSize`, the grid's box, the 6 cm beyond the mount and `LowestSafeFemurAngle`. The thorax mounts are not in it: `From` applies them, so a saved survey stays right when they move. |
| `For(reach, repo)` | The regions of the reach's map instance, worked out on the first call and shared after; callers asking at once wait for one. The first call works them out of the survey `repo` holds under `BuildKey`, asking the map nothing; when it holds none, builds them and stores their survey in `repo` under `BuildKey`. Later calls for the same map instance use neither their reach nor their repo. |
| `Build(reach)` | `From(Survey(reach))`. |
| `Survey(reach)` | The slow part, which asks the reach: per leg, the cells that pass the coverage conditions, each with the neighbours toward which the reach covers it, as a `LegReachSurvey` ([MotionPlanning](../../README.md)). |
| `From(survey)` | The fast part, which asks nothing: erodes the hard regions. Throws `KeyNotFoundException` for a survey that lacks a leg, and `ArgumentException` for a cell centre that is not the centre of a grid cell in the box. |
| `HasSameRegionsAs(other)` | Whether every leg's coverage, hard region and clearance, and so its soft region, are the same. |
| `InCoverage(legId, legFramePoint)`, `InHard(…)`, `Clearance(…)` | Grid reads. |
| `RemainingTravel(legId, groundPoint, twist, lean, parameters)` | Marches the point along its drift path every 0.5 cm (`TravelStep`), seen from the leg through `lean`, until it leaves the soft region: zero when it starts outside, `TravelLimit` (50 cm) when it does not drift or does not leave. |
| `HardTravel(legId, groundPoint, twist, lean)` | The same to the hard region's edge. |
| `MaxStep(legId, footprint, twist, lean, parameters)` | The soft travel forward and backward together, at most `MaxStepLength`. |

## Invariants

- Every type is immutable and clock-free; a `TimeSpan` passed in is the only
  time it knows.
- Angles in revolutions where they are read by people; `MinimumJerk` and the
  ramp's yaw axis compute in plain doubles (radians per second for yaw).

## Side Effects

- None.

## Verification

- Unit: [`MaydayTests/Unit/Domain/MotionPlanning/Internal/Gait`](../../../../../MaydayTests/Unit/Domain/MotionPlanning/Internal/Gait/README.md).
- Integration, on the default posture map: [`MaydayTests/Integration/Domain/MotionPlanning/Internal/Gait`](../../../../../MaydayTests/Integration/Domain/MotionPlanning/Internal/Gait/README.md).
