# Mayday

## Overview

The `Mayday/Mayday` project: the whole Mayday robot application in one
executable, like `Ellie/EllieMain` for Ellie. Each of its folders holds one
namespace (see [Folders](#folders)); this README covers the executable and its
composition root, which sit at the project root (namespace `Mayday` and the
top-level statements in `Program.cs`).

The composition root It loads the leg posture map,
reads the startup mode and starts the real robot with the behavior that mode
selects.

## Responsibility

Mayday executable startup and selection of the configured robot behavior.

## Public APIs

Executable entry point in `Program.cs`; `StartupMode` selects Run, Train or Keyboard.

## Interface

`Mayday/Mayday` is an executable: `MaydayTests.csproj` references it to test the
namespaces below, and no test uses the types at its root. Its interface is the process start, the
environment variable it reads and the launch profiles that set it.

### Startup

#### Entry point

Starts the robot and runs its behavior until the process ends. Top-level
statements in `Program.cs`. In order, it:

1. Loads `DefaultLegPostureByPositionMap.json` from `AppContext.BaseDirectory`
   with `LegPostureByPositionMapFileRepo.ForDefaultMapIn(...).Load()`, and
   creates a `MaydayRobotFactory` with that map, a
   `LegRegionsFileRepo.ForDefaultMapIn(...)` of the same directory, where the
   planner loads or saves the legs' regions of that map
   (`DefaultLegRegions.json`), and a `FailFastFatalErrorHandler`.
2. Reads `StartupMode` from the environment variable `mayday_startup_mode`.
3. Creates the robot for that mode (table below) with `TimeProvider.System`.
4. Calls `MaydayRobot.Start()` on a thread-pool task, and waits for whichever
   comes first: `Start()` ending or Ctrl+C (below).

A failure to create the robot (steps 1 to 3) is thrown with `ThrowIfFail()`.

#### Ctrl+C

The first Ctrl+C does not end the process: it starts
`MaydayRobot.StopAsync(TimeSpan.FromSeconds(2))`, which asks the behavior to
stop gracefully, waits up to 2 s, then cancels the robot's loops; the process
then exits with code 0. A second Ctrl+C during that wait calls
`MaydayRobot.StopNow()`, which cancels the loops at once. If `Start()` ends by
itself, its exception, if any, fails the process; otherwise it exits with code
0. Neither press is an emergency stop: the robot holds its last commanded
position ([ADR 0019](../../docs/adr/0019-behaviors-stop-gracefully.md)).

| Mode | Factory method | Behavior |
|---|---|---|
| `Run` | `MaydayRobotFactory.CreateWithSwayBehavior` | `SwayBehaviorController` over a `TrackingMaydayMotionPlanner`. |
| `Train` | `MaydayRobotFactory.CreateWithBabyLegsBehaviorController` | `BabyLegsBehaviorController` over a `StepByStepLearningMaydayDirectMotionCommander` with `InverseLegKinematicsNeuralNetwortTensorflowNetImpl`. |
| `Keyboard` | `MaydayRobotFactory.CreateWithKeyboardBehavior` with a `SystemKeyboard` and an `AnsiScreen` | `KeyboardBehaviorController` over a `TrackingMaydayMotionPlanner`: a person drives. Escape sits the robot down and ends the process. |

`Keyboard` needs a terminal: with its input redirected, it fails before
any hardware is touched. Start it with:

```powershell
$env:mayday_startup_mode = 'Keyboard'; dotnet run --no-launch-profile -c Release --project Mayday\Mayday
```

#### `StartupMode`

Names the behavior the executable starts. Enum in namespace `Mayday`:
`Run` (0), `Train` (1), `Keyboard` (2). File: `StartupMode.cs`.

#### `mayday_startup_mode`

The environment variable that selects the mode. Its value is parsed with
`Enum.TryParse<StartupMode>`, so it is case-sensitive and surrounding
whitespace is ignored.

| Value | Result |
|---|---|
| unset | Fails with `No startup mode specified in environment variable: mayday_startup_mode`. |
| `Run`, `Train`, `Keyboard` | Starts that mode. |
| a number | Parsed as the enum value: `0` starts `Run`, `1` starts `Train`, `2` starts `Keyboard`, any other number fails with `Invalid startup mode: <number>`. |
| comma-separated names | Combined bitwise: `Run,Train` starts `Train`. |
| anything else | Fails with `Invalid startup mode: <value>`. |

### Non-code assets

| File | What it does |
|---|---|
| `Properties/launchSettings.json` | Launch profiles `Run`, `Train` and `Keyboard`, each setting `mayday_startup_mode` to its name. |
| `appsettings.json` | Logging levels. No code reads it, and `Mayday.csproj` does not copy it to the output. |

`DefaultLegPostureByPositionMap.json` lives in [DataAccess](./DataAccess/README.md);
`Mayday.csproj` copies it to the root of the output directory, and with it to
the output directory of each referencing project.

## Folders

| Folder | Namespace | What it holds |
|---|---|---|
| [Domain](./Domain/README.md) | `Mayday.Domain` and its sub-namespaces | Hexapod structure, legs, postures, joint limits, kinematics, motion planning. |
| [Behaviors](./Behaviors/README.md) | `Mayday.Behaviors` | Behavior controllers, terminal-driven and automated. |
| [DataAccess](./DataAccess/README.md) | `Mayday.DataAccess`, `Mayday.DataAccess.Geometry` | The leg posture-by-position map file. |
| [Robots](./Robots/README.md) | `Mayday.Robots`, `Mayday.Robots.Base` | The robot factory and `MaydayRobot`. |

## Key Concepts

`mayday_startup_mode`, `DefaultLegPostureByPositionMap.json`, `MaydayRobotFactory`.

## Dependencies

`Program.cs` uses `Mayday.Robots` (`MaydayRobotFactory`, `MaydayRobot`),
`Mayday.DataAccess` (`LegPostureByPositionMapFileRepo`, `LegRegionsFileRepo`), `RobotDomain`
(`FailFastFatalErrorHandler`) and the `LanguageExt.Sys` package.
`Mayday.csproj` references the projects `Dynamixel`, `Generic` and
`RobotDomain`, and the packages its namespaces use: `LanguageExt.Sys`,
`JetBrains.Annotations`, and the TensorFlow, `Microsoft.ML` and ONNX packages
of [Domain](./Domain/README.md#dependencies).

## Dependency Rules

Own concrete startup configuration; do not move startup IO into shared domains.

### Namespace rules

The build checks the dependencies between this project's namespaces
([ADR 0016](../../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md)).
[`config.nsdepcop`](./config.nsdepcop) allows every dependency except these,
each of which fails the build with error `NSDEPCOP01` naming both namespaces
and both types:

| From | Must not use |
|---|---|
| `Mayday.Domain` and its sub-namespaces | `Mayday`, `Mayday.Behaviors`, `Mayday.DataAccess`, `Mayday.Robots`, `Dynamixel` |
| `Mayday.Behaviors` | `Mayday`, `Mayday.DataAccess`, `Mayday.Robots`, `Dynamixel` |
| `Mayday.DataAccess` and `Mayday.DataAccess.Geometry` | `Mayday`, `Mayday.Behaviors`, `Mayday.Robots` |
| `Mayday.Robots` and `Mayday.Robots.Base` | `Mayday` (the root namespace, which holds `StartupMode`) |

These are the directions the former projects' references forbade, plus three
they allowed but no code used: behavior using data access, and domain or
behavior using `Dynamixel`. Behavior reaches hardware and persistence only
through interfaces defined in the domain and wired in the composition root, as
`LegPostureByPositionMapRepo` is. The top-level statements of `Program.cs` are
not checked, and neither are `using` directives alone or XML doc `cref`s.

`scripts/Tests/NamespaceRules.Tests.ps1` fails the gate when this check is
turned off: the `NsDepCop` package reference with its analyzers, warnings as
errors in Debug and Release with `NSDEPCOP01` neither suppressed nor exempted,
an enabled config, or the denied directions above.

Fix a failing build at its cause; loosening the config is a Critical change.
These stricter rules are planned and not yet checked, because today's code
breaks them; each is added to the config in the change that fixes its last
break:

- no namespace uses its parent or another ancestor;
- a namespace uses a sibling's or child's own types, not its sub-namespaces;
- no cycles between sibling namespaces;
- a `Base` namespace uses nothing else in the project;
- `Internal` types are not used outside their namespace;
- domain uses no infrastructure.

## Invariants

The map is loaded before the mode is read, and the mode is checked before any
hardware is touched: a missing or invalid mode fails without opening the serial
port. A missing, unparsable or empty map file throws from `Load` before the
mode is read.

The map is always read from the application base directory, never from the
working directory.

Every startup failure ends the process with an unhandled exception: `Error`
values through `ThrowIfFail()`, map-loading exceptions directly. The unused
local function `PrintErrorToConsole` is not called. Planned (a `TODO` in
`CreateMaydayRobotFactory`): turn a failed map read into an `Error` instead of
an exception.

Fatal errors in the robot's periodic tasks end the process
(`FailFastFatalErrorHandler` calls `Environment.FailFast`).

## Side Effects

- Reads `DefaultLegPostureByPositionMap.json` from disk.
- A started planner reads `DefaultLegRegions.json` beside it, or, when it is
  missing or was saved for another map or build, builds the regions (about
  2 s) and writes it.
- Every mode opens the Dynamixel serial port through
  `DynamixelJointFactory.Create` and initializes every joint, which enables
  actuator torque. A port that cannot be opened fails startup.
- Every mode starts a background loop in `PeriodicallyBatchedJointDriver` that
  writes the joints' goal angles every 20 ms. The first `PeriodicScheduler`
  raises the whole process to `ProcessPriorityClass.High` and requests the
  high-resolution Windows timer (`HighResolutionWindowsTimerSetting`).
- `Run` moves the robot: it sits, stands wide, then sways on a periodic
  schedule, stepping as it turns and shifts slightly around where it stood
  up and changes its stance width. `Train` sets the neutral posture, then kicks the legs in a loop.
- The behavior runs until Ctrl+C or until `Start()` ends. Nothing disposes the
  joint factory, so the port stays open until the process ends.
- `Keyboard` stands the robot up, then moves it as the keys say.
- `Train` builds and compiles a TensorFlow.NET model and prints its summary to
  the console.
- `FailFastFatalErrorHandler` writes the exception to the console before
  ending the process.

## Architectural Constraints

Starting the executable can open a port and move real actuators.

## Common Pitfalls

- [Physical runs](../../knowledge/pitfalls/physical-runs.md); verify environment and map before execution.
- A numeric `mayday_startup_mode` such as `0`, or `Run,Train`, is accepted,
  and a lower-case `run` is not.

## Verification

- Run: `dotnet build Mayday\Mayday\Mayday.csproj`. No hardware-free test covers
  `Program.cs` or `StartupMode`.
- The factory methods `Program.cs` calls have tests in `MaydayTests`.
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Robots"`
  calls `CreateWithSwayBehavior` but never runs the returned effect, so it
  checks little. It does not move the robot or open the serial port, but it is
  not hardware-free: building the effect already opens the FTDI adapter (serial
  number `FT2H2YMW`), asks it for 1 ms latency and closes it again, when the
  adapter is plugged in. `MaydayTests.Integration.MaydayRobotTests`,
  despite its namespace, tests `MaydayRobotFactory` and `MaydayRobot`; its
  tests are `PhysicalRobotFact` and move the robot.
- Running `Mayday/Mayday` itself moves the robot: run it only after the operator
  confirms the robot, port and operating conditions.

## Related ADRs

[Hardware boundary](../../docs/adr/0002-hardware-adapter-boundary.md), [Test tiers](../../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md), [Namespace directions checked by the build](../../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md).

## Related Findings

None recorded.

## Related Root Causes

[Empty leg posture map](../../knowledge/root-causes/empty-leg-posture-map.md) (why `Load` rejects an empty map).

## Related Lessons Learned

None recorded.

## Related Failed Attempts

None recorded.
