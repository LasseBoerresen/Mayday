# Mayday.Domain motion planning integration test helpers

## Overview

Helpers for the reach, walking and stand-up tests in [Motion planning](../README.md), some
also used by the behavior and robot tests. It holds no tests.

## Interface

### `AcceleratedClock`

The real clock, running a given number of times as fast: time passes by itself
and waits really wait, only shorter. Use it where loops on threads of their own
must run beside each other as on the robot; `SimulatedClock` takes no time and
is the same on every run. A loop must still fit its work in the shorter period.
File: `AcceleratedClock.cs`.

### `EchoWalk`

An echo robot standing on its footprints, or stood up from `Sitting`
as sway does, with the default posture map and a planner that was not started; it walks
the planner and asserts the properties the
[walking property tests](../README.md) check. File: `EchoWalk.cs`.

### `PlannerTickedByTheClock`

A `TrackingMaydayMotionPlanner` whose `Start` subscribes its `TickOnce` to a
`SimulatedClock` instead of starting its own loop. File:
`PlannerTickedByTheClock.cs`.

### `ReachSweep`

Asks, against the robot's default posture map, whether each leg can reach its
tip target for a motion. Static class in namespace
`MaydayTests.Integration.Domain.MotionPlanning.Base`. File: `ReachSweep.cs`.

| Member | What it does |
|---|---|
| `UncoveredLegs(motion)` | The legs whose map does not cover their tip target: `Stance.GetTipPositionInThoraxFrameFor`, viewed from the leg, then `Covers` on the default map for left legs and on the map mirrored in Y for right legs, as `MaydayLegFactory` gives them. |
| `LegsOutsideHardRegion(motion)` | The legs whose tip target, computed as for `UncoveredLegs`, lies outside their hard region of `LegRegions`, built once from the default map. |
| `LowestMountHeight(motion)` | The height above the ground of the lowest leg mount for the motion's lean. |
| `StandingStillLeaned(rotation, shift)` | `Motion.StandingStill` with its lean rotated and shifted from its centre. |

All members are `internal static`.

### `RecordingMaydayStructure`

A `MaydayStructure` decorator that passes every call on to another and records
what `MoveTipsTo` sends and where it puts the tips, so a test sees what a
planner or commander commanded and, on echo joints, where the looked-up
postures put the tips. Safe to call from several threads, as from a started
planner's loop and the test at once. File: `RecordingMaydayStructure.cs`.

| Member | What it does |
|---|---|
| `SentTips` | Every set of tip targets sent through `MoveTipsTo`, oldest first, as a copy. |
| `ReachedTips` | Where the tips were in the thorax frame, by forward kinematics, right after each `MoveTipsTo`, in the order of `SentTips`, as a copy. |

### `SittingAndStanding`

Stands a robot up and sits it down through its planner's goal, echo or real,
and waits until it is there. Used by the manual tests and `StandStepSitTests`. File:
`SittingAndStanding.cs`.

| Member | What it does |
|---|---|
| `StandUp()` | Sets `Motion.StandingStill` and blocks until the body is there on its footprints. Throws `TimeoutException`, with the planner's status, after 40 s. |
| `StepTo(stanceRadius)` | The same to `Motion.StandingStill` at that stance width, stepping in place. |
| `SitDown()` | The same to `Motion.Sitting`, then clears the goal and blocks until the planner is idle. |
| `TrySitDown()` | `SitDown`, writing a timeout to the console instead of throwing it. |

### `SimulatedClock`

A `TimeProvider` on which waiting takes no real time: a `Task.Delay` on it runs
the simulation to the end of the delay on the waiting thread, so blocking code
such as a stand-up runs through at once and the same way every time. Use it for
code that waits; for a planner alone, `WalkingGoalRenewer` is enough. File:
`SimulatedClock.cs`.

| Member | What it does |
|---|---|
| `Ticked` | Raised every `TrackingMaydayMotionPlanner.Tick` of simulated time. Subscribe a planner's `TickOnce` instead of starting the planner. A handler that itself waits runs the simulation on from there. |
| `RunFor(duration)` | Runs the simulation for `duration`, for a test that waits. Fails past five simulated minutes in all, so code that waits for something that never happens does not hang. |

A `PeriodicScheduler` waits without a timer, so its loop stands still until
another thread runs the simulation.

### `WalkingGoalRenewer`

Drives a planner that was not started, as its loop would: each tick advances a
`FakeTimeProvider` by `TrackingMaydayMotionPlanner.Tick` and calls `TickOnce`.
File: `WalkingGoalRenewer.cs`.

| Member | What it does |
|---|---|
| Constructor `(planner, clock)` | The planner and the fake clock it was built with. |
| `WalkFor(motion, duration, afterTick)` | Ticks for `duration`, setting `motion` as the goal, arriving one tick later, before every tick, well within the goal timeout; calls `afterTick` after each tick. |
| `TickFor(duration, afterTick)` | Ticks for `duration` without touching the goal. |

### `WalkingSequence`

The moves of the manual walking test and its echo twin, shared so a change to
one changes both. Static class; each move is a `WalkingMove`. File:
`WalkingSequence.cs`.

| Member | What it does |
|---|---|
| `Moves` | From standing still at the default width: forward, backward and to the left at 0.03 m/s, turning left in place at 0.02 rev/s, then 1.2 times the default stance width and back to the default, in that order. |
| `MoveDuration` | 10 s: how long each move holds its goal, long enough for the person watching to follow the gait. |
| `SettleDuration` | 8 s: how long the body then stands still at the move's width. |
| `WalkingMove(Id, Motion, ExpectedChange, Description)` | A move's goal, its expected pose change by the end of its settling relative to where it began (nominally the twist times `MoveDuration`: the ramp down returns what the ramp up lost; zero for a width change). The body-speed limit slows the body while a foot nears the edge of its reach, so at the 0.215 m stance the walks go 4 to 10% short of it on echo, and what the body does, in words. `Settled` is standing still at its width. |

## Invariants

- `ReachSweep` moves no joint, so its answer does not depend on where the legs
  were before.

## Side Effects

- Loads the default posture map through
  [Domain/Base](../../Base/README.md), once per process, and builds its
  `LegRegions` on first use (several seconds).

## Verification

- Exercised by `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain.MotionPlanning"`.
