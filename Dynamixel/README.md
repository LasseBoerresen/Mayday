# Dynamixel

## Overview

The hardware adapter for Robotis Dynamixel XL430-W250 actuators. It implements
`RobotDomain`'s `ActuatorDriver` and `JointFactory` contracts on top of the
Dynamixel SDK's native C library, reached over an FTDI USB serial adapter. It
converts between register steps and `UnitsNet` quantities, and is the only
project that calls the native SDK.

## Responsibility

Adapt Dynamixel actuators and native serial communication to robot driver and joint contracts.

## Public APIs

`CommunicationBus`, `NativeSerialPortCommunicationBus`, `LowLevelCommunicationBusNativeInterop`, `Driver`, `DynamixelJointFactory`, `DynamixelJoint`, register/unit conversion types.

## Interface

All types are in namespace `Dynamixel`.

### Composition

- `DynamixelJointFactory(JointDriver)` (`DynamixelJointFactory.cs`):
  `JointFactory`, `IDisposable`.
  - `static Eff<DynamixelJointFactory> Create(RotationalSpeed velocityLimit,
    CancellationTokenSource, TimeProvider, FatalErrorHandler)`: opens the bus with
    `NativeSerialPortCommunicationBus.CreateInitialized`, then wires a `Driver`
    with the velocity limit,
    a `JointStateCacheDictImpl` and a `PeriodicallyBatchedJointDriver` into a
    factory. Fails with the bus's error when the port cannot be opened.
  - `New(Link parent, Link child, Transform passiveTransform, JointId,
    RobotDomain.Structures.RotationDirection, AttachmentOrder)`: creates a
    `DynamixelJoint` and calls its `Initialize` before returning it.
  - `Dispose()`: disposes the joint driver. It does not dispose the
    `NativeSerialPortCommunicationBus` that `Create` opened, so the port stays
    open.
- `DynamixelJoint` (`Dynamixeljoint.cs`): `Joint` whose `State` reads
  `JointDriver.GetState(id)`, whose `SetAngleGoal(Timed<Angle>)` calls
  `JointDriver.SetGoalAngleFor(id, goal)`, and whose `Initialize()` calls
  `JointDriver.Initialize(id, RotationDirection)`. Nothing in it is specific to
  Dynamixel (its TODO says so).

### Actuator driver

- `Driver(CommunicationBus, RotationalSpeed velocityLimit)` (`Driver.cs`):
  `ActuatorDriver` in actuator units. The robot owns the velocity limit and
  passes it in. Throws `ArgumentOutOfRangeException` for a limit that is not
  positive, which the actuator would read as no limit.
  - `Initialize(ActuatorId, RobotDomain.Structures.RotationDirection)`: reboots
    the actuator if `CommunicationBus.Ping` returns `false` or it reports a
    non-zero `HardwareErrorStatus` (logged, and logged again if the reboot does
    not clear it), disables
    torque, writes the velocity limit to `ProfileVelocity` (rounded up to whole
    steps), the
    `DriveMode` direction bit, position P/I/D gains (500, 200, 4000) and
    `ReturnDelayTime` 0, then enables torque.
  - `ReadAngles(IEnumerable<ActuatorId>)`: one group read of `PresentPosition`;
    an actuator that did not answer, or whose value is not a position
    (`StepAngle.IsStep`), is left out of the result, the latter with a log line.
  - `SetGoalAngles(IReadOnlyDictionary<ActuatorId, Angle>)`: one group write of
    `GoalPosition`.
  - `ReadAngle`, `ReadAngleGoal` (`ActuatorId`): single reads of
    `PresentPosition` and `GoalPosition`, tried up to three times. A read
    counts only when the actuator answered with a position
    (`StepAngle.IsStep`); when none of the three does, they throw
    `IOException`.
  - `ReadSpeed`, `ReadTemperature`, `ReadLoadRatio` (`ActuatorId`): single
    reads of `PresentVelocity`, `PresentTemperature` and `PresentLoad`. A read
    the actuator did not answer counts as 0.
  - `RotateAt(ActuatorId, RotationalSpeed)`: throws `NotImplementedException`.

### Communication bus

- `CommunicationBus` (`CommunicationBus.cs`): `IDisposable` interface for
  register access: group `Write(IReadOnlyDictionary<Id, uint>, ControlRegister)`
  and `Read(IEnumerable<Id>, ControlRegister)`, single `Write(Id,
  ControlRegister, uint)` and `Read(Id, ControlRegister)`, which returns
  `null` when the actuator did not answer, `Reboot(Id)` and
  `Ping(Id)`, which returns whether the actuator answered (an answer reporting
  an actuator error, such as a hardware alert, counts as answered).
