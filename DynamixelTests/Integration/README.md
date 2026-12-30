# Dynamixel integration tests

## Overview

Tests of the [Dynamixel](../../Dynamixel/README.md) adapter against the
real servos: they open the FTDI serial adapter through
`NativeSerialPortCommunicationBus` and write and read servo registers. Every
test here is physical (`Tier=Physical`); none runs without the robot. The
check of each servo's rotation direction against Mayday's model,
`RotationDirectionOnRobotTests`, tests Mayday's legs and lives in
[MaydayTests](../../Mayday/MaydayTests/Integration/README.md).

## Interface

### `NativeSerialPortCommunicationBusTests`

Writes goal positions to each servo and reads them back over the real bus.
File: `NativeSerialPortCommunicationBusTests.cs`. Test subject:
`NativeSerialPortCommunicationBus`.

| Test | What it checks |
|---|---|
| `GivenRobotIsAttached_WhenSetTwoGoalAnglesAndSleep1sBetween_ThenCurrentPositionWithin20` (`[PhysicalRobotFact]`) | For servo ids 1 to 18 in turn: enables torque, writes `GoalPosition` = the servo's sitting-tall angle plus 0.025 rev, waits 0.1 s, reads `GoalPosition` back and asserts the read was answered and is within 30 steps; then the same for the sitting-tall angle itself. |

The sitting-tall angles repeat Mayday's `MaydayLegPosture.SittingTall` (coxa
0 rev, femur -0.25 rev, tibia -0.11 rev), because this project does not
reference Mayday. Each leg has three consecutive ids: coxa, femur, tibia.

The name does not match the code: it waits 0.1 s, not 1 s, the tolerance is
30 steps, not 20, and it reads back the `GoalPosition` register (the command),
not the servo's present position, so it checks the register round trip, not
that the servo reached the angle.

## Invariants

- The test skips unless `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` is `True` in the
  TestSupport user secrets or the environment
  (`TestConfiguration.IsRobotClearToMove`). It does not check that the robot
  is connected: without the adapter,
  `NativeSerialPortCommunicationBus.CreateInitialized` fails with
  `Failed to open device with SN 'FT2H2YMW'`.
- `NativeSerialPortCommunicationBusTests` opens the bus in a field initializer
  and never disposes it: the adapter stays taken until the test process ends
  ([root cause](../../knowledge/root-causes/physical-tests-leak-the-serial-adapter.md),
  [MAY-81: Need: Mayday physical tests release the robot's port, so they all pass in one test process](https://linear.app/mayday-robot/issue/MAY-81)). Run its method in
  its own process, as `gate.ps1 -Physical` does.

## Side Effects

- It opens the FTDI adapter (serial number `FT2H2YMW`), sets its latency
  timer when that is above 1 ms (see [Dynamixel](../../Dynamixel/README.md)) and
  opens its COM port at 4 Mbit/s.
- It moves all 18 servos, one at a time, from wherever each is to its
  sitting-tall angle (first 0.025 rev past it, then onto it), at whatever
  profile velocity the servo holds. The robot ends in the sitting-tall
  posture. It enables torque on each servo and leaves it enabled.

## Verification

- Run: `dotnet test DynamixelTests\DynamixelTests.csproj --filter "FullyQualifiedName~DynamixelTests.Integration"`.
  The test is `Tier=Physical` and moves the robot. Run only after the
  operator confirms the robot, port and operating conditions. None of the
  tests here is hardware-free.
