# Mayday integration tests

## Overview

Physical tests that assemble Mayday the way the composition root does, echo
tests of how the sway and keyboard robots stop, and the check of each servo's
rotation direction against Mayday's model:
[Robots](../../../Mayday/Mayday/Robots/README.md) factories and
[Mayday.Domain](../../../Mayday/Mayday/Domain/README.md) structures over real
[Dynamixel](../../../Dynamixel/README.md) joints. The tests in this folder are in namespace `MaydayTests.Integration`. The hardware-free
domain tests are in [Domain](./Domain/README.md), the sway behavior's tests in
[Behaviors](./Behaviors/README.md); the object mothers in
[Domain/Base](./Domain/Base/README.md) and [Robots/Base](./Robots/Base/README.md).

## Interface

### `MaydayLegTests`

Moves the real legs through a `DefaultMaydayDirectMotionCommander` and checks
link transforms read from the structure, or asks the person watching. File:
`MaydayLegTests.cs`. Production types: `DynamixelJointFactory`,
`MaydayLegFactory`, `MaydayStructureFactory`,
`DefaultMaydayDirectMotionCommander`.

| Test | What it checks |
|---|---|
| `GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected` (`[PhysicalRobotTheory]`, rows from `TestObjectFactory.DataFor_GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected`) | Sets `MaydayLegPosture.Neutral` over 1 s, waits 1 s, and compares the LF leg's transform of each link from the structure's `GetTransformsOf`, which is in the body frame, with the leg-frame row placed at the LF mount (`Thorax.LeftFrontTransform + row`), within 1 cm and 0.01 rev. Its echo prediction is in [Mayday.Domain](Domain/README.md). |
| `GivenTipsAtStanceWidth_WhenMoveAllTipsDownThenUp_ThenAllTipsMoveVertically` (`[ManualRobotFact]`) | Sets all tips with `SetTipPositionsForLegs` to (0.125, 0, z) m, in 1 cm steps of 0.125 s: z from 0.18 m down to about −0.21 m, then from −0.22 m up to about 0.17 m (each loop stops before its bound), then asserts the human confirms all six tips moved straight down about 40 cm and back up. |

### `MaydayRobotTests`

Starts and stops a whole Mayday robot. File: `MaydayRobotTests.cs`. Test
subject: `MaydayRobot`, built with `TestObjectMother.MaydayRobotFactory`
from [Robots/Base](Robots/Base/README.md), or by hand on an echo structure.
Its sway echo test runs on a
[`SimulatedClock`](Domain/MotionPlanning/Base/README.md) that ticks the
planner, so the tests running beside it cannot stretch the stop it bounds.

| Test | What it checks |
|---|---|
| `GivenMayWithTerminalPostureBehaviorController_WhenStartThenSleepThenStop_ThenSucceeds` (`[PhysicalRobotFact]`) | `CreateWithTerminalPostureBehaviorController` with an empty `TestTerminal`, `Start` on a background task, 0.5 s wait, `await StopAsync(2 s)`: no exception reaches the test. The stop comes during wake-up, so the 2 s deadline passes, with a warning, and the token is cancelled before wake-up ends; the loop then ends on cancellation, without a sleep. |
| `GivenMayWithBabyLegsBehaviorController_WhenStartThenSleepThenStop_ThenSucceeds` (`[PhysicalRobotFact]`) | The same with `CreateWithBabyLegsBehaviorController`. |
| `GivenMayWithSwayBehavior_WhenStartThenSleepThenStop_ThenSucceeds` (`[PhysicalRobotFact]`) | The same with `CreateWithSwayBehavior`: the stop comes while the planner takes over or lifts the first feet to stand up, so a foot or two may step. |
| `GivenEchoSwayRobotAfterWakeUp_WhenStopAsync_ThenCompletesWithinASecondWithoutAGoalAndCancelsTheLoops` (`[Fact]`) | A `MaydayRobot` built by hand from a `SwayBehaviorController` over a `TrackingMaydayMotionPlanner` on an echo structure with the default map: once the stand-up is done and sway has set its own goal, one other than its standing goal `Motion.StandingStill` (waited for up to 1 min), `StopAsync(2 s)` completes within 1 s on the simulated clock, the planner has no goal and the robot's token is cancelled; `Start` then returns within 10 s. |
| `GivenKeyboardRobotFromTheFactoryOnEchoJoints_WhenStartedAndStopped_ThenItFollowedTheKeyAndEnds` (`[Fact]`) | The robot `CreateWithKeyboardBehavior` assembles, on echo joints and the real clock, with `W` pressed on its `TestKeyboard`: its `TestScreen` shows 0.010 m/s asked for forward, `StopAsync(2 s)` cancels the robot's token, `Start` returns within 10 s and no fatal error is reported. |

