# Pitfall

## Description

Changing the code that produces the legs' regions without bumping `LegRegions.BuildVersion`. Robots and tests load the regions' survey saved in `DefaultLegRegions.json` (or an `InMemoryLegRegionsRepo`) whenever its key matches, and the key is only `LegRegions.BuildKey` (the version, the grid and the coverage conditions) plus the SHA-256 of the posture map file. It does not see the code. Any change that can change the survey of an unchanged map needs the bump: the grid, the coverage conditions or the probing in `LegRegions`, `PostureMapLegReach`, or how `LegPostureByPositionMapDictImpl` answers a lookup.

## Why It Is Dangerous

Nothing fails. The robot loads the old regions in about 0.3 s and walks with them, and the planner's steps follow regions the current code would not build. A test that builds the regions fresh passes, while the robot, whose saved file outlives builds in its output directory, keeps the stale ones. The mistake shows only as odd stepping on the robot, if at all.

## Warning Signs

- A change under `Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/LegRegions.cs`, `PostureMapLegReach` or the posture map lookup, with no change to `BuildVersion` in the same commit.
- The first start after such a change does not take about 12 s to build the regions.
- Regions on the robot that differ from a fresh `LegRegions.Build` on the same map.

`BuildVersion` was introduced in MAY-171 at 1, with the rule in its XML doc; no stale load has been seen yet.

## Preferred Approach

Bump `LegRegions.BuildVersion` in the same commit as any change that can change a survey of an unchanged map. When unsure, bump it: the cost is one 12 s build on the next start. To check, build the regions fresh and compare with `HasSameRegionsAs` against the loaded ones, or delete `DefaultLegRegions.json` from the output directory.

## Related Components

[MotionPlanning/Internal/Gait](../../Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/README.md), [MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md), [DataAccess](../../Mayday/Mayday/DataAccess/README.md)

Related: [leg regions build time finding](../findings/leg-regions-build-time.md).
