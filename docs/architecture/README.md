# Architecture map

The [root README](../../README.md) describes Mayday's layered design. [CLAUDE.md](../../CLAUDE.md) describes development constraints; [the knowledge index](../../knowledge/INDEX.md) links decisions, incidents, and component documentation. Read project files for actual references before changing the dependency graph.

`Generic` and `RobotDomain` provide shared utilities and robot abstractions; `Dynamixel` adapts physical actuators. `Mayday/Mayday` holds Mayday's whole application in one project, one namespace per former project: `Mayday.Domain` (folder `Domain`) models hexapod structure and planning; `Mayday.Behaviors` (`Behaviors`) holds Mayday's behavior controllers, terminal-driven and automated; `Mayday.DataAccess` (`DataAccess`) persists Mayday maps; `Robots` assembles Mayday dependencies; and `Program.cs` with `Mayday.StartupMode` starts the application. `Ellie/EllieMain` contains Ellie's model, planning, behavior and composition. Each production project has its own test project (`GenericTests`, `RobotDomainTests`, `DynamixelTests`, `Mayday/MaydayTests`, `TestSupportTests`, `Ellie/EllieMainTests`), sharing the test infrastructure in `TestSupport`.

The intended dependency direction is from applications and adapters toward shared abstractions ([ADR 0001](../adr/0001-stable-robot-abstractions.md)). `Mayday/Mayday` references `Dynamixel` for its composition root; Mayday's domain code does not use it ([resolved finding](../../knowledge/findings/mayday-domain-hardware-reference.md)), and the build of `Mayday/Mayday` fails on a namespace dependency in a direction its former projects forbade ([ADR 0016](../adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md); the rules are in the [Mayday/Mayday README](../../Mayday/Mayday/README.md#namespace-rules)). Concrete device creation belongs at composition boundaries ([ADR 0002](../adr/0002-hardware-adapter-boundary.md)); physical tests require opt-in.

## Current project dependencies

The diagram shows the *direct project references* of the production projects and their direction, not every type-level relationship; consult the `.csproj` files for the complete graph.

```mermaid
flowchart LR
    Mayday["Mayday/Mayday"] --> Dynamixel
    Mayday --> RobotDomain
    Mayday --> Generic
    Dynamixel --> RobotDomain
    RobotDomain --> Generic
    Dynamixel --> Generic
    EllieMain["Ellie/EllieMain"] --> Dynamixel
    EllieMain --> RobotDomain
```

## Diagram conventions

Use small, source-controlled diagrams where they reduce the effort of understanding dependencies, object relationships, or temporal behavior. Prefer fenced Mermaid for inline Markdown rendering: a flowchart for boundaries/dependencies, `classDiagram` for key classes and interfaces, and `sequenceDiagram` for startup, scheduling, or device communication. PlantUML or another text-based format is also acceptable if its source and a human-viewable rendering are accessible from the documentation. Include a short textual explanation, mark existing versus intended relationships, and link reusable diagrams instead of copying them across READMEs. Update diagrams when relevant code or decisions change; avoid diagrams for trivial structures.
