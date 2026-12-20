# Finding: each leg has room to step about 9 cm in every direction on the default posture map

## Description

At the standing lean (ground 8 cm below the thorax, no tilt), the default
posture map gives each leg plenty of room to step on flat ground. Each leg's
coverage was taken as the ground-plane tip positions that:

- the leg's map covers (`Covers`);
- lie at least 6 cm beyond the coxa mount along the leg's outward direction;
- the map reaches with the femur at −0.25 rev or above.

Overlaps between legs were split along the bisector between their mounts. The
largest disc inside each leg's share is the room to step in any direction.

On the map of 1/128 m cells sampled at 1/384 rev joint steps (2026-12-20),
the largest discs are 9.3 cm (front, back legs) and 9.0 cm (centre legs), at
(±19.5, ±19.0), (−20.0, ±18.5) and (0, ±26.5 to 26.0) cm: within 0.5 cm of
the footprints, which stay where the 1/192 rev map put them.

### Room at the footprint across stance widths

The stance width scales the footprints about the thorax origin, so away from
the default width (26.75 cm) they leave their disc centres. The room at each
footprint is how far its leg's coverage reaches from it along the heading
where it reaches least, measured on rays every 1/360 rev to the last covered
point within 0.5 mm, on the 1/128 m map at the standing lean (2026-12-20):

| Width | Times the default | Front, back legs | Centre legs |
|---|---|---|---|
| 21.40 cm | 0.80 | 3.80 cm | 4.80 cm |
| 22.74 cm | 0.85 | 5.00 cm | 5.95 cm |
| 24.08 cm | 0.90 | 6.25 cm | 7.20 cm |
| 25.42 cm | 0.95 | 7.55 cm | 8.50 cm |
| 26.75 cm | 1.00 | 8.85 cm | 8.55 cm |
| 28.09 cm | 1.05 | 8.15 cm | 7.20 cm |
| 29.43 cm | 1.10 | 6.80 cm | 5.90 cm |
| 30.77 cm | 1.15 | 5.45 cm | 4.55 cm |
| 32.10 cm | 1.20 | 4.10 cm | 3.25 cm |

Past the first 0.05 times the default, the room falls by about 1.3 cm per
0.05 times on either side. The centre legs end with less when widening, the
front and back legs when narrowing. Every width from 0.8 to 1.15 times the
default leaves at least the 3.56 cm a step of the minimum 2 cm needs around
the footprint (half the step, the 1 cm soft-region margin and one 1/64 m
region cell); the tightest is the front and back legs' 3.80 cm at 0.8 times.
At 1.2 times the centre legs have only 3.25 cm.
`WalkingParameters.StanceWidthRange` is 0.8 to 1.15 times the default
(21.40 to 30.77 cm).

Measuring to the nearest uncovered point of a 5 mm grid instead, as the
largest-disc measurement does, overstated the room by up to one grid step:
0.3 to 0.45 cm here, enough to make 1.2 times look safe (3.70 cm).

### Earlier maps

On the map rebuilt at 1/192 rev joint steps (2026-12-18, no holes), measured
through `LegRegions` coverage, which answers exactly as the map's `Covers`:

| Legs | Share | Largest disc centre | Radius | Today's footprint |
|---|---|---|---|---|
| Front | 498 cm² | (±19.5, ±18.5) cm | 9.7 cm | (±15.6, ±15.6) cm |
| Centre | 362 cm² | (0, ±26.5) cm | 9.0 cm | (0, ±22.0) cm |
| Back | 498 cm² | (−19.5, ±18.5) cm | 9.7 cm | (−15.6, ±15.6) cm |

That allows steps of about 18 cm in any direction before margins, and from
each disc centre the soft region leaves at least 5 cm of travel along every
heading. Since MAY-121 Step 5a (2026-12-19) the footprints stand at these disc
centres (`Stance`); "today's footprint" in the tables is the old 22 cm circle. The holes of the old map cost about 3 cm of radius, and the old discs
sat 3–4 cm nearer the body.

On the map built at 1/64 rev joint steps (2026-12-13), which had holes:

| Legs | Coverage | Share | Largest disc centre | Radius | Today's footprint |
|---|---|---|---|---|---|
| Front | 380 cm² | 379 cm² | (±17.0, ±16.0) cm | 6.4 cm | (±15.6, ±15.6) cm |
| Centre | 372 cm² | 307 cm² | (0, ±22.5) cm | 6.5 cm | (0, ±22.0) cm |
| Back | 380 cm² | 372 cm² | (−17.0, ±16.0) cm | 6.4 cm | (−15.6, ±15.6) cm |

