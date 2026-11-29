# Mayday

## Responsibility

Group the Mayday hexapod's robot application.

## Public APIs

See [Mayday/Mayday](Mayday/README.md), the one project: Mayday's domain, behaviors, data access, robot factory and
executable, one namespace per folder.

## Key Concepts

A six-legged walking robot driven by Dynamixel actuators, separate from Ellie's wheeled structure. Like
[Ellie](../Ellie/README.md), Mayday keeps its application in one project and separates its parts with namespaces; its
only other projects are the ones it shares with Ellie (`Generic`, `RobotDomain`, `Dynamixel`).

## Dependencies

`Mayday/Mayday` references `Generic`, `RobotDomain` and `Dynamixel`. Its tests live in its test project, [MaydayTests](MaydayTests/README.md).

## Dependency Rules

Share foundational contracts, not Ellie-specific structure.

## Invariants

`Mayday/Mayday` is an executable that starts the real robot.

## Architectural Constraints

Keep concrete hardware startup in Mayday's composition root (`Program.cs` and the factories in `Robots`).

## Common Pitfalls

[Physical runs](../knowledge/pitfalls/physical-runs.md).

## Related ADRs

[Stable abstractions](../docs/adr/0001-stable-robot-abstractions.md), [hardware boundary](../docs/adr/0002-hardware-adapter-boundary.md).
