# Goal

Let Mayday's reactive gait (MAY-121) brake safely from any twist: whatever the
caller does next, every foot stays inside its reach region and the centre of
mass stays inside the support area while the body slows to rest.

## Attempt

Evaluated in the design, not built. Each tick, the walking core forecast the
braking that could follow: the twist ramping to zero, swings in the air
landing, the body drifting meanwhile. It bisected the body-speed factor and
the lean share so that every limit held over that forecast. If each tick
leaves a safe braking forecast, the next tick can always fall back to it, so
safety held by induction at any speed.

## Why It Failed

Three Goldfish review rounds on the design kept finding cases the induction
missed, and each fix added machinery that the next round found leaking:

- round 2 introduced the forecast to close round 1's gaps;
- round 3 found five holes in its induction: a goal change or timeout between
  ticks, a lift on the same tick as the fallback, feet landing during the
  forecast, seeding from an arbitrary pose, and fault recovery with a leg in
  the air;
- the twist ramp the forecast relied on never came to rest
  ([lesson](../lessons-learned/replan-each-tick-never-arrives.md)), so the
  forecast loop "until at rest" did not end.

Speed is not a priority for Mayday, and the root `CLAUDE.md` decision guidance
(commit `d0a74a0`) asks for the simplest solution and no elaborate safeguards
on these small, slow robots. The forecast bought speed nobody needed.

## Evidence

- The round 3 consolidated review (2026-12-17), stage 8: "Each round's fix
  added machinery that the next round found leaking"; the holes are its
  Majors M1–M5 and Blocker B1, summarised under Why It Failed. The review
  reports were working files and are not kept in the repository; the design's
  Alternative Q is the durable record.
- The design's
  [Alternative Q](../../docs/designs/may-121-reactive-stepping.md#alternative-q-forecast-the-braking-and-bisect-the-body-speed-factor)
  records the rejection (2026-12-17).
- PR #91 (commit `c55b262` on `master`) holds the simplified design.

## Lessons Learned

When a safety argument needs a new patch for every case a review finds, check
whether the need calls for that argument at all. A bound on the inputs (here,
the speed) can make a fixed margin enough, and a fixed margin has no cases to
miss.

## Preferred Alternative

Cap the twist low (`MaxTwist`: 5 cm/s and 0.03 rev/s) so the braking is
bounded: a stop takes one 0.3 s ramp, which moves the body at most 0.75 cm
and turns it enough to move the farthest foot about 0.65 cm. Fixed margins
sized for that braking allowance, rounded up to 1.5 cm, absorb it: the hard reach region is eroded by one cell, a lift needs
3 cm of stability margin, and the body slows when a foot nears its region's
edge. Rules are checked on the current state each tick. The forecast stays an
option if a faster `MaxTwist` makes the margins too small.

## Related Components

[Mayday.Domain](../../Mayday/Mayday/Domain/README.md),
[Mayday.Domain.MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md).

## Related Decisions

[MAY-121 design](../../docs/designs/may-121-reactive-stepping.md); its ADR for
reactive stepping (planned as ADR 0020) lands with the implementation.
