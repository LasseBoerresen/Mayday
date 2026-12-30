# Walking legs share their reach and keep apart

## Status

Accepted. Amends [ADR 0022](0022-mayday-walks-by-reactive-stepping.md): **Hard and soft regions**, and the lift checks and twist cap of **A reactive gait**.

## Context

`LegRegions` gave every point that two legs reach to the leg with the nearer mount, so no leg could ever hit another, wherever the others stood. That border was what kept Mayday slow: the front and hind legs could not step toward the middle legs, even while those stood far away. Without it, on echo, legs in a normal walk came no nearer to each other than about 0.08 m, while a leg is at most 0.047 m wide. The owner, driving the robot, asked for longer steps of the front and hind legs ([MAY-164](https://linear.app/mayday-robot/issue/MAY-164)).

## Decision

- **The legs' regions overlap.** A leg's coverage is all it reaches, clear of the body.
- **A lift checks the distance to the other legs.** `LegClearance` takes each leg as the line from its mount to its foot, seen from above. A swing keeps at least 0.06 m to every leg on the ground, as those drift during the swing, or comes no nearer than it is already. Legs beside each other never swing together, so swinging legs need no check against each other.
- **A leg steps shorter before it waits.** With another leg in the way, it tries shorter steps down to its footprint, then reports `Block.LegClearance`.
- **The twist is capped at 0.08 m/s and 0.05 rev/s**, up from 0.05 m/s and 0.03 rev/s: about what the longer steps sustain at a 0.25 m stance. Where the feet have less room the body slows by itself, so one cap serves every stance. The joint speed limit is unchanged.

## Alternatives Considered

- Keep the split with a smaller margin: simple, but the border stays where the legs are not.
- Boxes or meshes from the CAD model: needed for the body and low postures ([MAY-76](https://linear.app/mayday-robot/issue/MAY-76)), but each check costs more, and the CAD export is not in the repository yet.

## Why

A leg's coxa turns about an upright axis and its femur and tibia bend in one upright plane, so seen from above the leg is a straight line whatever its posture. The distance between two lines is exact enough and cheap enough to check at every sample of every lift.

## Consequences

- Benefits: longer steps and a faster walk; the reason a leg waits is in the status.
- Costs: which points a leg may use now depends on where the others stand, so a leg can be blocked by another. A faster robot has more momentum when it meets something.
- Limitations: legs passing over each other at different heights count as crossing. The body is still kept clear only by the 0.06 m beyond the mount and the lowest femur angle.

## Related Components

- `Mayday/Mayday/Domain/MotionPlanning/Internal/Gait` (`LegClearance`, `LegRegions`, `WalkingCore`)
- `LegClearanceTests`, `WalkingCoreTests` and the walking property tests (P15) in `Mayday/MaydayTests`
