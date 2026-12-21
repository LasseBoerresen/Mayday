# Unit test base

## Overview

Test infrastructure for Mayday's unit tests: the marker interface for test
object mothers (namespace `MaydayTests.Unit.Base`) and the `FakeJoint` and
`InMemoryLegRegionsRepo` test doubles.
It holds no tests and tests no production code.

## Interface

### `TestObjectMother`

Marks a class as a source of commonly used setup objects for tests. It has no
members.
File: `TestObjectMother.cs`.

`MaydayTests.Integration.Domain.Base.TestObjectMother` is the only class that
implements it. Other classes named `TestObjectMother`, such as
`MaydayTests.Integration.Robots.Base.TestObjectMother`, do not.

### `FakeJoint`

A `Joint` of [RobotDomain.Structures](../../../../RobotDomain/Structures/README.md)
that always measures the angle it was built with, like a servo that lags
forever, and records the goals it is given (namespace `MaydayTests.Unit.Base`).
File: `FakeJoint.cs`.

| Member | What it does |
|---|---|
| Constructor `(angle)` | Builds a joint with `Transform.Zero`, `RotationDirection.Forward`, `AttachmentOrder.LinkFirst`, a new `ComponentId`, between new `LinkName.Base` and `LinkName.Thorax` links. |
| `State` | Returns `JointState.Zero` with `Angle` set to the constructor's angle and `AngleGoal` to the last goal set (`JointState.Zero`'s until one is). |
| `SetAngleGoal(goal)` | Records `goal`. The measured angle does not change. |
| `Transform` (protected) | Always `Transform.Zero`. |

Users: `MaydayTests.Unit.Domain.MaydayLegTests` builds a `MaydayLeg` from
`FakeJoint`s to check that `GetPosture` reads the joints' measured angles and
`GetGoalPosture` their goals. `MaydayTests.Unit.Domain.DefaultMaydayStructureTests`
builds six such legs to check the commanded queries against the measured ones.

### `InMemoryLegRegionsRepo`

A `LegRegionsRepo` of [MotionPlanning](../../../Mayday/Domain/MotionPlanning/README.md)
held in memory, for any map (namespace `MaydayTests.Unit.Base`). Thread-safe.
File: `InMemoryLegRegionsRepo.cs`.

| Member | What it does |
|---|---|
| Constructor `()` | An empty repo: `Load` gives none. |
| Constructor `(buildKey, survey)` | A repo holding `survey` under `buildKey`. |
| `Load(buildKey)` | The survey last stored or given, when under the same key; else none. |
| `Store(buildKey, survey)` | Replaces what it holds and counts the store. |
| `Stores` | How many times `Store` was called. |

Users: the integration `TestObjectMother`s, whose planners and default-map
regions save in memory, and the `LegRegions` and planner unit tests.

## Invariants

- The interface has no members, so implementing it adds no obligation.
- `FakeJoint`'s measured angle is fixed: only `Angle` and `AngleGoal` differ
  from `JointState.Zero`, so the previous goal, speed, load and temperature are
  those of `JointState.Zero`.
- Use `FakeJoint` where measured and goal angles must differ, as on a robot
  whose servos lag. Use `EchoJoint` when a goal should be reached at once.

## Side Effects

- None.

## Verification

- No tests. It is compiled with the rest of the project:
  `dotnet build Mayday\MaydayTests\MaydayTests.csproj`. Run `FakeJoint`'s user:
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Domain.MaydayLegTests|FullyQualifiedName~MaydayTests.Unit.Domain.DefaultMaydayStructureTests"`
