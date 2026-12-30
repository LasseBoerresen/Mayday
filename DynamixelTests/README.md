# DynamixelTests

## Overview

The test project of the [Dynamixel](../Dynamixel/README.md) actuator adapter.
It references only `Dynamixel` and [TestSupport](../TestSupport/README.md), so
it builds no robot project. The conventions are in
[TestSupport/CLAUDE.md](../TestSupport/CLAUDE.md).

## Subdirectories & System Boundaries

| Folder | What it holds | Tiers |
|---|---|---|
| [Unit](./Unit/README.md) | `StepAngle`, `DynamixelRotationalSpeed`, `Driver`, `DynamixelJointFactory`, `PeriodicallyBatchedJointDriver`, on a mocked `CommunicationBus`; `FtdiLatencyTimer` on a scratch registry key; `NativeSerialPortCommunicationBus` on a fake port. | hardware-free |
| [Integration](./Integration/README.md) | `NativeSerialPortCommunicationBus` moving all 18 servos together and reading where they are. | `Tier=Physical` only |

Tests of Mayday's legs on the servos, such as the rotation direction check,
are in [MaydayTests](../Mayday/MaydayTests/Integration/README.md).

## Dependencies

`Dynamixel` (and through it `RobotDomain` and `Generic`), `TestSupport`; the
packages of `TestSupport/TestProject.props`.

## Invariants

- The unit tests open no serial port. The integration test opens the FTDI
  adapter and moves the robot; it skips unless the robot is clear to move
  (see [TestSupport](../TestSupport/README.md)).

## Side Effects

- `PeriodicScheduler`, used by the unit tests, sets the test process to high
  priority and 1 ms Windows timer resolution.
- The integration test opens the FTDI adapter (serial number `FT2H2YMW`) and
  moves all 18 servos.

## Verification

- Hardware-free: `dotnet test DynamixelTests\DynamixelTests.csproj --filter "Tier!=Physical&Tier!=Manual&Quarantine!=true"`.
  The gate runs it (listed in `scripts/test-projects.ps1`).
- The physical test moves the robot: run it only after the operator confirms
  the robot, port and operating conditions.

## Common Pitfalls

[Physical runs](../knowledge/pitfalls/physical-runs.md).

## Related Findings

[Dynamixel SDK single read accepts any status packet](../knowledge/findings/dynamixel-sdk-single-read-accepts-any-status-packet.md) (what `FakeDynamixelPort` models of it).

## Related Root Causes

[Late status packet read as a goal position](../knowledge/root-causes/late-status-packet-read-as-goal-position.md) (reproduced in `Unit`).

## Related Lessons Learned

[Decode a garbage value's bytes before guessing its source](../knowledge/lessons-learned/decode-a-garbage-value-before-guessing-its-source.md).

## Related ADRs

[Local gate](../docs/adr/0006-run-quality-gates-locally.md), [test tiers](../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md), [projects are deployment units](../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md).
