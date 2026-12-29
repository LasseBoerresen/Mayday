# Parallel tests each built the leg regions

## Symptoms

- `MaydayTests` (`Tier!=Physical&Tier!=Manual`) took about 3 m 50 s, and the tests that waited on the default map's leg regions took about 30 s each, though one build takes about 12 s ([build time finding](../findings/leg-regions-build-time.md)).
- `LegRegions.For` cached the regions per map instance, and the tests shared one loaded default map, so one build per test process was expected.

## Investigation

- The test `GivenPostureMapReach_WhenForFromSeveralThreadsAtOnce_ThenBuildsOnceForThatMap` calls `For` from eight threads at once on one map and counts the map's coverage questions. Against the old cache it counted 4,320,288 questions where one build asks 540,036: eight builds for eight callers.
- `ConditionalWeakTable.GetValue(key, createValueCallback)` runs the callback outside its lock. When several callers miss at once, each runs it, and the table keeps one result and drops the others.

## Root Cause

`LegRegions.For` stored the regions themselves in a `ConditionalWeakTable<LegPostureByPositionMap, LegRegions>` and built them in the `GetValue` callback. xUnit runs test classes in parallel, and several integration test classes start a planner on the shared default map at about the same time. Every class that asked before the first build finished started its own ~12 s build, so several builds ran at once on every core.

## Resolution

`fix: build leg regions once per map when asked concurrently` (MAY-171): the table holds a `Lazy<LegRegions>` per map, and `For` returns its `.Value`. Racing callers may still create several `Lazy` objects, but the table keeps one, and only that one's value is ever built; the others wait for it. `MaydayTests` dropped from 3 m 50 s to 3 m 13 s, and the tests that waited on the regions from about 30 s to about 13 s, on a machine loaded by other agents. Saving the regions beside the map (also MAY-171) later removed the build from most robot starts, not from the tests: each test process starts without saved regions and still builds them once, so that the tests check the current build.

## Prevention

- Cache an expensive value from `ConditionalWeakTable.GetValue`, `ConcurrentDictionary.GetOrAdd` or similar as a `Lazy<T>` (thread-safe by default), not the value itself: these run their factory once per racing caller.
- Test a cache that must build once with callers that ask at the same time, not only one after another.

## Related Components

[MotionPlanning/Internal/Gait](../../Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/README.md), [MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md), [MaydayTests](../../Mayday/MaydayTests/README.md)

## Related Tasks

[MAY-171: Need: Mayday loads its leg regions from a saved file and builds them only when their inputs change](https://linear.app/mayday-robot/issue/MAY-171)

## Related Decisions

[ADR 0022: Mayday walks by reactive stepping](../../docs/adr/0022-mayday-walks-by-reactive-stepping.md)