- `NativeSerialPortCommunicationBus` (`NativeSerialPortCommunicationBus.cs`):
  the native `CommunicationBus`, protocol 2.0. Its constructor is internal:
  composition uses `CreateInitialized`, and only `DynamixelTests` constructs it
  directly, over a fake `DynamixelPort`.
  - `static Eff<NativeSerialPortCommunicationBus> CreateInitialized()`: opens
    the FTDI device with serial number `FT2H2YMW`,
    reads its COM port name and closes it; then creates the SDK port and packet
    handlers, makes sure the adapter's latency timer is at 1 ms (see Common Pitfalls), opens the port (`FailedToOpenPortException` on failure), sets
    4,000,000 bit/s and a 2 ms packet timeout, which has no effect (see Common
  Pitfalls).
  - Group reads and writes use SDK sync groups, one per `ControlRegister`,
    created on first use. An empty group write or read touches no port; the
    read returns an empty dictionary. A group write throws `Exception` when an
    ID cannot be added to the group; a group read throws `Exception` when an ID
    cannot be added. When the group transfer fails (the SDK then makes no
    actuator's data available, even of those that answered), the read falls
    back to one single read per actuator and leaves out, and logs, each one that
    does not answer, so one silent actuator does not stop the periodic joint
    driver or freeze the other joints' angles.
  - Single reads and writes support 1, 2 and 4 byte registers and throw
    `NotSupportedException` for other sizes.
  - `Dispose()`: closes the port.
- Internal, in `Dynamixel.Internal` (`Internal/`): `DynamixelPort`, the SDK
  calls the bus makes on one open port, with port and protocol version bound,
  and `NativeDynamixelPort`, which forwards them to the native interop. The
  bus reaches the SDK only through it after `CreateInitialized`, so
  `DynamixelTests` (granted `InternalsVisibleTo`) can construct the bus over a
  fake port without hardware. `FtdiStatus.Check` turns a status of the FTDI
  library into success or an error naming the attempt. `FtdiLatencyTimer`
  reads the adapter's latency timer in Windows and sets it when it is higher
  than wanted.
- `LowLevelCommunicationBusNativeInterop`
  (`LowLevelCommunicationBusNativeInterop.cs`): `public static` `DllImport`
  bindings to `Lib\dxl_x64_c_4_0_2.dll` (port handler, packet handler, sync and
  bulk groups), copied from the Dynamixel SDK; Windows only.

### Registers and units

- `ControlRegister(Name, Area, Address, SizeInBytes, Access, InitialValue)`
  (`ControlRegister.cs`): record with one static property per XL430-W250
  register used here, from `ModelNumber` (address 0) to `IndirectData56`
  (address 661).
- `Id(int)` (`Id.cs`): `ActuatorId` for a Dynamixel ID; `Broadcast` (254),
  `FromBase(ActuatorId)`, implicit conversion to `byte`.
- `StepAngle` (`StepAngle.cs`): `StepCenter` (2,048), `IsStep(uint)`,
  `ToAngle(uint)`, `ToSteps(Angle)`.
- `DynamixelRotationalSpeed(uint Value)` (`DynamixelRotationalSpeed.cs`):
  `StepSize` (0.229 rpm), `FromRotationalSpeed(RotationalSpeed)`,
  which rounds up to the next step.
- `RotationDirection(uint Value)` (`RotationDirection.cs`): `Forward` (0),
  `Reverse` (1), `FromDomain(RobotDomain.Structures.RotationDirection)`.
- `PortNumber(int Value)` (`PortNumber.cs`): SDK port handle.
- `FailedToOpenPortException(PortNumber?)` (`FailedToOpenPortException.cs`):
  LanguageExt `Expected` error, code 0.
- Internal: `GroupNumber` (SDK group handle), `StepSpeed.ToSpeed(uint)`
  (steps × 0.229 rpm), `StepTemperature.ToTemperature(uint)` (one step per
  degree Celsius).

### Non-code assets

- `Lib/dxl_x64_c_4_0_2.dll`: native SDK library, copied to the output's `Lib`
  folder by `Dynamixel.csproj`.
- `XL430_W250_control_table.csv`: the actuator's control table, the reference
  for `ControlRegister` addresses. No code loads it.

## Key Concepts

IDs, control registers, batched reads/writes, motor angle and speed conversion.

## Class relationships

The factory creates a joint driver backed by a Dynamixel driver and communication bus. The bus interface keeps native port access replaceable; arrows below denote implementation or use, not project references.

```mermaid
classDiagram
    class JointFactory
    class JointDriver
    class ActuatorDriver
    class CommunicationBus
    class DynamixelJointFactory
    class PeriodicallyBatchedJointDriver
    class Driver
    class NativeSerialPortCommunicationBus
    DynamixelJointFactory ..|> JointFactory
    DynamixelJointFactory --> JointDriver : creates joints with
    PeriodicallyBatchedJointDriver ..|> JointDriver
    PeriodicallyBatchedJointDriver --> ActuatorDriver : uses
    Driver ..|> ActuatorDriver
    Driver --> CommunicationBus : uses
    NativeSerialPortCommunicationBus ..|> CommunicationBus
```

## Dependencies

`Generic`, `RobotDomain`, and native/vendor packages in `Dynamixel.csproj`
(`FTDI.FTD2XX_NET`; `CsvHelper` is referenced but no code uses it).

## Dependency Rules

Keep native SDK calls within this adapter; higher-level code should use stable contracts.

## Invariants

`NativeSerialPortCommunicationBus` serializes operations on its port; preserve lock coverage for shared native state. Every public operation except `Dispose`, and the lazy creation of its sync groups, runs under one lock, because the SDK keeps the last result per port and `CheckCommunicationResults` reads it after each call. `Dispose` closes the port without the lock, so dispose the bus only after every caller has stopped using it.

`Id` accepts 0 to 254 and throws `ArgumentOutOfRangeException` otherwise. `RotationDirection.FromDomain` throws `ArgumentOutOfRangeException` for an unknown direction.

`StepAngle` maps XL430 position steps 0 to 4,095 (4,096 counts per revolution, 0.088 degrees per count, center step 2,048) to angles from -0.5 up to, but not including, 0.5 revolutions, and rounds an angle to the nearest step. Every step the actuator can report round-trips through `ToAngle` and `ToSteps`, including both ends of the range. `ToSteps` throws `ArgumentException` for an angle outside that range. `IsStep` tells whether a register value is one of those steps; `ToAngle` does not check. Source: Robotis e-Manual, XL430-W250 control table.

A position `Driver` hands out is always a step the actuator answered with: `ReadAngle`, `ReadAngleGoal` and `ReadAngles` never turn an unanswered read, or a value outside steps 0 to 4,095, into an angle. `PeriodicallyBatchedJointDriver` sends the goal it read at `Initialize` straight back to the actuator, so a made-up goal would move the joint or, outside the range, stop the robot.

`Driver.Initialize` owns each actuator's Drive Mode register: it writes the rotation direction to bit 0 (0 normal, 1 reverse) and clears every other bit, whatever the actuator had stored. Bit 2 must stay clear (velocity-based profile), because the velocity limit is written to `ProfileVelocity` as a speed; with bit 2 set the actuator reads it as a move duration in ms. Source: Robotis e-Manual, XL430-W250 Drive Mode (address 10).

`Driver.Initialize` sends the EEPROM writes (`DriveMode`, `ReturnDelayTime`) after the torque-disable write, and enables torque last. It does not check that torque is off: with `NativeSerialPortCommunicationBus` a failed torque-disable write is only logged, and the actuator can then reject the EEPROM writes, which is also only logged, so the stored direction stays unchanged without any error.

`Driver` rejects a velocity limit that is not positive, because the actuator reads a `ProfileVelocity` of 0 as no limit. It does not check the upper end of the register's range; a write the actuator rejects is only logged. Mayday's limit, and why it has its value, is `JointLimits.Defaults.SpeedMax` in `Mayday.Domain`.

## Side Effects

- `NativeSerialPortCommunicationBus.CreateInitialized` opens and closes the FTDI
  device, then opens the serial port and keeps it open until the bus's
  `Dispose`. It logs to the console when opening the port and setting the
  baud rate succeed. `DynamixelJointFactory` never
  calls that `Dispose` (see
  [physical tests leak the serial adapter](../knowledge/root-causes/physical-tests-leak-the-serial-adapter.md)).
- Every `CommunicationBus` operation sends packets on the serial bus. Writes to
  `GoalPosition` and `TorqueEnable` move or hold the robot.
- `Driver.Initialize` reboots an actuator whose ping returns `false` or that
  reports a hardware error (a servo in failure mode still answers pings), blocking
  for 300 ms and then pinging again with delays doubling from 0.1 s while the
  delay is under 5 s (it does not fail if the actuator stays silent). It writes EEPROM
  (`DriveMode`, `ReturnDelayTime`) and RAM registers and enables torque.
- `DynamixelJointFactory.New` initializes the actuator through the joint driver,
  so with a real driver creating a joint enables its torque.
- `NativeSerialPortCommunicationBus.Reboot` retries once after a 1 s sleep when
  the first attempt throws.
- `NativeSerialPortCommunicationBus` and `Driver` write diagnostics (failed
  results, hardware errors, reboots) to the console.
- SDK sync groups are created per register on first use and never released.

## Architectural Constraints

Opening ports and enabling/moving motors are explicit hardware actions; do not run casually.

## Common Pitfalls

- [Physical runs](../knowledge/pitfalls/physical-runs.md); uncoordinated port access can corrupt communication.
- `CheckCommunicationResults` logs a failed transmission or packet error to the
  console and does not throw, and a group read leaves out an actuator that did
  not answer, so one failed read or write does not stop the robot. The
  periodic joint driver then keeps that joint's last measured angle, with
  nothing in the joint state saying it is stale. `Ping`, the single read and
  the group read act on the result: `Ping` returns `false`, a single read
  returns `null`, and the group read falls back to single reads. A failed
  write is only logged.
- The SDK takes a status packet from the actuator for the answer to a single
  transfer, matching it by ID at most, and copies as many bytes as the register has from it,
  whether or not the packet holds that many. It purges the port's receive
  side before each transmit, so only a status packet that reaches the PC
  after its read has timed out, while the next transfer with that actuator
  waits for its answer, is read as that transfer's answer. A successful read can then return
  a value built from another register's data, the packet's CRC and bytes of
  earlier packets. The bus cannot tell. `Driver` rejects such a value where
  it is not a position; a wrong value that is a valid step, or any other
  register's value, passes. See
  [the finding](../knowledge/findings/dynamixel-sdk-single-read-accepts-any-status-packet.md)
  and [the crash it caused](../knowledge/root-causes/late-status-packet-read-as-goal-position.md).
- The 2 ms packet timeout that `CreateInitialized` sets has no effect: the SDK
  sets its own timeout, 34 ms, at every transfer that waits for an answer
  (same finding).
- `StepSpeed.ToSpeed` and `Driver.ReadLoadRatio` take the raw `uint` register
  value; `ToSpeed` applies no sign conversion.
- The interop class's remarks name SDK v3.8.4; the bundled library is
  `dxl_x64_c_4_0_2.dll`.
- `CreateInitialized` finds the adapter by FTDI serial number and a Windows COM
  port name; it works only on Windows with that adapter.
- Windows gives a new adapter a latency timer of 16 ms, which every transfer
  that waits for an answer then takes. `CreateInitialized` checks the setting
  whenever its effect runs, so in tests and in production. Above 1 ms, Windows
  asks for administrator rights, and an elevated command writes the setting and
  restarts the adapter. Windows keeps it, so this happens once per adapter and
  computer, and again after its driver is reinstalled. When the rights are
  refused, the console shows a warning, the robot works at the old latency, and
  the next run asks again. The FTDI library's own `SetLatency` does not work:
  it holds only until the library closes the device.

## Verification

- Run: `dotnet test DynamixelTests\DynamixelTests.csproj --filter "FullyQualifiedName~DynamixelTests.Unit"`
  (hardware-free; uses Moq mocks of `CommunicationBus`). `EchoJointDriver`, a
  hardware-free `JointDriver` for other tests, lives in
  [TestSupport](../TestSupport/README.md).
- `DynamixelTests.Integration` tests are `PhysicalRobotFact`/`PhysicalRobotTheory`
  and move the robot: run them only after the operator confirms the robot, port
  and operating conditions.

## Related ADRs

[Hardware boundary](../docs/adr/0002-hardware-adapter-boundary.md), [Test tiers](../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md)

## Related Findings

[Mayday.Domain reference](../knowledge/findings/mayday-domain-hardware-reference.md), [Right coxa direction mismatch](../knowledge/findings/right-coxa-direction-mismatch.md), [SDK single read accepts any status packet](../knowledge/findings/dynamixel-sdk-single-read-accepts-any-status-packet.md).

## Related Root Causes

[Interpolation baseline drift](../knowledge/root-causes/interpolation-baseline-drift.md), [Step angle counts](../knowledge/root-causes/step-angle-4094-counts.md), [test host crash](../knowledge/root-causes/test-host-crash-from-scheduler-failfast.md), [physical tests leak the serial adapter](../knowledge/root-causes/physical-tests-leak-the-serial-adapter.md), [late status packet read as a goal position](../knowledge/root-causes/late-status-packet-read-as-goal-position.md)

## Related Lessons Learned

[Goal versus measured state](../knowledge/lessons-learned/goal-versus-measured-state.md), [Tests must discriminate](../knowledge/lessons-learned/tests-must-discriminate.md), [Decode a garbage value's bytes](../knowledge/lessons-learned/decode-a-garbage-value-before-guessing-its-source.md)

## Related Failed Attempts

[Measured-angle interpolation](../knowledge/failed-attempts/measured-angle-interpolation.md).
