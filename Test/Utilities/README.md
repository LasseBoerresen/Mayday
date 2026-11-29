# Test utilities

## Overview

What remains of the `Test` project's utilities (namespace `Test.Utilities`)
once the shared ones moved to [TestSupport](../../TestSupport/README.md): the
xUnit collection that runs real-clock tests alone. A collection definition
applies only to tests in its own assembly, so it stays beside the tests that
use it.

## Interface

### `RealClockCollection`

The xUnit collection for tests that measure timing on the real clock. It is
defined with `DisableParallelization = true`, so xUnit runs it alone, after
every parallel collection has finished, and other tests do not load the CPU
while it measures.
File: `RealClockCollection.cs`.

| Member | What it does |
|---|---|
| `Name` | The collection's name, `Real clock`, for `[Collection(RealClockCollection.Name)]`. |

Used by `Test.Unit.RobotDomain.Time.PeriodicSchedulerCadenceTests`.

## Invariants

- A test that asserts real-clock timing belongs in `RealClockCollection`. Run
  in parallel with the other tests, the scheduler's 20 ms cadence test saw
  stalls of up to 10 ms in its first half-second and failed about 1 full run
  in 6
  ([root cause](../../knowledge/root-causes/real-clock-test-stalled-by-parallel-tests.md)).

## Side Effects

None.
