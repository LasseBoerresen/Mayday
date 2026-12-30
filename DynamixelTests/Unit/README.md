# Dynamixel unit tests

## Overview

Unit tests of the `Dynamixel` actuator adapter
([production README](../../Dynamixel/README.md)): unit conversions, the
`Driver`, `DynamixelJointFactory`, `PeriodicallyBatchedJointDriver` (from
`RobotDomain.Motion`) running on a `Driver`, `FtdiStatus`, and
`NativeSerialPortCommunicationBus` over a fake port. The other tests' bus is a
Moq mock of `CommunicationBus`, so no serial port is opened.

## Interface

### `StepAngleTests`

Checks the conversion between XL430-W250 position steps (0 to 4095, 2048 the
center) and angles.
File: `StepAngleTests.cs`.

| Test | What it checks |
|---|---|
| `GivenPositionSteps_WhenFromPositionStep_ThenReturnsExpectedAngle` (theory) | `StepAngle.ToAngle` maps steps 0, 1024, 2048, 3072, 4095 to -0.5, -0.25, 0, 0.25 and 0.5 - 1/4096 revolutions. |
| `GivenAdjacentSteps_WhenToAngle_ThenDifferByOneCountOf360DegreesOver4096` | One step is 360/4096 degrees. |
| `GivenEveryValidStep_WhenToAngleThenToSteps_ThenReturnsTheSameStep` | `ToSteps(ToAngle(step))` returns `step` for every step 0 to 4095 (a loop: the iteration is the behavior). |
| `GivenAngleBetweenTwoSteps_WhenToSteps_ThenReturnsTheNearestStep` (inline theory) | `StepAngle.ToSteps` rounds to the nearest step. |
| `GivenLowestAngle_WhenToSteps_ThenReturnsStep0` | -0.5 revolutions is step 0. |
| `GivenAngleOutsideHalfRevolutionEitherSide_WhenToSteps_ThenThrows` (inline theory) | Angles below -0.5 or at and above 0.5 revolutions throw `ArgumentException`. |
| `GivenAngleJustBelowHalfRevolution_WhenToSteps_ThenReturnsHighestStep` | 0.5 - 1/4096 revolutions is step 4095. |
| `GivenRegisterValue_WhenIsStep_ThenTrueOnlyForStepsTheActuatorReports` (inline theory) | `StepAngle.IsStep` is true for 0 and 4095, false for 4096 and for the value the SDK built in the crash of 2026-12-20. |

### `DynamixelRotationalSpeedTests`

Checks the conversion to the actuator's speed unit.
File: `DynamixelRotationalSpeedTests.cs`.

| Test | What it checks |
|---|---|
| `Given_WhenDynamixelRotationalSpeedFrom1StepSpeed_ThenReturns1` | `DynamixelRotationalSpeed.FromRotationalSpeed(StepSize)` has `Value` 1. |

### `DriverTests`

Checks what `Driver.Initialize` writes to the Drive Mode and Profile Velocity
registers, when it reboots the actuator, that `Driver` rejects a velocity
limit the actuator would read as no limit, and that its position reads hand
out only positions the actuator answered with.
File: `DriverTests.cs`.

