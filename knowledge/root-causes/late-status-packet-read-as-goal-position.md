# A late status packet was read as a joint's goal position

## Symptoms

In a pre-push gate run on 2026-12-20 the physical test `MaydayRobotTests.GivenMayWithBabyLegsBehaviorController_WhenStartThenSleepThenStop_ThenSucceeds` crashed its test host. `FailFastFatalErrorHandler` ended the process from the `PeriodicScheduler` thread. The fail-fast message survived; abridged:

```text
System.ArgumentException: Angle bigger than a semicircle, got: '392973,0783691406 r'
   at Dynamixel.StepAngle.ThrowIfNotWithinSemiCircle
   at Dynamixel.StepAngle.ToSteps
   at Dynamixel.Driver.SetGoalAngles
   at RobotDomain.Motion.PeriodicallyBatchedJointDriver.SetGoalAngles
```

The rest of the test host's console output, where the bus logs each failed transfer, was lost. The fault was seen once.

## Investigation

- **The value is a register value.** `StepAngle.ToAngle` maps step `s` to `(s - 2048) / 4096` rev, so 392,973.0783691406 rev is the 32-bit value `0x5FF0D941`. The SDK assembles a 4-byte value least significant byte first, so the bytes arrived as `41 D9 F0 5F`.
- **The first three bytes are a status packet's tail.** A protocol 2.0 status packet from servo 15 with error byte 0 and the single data byte `41` is `FF FF FD 00 0F 05 00 55 00 41 D9 F0`: its CRC-16 is `0xF0D9`, sent low byte first. Among servos 1 to 18 with error byte 0, only ID 15 gives that CRC.
- **The fourth byte fits the packet before.** A read copies from index 9 of the SDK's receive buffer, so the fourth byte is index 12, one position behind the 12-byte packet, left from an earlier packet. A 13-byte packet (two data bytes) has its CRC high byte there. A load answer of 3 (0.3 %) from servo 15, `FF FF FD 00 0F 06 00 55 00 03 00 25 5F`, fits. The load was not observed: 16 load values within the register's ±1,000 give `5F`, and 3 is the one nearest 0 (the next are -68 and -132).

  | Byte | Value | What it is |
  |---|---|---|
  | 1 | `41` | The packet's one data byte: 65 °C if the packet answers a temperature read |
  | 2, 3 | `D9 F0` | The packet's CRC-16 |
  | 4 | `5F` | Fits the CRC high byte of a 2-byte answer from servo 15 read before it, such as a load of 3 |

- **Which read it was.** `PeriodicallyBatchedJointDriver.Initialize` reads, in a row from one servo and under the lock the periodic loop also takes: present position (4 bytes), velocity (4), load (2), temperature (1), goal position (4), goal position again. A 4-byte read after a 1-byte answer that follows a 2-byte answer matches only the first goal position read. The other single 1-byte read at start-up, the hardware error status in `Driver.Initialize`, is followed by writes, not by a 4-byte read. The value becomes `AngleGoal` with an arrival time in the past, so the next 20 ms tick hands it unchanged to `Driver.SetGoalAngles`, where `StepAngle.ToSteps` threw before anything was written to the servo.
- **Why the software accepted it.** As read in the Dynamixel SDK's source, its single read takes a status packet from the servo as the answer and copies four bytes from the data position, whatever the packet holds ([finding](../findings/dynamixel-sdk-single-read-accepts-any-status-packet.md)). `NativeSerialPortCommunicationBus.Read` returned the value, and `Driver.ReadAngleGoal` converted any value to an angle.
- **Not the behavior.** `BabyLegsBehaviorController` took no part: the test's first step, `MaydayRobotFactory.CreateWithBabyLegsBehaviorController`, creates and initializes every joint before it constructs the controller, and the thrown value is the register value itself, not a goal interpolated toward a posture. The group read of the present position took no part either.
- **Reproduced without the robot.** `FakeDynamixelPort` builds real status packets and keeps the receive buffer as the SDK does. With servo 15 at 65 °C and load 3, and the answer to the temperature read arriving late, `PeriodicallyBatchedJointDriverTests.GivenAnswerArrivesLateOnNativeBus_WhenInitialize_ThenJointGoalIsTheActuatorsGoalPosition` failed against the old code with the same exception text, digit for digit, through the same stack. The load 3 was chosen to fit, so the last digit matches by construction.
- **A sibling fault.** The same test's second row lets the goal position read itself go unanswered. The SDK returns 0 for a failed read, which the old code took for step 0: the goal -0.5 rev, with no error. Seen on `FakeDynamixelPort` only.
- **Not determined.** Which transfer's answer was late, and why. The bytes fit two sequences: the temperature read timed out and its answer arrived during the goal position read (drawn below), or an earlier transfer with servo 15 was late and every later read took the answer of the one before it. Servo 15, the right centre tibia, read 65 °C if the packet answers a temperature read. On the same day, in a later gate run, servo 2 answered writes with a hardware error in another physical test; whether that bears on this is not known.

