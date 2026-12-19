# Finding

## Description

Tip placement through the leg posture map (`LegPostureByPositionMapDictImpl.GetFor`, with the map in `MaydayDataAccess/DefaultLegPostureByPositionMap.json`) was accurate to about 1 cm on its first maps. Since the 1/128 m map (2026-12-19), tip moves within 3 cm of the footprints land within about 3.4 mm; farther out, and where the lookup switches between the two ways a leg reaches a point, errors are larger.

## Why It Matters

Every tip-position motion goes through this lookup: `MaydayLeg.MoveTipPositionTo`, `DefaultMaydayStructure.MoveTipsBy`/`MoveTipsTo`, and with them the `TrackingMaydayMotionPlanner` that sways and steps the robot. A test that moves tips by about 1 cm and checks the result at 1 cm cannot tell a working lookup from one that does nothing: the lean test passed at 1 cm with a lean of 2 mm against 10 mm expected.

## Evidence

Measured on the echo model with the real map, during MAY-71:

- The map had 7365 cells of 1/64 m (1.56 cm), built with 1/64 revolution joint steps from one left leg, and held 43,264 postures, about 6 per cell. Far from the body one joint step moved the tip more than a cell, so the map had holes: 37 missing cells with all six face neighbours mapped.
- Since 2026-12-18 the map is built with 1/192 revolution steps and keeps, per cell and per distinct way of reaching it, the posture whose tip is nearest the cell centre: 8605 cells, 16,113 postures, no holes. The cell count saturates there (8709 at 1/320).
- On 2026-12-19 the cells were halved to 1/128 m (0.78 cm) and the joint step to 1/384 rev: 61,159 cells, 87,469 postures, no holes (1/512 rev adds 0.2% more cells). Moving an echo leg's tip from its footprint posture to every target in a cube 3 cm to each side of its footprint, 3 mm apart, missed by at most 3.35 mm on all six legs (`DefaultLegPostureByPositionMapTests`); the 1/64 m map built at 1/192 rev missed by up to 5.99 mm (left rear leg: median 2.25 mm, 90th percentile 3.71 mm on that map; 1.13 mm and 1.81 mm on the new one).
- The 1/64 m cells also made walking swings jump: a lookup snaps between the postures kept per cell, so where a joint's angle changes steeply across a cell, the joint jumps by a fixed amount however slowly the tip moves. In MAY-121 Step 6's echo walks a femur jumped 0.023 rev between two 50 ms samples, which no slower swing could avoid.
- The bullets below were measured on the 1/64 rev map.
- `BuildNew` keys each posture by the cell its tip falls in. A stored posture puts the tip a median 7.6 mm from its cell center (90th percentile 10.2 mm, maximum 13.4 mm), but `GetFor` treats it as exactly at the center.
- `GetClosestFor` picks the stored posture nearest the current posture, not the one nearest the cell center.
- `GetFor` blends with a single neighbour cell, so the target's offset along the other two axes is dropped.
- Sweeping the left rear leg from −20 mm to +20 mm along X from its standing tip gave errors up to 11 mm, with a sawtooth at cell borders; a 0 mm target still moved the tip 3 mm.

## Recommendation

Near the footprints, treat map-based tip moves as accurate to about 4 mm, and elsewhere to about 1 cm until re-measured: test moves several times larger than that, or tolerances well below the move. Analytical inverse kinematics is planned as an alternative that the map can be compared against (MAY-74).

## Related Components

[MaydayDomain](../../Mayday/Mayday/Domain/README.md), [MaydayDataAccess](../../Mayday/Mayday/DataAccess/README.md), [Test](../../TestSupport/README.md)

## Related Decisions

None recorded. See also the [silent fallback pitfall](../pitfalls/posture-map-silent-fallback.md) and [empty leg posture map](../root-causes/empty-leg-posture-map.md).
