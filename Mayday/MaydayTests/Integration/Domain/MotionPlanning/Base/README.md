# Mayday.Domain motion planning integration test helpers

## Overview

Helpers for the reach and walking tests in [Motion planning](../README.md). It
holds no tests.

## Interface

### `ReachSweep`

Asks, against the robot's default posture map, whether each leg can reach its
tip target for a motion. Static class in namespace
`MaydayTests.Integration.Domain.MotionPlanning.Base`. File: `ReachSweep.cs`.

| Member | What it does |
|---|---|
| `UncoveredLegs(motion)` | The legs whose map does not cover their tip target: `Stance.GetTipPositionInThoraxFrameFor`, viewed from the leg as `SetStance` does, then `Covers` on the default map for left legs and on the map mirrored in Y for right legs, as `MaydayLegFactory` gives them. |
| `LegsOutsideHardRegion(motion)` | The legs whose tip target, computed as for `UncoveredLegs`, lies outside their hard region of `LegRegions`, built once from the default map. |
| `LowestMountHeight(motion)` | The height above the ground of the lowest leg mount for the motion's lean. |
| `StandingStillLeaned(rotation, shift)` | `Motion.StandingStill` with its lean rotated and shifted from its centre. |

All members are `internal static`.

### `RecordingMaydayStructure`

A `MaydayStructure` decorator that passes every call on to another and records
each set of tip targets sent through `MoveTipsTo`, oldest first, in
`SentTips`. File: `RecordingMaydayStructure.cs`.

### `WalkingGoalRenewer`

Drives a planner that was not started, as its loop would: each tick advances a
`FakeTimeProvider` by `TrackingMaydayMotionPlanner.Tick` and calls `TickOnce`.
File: `WalkingGoalRenewer.cs`.

| Member | What it does |
|---|---|
| Constructor `(planner, clock)` | The planner and the fake clock it was built with. |
| `WalkFor(motion, duration, afterTick)` | Ticks for `duration`, setting `motion` as the goal, arriving one tick later, before every tick, well within the goal timeout; calls `afterTick` after each tick. |
| `TickFor(duration, afterTick)` | Ticks for `duration` without touching the goal. |

## Invariants

- `ReachSweep` moves no joint, so its answer does not depend on where the legs
  were before.

## Side Effects

- Loads the default posture map through
  [Domain/Base](../../Base/README.md), once per process, and builds its
  `LegRegions` on first use (several seconds).

## Verification

- Exercised by `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain.MotionPlanning"`.
