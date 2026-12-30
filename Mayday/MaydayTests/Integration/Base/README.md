# Connected robot for the physical tests

## Overview

What the physical tests of [Integration](../README.md) share: the real Mayday,
and a check of its measured joint angles. It holds no tests. Namespace
`MaydayTests.Integration.Base`.

## Interface

### `ConnectedMayday`

The real robot's structure and what its servos report. Assembled as
`DynamixelJointFactory.Create` does, but it keeps the bus, so a test can read
servo registers beside the joint loop and release the port. File:
`ConnectedMayday.cs`.

| Member | What it does |
|---|---|
| `Connect(legPostureByPositionMap)` | Opens the port, initializes all 18 servos (torque on, an earlier hardware error cleared) and starts the joint loop. |
| `Structure` | The `DefaultMaydayStructure` on the robot's joints. |
| `MoveTo(posture, duration)` | Moves every leg to the posture and blocks for the duration. Only while no planner moves the robot. |
| `Sit()` | `MoveTo(MaydayLegPosture.Sitting)` over 2 s. |
| `AssertNoHardwareErrors()` | Fails naming each servo that does not answer in five reads or reports a hardware error, such as an overload. |
| `Dispose()` | Stops the joint loop and closes the port. |

### `JointTracking`

Compares measured with commanded joint angles. File: `JointTracking.cs`.

| Member | What it does |
|---|---|
| `AssertAtCommandedAngles(structure, tolerance, when, output)` | Fails naming each joint farther than `tolerance` from its goal. Writes the three largest differences. For a robot at rest. |

## Invariants

- The servos keep holding their last goal after `Dispose` and after the
  process ends: call `Sit()` first, also after a failure.
- An exception in the joint loop ends the test process
  (`FailFastFatalErrorHandler`).

## Side Effects

- `Connect` enables torque on every servo and holds the robot's port until
  `Dispose`. Run it only in a physical or manual test.

## Verification

- No tests of its own; used by `MaydayLegTests` and `StandStepSitTests`.