| Test | What it checks |
|---|---|
| `GivenDriveMode_WhenInitializeWithRotationDirection_ThenWritesExpectedDriveMode` (theory, `TheoryData<TestInput>`) | Whatever Drive Mode the servo reports, `Initialize` writes `0b0001` for `RotationDirection.Reverse` and `0b0000` for `Forward` to `ControlRegister.DriveMode`, once: the direction bit is set and the time-based-profile and torque-on-goal bits are cleared. |
| `GivenActuatorAnswersPing_WhenInitialize_ThenDoesNotReboot` | An actuator that answers its first ping is not rebooted. |
| `GivenActuatorAnswersPingButReportsHardwareError_WhenInitialize_ThenRebootsBeforeEnablingTorque` | An actuator that answers its ping but reports a hardware error (overload) is rebooted, pinged, and only then gets torque enabled. |
| `GivenDriver_WhenInitialize_ThenWritesVelocityLimitAsProfileVelocity` | With a 0.3 rev/s limit, `Initialize` writes 79 velocity steps (78.6 rounded up) to `ControlRegister.ProfileVelocity`, once. |
| `GivenZeroVelocityLimit_WhenConstruct_ThenThrows` | Constructing a `Driver` with a zero velocity limit throws `ArgumentOutOfRangeException`. |
| `GivenActuatorAnswersOnlyAfterSecondPingAfterReboot_WhenInitialize_ThenRebootsAndPingsUntilAnswerBeforeEnablingTorque` | An actuator that fails its ping is rebooted, pinged until it answers (here the second ping after the reboot), and only then gets torque enabled. Blocks about 0.4 s on the driver's real reboot wait and backoff. |
| `GivenFirstReadIsNotAnsweredWithAPosition_WhenReadPosition_ThenReturnsTheAngleOfTheNextRead` (theory, `TheoryData<PositionReadInput>`) | When the first read of `GoalPosition` (`ReadAngleGoal`) or `PresentPosition` (`ReadAngle`) is not answered, or answered with a value above step 4095, the driver reads again and returns the next read's angle. |
| `GivenNoReadIsAnsweredWithAPosition_WhenReadPosition_ThenThrowsAfterThreeReads` (same rows) | When no read is answered with a position, `ReadAngleGoal` and `ReadAngle` throw `IOException` after exactly three reads. |
| `GivenGroupReadHoldsAValueThatIsNotAPosition_WhenReadAngles_ThenLeavesThatActuatorOut` | `ReadAngles` leaves out an actuator whose group-read value is above step 4095 and returns the other's angle. |

### `NativeSerialPortCommunicationBusTests`

Checks what `NativeSerialPortCommunicationBus` reports from the SDK's
communication results, and that a failed transfer other than a ping is only
logged, on `FakeDynamixelPort` (`FakeDynamixelPort.cs`), a
`DynamixelPort` in which every actuator answers except the IDs passed to
`Silence`, whose transfers time out (`COMM_RX_TIMEOUT`, -3001). Like the SDK, one silent
actuator in a group read makes no actuator's data available. Reads return the
value set with `SetValue`, or 0. A single transfer reads its status packet as
the SDK does: it builds each answer as a protocol 2.0 status packet with its
CRC, takes the actuator's oldest unread packet for the answer, and copies as
many bytes as the register has from behind the error byte of its receive
buffer, which keeps the bytes of earlier packets. `AnswerLate(id, register)`
makes the answer to the next read of that register arrive after the read has
timed out, so every later single transfer with the actuator reads the packet
of the transfer before it. The fake does not model the SDK's purge of the
receive side before each transmit, which can end that shift on the robot
([finding](../../knowledge/findings/dynamixel-sdk-single-read-accepts-any-status-packet.md)).
File: `NativeSerialPortCommunicationBusTests.cs`.

| Test | What it checks |
|---|---|
| `GivenActuatorDoesNotAnswer_WhenPing_ThenReturnsFalse` | `Ping` returns `false` for a silent actuator. |
| `GivenActuatorAnswers_WhenPing_ThenReturnsTrue` | `Ping` returns `true` for an actuator that answers. |
| `GivenActuatorAnswersWithHardwareAlert_WhenPing_ThenReturnsTrue` | An answer with the hardware alert bit (bit 7) set in its error byte still counts as answered. |
| `GivenOneOfTwoActuatorsDoesNotAnswer_WhenGroupRead_ThenReturnsTheAnsweringActuatorsValue` | After the group transfer fails, the read returns the answering actuator's value and leaves out the silent one, without throwing. |
| `GivenEveryActuatorAnswers_WhenGroupRead_ThenReturnsEveryValue` | A successful group read returns each actuator's value. |
| `GivenNoActuators_WhenGroupRead_ThenReturnsNoValuesAndSendsNothing` | A group read of no actuators, as from the driver loop before the first joint is registered, returns nothing and sends nothing. |
| `GivenNoActuators_WhenGroupWrite_ThenSendsNothing` | A group write to no actuators sends nothing. |
| `GivenOtherActuatorDoesNotAnswer_WhenPing_ThenReturnsTrue` | Another silent actuator does not make the ping of an answering one fail. |
| `GivenActuatorDoesNotAnswer_WhenWriteToIt_ThenDoesNotThrow` | A single write to a silent actuator only logs the failure. |
| `GivenActuatorDoesNotAnswer_WhenReadFromIt_ThenDoesNotThrow` | A single read from a silent actuator only logs the failure. |
| `GivenActuatorDoesNotAnswer_WhenReadFromIt_ThenReturnsNoValue` | A single read from a silent actuator returns `null`, not the 0 the SDK hands back. |
| `GivenActuatorAnswers_WhenReadFromIt_ThenReturnsItsValue` (inline theory) | A single read from an answering actuator returns its register value, also when that is 0. |
| `GivenActuatorAnswersWithHardwareAlert_WhenGroupWriteGoalPositions_ThenDoesNotThrow` | A group write of goal positions while the last status packet reports a hardware alert only logs it. |

