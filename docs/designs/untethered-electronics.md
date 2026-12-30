# Mayday electronics upgrade: untethered on Linux

* **Author:** LB, with Claude
* **Date:** 2026-12-18; published 2026-12-19
* **Status:** Brainstorm brief, after one Goldfish review (6 lenses: 10 Blocker, 34 Major, 16 Nit findings). Not a formal design: each project's ADR issues turn its decisions into ADRs. Kept as the record of why the plan looks as it does; it is not updated as the work moves on.
* **Initiative:** [Mayday lives untethered in the home](https://linear.app/mayday-robot/initiative/mayday-lives-untethered-in-the-home-7870ad295ecc)
* **Vision:** [Lives in the home like a pet](https://github.com/LasseBoerresen/Mayday/blob/master/Mayday/VISION.md#lives-in-the-home-like-a-pet), [Senses its surroundings](https://github.com/LasseBoerresen/Mayday/blob/master/Mayday/VISION.md#senses-its-surroundings)

## Overview

Mayday is an 18-servo hexapod (Dynamixel XL430, 1.8 kg) driven from the owner's Windows PC through a U2D2 USB cable and powered by a 12 V 5 A supply that is too small. The servos reset on large, fast moves, probably because the voltage drops.

The upgrade has two parts:

1. **Now:** a stronger power supply and split power feeds (revision B, designed in [MAY-124](https://linear.app/mayday-robot/issue/MAY-124)) to stop the voltage drop.
2. **Then:** buy the hardware for a decade in one go, and integrate it in steps, until Mayday runs on its own computer and battery, charges on a nest, and runs its physical tests on board before every push.

The hardware chosen:

| Part | Choice | Why |
|---|---|---|
| Stop-gap supply | Cincon 12 V 16.67 A, 200 W desktop adapter (TRH220A120, or the medical TR220MA120), 4-pin DIN plug replaced by an XT60 | 3.3 times today's current; exact revision B parts are in [MAY-124](https://linear.app/mayday-robot/issue/MAY-124) |
| Computer | NVIDIA Jetson Orin Nano Super developer kit (8 GB, 67 TOPS, $399, Wi-Fi and Bluetooth included, 100 × 79 mm) | Runs neural nets for perception, gait and speech. The carrier also takes an Orin NX 16 GB module later. Fits the current body |
| OS and middleware | JetPack 7.2 (Ubuntu 24.04, CUDA 13), ROS 2 Jazzy | NVIDIA brought Orin onto JetPack 7.2; NVIDIA recommends Jazzy on it |
| Depth camera | Orbbec Gemini 335 ($264) | Global-shutter stereo pair usable as clean grayscale images for feature tracking, color camera, built-in IMU, depth from 0.10 m, under 3 W, ROS 2 wrapper |
| Microphones | 4-mic USB array with on-chip direction finding and echo cancelling (ReSpeaker XVF3800 class) | Turn toward sounds first; speech and a speaker later |
| Battery | 3S1P 18650, about 31 Wh charged to full, BMS for 40 A peaks | From PR #58's earlier draft; the owner accepts the runtime |
| Charger | TI BQ25798, configured by the Jetson over I²C | Charge voltage set in software, takes 3.6–24 V input, two inputs, powers the computer from the input when docked, measures voltages and currents |
| Computer power | Pololu U3V70A boost regulator to the carrier's input voltage | Holds the computer steady while the pack sags from 12.6 V to 9 V under servo peaks |
| Nest | Contact charging: gold pads on the belly, gold spring pins in a funnel, a detect pin with a 10 kΩ resistor, pins powered only when the robot is detected | Simpler, more efficient and stronger than wireless; wireless stays possible later on the same input |

Rough cost: about 9,800–10,100 DKK before contingency; the owner set the budget at up to about 20,000 DKK.

## Analysis

### What held up

All six reviewers accept buying the hardware in one go, the Jetson as the computer, ROS 2 for drivers and visualization only, a regulated computer rail, and a nest that powers its pins only after it detects the robot.

### Main objections

**1. Buying once does not mean building once.** Integrating a new computer, a Linux port, a remote gate, a power tree, a nest, sensors and ROS interop as one revision means that if one part fails, nothing works, and every fault arrives at once. The reviewers propose building in steps, each with its own hardware tag: B power fix, C computer in the body on plug-in power, D battery and power tree, E nest, F pressure sensors. This also swaps the C and D of PR #58's earlier draft, because the BQ25798 needs the computer to configure it.

**2. Walking is Mayday's top gap, and only the stop-gap is on that path.** Walking work should run in parallel from the start, and the project should say why perception hardware comes now.

**3. Power safety when Linux is down.**
- The breaker sits in front of everything, so every manual stop hard-cuts Linux and its SSD. The vision asks for a stop anyone can use at once. Proposed: a hardware pushbutton that cuts motor power only, which the Jetson cannot override; the motor switch defaults to off while the Jetson boots or crashes; the breaker stays as main fuse.
- Without the Jetson, the BQ25798 falls back to its power-on defaults, probably 12.6 V for 3S. Proposed: a pull-up that keeps charging disabled until the Jetson has written the configuration, and a deliberate watchdog policy.
- Nothing measures the servo current, so there is no state of charge, no "go to the nest when low" and no clean shutdown. Proposed: a shunt monitor (INA228 class) on the pack lead, read by the Jetson; it also replaces the watt meter.
- The 5 A fuse on the computer rail is too small for about 4.7 A worst case at 9 V; size it near 7.5 A. The rating of the charger's internal battery switch, which carries the whole computer load off the nest, is still unknown.
- The camera's IMU is off when the camera is off, so it cannot wake Mayday on a nudge. Proposed: a small I²C IMU on the Jetson.

**4. Measure before buying the power parts.** The reset cause is suspected, not measured, and walking power is unknown because Mayday cannot walk. The stop-gap milestone should log minimum `PresentInputVoltage` and servo resets before and after, and record standing, sway and fast-move power. The battery runtime test uses a stand-in workload, such as 10 minutes of sway and steps with the camera on.

**5. Moving the physical tests onto the robot is a project of its own.**
- Moving the U2D2 to the Jetson blocks every push until the remote gate works, because `--no-verify` is banned. One cutover issue: merge the remote gate while the U2D2 is still on the PC, move the cable, prove it with a push.
- The clear-to-move flag means "the robot next to me is placed safely". Untethered, a push could drive Mayday on its nest or in another room. An ADR amending ADR 0011 must say the flag stays on Windows and is forwarded per run, and add robot-state preconditions (pose or place, motor switch on, battery above a threshold or on plug-in power).
- Coverage from robot runs would come back empty: `scripts/coverage.ps1` drops source paths outside the Windows checkout. Needs path mapping and an ADR 0018 amendment.

**6. The code is Windows-only in three places** (found by the codebase reviewer, not in the original concept):
- `RobotDomain/Time/HighResolutionWindowsTimerSetting.cs` calls `winmm.dll` and `ntdll.dll`, and `PeriodicScheduler.cs` touches it from its static constructor (and raises process priority), which fails on Linux.
- `Dynamixel/NativeSerialPortCommunicationBus.cs` finds the U2D2 through the FTDI D2XX library and a COM port. On Linux: a udev rule giving a stable `/dev/serial/by-id/` name, a 1 ms latency timer (`/sys/bus/usb-serial/devices/<tty>/latency_timer`) and dialout membership. On Windows, `FtdiLatencyTimer` already sets the 1 ms.
- `Dynamixel/LowLevelCommunicationBusNativeInterop.cs` hard-codes the Windows `.dll` path.

Also: `bool` returns from the C SDK need one-byte marshalling, and the 2 ms packet timeout against Linux's 16 ms default latency would make every group read fail without an error. All of this can be fixed and tested on Windows and WSL before the hardware arrives.

**7. "C# joins ROS 2 through rcl" is much more work than it sounds.** rcl alone moves no messages; every message type needs generated structures and marshalling. Options: existing bindings (ros2_dotnet, ros2cs; check Jazzy and arm64), a thin bridge for a few message types, or C# writing MCAP and speaking the Foxglove protocol directly. Several reviewers would wait until the first C# feature needs ROS data, and spike first. It stays legitimate playground work (purpose 2), as its own milestone.

**8. The ADR 0022 in PR #58's earlier draft is overtaken.** This concept replaces its charger, its charger position, the breaker as motor switch, the wireless nest and the revision order. Settle PR #58 before writing new ADRs or Linear issues. (Resolved: PR #58 now holds only the built revision A and ADRs 0020–0021.)

**9. The budget has no margin.** It leaves out the shunt, the wake IMU, spare cells, connectors, reprints, nest mechanics, shipping and duty. Carry 15–20 % contingency and decide what slips first.

### Facts checked after the review

- JetPack 7.2 does support Orin (Jetson Linux 39.2, Ubuntu 24.04), and NVIDIA recommends Jazzy on it. Some reviewers recalled otherwise; the Orbbec SDK on that exact combination is still unchecked.
- The Cincon supply's datasheet: 12 V ±2 %, 16.67 A, 4-pin DIN plug with pins 1 and 2 positive and pins 3 and 4 negative, 950 mm of 16 AWG, over-voltage latch at 13.5 V. One distributor lists the medical TR220MA120 as discontinued.

## Goals vs. Non-Goals

* **In-Scope Goals:**
  * Stable servo power now: no resets from voltage drop, measured.
  * Mayday runs on board: Jetson, Ubuntu, the C# control software on linux-arm64.
  * Physical tests run on the robot before every push, triggered from the Windows gate, with coverage.
  * Battery power with a measured state of charge, a hardware motor stop, and a clean low-battery shutdown.
  * Charging on a nest when placed on it, with pins live only when the robot is detected.
  * Camera, IMU and microphones running under ROS 2, with live view in Foxglove and recordings replayed on the PC.
  * A plug-in power mode for development.
* **Out-of-Scope Non-Goals:**
  * Walking itself (its own project, run in parallel).
  * Autonomous docking, sparse hierarchical SLAM, speech, speaker, foot and belly pressure sensors: later projects.
  * Tuning the joint velocity limit: it is the actuators' own top speed (1 rev/s), lowered only if resets return.
  * Ellie.
  * A custom power PCB in the first pass, unless no usable BQ25798 board exists.

## Alternatives Weighed

* **Jetson Orin NX 16 GB now:** about 8,000 DKK and twice the idle power; the dev kit carrier accepts it later.
* **Seeed reComputer Mini carrier:** carrier discontinued; Super mode not confirmed.
* **Connect Tech Hadron carrier:** about $412 for the carrier alone, 14-week lead times, Wi-Fi card separate. The dev kit fits the body.
* **Raspberry Pi 5 with an AI accelerator:** set aside by reviewers; no CUDA for learned control and speech.
* **Orbbec Gemini 336:** its IR-pass filter blocks the visible light that makes the stereo pair usable for feature tracking indoors.
* **Intel RealSense D435i:** twice the price of the Gemini 335.
* **OAK-D Pro:** runs neural nets on the camera, which matters less with a Jetson.
* **Wireless charging now:** 12 V receivers cannot charge a 3S pack without a buck-boost charger, deliver 24–48 W, need 3–10 mm alignment and waste more as heat. Kept as a later option on the same input.
* **IP2369 standalone charger (PR #58's earlier draft):** no official datasheet, 4.1 V set by a resistor value from a third-party summary. The reviewers argued that a standalone 4.1 V module plus a shunt is safe by default, while the BQ25798 depends on the Jetson; the owner chose the BQ25798, since a full charge is acceptable and the Jetson arrives with the battery.
* **A 12 V supply wired straight to the servo bus beside the battery:** would charge the pack without control.
* **Pressure sensors in this iteration:** wanted, but deferred; contact estimate from servo load first.
* **One big revision:** see objection 1.
* **Dense SLAM map:** the owner's SLAM keeps only a sparse hierarchy (rooms, connections, rough object and nest positions) and a decimated local surface near the feet.

## Key Decisions & Staging for Next Steps

**Decided by the owner:**
- Buy the hardware in one go; software capabilities grow in small steps. No vision change: walking is being built in a parallel session, so this work addresses the other gaps.
- Jetson Orin Nano Super dev kit, Gemini 335, 4-mic array, 31 Wh pack, contact nest, Ubuntu 24.04, ROS 2 Jazzy.
- Revision B uses the Cincon 12 V 16.67 A supply now.
- Physical tests run on the robot before every push. Preconditions: on a stand or sitting, motors on, on plug-in power or above 30 % charge; otherwise the push fails with instructions.
- Pressure sensors in a later milestone.
- PR #58 is inspiration, not a decision record: it keeps ADRs 0020–0021 and drops ADR 0022. This brief wins where they differ.
- The hardware README describes only the built revision. Earlier revisions are read from git at their `mayday-hw-<letter>` tags; planned revisions live in Linear until they are built.
- A small motors-only stop button on the outside of the body (for example under the tail), wired in hardware; the breaker stays as main fuse.
- Charger: BQ25798. Charge to full (4.2 V per cell, the simple default). Set 4.1 V in software only if it costs nothing; no extra hardware or logic to enforce it.
- Development power: a 20 V supply on the charger's second input with the pack fitted. No battery-substitute mode is designed for now.
- Code becomes platform-independent by design: configured port name instead of the FTDI D2XX lookup, native libraries per runtime under `runtimes/<rid>/native`, a scheduler that does not depend on Windows timer resolution, gate scripts on PowerShell 7. First Linux target: Ubuntu 24.04 on the owner's laptop with the U2D2 plugged in, then the Jetson.
- C# talks to ROS 2 through a thin C++ shim on rclcpp with a flat C API, called from a new adapter project; started when the first C# feature needs ROS data.
- Linear: one initiative with eight projects and six later ones (below).
- Budget up to about 20,000 DKK.

**Staging, as created in Linear on 2026-12-18:**

| Project | Milestones | Depends on |
|---|---|---|
| [Mayday's servos have stable power](https://linear.app/mayday-robot/project/maydays-servos-have-stable-power-0f14bb354097) | Revision B built and measured | none |
| [Mayday's code runs on any OS](https://linear.app/mayday-robot/project/maydays-code-runs-on-any-os-3ddf9fc534bf) | The same code drives Mayday from Windows and Ubuntu | none |
| [Mayday runs on its onboard computer](https://linear.app/mayday-robot/project/mayday-runs-on-its-onboard-computer-aad1b5071ae5) | Parts checked and ordered; the Jetson on the bench; revision C in the body | stable power (before ordering power parts), any-OS code |
| [Mayday's physical tests run on board before every push](https://linear.app/mayday-robot/project/maydays-physical-tests-run-on-board-before-every-push-8d632bad5e15) | The gate runs physical tests on the robot | the Jetson on the bench |
| [Mayday runs on its battery](https://linear.app/mayday-robot/project/mayday-runs-on-its-battery-10349d97fc01) | The power tree on the bench; revision D, untethered | onboard computer |
| [Mayday's camera, IMU and microphones show live on the PC](https://linear.app/mayday-robot/project/maydays-camera-imu-and-microphones-show-live-on-the-pc-824b5295c603) | Sensors in ROS 2, live and recorded | the Jetson on the bench |
| [Mayday's C# code talks to ROS 2](https://linear.app/mayday-robot/project/maydays-c-code-talks-to-ros-2-67f229522ce4) | Joint states and frames from C# | sensors; starts when a C# feature needs ROS data |
| [Mayday charges on its nest](https://linear.app/mayday-robot/project/mayday-charges-on-its-nest-f28af8b809f0) | Revision E, the nest | battery |

*Later projects, in the same initiative:* turning toward sounds; finding the nest and docking alone; foot and belly pressure (contact from servo load first, revision F later); sounds and speech; sparse hierarchical SLAM; recorded sessions as hardware-free tests.

**ADRs needed:** power architecture and charging (in place of the dropped draft ADR 0022); docking interface; onboard Linux computer and runtime; ROS 2 at the edges and the C# seam; ADR 0011 amendment (remote physical gate); ADR 0018 amendment (remote coverage); possibly firmware in the repo.

**Still open (decide when the issue starts):**
- Manual tests (`[ManualRobotFact]`) from the robot: a remote answer channel, or keep them run from the PC.
- Nest detection: a microcontroller (a second firmware codebase that needs a test policy), or an eFuse with a detect circuit and no firmware.
- Agent permissions: ask rules for SSH commands in `.claude/settings.json` when SSH arrives (owner's decision).
- Orin NX 16 GB instead of the Orin Nano Super, now that the budget allows it (current choice: Nano, NX later on the same carrier if needed).
