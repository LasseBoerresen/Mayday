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

Sends all servos to goal positions together and reads their measured positions
back over the real bus. File: `NativeSerialPortCommunicationBusTests.cs`. Test
subject: `NativeSerialPortCommunicationBus`.

| Test | What it checks |
|---|---|
| `GivenRobotIsAttached_WhenAllServosAreSentToTwoGoalAngles_ThenEachServosMeasuredAngleReachesBoth` (`[PhysicalRobotFact]`) | Reboots any servo that starts with a hardware error, limits the speed of servo ids 1 to 18 to 0.2 rev/s, enables their torque, and writes `GoalPosition` = each servo's sitting-tall angle plus 0.025 rev, then the sitting-tall angle itself. After each, every `PresentPosition` comes within 0.0075 rev of its goal within 5 s. Prints how long it took. |

The sitting-tall angles repeat Mayday's `MaydayLegPosture.SittingTall` (coxa
0 rev, femur -0.25 rev, tibia -0.11 rev), because this project does not
reference Mayday. Each leg has three consecutive ids: coxa, femur, tibia.

## Invariants

- The test skips unless `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` is `True` in the
  TestSupport user secrets or the environment
  (`TestConfiguration.IsRobotClearToMove`). It does not check that the robot
  is connected: without the adapter,
  `NativeSerialPortCommunicationBus.CreateInitialized` fails with
  `Failed to open device with SN 'FT2H2YMW'`.
- The test closes the port when it ends.

## Side Effects

- It opens the FTDI adapter (serial number `FT2H2YMW`), sets its latency
  timer when that is above 1 ms (see [Dynamixel](../../Dynamixel/README.md)) and
  opens its COM port at 4 Mbit/s.
- It moves all 18 servos together, from wherever each is to its
  sitting-tall angle (first 0.025 rev past it, then onto it), at
  0.2 rev/s, which the servos keep until Mayday's driver sets its own. The robot ends in the sitting-tall
  posture. It enables torque on each servo and leaves it enabled.

## Verification

- Run: `dotnet test DynamixelTests\DynamixelTests.csproj --filter "FullyQualifiedName~DynamixelTests.Integration"`.
  The test is `Tier=Physical` and moves the robot. Run only after the
  operator confirms the robot, port and operating conditions. None of the
  tests here is hardware-free.
