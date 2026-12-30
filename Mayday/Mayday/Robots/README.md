# Robots

## Overview

Builds a runnable Mayday robot: it wires the Dynamixel joints, the default
hexapod structure, a direct motion commander, a motion planner where the
behavior walks, and one behavior controller into a
`MaydayRobot` that can be started and stopped. `Program.cs` calls it at startup and
the tests in `MaydayTests` call it to drive the real robot.

## Responsibility

Assemble Mayday structures, planners, direct motion commanders, behavior, and actuator factory into a runnable robot.

Robots knows what Mayday is made of, not how it is used: it does not know
which program starts it, from where its configuration comes or how the
process runs. That is why it is a namespace of its own, apart from the composition root in `Program.cs`,
which faces the outside world.

## Public APIs

`MaydayRobotFactory` and `Base.MaydayRobot` (`Start`, `StopAsync`, `StopNow`).

## Interface

### `MaydayRobotFactory`

Creates Mayday robots, each with its own hardware connection. Class in
namespace `Mayday.Robots`. File: `MaydayRobotFactory.cs`.

Constructor: `(LegPostureByPositionMap LegPostureByPositionMap,
LegRegionsRepo legRegionsRepo, FatalErrorHandler fatalErrorHandler)`. The map
goes to every leg and the planner; the repo, where the regions of that map are
saved, to the planner; the handler goes to the joint driver and, where it
takes one, the planner and behavior. `Program.cs` passes the map it loads and
`LegRegionsFileRepo.ForDefaultMapIn` of the same directory.

Every method returns an `Eff<MaydayRobot>`. Calling the method, before the
effect runs:

1. Creates a new `CancellationTokenSource`, which the robot will own.
2. Calls `DynamixelJointFactory.Create(JointLimits.Defaults.SpeedMax, cts,
   timeProvider, fatalErrorHandler)`, which already looks up the FTDI adapter
   (see Side Effects). The driver writes that joint speed limit to every
   actuator.

Running the effect then builds, in order:

1. The serial bus and the `DynamixelJointFactory`, whose
   `PeriodicallyBatchedJointDriver` starts writing at once.
2. A `MaydayLegFactory` over that joint factory and the map, and the default
   structure from `MaydayStructureFactory.CreateDefault()`, which creates and
   initializes every joint.
3. The direct motion commander, the planner and the behavior controller in
   the table below. Each behavior gets only the interfaces it uses: the
   planner, the commander, or the structure as a read-only
   `MaydayStructureView`. Every robot builds a `TrackingMaydayMotionPlanner`,
   because a direct motion commander refuses commands unless the planner is
   idle; only sway and the keyboard behavior start it and set goals. It gets `ReachBudget.Measured`, so
   it clamps lean goals to what the default posture map covers,
   `WalkingParameters.Default`, the map, the regions repo, the joint speed
   limit `JointLimits.Defaults.SpeedMax` and a 0.5 s goal timeout. A planner
   that is never started never loads or builds its leg regions.
4. A `MaydayRobot` over the controller and the token source.

The token source belongs to the call, not to a run. Running the same effect a
second time opens the serial port again, which fails while the first robot
holds it (see Invariants), so it does not give a second robot.

| Method | Direct motion commander | Planner | Behavior controller | Called by |
|---|---|---|---|---|
| `CreateWithTerminalPostureBehaviorController(Terminal, TimeProvider)` | `DefaultMaydayDirectMotionCommander` | `TrackingMaydayMotionPlanner`, never started | `TerminalPostureBehaviorController`, reading commands from the `Terminal` and printing tip positions from the structure | Tests only |
| `CreateWithBabyLegsBehaviorController(TimeProvider)` | `StepByStepLearningMaydayDirectMotionCommander` with `InverseLegKinematicsNeuralNetwortTensorflowNetImpl` | `TrackingMaydayMotionPlanner`, never started | `BabyLegsBehaviorController` | `Main` (`Train`), tests |
| `CreateWithKeyboardBehavior(Keyboard, Screen, TimeProvider)` | None | `TrackingMaydayMotionPlanner` | `KeyboardBehaviorController`, reading keys from the `Keyboard` and drawing on the `Screen`. An overload takes the joint factory and the token source, so it also runs on echo joints | `Program.cs` (`Keyboard`), tests |
| `CreateWithSwayBehavior(TimeProvider)` | None | `TrackingMaydayMotionPlanner` | `SwayBehaviorController` | `Program.cs` (`Run`), tests |