### `FtdiStatusTests`

Checks how `FtdiStatus.Check` reads the status codes of the FTDI adapter's
library, without an adapter.
File: `FtdiStatusTests.cs`.

| Test | What it checks |
|---|---|
| `GivenOk_WhenCheck_ThenSucceeds` | `FT_OK` is a success. |
| `GivenDeviceNotFound_WhenCheck_ThenFailsNamingTheAttemptAndTheStatus` | Any other status is an error naming the attempt and the status. |

### `FtdiLatencyTimerTests`

Checks when `FtdiLatencyTimer` asks to set an adapter's latency timer, on a
scratch key of the current user's registry, without an adapter or
administrator rights. File: `FtdiLatencyTimerTests.cs`.

| Test | What it checks |
|---|---|
| `GivenAdapterAt16Ms_WhenEnsureAtMost1Ms_ThenSetsItElevatedAndRestartsOnlyThatAdapter` | One elevated command, for the adapter with the serial number only. |
| `GivenAdapterAlreadyAt1Ms_WhenEnsureAtMost1Ms_ThenNeverAsksForAdministratorRights` | No command. |
| `GivenAdapterNeverSeen_WhenEnsureAtMost1Ms_ThenDoesNothing` | No command. |
| `GivenUserRefusesToElevate_WhenEnsureAtMost1Ms_ThenReturnsWithTheTimerUnchanged` | A refusal does not throw. |
| `GivenSettingWrittenButRestartFails_WhenEnsureAtMost1Ms_ThenWarns` | The console shows a warning with the exit code, because the adapter still runs at the old latency. |
| `GivenProgram_WhenRun_ThenReturnsItsExitCode` | `FtdiLatencyTimer.Run` waits for the program and returns its exit code. |

### `DynamixelJointFactoryTests`

Checks that joints from `DynamixelJointFactory` delegate to the `JointDriver`.
File: `DynamixelJointFactoryTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMockAdapter_WhenCreateJoint_ThenAdapterInitializeCalledWithJointId` | `New(...)` calls `JointDriver.Initialize` with the joint's `JointId` and rotation direction. |
| `GivenAdapter_WhenCreateJointAndCallSetGoal_ThenAdapterSetGoalCalledOnce` | `SetAngleGoal` on the created joint calls `JointDriver.SetGoalAngleFor` with the same id and goal. |

### `PeriodicallyBatchedJointDriverTests`

Checks that `PeriodicallyBatchedJointDriver` initializes actuators through the
`Driver`, writes goals from its periodic loop, and hands loop errors to the
`FatalErrorHandler`.
File: `PeriodicallyBatchedJointDriverTests.cs`.

