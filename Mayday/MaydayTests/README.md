# MaydayTests

## Overview

The test project of [Mayday/Mayday](../Mayday/README.md), the hexapod's
application: its domain, behaviors, data access and robot factories. It
references `Mayday/Mayday` and [TestSupport](../../TestSupport/README.md). The
conventions are in [TestSupport/CLAUDE.md](../../TestSupport/CLAUDE.md).

## Subdirectories & System Boundaries

| Folder | What it holds | Tiers |
|---|---|---|
| [Unit/Base](./Unit/Base/README.md) | The `TestObjectMother` marker interface and the `FakeJoint` test double. | no tests |
| [Unit/Domain](./Unit/Domain/README.md) | `DefaultMaydayStructure`, `MaydayLeg`, posture maps, `Thorax` and `ViewedFrom`, `Stance`, `ReachBudget`. | hardware-free |
| [Unit/Domain/MotionPlanning/Internal/Gait](./Unit/Domain/MotionPlanning/Internal/Gait/README.md) | The walking core's building blocks. | hardware-free |
| [Unit/Behaviors/Internal](./Unit/Behaviors/Internal/README.md) | `SwayStep` and `SwayGoals`: the sway's random leans, body poses and stance widths, its twist toward the body pose, and when it draws a new target. | hardware-free |
| [Unit/DataAccess](./Unit/DataAccess/README.md) | `LegPostureByPositionMapFileRepo` with the JSON maps in `TestData`. | hardware-free, one skipped `Tier=Manual` rebuilder |
| [Unit/Robots](./Unit/Robots/README.md) | `MaydayRobotFactory.CreateWithSwayBehavior`. | not physical, but opens the FTDI adapter when plugged in |
| [Unit/Robots/Base](./Unit/Robots/Base/README.md) | `MaydayRobot`'s stop order and `StopNow`, with a mocked behavior. | hardware-free |
| [Integration/Behaviors](./Integration/Behaviors/README.md) | Each behavior controller on echo, with the sway and baby-legs graceful stops; the sway's goals through the planner on echo; the manual sway test. | hardware-free, `Tier=Manual` |
| [Integration](./Integration/README.md) | `MaydayLegTests` and the start and stop of the sway robot on the real robot; the sway robot's graceful stop on echo; each servo's rotation direction against the model. | `Tier=Physical`, `Tier=Manual`, one hardware-free |
| [Integration/Base](./Integration/Base/README.md) | `ConnectedMayday`: the real robot for a physical test; `JointTracking`: measured against commanded joint angles. | no tests |
| [Integration/Domain](./Integration/Domain/README.md) | Lean, tip moves and link transforms of an echo `DefaultMaydayStructure`; the manual tips-forward test. | hardware-free, `Tier=Manual` |
| [Integration/Domain/MotionPlanning](./Integration/Domain/MotionPlanning/README.md) | Measures and guards `ReachBudget.Measured` against the default posture map; the planner's goal clamp; the manual tilt and turn tests and their echo twins; standing up, stepping in place and sitting down on the robot and on echo. | hardware-free, `Tier=Physical`, `Tier=Manual` |
| [Integration/Domain/MotionPlanning/Internal/Gait](./Integration/Domain/MotionPlanning/Internal/Gait/README.md) | Guards the soft-region travel of each leg on the default posture map; measures a swing's peak joint speeds. | hardware-free |
| [Integration/Domain/MotionPlanning/Base](./Integration/Domain/MotionPlanning/Base/README.md) | `ReachSweep`: which legs a motion leaves uncovered by the default map. | no tests |
| [Integration/Domain/Base](./Integration/Domain/Base/README.md) | `TestObjectMother`: neutral and default posture maps, echo structures and legs. | no tests |
| [Integration/Robots/Base](./Integration/Robots/Base/README.md) | `TestObjectMother.MaydayRobotFactory`, the real hardware factory. | no tests |

## Dependencies

`Mayday/Mayday` (and through it `Dynamixel`, `RobotDomain` and `Generic`),
`TestSupport`; the packages of `TestSupport/TestProject.props`.

## Invariants

- Hardware-free tests that place tips use the default posture map, not the
  neutral one (see [Integration/Domain/Base](./Integration/Domain/Base/README.md)).
- `MaydayRobotTests` never releases the serial adapter, so the pre-push gate
  runs each physical test method in its own process
  ([MAY-81: Need: Mayday physical tests release the robot's port, so they all pass in one test process](https://linear.app/mayday-robot/issue/MAY-81)).
- Do not treat a passing skipped physical test as evidence of real-hardware
  behavior.

## Side Effects

- Physical and manual tests open the FTDI adapter (serial number `FT2H2YMW`)
  and its COM port, enable torque and move the robot; manual tests open a
  PowerShell prompt window.
- Building any `MaydayRobotFactory` robot effect opens and closes the FTDI
  adapter when it is plugged in, even when the effect is never run.
- Any test that uses `PeriodicScheduler` sets the whole test process to high
  priority and 1 ms Windows timer resolution.
- `Unit/DataAccess/TestData/*.json` are copied to the output directory and
  read from there; `DefaultLegPostureByPositionMap.json` comes from
  `Mayday/Mayday/DataAccess`.

## Verification

- Without moving the robot (still reaches the FTDI adapter, see above):
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "Tier!=Physical&Tier!=Manual&Quarantine!=true"`,
  or `scripts\gate.ps1`, which also forces the robot to not clear-to-move.
- Physical and manual runs move the robot: only after the operator confirms
  the robot, port and operating conditions.

## Common Pitfalls

[Physical runs](../../knowledge/pitfalls/physical-runs.md), [posture map silent fallback](../../knowledge/pitfalls/posture-map-silent-fallback.md).

## Related Findings

[The slowest 5% of tests take 95% of the test time](../../knowledge/findings/slowest-tests-take-most-test-time.md), almost all of them here.

## Related ADRs

[Local gate](../../docs/adr/0006-run-quality-gates-locally.md), [test tiers](../../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md), [projects are deployment units](../../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md).

## Related Root Causes

[Physical tests leak the serial adapter](../../knowledge/root-causes/physical-tests-leak-the-serial-adapter.md), [tip position test used the neutral map](../../knowledge/root-causes/tip-position-test-used-neutral-map.md), [rear femur hits the body](../../knowledge/root-causes/rear-femur-hits-body.md), [empty leg posture map](../../knowledge/root-causes/empty-leg-posture-map.md), [parallel tests stalled a real-clock test](../../knowledge/root-causes/real-clock-test-stalled-by-parallel-tests.md) (why `WallClockCollection` exists), [late status packet read as a goal position](../../knowledge/root-causes/late-status-packet-read-as-goal-position.md) (a crash of a physical test at start-up), [parallel tests each built the leg regions](../../knowledge/root-causes/concurrent-leg-regions-builds.md).
