# Unit test base

## Overview

Test infrastructure for Mayday's unit tests: the marker interface for test
object mothers (namespace `MaydayTests.Unit.Base`) and the `FakeJoint` test double.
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
that always reports the angle it was built with and cannot be moved
(namespace `MaydayTests.Unit.Base`).
File: `FakeJoint.cs`.

| Member | What it does |
|---|---|
| Constructor `(angle)` | Builds a joint with `Transform.Zero`, `RotationDirection.Forward`, `AttachmentOrder.LinkFirst`, a new `ComponentId`, between new `LinkName.Base` and `LinkName.Thorax` links. |
| `State` | Returns `JointState.Zero` with `Angle` set to the constructor's angle. |
| `SetAngleGoal(goal)` | Throws `NotImplementedException`. |
| `Transform` (protected) | Always `Transform.Zero`. |

User: `MaydayTests.Unit.Domain.MaydayLegTests` builds a `MaydayLeg` from
`FakeJoint`s to check that `GetPosture` reads the joints' angles.

## Invariants

- The interface has no members, so implementing it adds no obligation.
- `FakeJoint`'s state is fixed: only `Angle` differs from `JointState.Zero`, so
  goals, speed, load and temperature are those of `JointState.Zero`.
- Use `FakeJoint` only where the code under test reads joint state. Any call
  to `SetAngleGoal` fails the test; use `EchoJoint` when goals must be
  accepted.

## Side Effects

- None.

## Verification

- No tests. It is compiled with the rest of the project:
  `dotnet build Mayday\MaydayTests\MaydayTests.csproj`. Run `FakeJoint`'s user:
  `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.Domain.MaydayLegTests"`