That allows steps of about 12 cm in any direction before margins. The disc
centres lie about 23.3 cm (front, back) and 22.5 cm (centre) from the thorax
origin, close to today's 22 cm circle of footprints. Moving the front and back
footprints there would give them about 1.4 cm more room in every direction.
The centre legs' share is smaller, but their largest disc is as large as the
others'.

Other observations from the same measurement:

- A plain minimum distance from the coxa mount is the wrong inward filter. It
  keeps a large region under the body, where every leg's coverage overlaps.
  Measuring the distance beyond the mount along the leg's outward direction
  removes it; with 6 cm, front–front and back–back coverages no longer
  overlap, and same-side neighbours share about 37 cm².
- The femur filter barely changes the coverage at this height.
- The 1/64 rev map's coverage had many small holes, so a scan across it had
  to step linearly, not bisect (as in the [lean reach budget](lean-reach-budget.md)).
- The disc shrinks with a stricter outward filter: 6.7–6.8 cm at 4 cm,
  5.5 cm at 8 cm.

The ground-plane room is larger than the [lean reach budget](lean-reach-budget.md)
suggests (a 3.10 cm shift edge on the 1/64 rev map; 4.70 cm, T0 = 3.1 cm, at
the coverage-centred footprints): that budget is set where a diagonal or
vertical body move first leaves a hard region, not by room on the ground.

## Why It Matters

- The stance width can change by stepping between 0.8 and 1.15 times the
  default without a leg running out of room for a minimum step; the narrowest
  setting is the closest to the limit, so a map change shows there first.

- Reactive stepping can be designed against today's map: neither extending
  the map nor analytical inverse kinematics
  ([MAY-74: Need: Mayday has analytical inverse kinematics with sub-mm accuracy](https://linear.app/mayday-robot/issue/MAY-74/need-mayday-has-analytical-inverse-kinematics-with-sub-mm-accuracy))
  has to come first.
- Footprints placed at each leg's coverage centre differ little from today's
  circle, so one stance-width number can keep scaling them.
- Until postures are kept clear of the body
  ([MAY-76: Need: Mayday never commands a leg posture that hits its own body](https://linear.app/mayday-robot/issue/MAY-76/need-mayday-never-commands-a-leg-posture-that-hits-its-own-body)),
  reach regions need the outward filter, not a plain distance from the mount.
- The numbers hold for the standing lean only. A lean while walking moves the
  ground relative to each leg and changes them.

## Evidence

- Per-width room measured 2026-12-20 on echo by
  `GivenDefaultMap_WhenStandingStillAtEveryWidthInTheRange_ThenEveryLegHasRoomForTheMinimumStepAtItsFootprint`
  in `StepRoomTests`, on the same 5 mm grid and coverage; it guards every
  width in `WalkingParameters.StanceWidthRange`. With the range widened to
  1.2 times the default it fails: the centre legs have 3.25 cm at 32.10 cm.

- Rebuilt-map numbers measured 2026-12-18 by the same test, then reading
  `LegRegions.InCoverage`.
- Measured 2026-12-13 on echo with the default map by
  `GivenDefaultMap_WhenStandingStill_ThenEveryLegsShareHoldsA6CmStep` in
  [StepRoomTests](../../Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md),
  on a 5 mm grid, with detailed console output. The test
  asserts every leg's disc is at least 3 cm plus 1/64 m (4.56 cm); with
  the outward filter raised to 13 cm it failed at 3.2–3.5 cm.
- Exploratory runs before the test was trimmed compared the filters: map only,
  minimum mount distance of 0, 6, 8 and 10 cm, and outward distance of 4, 6
  and 8 cm. The ASCII coverage maps showed the overlap under the body for the
  plain distance filters.
- The femur threshold comes from
  [rear femur hits the body](../root-causes/rear-femur-hits-body.md):
  −0.25 rev was clear, while −0.3 rev (the original `SittingTall`) touched the
  body and about −0.36 rev hit it.

## Recommendation

Design stepping against today's map with the outward filter of 6 cm and the
femur filter. Place footprints near each leg's disc centre. Keep the stance
width within 0.8 to 1.15 times the default, and re-measure before widening
the range. Rerun
`StepRoomTests` with detailed console output when the map, the leg geometry or
the standing lean changes, and before relying on these numbers at another
lean.

## Related Components

[Mayday.Domain.MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md),
[motion planning integration tests](../../Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md).

## Related Decisions

[Lean reach budget](lean-reach-budget.md);
[posture map accuracy](posture-map-accuracy.md);
[rear femur hits the body](../root-causes/rear-femur-hits-body.md);
[ADR 0013](../../docs/adr/0013-right-legs-reverse-coxa-and-mirrored-posture-lookup.md) (right legs use the left-leg map mirrored in Y).
