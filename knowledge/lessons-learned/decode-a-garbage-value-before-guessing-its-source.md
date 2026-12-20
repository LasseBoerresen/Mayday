# Decode a garbage value's bytes before guessing its source

## Situation

A physical test crashed its test host because a joint's goal was 392,973.0783691406 rev ([root cause](../root-causes/late-status-packet-read-as-goal-position.md)). The task that asked for the diagnosis came with a hypothesis: a garbled group read of the present position put a garbage angle into the joint-state cache, and the tip kicks of `BabyLegsBehaviorController` turned it into a goal.

## Observation

The hypothesis named the wrong read and the wrong writer of the goal, and the value itself pointed away from both before the group read or the behavior was examined:

- Converted back through `StepAngle`, the angle is the register value `0x5FF0D941`. An angle that maps to a whole 32-bit number was read from a register and sent on untouched, not computed or interpolated.
- In the order the bytes arrive, `41 D9 F0 5F`, the next two after the first are the CRC-16 of a protocol 2.0 status packet from servo 15 carrying the one byte `41`. So the value named its servo and the fault: a 4-byte read that ran past a 1-byte answer, which at 65 °C fits a temperature.
- Matched against the code's read order, a 4-byte read after a 1-byte answer is the goal position read in `PeriodicallyBatchedJointDriver.Initialize`, which named the method. The last byte fits a 2-byte answer read before the temperature, such as a small load; it is consistent with that order, not proof of it.

That took a CRC routine, the packet layout, the register sizes and the order of the reads, not the robot. The hypothesis would have led to the group read and the behavior controller, neither of which took part.

## Recommendation

When a device hands back an impossible value, decode it before forming a hypothesis about the code:

1. Convert it back to the raw register value and write it in hex.
2. Split it into bytes in the order they arrive on the wire.
3. Compare the bytes with the protocol's packet layout: data of another register, checksum, header, length, and what an earlier packet would leave behind. Say which bytes match exactly and which only fit a chosen value.

Then reproduce it on a test double that models the wire format (`FakeDynamixelPort` builds real status packets), so the reproduction gives the same value and not merely a wrong one.

## Related Components

[Dynamixel](../../Dynamixel/README.md), [DynamixelTests](../../DynamixelTests/README.md)

## Related Tasks

[MAY-173: Need: A Dynamixel position read without a valid answer never becomes a joint's goal or measured angle](https://linear.app/mayday-robot/issue/MAY-173/need-a-dynamixel-position-read-without-a-valid-answer-never-becomes-a), pull request #111.
