# Finding

## Description

Building `LegRegions` for the default posture map takes about 2 s on the development PC (Debug, idle machine), down from about 12 s before MAY-163, when each of its about a million posture lookups hashed and compared positions with their units. Almost all of it is the survey (`LegRegions.Survey`), which asks the posture map about every grid cell of every leg; working the regions out of a survey (`LegRegions.From`) takes about 0.2 s. The survey is saved beside the posture map, in `DefaultLegRegions.json` (about 1.4 MB) in the output directory, by `LegRegionsFileRepo`, keyed by `LegRegions.BuildKey` and the SHA-256 of the map file. A start whose map file and build key match the saved file loads it and works the regions out in about 0.3 s; any other start builds them (about 2 s) and saves them. `LegRegions.For` caches the result per map instance, and callers asking at once share one build. `TrackingMaydayMotionPlanner` gets the regions in the background from `Start` (or from the first tick with a goal), and each tick waits for them outside the planner's lock.

## Why It Matters

Until the regions exist, the planner's tick blocks, so a robot told to move right after start-up stands still. With a saved file that wait is about 0.3 s. The first start after the map, the build key or the saved file changes still builds, about 2 s: on the robot, before regions were saved and while a build took about 12 s, this cost the first sway goal about 7.5 s, so a "minute of swaying" swayed for about 50 s. The build also loads every core while the 20 ms joint loop runs. A saved survey stays valid only while `LegRegions.BuildVersion` is bumped with the code that produces it ([stale saved leg regions pitfall](../pitfalls/stale-saved-leg-regions.md)).

## Evidence

- MAY-171: on the default map, the saved file is about 1.4 MB, and loading it and working out the regions took about 0.3 s, against about 12 s for a build then (test output). The regions loaded back equal a fresh build in every leg (`GivenDefaultMapsRegionsSavedToAFile_WhenLoadedBack_ThenEveryLegsRegionsEqualAFreshBuild`). Not yet measured on the robot.
- MAY-163: keying the lookup by whole-number cells and keeping its inner loops on plain numbers brought the build to about 2 s with an identical survey and identical regions (hashes compared before and after). Not yet measured on the robot.
- Concurrent builds (fixed in MAY-171): before the cache held a `Lazy`, parallel test classes each built the regions at once ([root cause](../root-causes/concurrent-leg-regions-builds.md)).
- On echo joints, the first build in a test process took about 12 s (measured while building Step 5c, `a38b755`; recorded in the [design's file table](../../docs/designs/may-121-reactive-stepping.md)).
- Manual sway test on the robot, 2026-12-19 (`GivenSittingRobot_WhenSwayingForAMinute_…`, passed): the planner's `PeriodicScheduler` logged `Action exceeded time slot of 00:00:00.0500000 … by 00:00:07.5273540` once, after the 3 s wake-up. That puts the build at roughly 10.5 s in that run. The 20 ms joint loop overran its slot 24 times, each by about 2 to 8 ms. The joint-loop overruns are not proven to come from the build; that is a hypothesis.
- The same run printed 2,484 `No leg posture for cell position …, using current` lines from `LegPostureByPositionMapDictImpl.GetClosestFor`. The first four 2 s goal log lines arrived after 414, 1,242, 1,656 and 2,070 of them, so they looked as if some came from ticks. They did not: traced on echo with stack traces (2026-12-20), every one came from the build's femur filter (`PassesFilters`), which ran in the background while the planner ticked. One build on that run's map (`3cbf004`) printed exactly 2,484 lines. All of them were neighbour lookups at grid-cell centres, where all 26 neighbours tie and the first, (−1, −1, −1), was unmapped; they had no weight in the result. On that map the grid and map cells were the same 1/64 m cells, so every cell the build checked had its own centre mapped. On today's 1/128 m map the build also looks up the centres of cells the map covers only toward a neighbour (2,370 per build), which fall back to `Standing` and pass the filter; that kind printed nothing on the robot.

  No foot was left in place by them: sway and walking runs on echo with the default map printed no misses from ticks. Since [PR #107](https://github.com/LasseBoerresen/Mayday/pull/107) the build prints none, and the regions are unchanged ([silent fallback pitfall](../pitfalls/posture-map-silent-fallback.md)).

## Recommendation

Bump `LegRegions.BuildVersion` with any change that can change the survey of an unchanged map, so robots and tests do not load stale regions. When a behavior must move right after start-up on a fresh build or map, start the planner (or call `LegRegions.For`) as early as possible. A `No leg posture for cell position` line means a real fallback, such as a target outside a leg's hard region.

## Related Components

[MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md), [DataAccess](../../Mayday/Mayday/DataAccess/README.md), [MotionPlanning/Internal/Gait](../../Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/README.md), [Behaviors](../../Mayday/Mayday/Behaviors/README.md)

## Related Decisions

[ADR 0022: Mayday walks by reactive stepping](../../docs/adr/0022-mayday-walks-by-reactive-stepping.md), [The slowest 5% of tests take 95% of the test time](slowest-tests-take-most-test-time.md) (the build is one of the causes)
