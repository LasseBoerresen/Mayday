# Robots integration test object mother

## Overview

Gives tests the real [Robots](../../../../Mayday/Robots/README.md) factory for
Mayday. It holds no tests, but what it builds opens the serial port when its
methods run.

## Interface

### `TestObjectMother`

Builds a `MaydayRobotFactory` for tests. Class `internal` in namespace
`MaydayTests.Integration.Robots.Base`. File: `TestObjectMother.cs`.

| Member | What it does |
|---|---|
| `MaydayRobotFactory` | A new `MaydayRobotFactory` with the neutral map (`MaydayTests.Integration.Domain.Base.TestObjectMother.LegPostureByPositionMap`, see [Mayday.Domain/Base](../../Domain/Base/README.md)), a new, empty `InMemoryLegRegionsRepo` ([Unit/Base](../../../Unit/Base/README.md)) and a `FailFastFatalErrorHandler`. |

Users: `MaydayTests.Integration.MaydayRobotTests` ([Integration](../../README.md))
and `Unit/Robots/MaydayDayRobotFactoryTests.cs`.

## Invariants

- It is the production hardware factory, so it keeps the production
  fail-fast handler: an exception in a periodic loop ends the test process.
  Do not use it in a hardware-free test that runs its effects.
- The neutral map holds one posture, for the origin: robots from this
  factory cannot place tips through posture lookups.

## Side Effects

- None when the property is read. Every `MaydayRobotFactory.Create...`
  method calls `DynamixelJointFactory.Create`, which touches the FTDI adapter
  when it is plugged in (opens it, sets latency, reads the COM port name,
  closes it) while the effect is built; running the effect opens the serial port and initializes
  the joints.

## Verification

- No tests of its own. See [Integration](../../README.md) for the physical
  tests that use it.
