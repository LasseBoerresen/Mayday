# RobotDomainTests

## Overview

The test project of the shared foundation `RobotDomain`
([production README](../RobotDomain/README.md)), one folder under `Unit` per
production namespace. It references only `RobotDomain` and
[TestSupport](../TestSupport/README.md), so it builds no robot project. The
tests need no hardware and no robot structure. The tests of
`PeriodicallyBatchedJointDriver` (`RobotDomain.Motion`) run it on a Dynamixel
`Driver` and live in [DynamixelTests](../DynamixelTests/Unit/README.md). The
conventions are in [TestSupport/CLAUDE.md](../TestSupport/CLAUDE.md).

## Subdirectories & Boundaries

| Folder | Contents |
|---|---|
| [Unit/Behavior](./Unit/Behavior/README.md) | `TerminalBehaviorControllerTests`: the terminal command loop, its sleep and its graceful stop, through a test subclass and a blocking test terminal. |
| [Unit/Geometry](./Unit/Geometry/README.md) | `QTests`, `TransformTests`, `XyzTests`: rotations, transform chaining and halfway interpolation, `Xyz` construction. |
| [Unit/Motion](./Unit/Motion/README.md) | `LinearStepsMotionPlanTests`: which step a plan returns at a time. |
| [Unit/Structures](./Unit/Structures/README.md) | `ComponentAttachmentTests`: `Link` and `Attachment` wiring. |
| [Unit/Time](./Unit/Time/README.md) | `PeriodicSchedulerTests`: cadence under a fake clock, and fatal-error handling. `PeriodicSchedulerCadenceTests`: cadence on the real clock, run without other tests in parallel through `RealClockCollection`. |

No test here is `Tier=Physical` or `Tier=Manual`. The first `PeriodicScheduler`
either class builds raises the test process's priority and Windows timer resolution (see
[Time](./Unit/Time/README.md#side-effects)).

## Verification

- Run: `dotnet test RobotDomainTests\RobotDomainTests.csproj`. The gate runs
  it (listed in `scripts/test-projects.ps1`).
- Blocking run, without quarantined tests: `dotnet test RobotDomainTests\RobotDomainTests.csproj --filter "Quarantine!=true"`

## Related ADRs

[Local gate](../docs/adr/0006-run-quality-gates-locally.md), [test tiers](../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md), [projects are deployment units](../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md).