| Test | What it checks |
|---|---|
| `Given_WhenInitialize_ThenCallsCommunicationBusTorqueEnableWithValue1` | `Initialize` writes 1 to `ControlRegister.TorqueEnable`, once. |
| `Given_WhenInitialize_ThenCallsCommunicationBusWriteVelocityLimit` | `Initialize` writes `ControlRegister.ProfileVelocity`, once. |
| `GivenInitializedJoint_WhenSetGoalAngle_ThenBatchWriteContainsStepsForThatJoint` | After `SetGoalAngleFor` with 30°, a batch write to `ControlRegister.GoalPosition` eventually (within 1 s) holds `StepAngle.ToSteps(30°)` for the joint. |
| `GivenBusReadThrows_WhenDriverRuns_ThenFatalErrorHandlerReceivesTheException` | An exception from the bus's batch `Read` in the loop reaches the injected `RecordingFatalErrorHandler`. |
| `GivenActuatorStopsAnsweringOnNativeBus_WhenDriverRuns_ThenKeepsMeasuringTheOtherAndWritingGoals` | On a real `Driver` and `NativeSerialPortCommunicationBus` over `FakeDynamixelPort`, with two initialized joints, silencing one leaves the loop measuring the other (its moved angle reaches the joint state) and writing goals (10 more group writes), within 5 s, and nothing reaches the `RecordingFatalErrorHandler` (MAY-110). |
| `GivenAnswerArrivesLateOnNativeBus_WhenInitialize_ThenJointGoalIsTheActuatorsGoalPosition` (theory, `TheoryData<LateAnswerInput>`) | On the same real stack, with joint 15 at 65 °C and 0.3 % load, the values decoded and fitted from the [crash of 2026-12-20](../../knowledge/root-causes/late-status-packet-read-as-goal-position.md): when the answer to the temperature read, or to the goal position read, arrives late, `Initialize` still leaves the joint's goal at the actuator's goal position, the loop writes 10 goals, and nothing reaches the `RecordingFatalErrorHandler`. |

## Invariants

- No test opens a port: every `Driver` gets a `Mock<CommunicationBus>`,
  except in the two `...OnNativeBus...` tests of
  `PeriodicallyBatchedJointDriverTests`,
  and every `NativeSerialPortCommunicationBus` a `FakeDynamixelPort`.
- No test reboots by accident. Every test that calls `Initialize` on a mock
  sets its `Ping` to return `true` and reports no hardware error (Moq's
  default `null`, which the driver counts as 0, or an explicit
  `HardwareErrorStatus` setup where a catch-all
  single read returns another value), except the `DriverTests` reboot tests,
  which set the pings and status they need. The native-bus tests rely on
  `FakeDynamixelPort` answering every actuator it has not silenced and
  reading 0 from every register not set with `SetValue`: a non-zero
  `HardwareErrorStatus` default would make it reboot and block on the
  backoff. The `failingBusMock` of
  `GivenBusReadThrows_WhenDriverRuns_ThenFatalErrorHandlerReceivesTheException`
  sets up only the batch `Read`; that test never calls `Initialize`.
- `PeriodicallyBatchedJointDriver` starts its loop in its constructor, so the
  test class sets up every bus read the loop and `Initialize` use (batch
  `Read` returns an empty dictionary, single `Read` returns
  `StepAngle.StepCenter`), and disposes the driver after each test. An
  unconfigured read would throw on the loop thread
  ([pitfall](../../knowledge/pitfalls/periodic-loops-in-tests.md)).
- Goal writes are asserted "eventually" with a bounded `SpinWait.SpinUntil`,
  not "once": the loop repeats the write every period.
- The goal under test (30°) differs from the initial goal (center step), so
  the test can tell them apart.
- Physical tests must not use `RecordingFatalErrorHandler`; these unit tests
  do.

## Side Effects

- `PeriodicallyBatchedJointDriverTests` runs a 1 ms loop on
  `TimeProvider.System` through `PeriodicScheduler`. The first scheduler in the
  test process sets the process priority to `High` and requests a 1 ms Windows
  timer resolution for the rest of the run (see
  [RobotDomain time tests](../../RobotDomainTests/Unit/Time/README.md#side-effects)).
- No serial port, file or hardware access.

## Verification

- Run: `dotnet test DynamixelTests\DynamixelTests.csproj --filter "FullyQualifiedName~DynamixelTests.Unit"`
