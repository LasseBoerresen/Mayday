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

- Rebuilt-map numbers measured 2026-12-18 by the same test, then reading
  `LegRegions.InCoverage`.
- Measured 2026-12-13 on echo with the default map by
  `GivenDefaultMap_WhenStandingStill_ThenEveryLegsShareHoldsA6CmStep` in
  [StepRoomTests](../../Mayday/MaydayTests/Integration/Domain/MotionPlanning/README.md),
  on a 5 mm grid, with detailed console output. The test
  asserts every leg's disc is at least 3 cm plus one map cell (4.56 cm); with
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
femur filter. Place footprints near each leg's disc centre. Rerun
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