## Failure Sequence (if helpful)

Observed: the goal 392,973.0783691406 rev. Decoded from it: the four bytes and their order. Read in the SDK's source: that the packet is accepted and four bytes copied. Fitted: the load 3. Hypothesis: that the temperature read timed out, and so the values the load and temperature reads returned.

```mermaid
sequenceDiagram
    participant J as Initialize of joint 15
    participant S as SDK single read
    participant A as Servo 15
    J->>S: read load, 2 bytes
    S->>A: READ
    A-->>S: status packet, 13 bytes, data 03 00
    S-->>J: 3
    J->>S: read temperature, 1 byte
    S->>A: READ
    Note over S,A: the answer does not arrive in time (hypothesis)
    S-->>J: failed, value 0
    J->>S: read goal position, 4 bytes
    S->>A: READ
    A-->>S: the temperature read's status packet, 12 bytes, data 41
    Note over S: ID matches and CRC is valid, so it is accepted<br/>4 bytes copied from the data position: 41 D9 F0 5F
    S-->>J: 0x5FF0D941, success
    Note over J: AngleGoal is 392,973 rev<br/>next tick: StepAngle.ToSteps throws, FailFast
```

The servo's own answer to the goal position read is left out: by the hypothesis it arrived later still, and nothing read it before the process ended.

## Root Cause

Two things combined, once an answer arrived late:

1. The SDK's single read accepts a status packet that is not the answer to its own request, and builds the value from bytes behind the packet's data.
2. Nothing between the SDK and the joint state questioned a position: the bus passed on any value, and the SDK's 0 for a failed read; `Driver` turned any value into an angle; `PeriodicallyBatchedJointDriver` sends the goal it read at `Initialize` straight back to the servo.

What made an answer late is not known.

## Resolution

Pull request #111, for the issue under Related Tasks:

- `CommunicationBus.Read(Id, ControlRegister)` returns `null` when the servo did not answer.
- `Driver.ReadAngle` and `ReadAngleGoal` accept only an answered read whose value is a step the servo can report, 0 to 4,095 (`StepAngle.IsStep`). They try three times, then throw `IOException`. `Driver.ReadAngles` leaves out, and logs, a group-read value that is not a step.

Verified without the robot: the reproduction fails before and passes after. On the robot the pre-push gate ran three times with the fix: it passed twice, and once failed in another physical test, `NativeSerialPortCommunicationBusTests.GivenRobotIsAttached_WhenSetTwoGoalAnglesAndSleep1sBetween_ThenCurrentPositionWithin20`, with servo 2 answering writes with a hardware error (not examined). The last run's logs hold no failed transfer and no rejected position; the earlier runs' logs were overwritten. So the handling of a late answer has not been observed on the robot.

Still open: the bus cannot tell a late status packet from the right one. A wrong answer that is a valid step passes, and so does a wrong value in the velocity, load, temperature and hardware error reads.

## Prevention

- A read from a device reports "no answer" as its own result, never as a value the device could have sent.
- Check a register value against what the register can hold at the place where it becomes a typed quantity.
- Test a bus against a double that models the wire format. A mock that returns values cannot produce a value made of another packet's bytes.
- [Decode a garbage value's bytes before guessing its source](../lessons-learned/decode-a-garbage-value-before-guessing-its-source.md).

## Related Components

[Dynamixel](../../Dynamixel/README.md), [RobotDomain/Motion](../../RobotDomain/Motion/README.md), [DynamixelTests](../../DynamixelTests/README.md), [MaydayTests](../../Mayday/MaydayTests/README.md)

## Related Tasks

[MAY-173: Need: A Dynamixel position read without a valid answer never becomes a joint's goal or measured angle](https://linear.app/mayday-robot/issue/MAY-173/need-a-dynamixel-position-read-without-a-valid-answer-never-becomes-a). Earlier crashes through the same fail-fast: [test host crash from scheduler FailFast](test-host-crash-from-scheduler-failfast.md), [step angle counts](step-angle-4094-counts.md).

## Related Decisions

[ADR 0002](../../docs/adr/0002-hardware-adapter-boundary.md)