The behaviors are described in [Mayday.Behaviors](../Behaviors/README.md).

### `MaydayRobot`

A composed robot: starts its behavior and stops it. Class in namespace
`Mayday.Robots.Base`. File: `Base/MaydayRobot.cs`.

Constructor: `(BehaviorController behaviorController, CancellationTokenSource
cancelTokenSource)`.

| Member | What it does |
|---|---|
| `Unit Start()` | Calls `behaviorController.Start()`: runs the behavior on the calling thread and returns when it ends. |
| `Task StopAsync(TimeSpan deadline)` | Stops gracefully, then hard: awaits `behaviorController.StopAsync` with a token cancelled after `deadline`, writes a warning to the console if the deadline passed first, then cancels the token source. It does not wait for `Start()` to return. |
| `void StopNow()` | Cancels the token source at once, without asking the behavior. |

`MaydayRobot` is not `IDisposable` and disposes nothing.

## Key Concepts

Concrete composition, cancellation token ownership, alternative behavior configurations.

## Dependencies

`Mayday.Behaviors` directly and its transitive domain/adapter/data-access
dependencies. The code uses `Dynamixel` (`DynamixelJointFactory`),
`Mayday.Domain` (`LegPostureByPositionMap` and the leg, structure, planner
and commander types), `RobotDomain` (`BehaviorController`, `FatalErrorHandler`), `Generic`
(`Terminal`, `Keyboard`) and `LanguageExt` (`Eff`, `Unit`). `MaydayRobotFactory.cs` has a
`using Mayday.DataAccess;` that no code uses. `Program.cs` and `MaydayTests`
use it.

## Dependency Rules

Compose concrete objects here rather than in the shared domain.

Take everything that depends on how the robot is used as a constructor or
method parameter: today the leg posture map, the `FatalErrorHandler`, the
`TimeProvider`, the `Terminal` and the `Keyboard`. Startup IO and process concerns belong in
the caller (`Program.cs`): reading files, environment variables and launch
settings, choosing the behavior, and how the process blocks and ends. The
actuator hardware is the exception today: every factory method creates the
Dynamixel joints itself through `DynamixelJointFactory.Create`, and with them
the hard-coded adapter serial number `FT2H2YMW` and the `High` process
priority their driver loop sets. So a caller cannot choose other joints,
another adapter or the normal process priority through this namespace.

## Invariants

