# Finding: each leg has room to step about 9 cm in every direction on the default posture map

## Description

With the ground 0.08 m below the thorax (the standing lean until MAY-167), no tilt, the default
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

The stance width scales the footprints about the thorax origin. The room at
each footprint is how far its leg's coverage reaches from it along the heading
where it reaches least, measured on rays every 1/360 rev to the last covered
point within 0.5 mm, on the 1/128 m map at the standing lean of the 0.215 m
stance, the ground 0.12 m below the thorax (2026-12-20):

| Width | Times the default | Front, back legs | Centre legs |
|---|---|---|---|
| 0.190 m | 0.88 | 0.0175 m | 0.0280 m |
| 0.200 m | 0.93 | 0.0275 m | 0.0380 m |
| 0.205 m | 0.95 | 0.0325 m | 0.0430 m |
| 0.210 m | 0.98 | 0.0375 m | 0.0480 m |
| 0.215 m | 1.00 | 0.0425 m | 0.0525 m |
| 0.230 m | 1.07 | 0.0575 m | 0.0675 m |
| 0.250 m | 1.16 | 0.0775 m | 0.0845 m |
| 0.265 m | 1.23 | 0.0930 m | 0.0855 m |
| 0.280 m | 1.30 | 0.0835 m | 0.0740 m |
| 0.300 m | 1.40 | 0.0635 m | 0.0545 m |
| 0.310 m | 1.44 | 0.0530 m | 0.0445 m |
| 0.315 m | 1.47 | 0.0480 m | 0.0395 m |
| 0.320 m | 1.49 | 0.0430 m | 0.0345 m |
| 0.340 m | 1.58 | 0.0230 m | 0.0145 m |

The room peaks near the coverage centres, about 0.26 m, and falls by about
0.01 m per 0.01 m of width on either side: narrowing walks every footprint
straight toward the inner edge of its coverage, which stands still in the
thorax frame. At 0.17 m and below the front and back footprints lie outside
their coverage. The centre legs end with less when widening, the front and
back legs when narrowing. Every width from 0.21 m to 0.315 m leaves at least
the 0.0356 m a step of the minimum 0.02 m needs around the footprint (half the
step, the 0.01 m soft-region margin and one 1/64 m region cell); the tightest
are the front and back legs' 0.0375 m at 0.21 m and the centre legs' 0.0395 m
at 0.315 m. At 0.205 m the front and back legs have only 0.0325 m, at 0.32 m
the centre legs 0.0345 m. `WalkingParameters.StanceWidthRange` is 0.21 m to
0.315 m, in lengths rather than shares of the default width, because the
coverage edges do not move with it: the 0.8 to 1.15 times measured at the old
0.2675 m stance became 0.172 m to 0.247 m when the default narrowed to
0.215 m, and at 0.172 m no leg had room for the minimum step. The default
width sits 0.005 m above the range's least, so a narrowing sway of up to 0.05
times the default is clamped at 0.21 m.

Measuring to the nearest uncovered point of a 5 mm grid instead, as the
largest-disc measurement does, overstated the room by up to one grid step:
0.003 to 0.0045 m at the old 0.2675 m stance, enough to make 1.2 times it
look safe (0.037 m).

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
heading. From MAY-121 Step 5a (2026-12-19) the footprints stood at these disc
centres; since MAY-167 (2026-12-20) `Stance` scales that layout to a
0.215 m stance, 0.12 m below the thorax, nearer the body than the discs; "today's footprint" in the tables is the old 22 cm circle. The holes of the old map cost about 3 cm of radius, and the old discs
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
the coverage-centred footprints; 0.032 m, T0 = 0.016 m, at the 0.215 m stance): that budget is set where a diagonal or
vertical body move first leaves a hard region, not by room on the ground.

## Why It Matters

- The stance width can change by stepping between 0.21 m and 0.315 m without
  a leg running out of room for a minimum step; the narrowest setting, next to
  the 0.215 m default, is the closest to the limit, so a map or lean change
  shows there first.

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
  width in `WalkingParameters.StanceWidthRange`. With the range's least at
  0.8 times the 0.215 m default (0.172 m) it fails: the front and back
  footprints lie outside their coverage.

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
femur filter. The 0.215 m default puts the footprints inside the disc centres,
with about half their room, by choice: it shortens the femurs' lever
(MAY-167). Keep the stance
width within 0.21 m to 0.315 m, and re-measure before widening the range. Rerun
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
