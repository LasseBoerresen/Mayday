# The Dynamixel SDK takes any status packet from a servo as the answer to a single read

## Description

How the Dynamixel SDK's C library handles the answer to a transfer, read in its source at tag 4.0.2 (`c/src/dynamixel_sdk/`), and what that costs on the robot. The functions named are the protocol 2.0 ones behind the calls `NativeSerialPortCommunicationBus` makes. A servo here is a Dynamixel actuator.

**Single transfers** (`readTxRx2`, `writeTxRx2`, `txRxPacket2`, `rxPacket2`):

1. **The answer is matched by ID at most.** `rxPacket2` accepts any status packet with a valid CRC. `txRxPacket2` compares its ID with the request's, and on a mismatch receives one more packet, which it accepts whatever its ID. Nothing ties the packet to the request's instruction, register or length; a status packet carries none of them.
2. **A read copies the requested number of bytes, not the received number.** `readTxRx2` copies as many bytes as the register has from the packet's data position (index 9 of the receive buffer). The packet's own length is used to receive it and check its CRC, and is never compared with the requested length.
3. **The receive buffer is reused and never zeroed.** Every transfer reallocates the same buffer: a read to 1,024 bytes, a write or reboot to 11, a ping to 14. Between reads in a row, the bytes of an earlier, longer packet stay behind a shorter one, so a read answered by a shorter packet returns that packet's data, then its CRC, then bytes of earlier packets, and reports success. After a write, reboot or ping, the bytes beyond 11 (14) are not guaranteed to survive.
4. **A failed read returns 0.** `read1ByteTxRx2`, `read2ByteTxRx2` and `read4ByteTxRx2` return the value only on success and 0 otherwise. Only the communication result tells a failed read from a register that holds 0.
5. **The receive side is purged before each transmit.** `txPacket2` calls `clearPort`, on Windows `PurgeComm` with `PURGE_RXABORT | PURGE_RXCLEAR`. A late answer already in the PC's input buffer is thrown away at the next transmit. One that reaches it while the next transfer with that servo waits for its answer is taken for that answer; one that arrives while a transfer with another servo waits takes the mismatch path of point 1.
6. **The timeout is fixed by the SDK.** Every transfer that waits for an answer sets it to `bytes × time per byte + 2 × 16 ms + 2 ms`, with the 16 ms compiled in as the USB adapter's assumed latency timer. At 4,000,000 bit/s that is 34 ms for a single transfer, and 34.7 ms as one deadline for a group read of 18 positions. The 2 ms that `NativeSerialPortCommunicationBus.CreateInitialized` sets with `setPacketTimeoutMSec` is overwritten by the next such transfer and has no effect.

**Group reads** (`groupSyncReadRxPacket`):

7. **Answers are assigned by arrival order.** The packet's ID is not compared with the servo it is stored for, and its error byte is not looked at.
8. **One failed receive makes the whole group unavailable.** `groupSyncReadIsAvailable` then returns false for every servo, also for those already received.

**On the robot:**

9. **How long a transfer takes is set by the USB adapter's latency timer.** At Windows' default of 16 ms, a single transfer that waits for an answer took 16 to 17 ms, inferred from tick overruns. Starting one joint makes 16 of them, which put the start-up of 18 joints at about 4.9 s (computed from the ticks, not timed as a whole). At 1 ms, which `FtdiLatencyTimer` sets since 2026-12-30, a single read takes 1.0 ms and a group read of all 18 servos 2.0 ms (medians, timed directly).

## Why It Matters

- A wrong answer comes back as a successful read. It caused the [crash of 2026-12-20](../root-causes/late-status-packet-read-as-goal-position.md), where a temperature answer was read as a goal position of 392,973 rev.
- `Driver` rejects such a value only where it is a position outside steps 0 to 4,095. A wrong answer that is a valid step, and a wrong value in any other register, pass unnoticed.
- A group read can store one servo's position under another whenever the packets do not arrive one per servo in order: a late answer to an earlier single read arrives first, or an answer is missing and a stray packet fills the count. All such values are valid steps. This follows from the source; it has not been observed.
- Start-up time is set by the time per transfer. With the latency timer at 16 ms, a single transfer made beside the 20 ms loop takes most of a tick; at 1 ms it takes about a twentieth.
- `FakeDynamixelPort` models points 2 to 4 and, of point 1, that a single transfer takes the servo's next status packet whatever it answers. It does not model the ID mismatch path, the purge, the buffer shrinking at a write, or group reads built from packets: after `AnswerLate`, the late packet waits for the next single transfer with that servo, also across transfers with other servos and group reads, and every later single transfer with that servo reads the answer of the one before it. That is the longest shift the robot could see.