- Each robot's `CancellationTokenSource` drives its
  `PeriodicallyBatchedJointDriver`, its behavior controller and, for the sway
  and keyboard robots, the planner's tracking loop (their controllers call
  `motionPlanner.Start(ct)`; the terminal and baby-legs robots never start
  their planner). Cancelling it ends them all: the goal writes to the servos
  end within one 20 ms period, and the behavior ends after its current step,
  which for the terminal robot means after the next input line. It is not an
  emergency stop: the robot holds its last commanded position (see
  [Mayday.Behaviors invariants](../Behaviors/README.md#invariants)).
- `StopAsync` orders the stop: graceful first, so the behavior finishes its
  step (sway clears the planner's goal) while the planner and joint loops
  still run, then hard, by cancelling the token source, even when the
  deadline passed first ([ADR 0019](../../../docs/adr/0019-behaviors-stop-gracefully.md)).
- A stopped robot cannot be restarted: the token stays cancelled, so its joint
  driver no longer writes to the servos.
- Every run of a factory effect opens the serial port again and creates a new
  joint factory. The FTDI adapter has one owner at a time, so creating a
  second robot in the same process fails while the first still holds the port.
- Nothing disposes the `DynamixelJointFactory` or its serial bus: the port
  stays open until the process ends (tracked in
  [MAY-81](https://linear.app/mayday-robot/issue/MAY-81)). If the effect fails
  after the port opened, for example while initializing a joint, the port and
  the driver loop stay alive and no robot is returned through which to stop
  them.
- A failed adapter status or port setup is an `Error` of the effect, which
  `RunUnsafe()` throws. An exception thrown by the FTDI library during the
  eager adapter lookup is not caught and escapes the factory call itself.
- The structure is always `MaydayStructureFactory.CreateDefault()`.

## Side Effects

- Calling a factory method, before its effect runs, opens the FTDI adapter
  (serial number `FT2H2YMW`), requests 1 ms latency, reads its COM port name
  and closes it again, when the adapter is plugged in and free
  (`NativeSerialPortCommunicationBus.CreateInitialized`). The latency request
  does not change the COM port's latency (a `TODO` there).
- Running the effect opens the serial port and keeps it open, and starts the
  `PeriodicallyBatchedJointDriver` loop that writes goal angles every 20 ms,
  before any joint exists. The first `PeriodicScheduler` in the process raises
  it to `ProcessPriorityClass.High`. It then initializes every joint of the
  default structure through `Driver.Initialize`, which writes the actuators'
  configuration registers and enables torque (see
  [Dynamixel](../../../Dynamixel/README.md)). The port open and baud rate are logged
  to the console.
- `CreateWithBabyLegsBehaviorController` also builds and compiles a
  TensorFlow.NET model and prints its summary to the console.
- `MaydayRobot.Start()` moves the real robot, as its behavior controller
  describes, and blocks the calling thread.

## Architectural Constraints

Treat factory methods returning `Eff<MaydayRobot>` as potentially hardware-affecting.

## Common Pitfalls

- [Physical runs](../../../knowledge/pitfalls/physical-runs.md); do not call creation just to inspect configuration.
- Creating the effect is not hardware-free: it already opens and closes the
  FTDI adapter, even when the effect is never run.

## Verification

- Run: `dotnet build Mayday\Mayday\Mayday.csproj`.
- `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Robots"`
  runs `MaydayDayRobotFactoryTests`, which calls `CreateWithSwayBehavior` and
  `CreateWithKeyboardBehavior` but never runs the returned effect, so its assertion inside `Map` never runs and
  it checks only that creating the effect does not throw. It opens the FTDI
  adapter when that is plugged in (see Side Effects).
- `MaydayTests.Integration.MaydayRobotTests`, despite its namespace, tests
  `MaydayRobotFactory` and `MaydayRobot`: it starts the terminal, baby-legs
  and sway robots on a background task, awaits `StopAsync(2 s)` after 0.5 s
  and returns without waiting for `Start()`, which ends later. Those tests are
  `PhysicalRobotFact` and move the robot: run them only after the operator
  confirms the robot, port and operating conditions. Its hardware-free tests
  stop a hand-built sway robot and the factory's keyboard robot on echo joints.
- `MaydayTests.Unit.Robots.Base.MaydayRobotTests` checks the stop order and
  `StopNow` with a mocked behavior:
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Robots"`.

## Related ADRs

[Hardware boundary](../../../docs/adr/0002-hardware-adapter-boundary.md), [behaviors stop gracefully](../../../docs/adr/0019-behaviors-stop-gracefully.md).

## Related Findings

[Current domain reference](../../../knowledge/findings/mayday-domain-hardware-reference.md).

## Related Root Causes

[Physical tests leak the serial adapter](../../../knowledge/root-causes/physical-tests-leak-the-serial-adapter.md) (why the port stays open).

## Related Lessons Learned

None recorded.

## Related Failed Attempts

None recorded.
