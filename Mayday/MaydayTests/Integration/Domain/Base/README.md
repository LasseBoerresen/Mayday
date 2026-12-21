# Mayday.Domain integration test object mother

## Overview

Builders for the leg posture maps, echo structures and planners that integration tests
use with [Mayday.Domain](../../../../Mayday/Domain/README.md) and
[Mayday.DataAccess](../../../../Mayday/DataAccess/README.md). It holds no tests.

## Interface

### `TestObjectMother`

Gives tests a posture map, or a hardware-free leg or structure of echo joints.
Class in namespace `MaydayTests.Integration.Domain.Base`, implementing the
marker interface `MaydayTests.Unit.Base.TestObjectMother`. File: `TestObjectMother.cs`.

| Member | What it does |
|---|---|
| `LegPostureByPositionMap` | A new neutral map, `LegPostureByPositionMapDictImpl.CreateNeutral()`: one mapping, origin to `MaydayLegPosture.Neutral`. Any other tip position falls back to the current posture. |
| `DefaultLegPostureByPositionMap` | The map the robot uses, loaded once from `DefaultLegPostureByPositionMap.json` in `AppContext.BaseDirectory` with `LegPostureByPositionMapFileRepo.ForDefaultMapIn(...).Load()`. |
| `CreateEchoStructureWithDefaultMap()` | A new `DefaultMaydayStructure` from `MaydayStructureFactory.CreateDefault()` with `EchoJointFactory` joints and the default map. |
| `CreateEchoLegWithDefaultMap(legId)` | A new `MaydayLeg` for `legId` from `MaydayLegFactory` with `EchoJointFactory` joints and the default map. |
| `DefaultMapRegionsRepo` | The `InMemoryLegRegionsRepo` ([Unit/Base](../../../Unit/Base/README.md)) every test's regions of the default map are saved in: empty at the start of a test process, so the first test that needs the regions builds them, about 12 s, and stores their survey here. |
| `DefaultLegRegions` | The legs' regions of the default map, `LegRegions.For` with `DefaultMapRegionsRepo`: built once per test process and shared with every planner on that map. |
| `CreatePlannerWithDefaultMap(structure, timeProvider, reachBudget?, fatalErrorHandler?)` | A new `TrackingMaydayMotionPlanner` as the robot builds it, looking postures up in the default map, with `DefaultMapRegionsRepo`: default walking parameters, `JointLimits.Defaults.SpeedMax`, a 0.5 s goal timeout, `ReachBudget.Measured` unless given, and a new `RecordingFatalErrorHandler` unless given. |
| `StandAtFootprints(structure, motion)` | Stands the structure at once (goals already arrived): `StandingWide` on all legs, then every tip on its footprint under the motion's lean. |

All members are `internal static`. Users: the tests in
[Mayday.Domain](../README.md), [MotionPlanning/Base](../MotionPlanning/Base/README.md), [Dynamixel](../../../../../DynamixelTests/Integration/README.md),
[Integration](../../README.md), [Robots/Base](../../Robots/Base/README.md), and
unit tests in `Unit/Domain`.

## Invariants

- A test that moves tips or looks up postures uses
  `DefaultLegPostureByPositionMap` (or a map built for its targets), never the
  neutral map: the neutral map finds a posture only for the origin
  ([root cause](../../../../../knowledge/root-causes/tip-position-test-used-neutral-map.md),
  [pitfall](../../../../../knowledge/pitfalls/posture-map-silent-fallback.md)).
- The neutral map has one mapping because `LegPostureByPositionMapDictImpl`
  rejects an empty map
  ([root cause](../../../../../knowledge/root-causes/empty-leg-posture-map.md)).
- `DefaultLegPostureByPositionMap` is shared by every test in the process
  (`Lazy`); `LegPostureByPositionMap` and the echo builders return new
  instances on each call.
- The default map is read from the test output directory, where
  `Mayday.csproj` copies the JSON file; a missing or empty file
  throws on first use.

## Side Effects

- `DefaultLegPostureByPositionMap` and the echo builders read
  `DefaultLegPostureByPositionMap.json` from disk, once per test process.
- Otherwise none: echo joints touch no hardware.

## Verification

- No tests of its own. Its users run with:
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration.Domain&Tier!=Physical&Tier!=Manual"`
  (hardware-free).