## Evidence

- **SDK source.** Two readers independently read `protocol2_packet_handler.c`, `packet_handler.c`, `port_handler.c`, `port_handler_windows.c` and `group_sync_read.c` on 2026-12-20, at tag 4.0.2 of `ROBOTIS-GIT/DynamixelSDK` (one read two of the files on `master`, whose text hashes equal the tag's). One reader found `protocol2_packet_handler.c`, `group_sync_read.c` and `port_handler_windows.c` identical at tag 3.7.31, by hash of the raw text; the interop class's remarks name 3.8.4, between the two. The bundled `Lib/dxl_x64_c_4_0_2.dll` was not inspected; that it was built from this source unchanged is assumed from its name.
- **Points 1 to 3 on the robot, in part.** The crash value decodes to a status packet's data byte and its CRC (points 1 and 2); its last byte fits a byte left from the packet before (point 3, one byte). Point 4, the ID mismatch path of point 1, and points 5 to 8 are read in the source only.
- **Point 5, in part.** That `PurgeComm` runs is read in the source. That an answer can still arrive after it is inferred from the crash, not observed. What holds an answer back is not known.
- **Point 9, at 16 ms.** `PeriodicScheduler` logs by how much a tick overran its 20 ms. In the physical tests of the last gate run of 2026-12-20 (20:52), the tick that waits for one joint's start-up overran by 252 ms, so it lasted 272 ms, within 0.3 ms for joints 6 to 18 in four test processes; joints 1 to 5 took 262 to 273 ms. That tick holds the joint's 16 single transfers and one group read: 16.0 ms each if the group read costs one answer's wait, 17.0 ms if it costs nothing. A start-up with a servo reboot gave 16.1 to 17.0 ms the same way. Three other gate runs that day give the same 272 ms with single ticks off by up to 16 ms; one process at 14:32 took 280 to 574 ms per joint with no failed transfer logged, probably on a loaded machine. After start-up, two of the last run's four processes logged one overrun each, of about 9 ms. No single transfer was timed directly at 16 ms.
- **Point 9, at 1 ms.** On 2026-12-30 the adapter's `LatencyTimer` in the Windows registry read 16, and 1 after `FtdiLatencyTimer` had set it and restarted the adapter. A read-only program then timed the robot's bus on a quiet PC: 500 single reads of `PresentPosition` had a median of 1.00 ms and a 99th percentile of 1.08 ms; 5,000 group reads of 18 servos had medians of 2.00 to 2.04 ms, and none failed. In a gate run the same day, the longest start-up overrun of a 20 ms tick was 7 ms, against 252 ms before.
- **The cause of the 16 ms is confirmed** by that change: only the latency timer differed. The FTDI library's `SetLatency`, which the bus called before, did not help, because its setting is lost when the library closes the device, before the COM port opens.

## Recommendation

- Treat a single read's value as trustworthy only as far as it is checked: `Driver` checks positions, nothing checks the rest.
- Nothing in a status packet names the request it answers, so the bus can only narrow the gap: parse the packet itself over the SDK's raw port functions (`writePort`, `readPort`) and reject one whose length does not fit the register, or wait out and discard late answers after a failed transfer. A late answer of the same length still passes either way. The SDK's split `readTx` and `readRx` calls copy like the single read and do not help. Neither option is built.
- Keep the adapter's latency timer at 1 ms. `CreateInitialized` checks it each time it opens the bus; see [Dynamixel](../../Dynamixel/README.md), Common Pitfalls.
- Do not rely on `setPacketTimeoutMSec` to shorten a transfer's timeout.

## Related Components

[Dynamixel](../../Dynamixel/README.md), [DynamixelTests](../../DynamixelTests/README.md)

## Related Decisions

[ADR 0002](../../docs/adr/0002-hardware-adapter-boundary.md)