The physical tests have no assertion: an exception thrown inside the
background `Start` is not observed by the test. `MaydayRobot`'s stop order and
`StopNow` are unit-tested in
[Unit/Robots/Base](../Unit/Robots/Base/README.md).

### `RotationDirectionOnRobotTests`

Checks that the rotation direction each servo stores matches the Mayday model.
Read-only. File: `RotationDirectionOnRobotTests.cs`.

| Test | What it checks |
|---|---|
| `GivenRobot_WhenReadDriveMode_ThenDirectionBitMatchesModel` (`[PhysicalRobotTheory]`, 18 rows: every `MaydayLegId.AllLegIds` x joints 1 to `MaydayLeg.JointCount`) | Reads the servo's `ControlRegister.DriveMode` and asserts the read was answered and bit 0 (`0` normal, `1` reverse) equals `Dynamixel.RotationDirection.FromDomain(...)` of the direction the model gives that joint. Writes each row's Drive Mode to the test output. |

| Helper | What it does |
|---|---|
| `TestInput(TestId Id, MaydayLegId MaydayLegId, int JointNumber)` | One theory row; `Id` is `<Side><SidePosition>-<joint>`. |
| `RecordingJointFactory` (private) | A `JointFactory` that records the `RotationDirection` asked for per `JointId` and returns echo joints from `EchoJointFactory`. |
| `ModelRotationDirectionOf` (private) | Builds the leg with `MaydayLegFactory`, the recording factory and the neutral map from [Mayday.Domain/Base](./Domain/Base/README.md), and returns the recorded direction. |

## Invariants

- Physical tests skip unless `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` is `True` in the
  TestSupport user secrets or the environment; the manual test also needs
  `MAYDAY_HUMAN_IS_PRESENT` = `True`. Neither checks that the robot is
  connected.
- Both classes use the neutral map (`LegPostureByPositionMap` of
  [Mayday.Domain/Base](Domain/Base/README.md)), which finds a posture
  only for the origin. The manual tip test therefore depends on posture
  lookups the neutral map cannot answer
  ([pitfall](../../../knowledge/pitfalls/posture-map-silent-fallback.md)).
- Physical tests keep `FailFastFatalErrorHandler`: an exception in a periodic
  loop ends the test process.
- Nothing is disposed. `MaydayLegTests` holds its joint factory, structure and
  direct motion commander in `static readonly` fields, so the port stays open for the whole
  test process; each `MaydayRobotTests` test opens its own and never closes
  it. Run each physical method in its own process, as `gate.ps1 -Physical`
  does ([root cause](../../../knowledge/root-causes/physical-tests-leak-the-serial-adapter.md),
  [MAY-81: Need: Mayday physical tests release the robot's port, so they all pass in one test process](https://linear.app/mayday-robot/issue/MAY-81)).
- No test returns the robot to a resting posture.
- `RotationDirectionOnRobotTests` never writes, enables torque or calls
  `Driver.Initialize`, so it reports the Drive Mode the servos hold before an
  initialization changes it. It opens the bus lazily, on first use, and
  disposes it in `Dispose` (closing the port). Its model side comes from
  `MaydayLegFactory`, so it checks the convention of
  [ADR 0013](../../../docs/adr/0013-right-legs-reverse-coxa-and-mirrored-posture-lookup.md).

## Side Effects

- `RotationDirectionOnRobotTests` opens the FTDI adapter, reads one register
  per servo and writes to the xUnit test output; it does not move the robot.
  The other tests:

- Opens the FTDI adapter and serial port, initializes every joint (torque
  enabled) and starts the 20 ms joint loop through a `PeriodicScheduler`
  (process priority `High`, 1 ms Windows timer resolution).
- Moves the robot: `MaydayLegTests` to `Neutral` or through the tip sweep.
  The terminal posture robot schedules `Sitting`, `SittingTall`, `Sitting`
  (1 s each); `Start` is not awaited, so this continues after the test
  returns. The baby-legs robot schedules `Neutral` over 1 s; the stop at
  0.5 s ends it before its kick loop.
- `CreateWithBabyLegsBehaviorController` builds and compiles a TensorFlow.NET
  model (`InverseLegKinematicsNeuralNetwortTensorflowNetImpl`) and prints its
  summary.
- `TestTerminal` writes to the console; `MaydayLegTests` writes to the test
  output; the manual test opens a PowerShell prompt window
  (`ConsoleWindowHumanPrompt`, 10 minute timeout).

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Integration&FullyQualifiedName!~MaydayTests.Integration.Domain&FullyQualifiedName!~MaydayTests.Integration.Behaviors"`.
  All tests but the echo sway robot test are `Tier=Physical` or
  `Tier=Manual`, and all of those but `RotationDirectionOnRobotTests` move the
  robot: run only after the operator confirms the robot, port and operating
  conditions. Add `&Tier!=Physical&Tier!=Manual` for the hardware-free test.
