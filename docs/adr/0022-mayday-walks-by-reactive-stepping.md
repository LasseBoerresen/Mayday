# Mayday walks by reactive stepping

## Status

Accepted. [ADR 0025](0025-sitting-and-standing-are-body-heights.md) amends **Seeding**: a foot outside its hard region steps in, and sway wakes up by goals alone. [ADR 0027](0027-walking-legs-share-their-reach-and-keep-apart.md) amends **A reactive gait** and **Hard and soft regions**: the legs' regions overlap, a lift checks the distance to the other legs, and the twist is capped at 0.08 m/s and 0.05 rev/s.

## Context

Until now `TrackingMaydayMotionPlanner` held every foot on its footprint and moved only the body: it tracked a goal's lean and stance width and ignored `Motion.Twist`, so Mayday could not leave its spot. Mayday's vision is a pet that roams the home ([Mayday vision](../../Mayday/VISION.md)), and walking at a commanded twist is the first step ([MAY-121](https://linear.app/mayday-robot/issue/MAY-121), [design](../designs/may-121-reactive-stepping.md)). The design weighed scripted gaits against reactive rules, a new planner against growing the existing one, and the frames the feet live in. This ADR records what MAY-121 Step 5c built and the decisions it rests on; Steps 6 to 8 complete the gait within them.

## Decision

- **The planner owns the feet.** While it is not idle, `TrackingMaydayMotionPlanner` decides every tip: each 50 ms tick it sends all six targets through `MaydayStructure.MoveTipsTo`, timed one tick ahead, so the joint driver's 20 ms interpolation draws the path between them. Direct posture and tip commands are for an idle planner (`MaydayPlannerStatus.IsIdle`); callers wait for it.
- **The tracking planner grows into the stepping planner.** One Mayday motion planner, keeping its name and place: at zero twist the feet step home and stand, so a goal that only leans sways the body in place, and sway runs on the stepping tick. `Plan` is kept for the `MotionPlanner<T>` contract, which Ellie also implements; what the planner is doing is in `Status`.
- **A thin shell around a pure core.** `WalkingCore.Next(state, goal, dt, ...)` decides how Mayday walks with no clock, scheduler or hardware, so it is tested by calling it in a loop. The shell seeds the state, applies the goal timeout, calls the core, sends the targets, sums the dead-reckoned pose and publishes the status. `TickOnce` is public, under the lock the `Goal` setter takes, so tests tick a planner that was not started under a fake clock ([finding](../../knowledge/findings/periodic-scheduler-not-steppable-under-fake-time.md)).
- **A reactive gait, not a scripted one.** No phase, cadence or leg sequence: a leg lifts when its foot has drifted a whole step from its landing point or runs short of room, most urgent first, when the lift checks allow. Step length grows with drift speed. The checks since Step 6: no neighbour in the air, at most two legs in the air, the whole swing inside the leg's hard region, every joint within 80% of the joint speed limit (lengthening the swing up to 0.8 s before refusing it), and the centre of mass 3 cm inside the other grounded feet throughout the swing. The body slows as a grounded foot nears the edge of its hard region, and the twist is capped at 5 cm/s and 0.03 rev/s.
- **Hard and soft regions.** Where each leg may put its foot is a 3D grid in the leg's frame built once from the posture map (`LegRegions`): the hard region, every point of which the map covers, bounds swings and targets; the soft region, 1 cm inside it, bounds how far a grounded foot may drift. A target outside its hard region, which only a bug causes, is sent anyway, flagged in the status and logged.
- **The ground frame, no world frame.** Feet live in a frame on the ground under the thorax's unleaned origin, moving and yawing with the body. Each tick the grounded feet move by the inverse of the body's planar motion, computed in `double`, so nothing grows with walking time. Reach is checked in the leg's frame, through the applied lean, so a lean uses up a foot's room just as walking does.
- **The goal timeout.** A goal's twist lasts 0.5 s (set by `MaydayRobotFactory`) unless the goal is set again: a caller that walks keeps confirming it, as with a remote control's dead-man switch. Only the twist expires; the lean and stance width are kept, so sway, setting a goal every 2 s at zero twist, needs no renewal.
- **Seeding.** A goal on an idle planner waits until the legs' commanded goals have arrived, then takes over with every foot grounded where its commanded tip is, under the lean a plane fit through the tips gives. Feet away from their footprints step home by the normal rule. A foot outside its hard region cannot lift, so sway's wake-up ends by sliding every tip onto its footprint through the direct commander.
- **Where the code lives.** The planner, `WalkingParameters` and `MaydayPlannerStatus` are root types of `Mayday.Domain.MotionPlanning`; the core and its building blocks are in `Mayday.Domain.MotionPlanning.Internal.Gait`, used only by the planner, and move to `RobotDomain.Geometry` only when a second user appears.

## Alternatives Considered

- **Scripted gait patterns** (tripod or wave, modulated by the twist), **a phase-based gait whose duty factor changes with speed**, **Cruse/Walknet rules adopted whole**, **coupled oscillators** and **a neural network** (design Alternatives A to E). Rejected for now: a fixed pattern cannot react to a foot running out of room or to a lean, and the learned approaches need the simulator and data that do not exist yet. The reactive core is the base they can replace later.
- **A new stepping planner beside the tracking planner** (Alternative F). Rejected by the owner: two planners that place feet would diverge, and sway would stay on the old one.
- **Feet in a world (odometry) frame** (G), or **everything in the thorax frame** (H). Rejected: a world frame grows with walking time and needs a transform per footprint; the thorax frame moves grounded feet whenever the body leans.
- **The behavior times out its own input** (K). Rejected: every walking caller would need it, and a hung caller would keep the robot walking.
- **A remaining-travel lift threshold that grows with speed** (O), **lengthening swings before slowing the body** (P) and **forecasting the braking** (Q): see the design and the [failed attempt](../../knowledge/failed-attempts/braking-forecast-for-reactive-stepping.md); they concern Step 6's limits.

## Why

A reactive gait needs no tuning per speed and degrades gracefully: what a leg cannot do it waits for, and the reasons are in the status. Keeping the core pure makes every rule testable in a loop and on echo joints, which is how this project grows reliability without the robot. One planner keeps sway and walking on one path.

## Consequences

- Benefits: Mayday can walk at a commanded twist and turn in place; the feet return home at zero twist; the status explains every tick; the walking properties are guarded by hardware-free tests.
- Costs: the planner sends tips every 50 ms while not idle, so a robot that only leans keeps the planner busy; working out the leg regions takes seconds when the planner starts; sway's wake-up takes 3 s instead of 2 s.
- Limitations: walking is verified on echo joints, not yet on the robot (Step 8).

## Related Components

[Mayday.Domain.MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md), [Internal/Gait](../../Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/README.md), [Mayday.Behaviors](../../Mayday/Mayday/Behaviors/README.md), [Mayday.Robots](../../Mayday/Mayday/Robots/README.md).

## Related ADRs

[ADR 0019: Behaviors stop gracefully](0019-behaviors-stop-gracefully.md) (a walking stop lands its legs first), [ADR 0013: Mirrored posture lookup](0013-right-legs-reverse-coxa-and-mirrored-posture-lookup.md) (the regions of right legs).

## Related Findings

[Leg step room](../../knowledge/findings/leg-step-room.md), [Lean reach budget](../../knowledge/findings/lean-reach-budget.md), [PeriodicScheduler is not steppable under fake time](../../knowledge/findings/periodic-scheduler-not-steppable-under-fake-time.md).

## Related Root Causes

None recorded.
