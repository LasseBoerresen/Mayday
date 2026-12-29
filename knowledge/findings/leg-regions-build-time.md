# Finding

## Description

Building `LegRegions` for the default posture map takes about 12 s on the development PC. `LegRegions.For` caches the result per map instance for as long as that instance lives, so only the first planner on a map instance pays it; loading a new map instance pays it again. `TrackingMaydayMotionPlanner` starts the build in the background from `Start` (or from the first tick with a goal), and each tick waits for it outside the planner's lock. Sway starts the planner before its 3 s wake-up so the build overlaps the wake-up, but the wake-up is the shorter of the two.

## Why It Matters

Until the regions exist, the planner's tick blocks, so a robot told to move right after start-up stands still for several seconds. On the robot this cost the first sway goal about 7.5 s, so a "minute of swaying" swayed for about 50 s. Any behavior that starts moving soon after start-up hits the same wait. The build also loads the CPU while the 20 ms joint loop runs.

## Evidence

- On echo joints, the first build in a test process took about 12 s (measured while building Step 5c, `a38b755`; recorded in the [design's file table](../../docs/designs/may-121-reactive-stepping.md)).
- Manual sway test on the robot, 2026-12-19 (`GivenSittingRobot_WhenSwayingForAMinute_…`, passed): the planner's `PeriodicScheduler` logged `Action exceeded time slot of 00:00:00.0500000 … by 00:00:07.5273540` once, after the 3 s wake-up. That puts the build at roughly 10.5 s in that run. The 20 ms joint loop overran its slot 24 times, each by about 2 to 8 ms. The joint-loop overruns are not proven to come from the build; that is a hypothesis.
- The same run printed 2,484 `No leg posture for cell position …, using current` lines from `LegPostureByPositionMapDictImpl.GetClosestFor`. The first four 2 s goal log lines arrived after 414, 1,242, 1,656 and 2,070 of them, so they looked as if some came from ticks. They did not: traced on echo with stack traces (2026-12-20), every one came from the build's femur filter (`PassesFilters`), which ran in the background while the planner ticked. One build on that run's map (`3cbf004`) printed exactly 2,484 lines. All of them were neighbour lookups at grid-cell centres, where all 26 neighbours tie and the first, (−1, −1, −1), was unmapped; they had no weight in the result. On that map the grid and map cells were the same 1/64 m cells, so every cell the build checked had its own centre mapped. On today's 1/128 m map the build also looks up the centres of cells the map covers only toward a neighbour (2,370 per build), which fall back to `Standing` and pass the filter; that kind printed nothing on the robot.

  No foot was left in place by them: sway and walking runs on echo with the default map printed no misses from ticks. Since [PR #107](https://github.com/LasseBoerresen/Mayday/pull/107) the build prints none, and the regions are unchanged ([silent fallback pitfall](../pitfalls/posture-map-silent-fallback.md)).

## Recommendation

When a behavior must move right after start-up, start the planner (or call `LegRegions.For`) as early as possible, or build the regions once in the composition root before behaviors start. A faster build or regions persisted with the map would remove the wait; neither is planned yet. A `No leg posture for cell position` line now means a real fallback, such as a target outside a leg's hard region.

## Related Components

[MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md), [MotionPlanning/Internal/Gait](../../Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/README.md), [Behaviors](../../Mayday/Mayday/Behaviors/README.md)

## Related Decisions

[ADR 0022: Mayday walks by reactive stepping](../../docs/adr/0022-mayday-walks-by-reactive-stepping.md), [The slowest 5% of tests take 95% of the test time](slowest-tests-take-most-test-time.md) (the build is one of the causes)
