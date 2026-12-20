# Vocabulary

Use these terms exactly, in the report and in conversation. Domain names come from [CONTEXT.md](../../../CONTEXT.md).

## Depth

**Module**: anything with an interface and an implementation: a method, a type, a namespace, a project. _Avoid_: component, service, unit.

**Interface**: everything a caller must know to use a module correctly: signatures, invariants, ordering, error modes, required configuration, units of measure. Not the C# `interface` keyword. _Avoid_: API, signature.

**Implementation**: the code inside a module.

**Depth**: how much behavior a caller or test reaches per unit of interface it must learn. **Deep**: much behavior behind a small interface. **Shallow**: little behavior behind an interface of similar size.

**Leverage**: what callers get from depth. One implementation is reused by every call site and test.

**Locality**: what maintainers get from depth. Change, defects and verification concentrate in one place.

**Seam**: a place where behavior can be changed without editing the code at that place. A module's interface is a seam. A deep module may also have internal seams that only its own tests use; those are not part of its interface. _Avoid_: boundary.

**Port**: an interface declared at a seam for something outside the module to satisfy. The side that calls it owns it.

**Adapter**: a concrete thing that satisfies a port. The term describes a role; an adapter may be any size.

**Echo joint**: `EchoJoint` in `RobotDomain`, a joint without hardware that reports the angle of the last goal it was given. It runs a robot's structure and behaviors in hardware-free tests.

## Direction

**Layer**: a set of modules with the same allowed dependencies. From **Architecture** in the root `CLAUDE.md`, outermost first:

1. Composition roots.
2. Behaviors, and at the same level each adapter (`Dynamixel`, a robot's data access) as a layer of its own. Behaviors and adapters do not depend on each other.
3. Robot-specific domain.
4. `RobotDomain`.
5. `Generic`.

**Inward / outward**: toward `RobotDomain` and `Generic` / toward composition roots. Dependencies point inward.

**Dependency direction**: which module's source names the other. Inverting it means the inner side declares a port and the outer side supplies the adapter.

**Composition root**: the only places concrete adapters are constructed and lifecycles owned: `Mayday\Mayday\Program.cs`, the factories in `Mayday\Mayday\Robots`, `Ellie\EllieMain\Program.cs`.

**Namespace roles** inside a project: the **root** namespace holds its public types; **base** types depend on nothing else in the project while most of it depends on them; **`Internal`** holds implementation details no other project or namespace uses; everything else sits in a topic sub-namespace beside the concept it models. Where a project's `README.md` plans a layout, that layout decides.

## Principles

- **Depth belongs to the interface.** A deep module may be built from small swappable parts, as long as they stay out of its interface.
- **The deletion test.** Delete the module in thought. If complexity vanishes, it was a pass-through: remove it. If complexity reappears in every caller, keep it.
- **The interface is the test surface.** A test that must reach past the interface says the interface omits something callers need.
- **Dependencies point inward; that is all that is taken from clean architecture.** Do not add pass-through layers (use case, gateway, repository) to look layered; the deletion test removes them.

## Dependency categories

Classify what a deepening depends on. The category sets how the deepened module is tested.

| Category | Examples in this repository | How to test |
|---|---|---|
| In-process | geometry, kinematics, planning, in-memory state | Merge and test through the new interface. No port. |
| Local stand-in | files in a temp folder | Test with the stand-in. The seam stays internal. |
| Hardware and time | actuators, the serial bus, sensors, the clock and scheduler | Port owned by the inner layer, adapter in `Dynamixel` or a data-access namespace, wired in a composition root. Hardware-free tests use the echo joints or a test double. |
