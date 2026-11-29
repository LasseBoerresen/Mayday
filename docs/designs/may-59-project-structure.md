# Mayday has Ellie's project structure, with namespace rules checked on every build

*   **Author:** LB
*   **Status:** Implemented ([ADR 0016](../adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md))
*   **Date:** 2026-11-29
*   **Issue:** [MAY-59: Mayday and Ellie have a cleaner project structure before continuing features.](https://linear.app/mayday-robot/issue/MAY-59/mayday-and-ellie-have-a-cleaner-project-structure-before-continuing)

--------------------------------------------------------------------------------

## Overview

Mayday's code is split across five projects (`MaydayDomain`, `ManualBehavior`, `MaydayDataAccess`, `Robots`, `Main`),
and all tests for every project live in one `Test` project. Ellie, the newer robot, keeps its whole application in one
project (`Ellie/EllieMain`) and separates its parts with namespaces. Its only projects are the ones it deploys or
shares.

This design moves Mayday to Ellie's principle: one Mayday project, `Mayday/Mayday`, with each of today's five projects
turned into one namespace inside it. It splits `Test` into one test project per production project. Because namespaces
do not stop a `using` the way a missing project reference does, it adds a check of namespace dependencies:
**NsDepCop**, a Roslyn analyzer, fails the build of `Mayday/Mayday`, in the IDE and on the command line, wherever code
uses a namespace in a direction the old project references forbade. Its `config.nsdepcop` allows everything else.
Today's code breaks none of the denied directions, so the check needs no baseline of existing violations.

The stricter rules the project boundaries never expressed (no upward dependencies, no cycles between sibling
namespaces, base and `Internal` namespaces) are not switched on here, because today's code breaks them in many places.
Each is added later, as more lines in the config, in the change that fixes the code it would flag.

The change is a restructuring. Robot behavior, motion limits and the gate's existing checks stay as they are.

## The Problem

**Two robots, two structures.** A reader who learns Ellie's layout cannot use it to find their way in Mayday, and the
reverse. `Ellie/EllieMain` holds 12 source files in one project with four namespaces (`Base`, `Behaviors`,
`MotionPlanning`, `Structures`). Mayday's 47 source files are spread over five projects, two of which hold two files
each (`Robots`, `Main`) and one holds three (`MaydayDataAccess`). The project split encodes boundaries that, in Ellie,
are namespaces.

**Project boundaries enforce only some rules, and the wrong granularity.** A project reference allows every type in
one project to use every public type in another. It cannot say:

*   a namespace must not depend on its parent ([namespace roles](#namespace-roles-used-in-this-design));
*   two sibling namespaces must not depend on each other;
*   nothing outside a project may use its `Internal` namespace;
*   domain types must not depend on infrastructure such as data access or the actuator adapter.

These rules exist today only as prose in READMEs and CLAUDE.md, so nothing fails when they break. Known breaks already
exist: `RobotDomain.Motion` and `RobotDomain.Structures` depend on each other
([MAY-98: Need: Motion and Structures depend in one direction only](https://linear.app/mayday-robot/issue/MAY-98)), and
`MaydayDomain.MotionPlanning` uses types from the `MaydayDomain` root while the root uses `MotionPlanning`.

`MaydayDomain` also references `Dynamixel` ([finding](../../knowledge/findings/mayday-domain-hardware-reference.md)), but no
`MaydayDomain` source file uses a `Dynamixel` type: the reference is a mistake, and the merge removes it. After the
merge, though, `Mayday/Mayday` must reference `Dynamixel` for its composition root, so only a namespace rule can keep
`Mayday.Domain` from starting to use it.

**One test project depends on almost everything.** `Test` references eight of the solution's production projects,
including the `Main` executable. Testing a `Generic` utility compiles and loads Mayday's composition root. A test
cannot show by its project which component it tests, and `Ellie/EllieMainTests` references `Test` to reuse its
utilities, so Ellie's tests also depend on all of Mayday.

**This blocks feature work.** The issue asks for the cleanup before more features land, so that new code goes into
the target structure instead of adding to what has to move later.

### Namespace roles used in this design

These are the roles the owner uses for namespaces inside one project (recorded for `MaydayDomain` in its README as a
planned layout):

*   **Root** (`Mayday`, the root namespace of the merged `Mayday/Mayday` project): the few types general to the whole
    project. They may depend on child namespaces; no child namespace depends on them.
*   **Base** (`*.Base`): general types that depend on nothing else in the project; most other types depend on them.
*   **Topic** (`Mayday.Domain`, `Mayday.Domain.MotionPlanning`, ...): a coherent set of types about one subject.
*   **Internal** (`*.Internal`): types not to be used outside their project. They are meant to be C# `internal`;
    today `MirroredInYLegPostureByPositionMap` is `public` and its tests live in another assembly, so nothing enforces
    the role until its planned rule lands.

Top-level statements in a `Program.cs` compile into the global namespace. That is each executable's composition root,
which may use anything its project references, and it sits outside these roles.

## Goals

1.  **One Mayday project.** The code of `MaydayDomain`, `ManualBehavior`, `MaydayDataAccess`, `Robots` and `Main` lives
    in one project, `Mayday/Mayday` with root namespace `Mayday`. Each old project becomes one namespace in it (see
    [namespace map](#mayday-namespace-map)). The solution's production projects are then `Generic`, `RobotDomain`,
    `Dynamixel`, `Mayday/Mayday` and `Ellie/EllieMain`. The unreferenced placeholder projects `DataAccess`
    (`ClassLibrary1.Class1`) and `Ternimal` (a greeting console) are deleted.
2.  **One test project per production project.** Each production project has a test project that references only that
    project, what it already depends on, and shared test support. No test project references a project it does not
    test, except shared test support.
3.  **Today's project directions fail the build.** Inside `Mayday/Mayday`, every dependency direction that today's
    project references forbid (for example, domain using behavior, or data access using the composition root) is
    denied in its `config.nsdepcop`. A violation is an `NSDEPCOP01` error naming both namespaces and both types, so
    `dotnet build` and the IDE fail on it, and with them `scripts\gate.ps1`, the Stop hook and the pre-push gate. Three
    directions the old references allowed but no code uses are denied as well: behavior using data access, and domain
    or behavior using `Dynamixel` ([mapping](#dependency-rules-as-a-denylist)).
4.  **No lost enforcement.** Every pair of projects that cannot reference each other today becomes a pair of
    namespaces that cannot use each other, unless this design names the pair as a deliberate change. The shared
    projects (`Generic`, `RobotDomain`, `Dynamixel`) and `Ellie/EllieMain` keep their project references as their
    boundaries.
5.  **Stricter rules land one at a time, with their fixes.** The rules the project boundaries never expressed are
    recorded in the ADR as planned:
    *   **No upward dependency.** Inside a project, a namespace may use its siblings and its children, never its parent
        or any other ancestor.
    *   **No reaching past a namespace's root.** A namespace uses a sibling's or child's own types, not that namespace's
        sub-namespaces (CLAUDE.md: depend only on another namespace's root types).
    *   **No cycles between siblings.** If sibling A uses sibling B, directly or through other siblings, B does not use
        A.
    *   **Base depends on nothing else in its project.**
    *   **`Internal` stays inside its project.**
    *   **Domain does not depend on infrastructure**, beyond the Mayday directions of Goal 3.

    Each becomes `Disallowed` lines in the change that removes the code breaking it, so a rule is never switched on
    with violations and no baseline is needed.
6.  **No behavior change.** Every test that exists before the change exists after it, in the test project of its
    system under test, with the same traits and the same result. The gate, its Pester tests, the Stop hook and the
    pre-push gate behave as before, including the physical tier, one process per physical test method and the
    operator's `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` flag in user secrets. NsDepCop on `Mayday/Mayday` is the only check
    added; the gate's steps stay the same and run once per gated test project.
7.  **Docs describe the new layout.** Root CLAUDE.md, project CLAUDE.md files, READMEs, the architecture map and the
    knowledge index name the new projects and namespaces, and an ADR records the decision.

## Non-Goals

*   **Changing robot behavior, motion limits or hardware access.** Joint limits, velocity limits and the driver stay as
    they are.
*   **Restructuring Ellie's production code.** `Ellie/EllieMain` already keeps its application in one project. Ellie
    changes only where the test split forces it (its reference to `Test`), and it gets no NsDepCop config in this
    change.
*   **Adding `Ellie/EllieMainTests` to the gate.** It can start physical devices; that is a separate decision.
*   **Merging the shared projects.** `Generic`, `RobotDomain` and `Dynamixel` stay separate projects because both robots
    deploy them.
*   **Renaming Mayday's namespaces to Ellie's roles.** Mayday keeps one namespace per old project (`Mayday.Domain`,
    `Mayday.Behaviors`, ...) rather than Ellie's `Structures`/`MotionPlanning`/`Behaviors` split. A later change can
    move types toward that shape as the stricter rules land.
*   **Switching on the stricter rules now.** Today's code breaks them in many places: `Mayday.Domain.MotionPlanning`
    and the types directly in `Mayday.Domain` use each other, the behavior controllers and the robot factory use
    `Mayday.Domain.MotionPlanning`, `RobotDomain.Motion` and `RobotDomain.Structures` use each other
    ([MAY-98](https://linear.app/mayday-robot/issue/MAY-98)), and so do Ellie's `Structures` and `MotionPlanning`.
    Switching them on would need a baseline of these violations and tooling to keep it honest
    ([alternative](#rules-all-rules-now-with-a-baseline)).
*   **Fixing [MAY-99: Need: RobotDomain code names no specific robot](https://linear.app/mayday-robot/issue/MAY-99).**
    Robot names in `RobotDomain` are a naming problem, not a dependency the rules can see.
*   **Fixing breaks of the stricter rules.** Types keep their names; only namespaces, file locations and project files
    change.
*   **Namespace rules for other projects, test projects and composition roots.** NsDepCop runs on `Mayday/Mayday` only.
    Test projects are organized by their system under test, and NsDepCop does not analyze top-level statements.

## Open Questions

None. Four facts about NsDepCop are verified in step 1 of the [order of the change](#order-of-the-change) rather than
decided: a `Disallowed` entry overrides `<Allowed From="*" To="*"/>`; `X.*` also matches `X` itself; with
`TreatWarningsAsErrors`, `NSDEPCOP01` fails the build; and a use of a type compiled in another project (for example
`Mayday.Domain` using a `Dynamixel` type) is reported. Step 1 says what happens when one of them fails.

## Critical User Journeys (CUJs)

### CUJ 1: A forbidden dependency fails the build

*   **Given**: the restructured solution builds and the gate passes.
*   **When**: a developer adds a use of a `Mayday.Behaviors` type to a type in `Mayday.Domain`.
*   **Then**: the IDE and `dotnet build` show the error `NSDEPCOP01` naming `Mayday.Domain`, `Mayday.Behaviors` and
    both types; the gate's build step fails, so the Stop hook blocks the turn until it is fixed.

### CUJ 2: Testing one component builds only what it needs

*   **Given**: a change to a `Generic` utility.
*   **When**: the developer runs `dotnet test` on `GenericTests`.
*   **Then**: only `Generic`, `GenericTests`, `TestSupport` and the shared projects `TestSupport` references build;
    `Mayday/Mayday` is not compiled or loaded.

### CUJ 3: The pre-push gate behaves as before

*   **Given**: the operator's clear-to-move flag is set in user secrets and the robot is connected.
*   **When**: the developer pushes a code change.
*   **Then**: the gate reads the same flag, runs every non-manual test across all gated test projects, runs each
    physical test method in its own process, and fails on any skipped test, as it does today.

### CUJ 4: A reader finds Mayday's code in one project, like Ellie's

*   **Given**: a reader who knows that `Ellie/EllieMain` holds all of Ellie.
*   **When**: they look for Mayday's motion planning, behavior or composition root.
*   **Then**: they find it in `Mayday/Mayday` under the namespace named after its old project, and the project's README
    states the namespace directions its build enforces.

## Technical Plan (Architecture)

### Projects after the change

```mermaid
flowchart LR
  subgraph Production
    Generic
    RobotDomain --> Generic
    Dynamixel --> RobotDomain
    Dynamixel --> Generic
    Mayday["Mayday/Mayday (exe)"] --> Dynamixel
    Mayday --> RobotDomain
    Mayday --> Generic
    EllieMain["Ellie/EllieMain (exe)"] --> Dynamixel
    EllieMain --> RobotDomain
  end
  subgraph Tests
    TestSupport --> RobotDomain
    TestSupport --> Generic
    GenericTests --> Generic
    RobotDomainTests --> RobotDomain
    DynamixelTests --> Dynamixel
    MaydayTests["Mayday/MaydayTests"] --> Mayday
    EllieMainTests["Ellie/EllieMainTests"] --> EllieMain
    TestSupportTests --> TestSupport
  end
  GenericTests --> TestSupport
  RobotDomainTests --> TestSupport
  DynamixelTests --> TestSupport
  MaydayTests --> TestSupport
  EllieMainTests --> TestSupport
```

`Mayday/Mayday` references only the shared projects; the five Mayday projects and the references between them
disappear, and `MaydayDomain`'s unused `Dynamixel` reference goes with them.

### Mayday namespace map

Each old project becomes one namespace, and its sub-namespaces keep their names under it. Folders follow namespaces.

| Old project and namespace | New folder in `Mayday/Mayday/` | New namespace |
|---|---|---|
| `Main/Program.cs` (top-level statements) | root | global (composition root) |
| `Main/StartupMode.cs` (`Main`) | root | `Mayday` |
| `Robots` (`MaydayRobotFactory`) | `Robots/` | `Mayday.Robots` |
| `Robots.Base` (`MaydayRobot`) | `Robots/Base/` | `Mayday.Robots.Base` |
| `MaydayDomain` root (17 files) | `Domain/` | `Mayday.Domain` |
| `MaydayDomain.Components` | `Domain/Components/` | `Mayday.Domain.Components` |
| `MaydayDomain.Internal` | `Domain/Internal/` | `Mayday.Domain.Internal` |
| `MaydayDomain.MotionPlanning` | `Domain/MotionPlanning/` | `Mayday.Domain.MotionPlanning` |
| `ManualBehavior` | `Behaviors/` | `Mayday.Behaviors` |
| `MaydayDataAccess`, `.Geometry` | `DataAccess/`, `DataAccess/Geometry/` | `Mayday.DataAccess`, `.Geometry` |

### Dependency rules as a denylist

`Mayday/Mayday` gets a `config.nsdepcop` file next to its `.csproj`. It allows every reference
(`<Allowed From="*" To="*"/>`) and denies, with `Disallowed` entries, each direction today's project references
forbid. A `Disallowed` entry overrides the general `Allowed` one. Today's project references become these directions
inside Mayday:

| Old project reference | Namespace direction |
|---|---|
| `Main` → `Robots`, `ManualBehavior`, `MaydayDomain`, `Dynamixel`, ... | composition root (global namespace), not checked; `Mayday` (`StartupMode`) may use its children |
| `Robots` → `ManualBehavior` (and through it `MaydayDomain`, `MaydayDataAccess`, `Dynamixel`) | `Mayday.Robots` → `Mayday.Behaviors`, `Mayday.DataAccess`, `Mayday.Domain`, `Dynamixel`: allowed |
| `ManualBehavior` → `MaydayDomain` | `Mayday.Behaviors` → `Mayday.Domain`: allowed |
| `ManualBehavior` → `MaydayDataAccess` (unused in code) | **denied**: a deliberate tightening, because behavior is not infrastructure |
| `ManualBehavior` → `Dynamixel`, through `MaydayDomain`'s reference (unused in code) | **denied**: a deliberate tightening; behavior controllers reach hardware only through interfaces defined in domain and wired in the composition root, as `LegPostureByPositionMapRepo` is today |
| `MaydayDataAccess` → `MaydayDomain` | `Mayday.DataAccess` → `Mayday.Domain`: allowed |
| `MaydayDomain` → `Dynamixel` (unused in code) | **denied**: domain does not use the actuator adapter |

Every direction the old references did not allow is denied: no child of `Mayday` uses a sibling its old project could
not reference, and none uses the `Mayday` namespace itself (`StartupMode`, in the `Main` project today). So every
reference today's projects forbid stays forbidden (Goal 4). Code search shows no use of a denied direction today:
`MaydayDomain`, `ManualBehavior` and `MaydayDataAccess` use no `Dynamixel`, `Robots` or `Main` type.

NsDepCop 3.3.0 is added as an analyzer-only package reference to `Mayday/Mayday/Mayday.csproj`. The project treats
warnings as errors, so an `NSDEPCOP01` (illegal reference) fails its build. The config arrives right after the move
into one project and is written in the old namespace names first, so the build checks the namespace rename that
follows ([order of the change](#order-of-the-change)).

What NsDepCop sees, per its documentation: every reference written in a type declaration, including `const` fields,
`nameof`, `typeof` and attribute arguments, and types from other projects. It does not see `using` directives on their
own, XML doc `cref`s, or code outside a type declaration (top-level statements).

The stricter rules of Goal 5 are left out of the config. When a later change removes the last break of one of them,
it adds that rule's `Disallowed` lines in the same commit.

### Test projects

The tests in `Test/` move to the test project of their system under test, keeping their `Unit/` and `Integration/`
folders:

| Folder in `Test/` today | New test project |
|---|---|
| `Unit/Generic` | `GenericTests` |
| `Unit/RobotDomain/*`, `Unit/Components/ComponentAttachmentTests.cs` | `RobotDomainTests` |
| `Unit/Dynamixel` (tests), `Integration/Dynamixel` (tests) | `DynamixelTests` |
| `Unit/Base`, `Unit/Components` (except `ComponentAttachmentTests`), `Unit/MaydayDomain/*`, `Unit/MaydayDataAccess`, `Unit/Robots`, `Integration/Main`, `Integration/MaydayDomain`, `Integration/Robots` | `Mayday/MaydayTests` |
| `Utilities/` except `RealClockCollection.cs`, and helpers for more than one test project (`Unit/TestId.cs`, `Unit/TestObjectFactory.cs`, `Unit/Dynamixel/EchoJointDriver.cs`) | `TestSupport` |
| `Unit/Utilities` (tests of `HumanVerifier`) | `TestSupportTests` |

The [Detailed Implementation Plan](#detailed-implementation-plan) lists each file. A test goes where the type it tests
lives; for example, a test of a Mayday leg on the robot belongs in `MaydayTests` even when it lives under `Dynamixel`
today. A helper used by one test project stays in it: `FakeJoint` is used only by `MaydayLegTests`, so it moves to
`MaydayTests`. `EchoJointDriver` implements `RobotDomain.Motion.JointDriver` and uses only `RobotDomain` types; it is
meant for any hardware-free test, so it moves to `TestSupport`. An xUnit collection definition must sit in the
assembly of the tests that use it, so `RealClockCollection` moves to `RobotDomainTests` with
`PeriodicSchedulerCadenceTests`.

**`TestSupport`** is a class library, not a test project. It references `Generic` and `RobotDomain` and never a robot
project, so Ellie's tests use it without depending on Mayday. Two props files hold what every test project shares
today through `Test.csproj`, so package versions have one source:

*   `TestSupport/TestLibraries.props`: target framework, `TreatWarningsAsErrors` and the library packages (xUnit,
    AwesomeAssertions, Moq, the configuration packages). `TestSupport` imports it.
*   `TestSupport/TestProject.props`: imports `TestLibraries.props` and adds the test-runner packages. Each gated test
    project imports it. `Ellie/EllieMainTests` keeps its own package references; it is outside the gate.

`TestSupport.csproj` carries the existing `UserSecretsId` (`de615b0d-…`). `TestConfiguration` reads user secrets
through `AddUserSecrets<TestConfiguration>()`, which takes the id from the assembly that declares `TestConfiguration`,
so with the id on `TestSupport` every test project reads the operator's existing secrets file and the flag keeps
applying.

### The gate across several test projects

`scripts/gate.ps1` runs `Test/Test.csproj` in four places and reads its `UserSecretsId` once. After the change:

*   One list, `scripts/test-projects.ps1`, names the gated test projects: `GenericTests`, `RobotDomainTests`,
    `DynamixelTests`, `Mayday/MaydayTests`, `TestSupportTests`. The gate and the quarantine ratchet both read it. Each
    `dotnet test` call the gate makes today runs once per listed project, with the same filters, and the gate fails if
    any run fails.
*   Physical test methods are listed per project and each runs in its own process with its project, as today. The
    check that at least one physical test is listed counts across all projects, since some have none.
*   The `UserSecretsId` is read from `TestSupport/TestSupport.csproj`.
*   A Pester test fails when a `*Tests.csproj` in `Mayday.sln` is neither in the gated list nor in the gate's explicit
    exclusion list (`Ellie/EllieMainTests`), so a new test project cannot be skipped by forgetting to list it.
*   `scripts/quarantine-ratchet.ps1` reads the C# files under `Test/` and under every gated test project, at both
    revisions it compares, so a test moved with its name unchanged is still recognized.

**Hardware prompts.** `.claude/settings.json` asks before any command that names `Main.exe` or `Main.dll`, because
`Main` starts real hardware; the pattern also covers `EllieMain`. The merged executable is `Mayday.exe`, which the
pattern does not match, so `*Mayday.exe*` and `*Mayday.dll*` ask rules are added for Bash and PowerShell. Rules are only
added, none removed. As a change to permission settings, it is made only with the owner's approval in the
implementing session.

An explicit list is chosen over discovering test projects by name. Discovery would pick up `Ellie/EllieMainTests`,
which can start physical devices, unless it is excluded anyway; the Pester test gives the safety of discovery without
running a project by accident.

### Order of the change

Each step builds and passes the gate on its own, and refactoring comes before the behavior change it enables:

1.  **Check NsDepCop** on a scratch solution: the four facts in [Open Questions](#open-questions). This confirms what
    the plan relies on before anything depends on it.
2.  **Move shared test helpers to `TestSupport`**, namespaces unchanged (refactor).
3.  **Remove the one warning** Mayday's projects have today (an unused local function in `Main/Program.cs`), then
    **turn on `TreatWarningsAsErrors`** in `ManualBehavior`, `MaydayDataAccess`, `Robots` and `Main`, so the merged
    project keeps `MaydayDomain`'s setting (two refactor commits).
4.  **Move Mayday's files into `Mayday/Mayday`** with `git mv`, keeping their namespaces, so history follows each file
    (refactor).
5.  **Deny today's forbidden directions** with NsDepCop and the `config.nsdepcop` in the old namespace names, with the
    ADR (feat: the build now fails on those directions).
6.  **Rename Mayday's namespaces** to the map above; the config follows (refactor).
7.  **Delete `DataAccess` and `Ternimal`** (chore).
8.  **Split `Test`** into the test projects, files moved with namespaces unchanged, with the gate, its Pester tests and
    CI updated in the same commit (refactor: same tests, same results).
9.  **Rename test namespaces** after their test projects (refactor).
10. **Record what was learned** (docs: task summary and any findings, through `record-knowledge`).

Documentation for each step's changes ships in that step's commit.

## Alternatives Considered

These were weighed while drafting this design; no brainstorm brief preceded it.

### Layout: Ellie-shaped namespaces for Mayday

`MaydayDomain`'s root types become `Mayday.Structures`, beside `Mayday.Components`, `Mayday.MotionPlanning`,
`Mayday.Behaviors` and `Mayday.DataAccess`; the root holds the entry point, the factory and `MaydayRobot`.

*   **Pros**: both robots share one layout; a reader who knows Ellie finds Mayday's parts under the same names. Fewer
    upward violations, since `MaydayDomain`'s root types stop being a parent.
*   **Cons**: each of the 17 `MaydayDomain` root types and `Robots.Base` needs a placement decision, so the move is not
    mechanical, and the coupling it exposes is the same (`Structures` ↔ `MotionPlanning` and `Structures` ↔
    `Components` become sibling cycles instead of upward uses). Old project references no longer map one to one to
    namespace directions, so checking Goal 4 needs a type-by-type argument.
*   **Reason for Rejection**: the owner chose the one-to-one mapping. The move stays mechanical and reviewable, and the
    Ellie shape can be reached later, type by type, as the stricter rules land.

### Rules: all rules now, with a baseline

Switch on every rule of Goal 5 in allowlists for all five production projects now. NsDepCop reports each break as a
warning; a gate script collects the warnings from per-project SARIF files and compares them with a checked-in baseline
of type pairs, failing on a new pair and on a stale one; a checker keeps the allowlists from being loosened instead of
the baseline; and a pre-push ratchet stops the baseline from growing. This was the first version of this design.

*   **Pros**: a new break of any rule is caught from the first day, not only when its rule lands.
*   **Cons**: the baseline starts large and mostly cannot shrink. Under the one-to-one map, every child of
    `Mayday.Domain` uses the types directly in `Mayday.Domain`, and the behavior controllers and the robot factory use
    `Mayday.Domain.MotionPlanning`; those lines go away only with the deferred re-layout, and renaming or moving a
    baselined type fails the ratchet. The machinery is large: a SARIF collector, an allowlist checker that re-implements
    NsDepCop's pattern matching (the long tail the
    [lesson](../../knowledge/lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md) warns of), a roles file, a
    baseline and a ratchet, each with tests. Violations stay warnings, so the build does not fail and permanent
    warnings hide new ones in the IDE.
*   **Reason for Rejection**: Goal 4 needs only today's directions, which today's code does not break. Each stricter
    rule can land with the fix for its breaks, as a few config lines, so no baseline or extra tooling is needed. Two
    variants of the baseline were also weighed and rejected:
    *   **Debt in the allowlist**: allow each pair that has violations today and make `NSDEPCOP01` an error. Once a
        pair is allowed, any number of new uses inside it pass unseen, and nothing shows when its last violation is
        gone.
    *   **`MaxIssueCount` as a ratchet**: it counts, so fixing one violation and adding another passes.

### Enforcement: architecture tests with ArchUnitNET

An xUnit project loads the production assemblies and checks the forbidden directions, alone or alongside NsDepCop.

*   **Pros**: rules written once, in code; they can be derived from the namespace hierarchy.
*   **Cons**: it reads compiled IL, so it misses uses the compiler removes (`const` values, `nameof`) and sees
    compiler-generated types (closures, state machines). It gives no IDE or build feedback; a violation shows up only
    when the tests run.
*   **Reason for Rejection**: the owner chose one tool that reads source. NsDepCop fails the build and shows the error in
    the IDE as the code is written.

### Enforcement: source-level architecture tests with Roslyn

A custom test loads the projects through `MSBuildWorkspace` and computes type dependencies from source, as NsDepCop
does.

*   **Pros**: sees what NsDepCop sees, with rules written in C#.
*   **Cons**: the most custom code to write and test ([ADR 0007](../adr/0007-infrastructure-code-is-tested-like-product-code.md)), and the slowest test in the gate.
*   **Reason for Rejection**: NsDepCop gives the same result with no custom code.

### Gate: discover test projects by name

Run every `*Tests.csproj` in the solution instead of listing gated projects.

*   **Pros**: a new test project is gated without editing the gate.
*   **Cons**: it would run `Ellie/EllieMainTests`, which can initialize physical devices, unless it is excluded by a
    list anyway.
*   **Reason for Rejection**: an explicit list with a Pester test that fails on any unlisted test project gives the
    same safety without the risk of driving hardware by accident.

### Placeholders: keep `DataAccess` and `Ternimal`

*   **Pros**: no deletion; keeps whatever they were meant to seed.
*   **Cons**: two projects outside both runtimes, and outside `Mayday.sln`, that the rules and docs would have to
    cover or exempt.
*   **Reason for Rejection**: the owner chose to delete them; neither holds more than a placeholder.

### Naming: `Mayday/MaydayMain` or `Mayday/MaydayRobot`

*   **Pros**: `MaydayMain` mirrors `Ellie/EllieMain`; `MaydayRobot` avoids sharing the name `Mayday` with the repository
    and `Mayday.sln`.
*   **Cons**: `MaydayMain` reads as an entry point only; `MaydayRobot` breaks the parallel with Ellie.
*   **Reason for Rejection**: the owner chose `Mayday/Mayday` with root namespace `Mayday`. Docs say "the `Mayday/Mayday`
    project" where the repository could be meant.

--------------------------------------------------------------------------------

## Non-Functional Requirements

*   **Safety.** No step runs `Mayday/Mayday`, `Ellie/EllieMain` or a physical test outside the pre-push gate, which
    runs under the operator's standing clear-to-move flag. `Ellie/EllieMainTests` can initialize physical devices, so
    it is run only after the owner confirms the robot, port and conditions in the implementing session. The hardware
    ask rules in `.claude/settings.json` gain the new executable's name; none is removed.
*   **Gate time.** NsDepCop runs inside the existing compile of `Mayday/Mayday`, so it adds no build. Splitting `Test`
    into five gated projects turns each of the gate's four `dotnet test` calls into five, one start-up per project.
*   **Rollback.** Each commit builds and passes the gate on its own, so reverting commits newest first leaves a passing
    tree after each revert. The NsDepCop check alone is removed by deleting its package reference and
    `config.nsdepcop`, which keeps the new structure.

--------------------------------------------------------------------------------

## Detailed Implementation Plan

The plan is grouped by the commits of the [order of the change](#order-of-the-change). "Move" means `git mv` with no
content change in the same commit, unless the entry says otherwise. Namespace changes follow the
[namespace map](#mayday-namespace-map) for production code. For tests, a namespace is the test project's name followed
by the file's folder path inside that project: `Mayday/MaydayTests/Unit/Domain/Components/ThoraxTests.cs` gets
`MaydayTests.Unit.Domain.Components`. Types in `TestSupport` get `TestSupport`.

### Step 1: Check NsDepCop (no commit)

In a temporary directory outside the repository: a solution with two class libraries, `A` referencing `B`, both with
NsDepCop 3.3.0, and `A` with `TreatWarningsAsErrors` and a `config.nsdepcop` that holds `<Allowed From="*" To="*"/>`
plus `Disallowed` entries. Confirm, and record the results in the ADR of step 5:

1.  a `Disallowed` entry overrides the general `Allowed` one: a use it names reports `NSDEPCOP01`;
2.  `X.*` also matches `X` itself: `Disallowed From="A.X.*"` reports a use from a type directly in `A.X`;
3.  with `TreatWarningsAsErrors`, `NSDEPCOP01` fails the build of `A`;
4.  a use of a type from `B` that a `Disallowed` entry names reports `NSDEPCOP01` (the cross-project question);
5.  the package finds a `config.nsdepcop` next to the `.csproj` by itself, or needs
    `<AdditionalFiles Include="config.nsdepcop" />`; record which.

If check 2 fails, the config lists each namespace both with and without `.*`. If check 4 fails, the `Dynamixel`
entries are recorded in the ADR as reviewed, not enforced, and a Linear issue is proposed to the owner. If check 1 or 3
fails with the config wired as check 5 found, the plan stops for a new design decision.

### Step 2: `refactor: move shared test helpers into TestSupport`

#### `TestSupport/TestSupport.csproj` (Create)

*   **Type / Scope**: class library.
*   **Proposed Changes**: references `Generic` and `RobotDomain`; imports `TestLibraries.props`; carries `UserSecretsId`
    `de615b0d-591a-44e6-8040-6f9239d5d5dc`, moved from `Test/Test.csproj`, because
    `AddUserSecrets<TestConfiguration>()` reads the id from `TestConfiguration`'s assembly.

#### `TestSupport/TestLibraries.props` (Create)

*   **Type / Scope**: MSBuild props, imported by `TestSupport` and by `TestProject.props`.
*   **Proposed Changes**: the settings and library packages `Test/Test.csproj` has before this step: `net10.0`, implicit
    usings, nullable, `IsPackable=false`, `TreatWarningsAsErrors` in Debug and Release, and the packages
    AwesomeAssertions, JetBrains.Annotations, LanguageExt.Core, LanguageExt.FSharp, Microsoft.Extensions.Configuration,
    Microsoft.Extensions.Configuration.EnvironmentVariables, Microsoft.Extensions.Configuration.UserSecrets,
    Microsoft.Extensions.TimeProvider.Testing, Moq and xunit, at the same versions.

#### `TestSupport/TestProject.props` (Create)

*   **Type / Scope**: MSBuild props, imported by each gated test project.
*   **Proposed Changes**: imports `TestLibraries.props`; adds `IsTestProject=true` and the test-runner packages
    coverlet.collector, Microsoft.NET.Test.Sdk and xunit.runner.visualstudio, at the versions in `Test/Test.csproj`
    and with their `PrivateAssets`/`IncludeAssets` metadata. A class library that imported these packages would become
    a test host, so `TestSupport` imports only `TestLibraries.props`.
*   **Imports**: a `.props` file imports another as
    `<Import Project="$(MSBuildThisFileDirectory)TestLibraries.props" />`; a test `.csproj` imports
    `TestProject.props` by a relative path, first in the file.

#### Moves into `TestSupport/` (namespaces unchanged until step 9)

*   `Test/Utilities/{HumanPrompt, HumanVerifier, ManualRobotFactAttribute, PhysicalRobotFactAttribute,
    PhysicalRobotTheoryAttribute, QuarantineAttribute, RecordingFatalErrorHandler, TestConfiguration, TestTerminal}.cs`
    → `TestSupport/`.
*   `Test/Unit/TestId.cs`, `Test/Unit/TestObjectFactory.cs` → `TestSupport/`; both are used by tests that will live in
    several test projects.
*   `Test/Unit/Dynamixel/EchoJointDriver.cs` → `TestSupport/`. It implements `RobotDomain.Motion.JointDriver` and uses
    only `RobotDomain` types, so any hardware-free test can use it. Its one content change: delete the unused
    `using Dynamixel;`, which would not compile in `TestSupport`, because `TestSupport` does not reference `Dynamixel`.
*   `Test/Utilities/README.md` → `TestSupport/README.md`, rewritten for the project: responsibility, the types above
    (with the `EchoJointDriver` section of `Test/Unit/Dynamixel/README.md`, removed there), the user-secrets
    invariant, and that it references no robot project. `RealClockCollection`'s section stays in a short
    `Test/Utilities/README.md` until step 8 moves it into `RobotDomainTests/Unit/Time/README.md`.
*   The types keep their namespaces (`Test.Utilities`, `Test.Unit`, `Test.Unit.Dynamixel`); a namespace need not match
    its folder or assembly. One content change in `ManualRobotFactAttribute`, `PhysicalRobotFactAttribute`,
    `PhysicalRobotTheoryAttribute` and `QuarantineAttribute`: the assembly argument of `[TraitDiscoverer]` becomes
    `"TestSupport"`. xUnit looks the discoverer up by assembly name, and with `"Test"` the `Tier` and `Quarantine`
    traits silently disappear. No test file changes; step 9 renames the namespaces.

#### `Test/Test.csproj`, `Mayday.sln` (Modify)

*   `Test.csproj`: import `TestProject.props` and remove the package references it supplies; reference `TestSupport`;
    drop the `UserSecretsId`. `Mayday.sln`: `dotnet sln add TestSupport/TestSupport.csproj`.

#### `Ellie/EllieMainTests/EllieMainTests.csproj` (Modify)

*   Replace the `Test` reference with `TestSupport`, so Ellie's tests no longer depend on Mayday. `EllieMainTests` keeps
    its own package references and versions: it is outside the gate, and aligning them is not part of this change.
    `Ellie/EllieMainTests/README.md` and `Ellie/README.md` state the new dependency.

#### `scripts/gate.ps1`, `scripts/Tests/Gate.Tests.ps1` (Modify)

*   Read `UserSecretsId` from `TestSupport/TestSupport.csproj`; the fixture at `Gate.Tests.ps1:643` writes that file
    instead of `Test/Test.csproj`. Test first: the fixture change makes the existing test red until the script follows.

#### Docs (Modify)

*   `Test/CLAUDE.md` and `Test/README.md`: point to `TestSupport` for the utilities and for `EchoJointDriver`.
*   `Dynamixel/CLAUDE.md` and `Dynamixel/README.md`: `EchoJointDriver` lives in `TestSupport`.
*   `CLAUDE.md` (root): `Test` row of the solution table mentions `TestSupport`; the physical-hardware hard rule's
    "Test user secrets" becomes "TestSupport user secrets".
*   `scripts/gate.ps1`: the help text of `-ClearToMoveCommand` and the clear-to-move message name `TestSupport`'s user
    secrets.

### Step 3a: `refactor: remove the unused PrintErrorToConsole`

#### `Main/Program.cs` (Modify)

*   Delete the unused local function `PrintErrorToConsole`. A `--no-incremental` build of `Main` on 2026-11-29 shows it
    as the one warning in `ManualBehavior`, `MaydayDataAccess`, `Robots` and `Main`: `CS8321`.

### Step 3b: `refactor: treat warnings as errors in the rest of Mayday`

#### `ManualBehavior/ManualBehavior.csproj`, `MaydayDataAccess/MaydayDataAccess.csproj`, `Robots/Robots.csproj`, `Main/Main.csproj` (Modify)

*   Add `TreatWarningsAsErrors` for Debug and Release, as `MaydayDomain.csproj` has it. The merged project keeps
    `MaydayDomain`'s setting; without this step, merging would either drop it for the domain code or fail on warnings
    in code that never had it.

### Step 4: `refactor: move Mayday's projects into Mayday/Mayday`

Moves only, namespaces unchanged, so `git log --follow` keeps each file's history. The new project builds because a
namespace need not match its folder.

#### `Mayday/Mayday/Mayday.csproj` (Create)

*   **Type / Scope**: executable (`OutputType=Exe`), root namespace `Mayday`, `net10.0`, nullable, implicit usings,
    `TreatWarningsAsErrors` in Debug and Release.
*   **Proposed Changes**: references `Generic`, `RobotDomain`, `Dynamixel`; the union of the five projects' packages
    (`LG.Microsoft.ML.OnnxTransformer`, `Microsoft.ML`, `Microsoft.ML.OnnxRuntime`, `SciSharp.TensorFlow.Redist`,
    `TensorFlow.Keras`, `TensorFlow.NET`, `LanguageExt.Sys`, `JetBrains.Annotations`) at the versions in the five
    `.csproj` files; `Mayday/Mayday/DataAccess/DefaultLegPostureByPositionMap.json` copied to the output root by a
    `None Update` item with `Link="DefaultLegPostureByPositionMap.json"` and `CopyToOutputDirectory="PreserveNewest"`,
    because `LegPostureByPositionMapFileRepo.DefaultMapFileName` is a bare name resolved against the output directory.

#### Moves

| From | To |
|---|---|
| `Main/Program.cs`, `Main/StartupMode.cs`, `Main/appsettings.json`, `Main/Properties/launchSettings.json` | `Mayday/Mayday/` (same relative paths) |
| `Robots/MaydayRobotFactory.cs`, `Robots/Base/MaydayRobot.cs` | `Mayday/Mayday/Robots/`, `Mayday/Mayday/Robots/Base/` |
| `MaydayDomain/*.cs` (17 files: `DefaultMaydayStructure`, `EchoJointFactory`, `JointLimits`, `LegPostureByPositionMap`, `LegPostureByPositionMapDictImpl`, `LegPostureByPositionMapRepo`, `LegProperty`, `MaydayLeg`, `MaydayLegFactory`, `MaydayLegId`, `MaydayLegPosture`, `MaydayStructure`, `MaydayStructureFactory`, `MaydayStructurePosture`, `MaydayStructureSet`, `MaydayStructureSetExtensions`, `SidePosition`) | `Mayday/Mayday/Domain/` |
| `MaydayDomain/Components/{Coxa, Femur, Thorax, Tibia}.cs` | `Mayday/Mayday/Domain/Components/` |
| `MaydayDomain/Internal/MirroredInYLegPostureByPositionMap.cs` | `Mayday/Mayday/Domain/Internal/` |
| `MaydayDomain/MotionPlanning/*.cs` (14 files) | `Mayday/Mayday/Domain/MotionPlanning/` |
| `ManualBehavior/{BabyLegsBehaviorController, PostureCommand, SwayBehaviorController, TerminalPostureBehaviorController}.cs` | `Mayday/Mayday/Behaviors/` |
| `MaydayDataAccess/{LegPostureByPositionMapFileRepo, MaydayLegPostureDao}.cs`, `MaydayDataAccess/DefaultLegPostureByPositionMap.json` | `Mayday/Mayday/DataAccess/` |
| `MaydayDataAccess/Geometry/XyzDao.cs` | `Mayday/Mayday/DataAccess/Geometry/` |
| `MaydayDomain/README.md`, `MaydayDomain/{Components, Internal, MotionPlanning}/README.md` | `Mayday/Mayday/Domain/README.md` and the matching sub-folders |
| `ManualBehavior/README.md` | `Mayday/Mayday/Behaviors/README.md` |
| `MaydayDataAccess/README.md`, `MaydayDataAccess/Geometry/README.md` | `Mayday/Mayday/DataAccess/README.md`, `.../Geometry/README.md` |
| `Robots/README.md` | `Mayday/Mayday/Robots/README.md` |
| `Main/README.md` | `Mayday/Mayday/README.md` |

#### Delete

*   `MaydayDomain/MaydayDomain.csproj`, `ManualBehavior/ManualBehavior.csproj`, `MaydayDataAccess/MaydayDataAccess.csproj`,
    `Robots/Robots.csproj`, `Main/Main.csproj`, and the emptied folders.

#### `Mayday.sln` (Modify)

*   `dotnet sln remove` the five projects; `dotnet sln add Mayday/Mayday/Mayday.csproj` into a `Mayday` solution
    folder, as Ellie's projects sit in an `Ellie` folder.

#### `Test/Test.csproj` (Modify)

*   Replace the references to the five projects with `Mayday/Mayday/Mayday.csproj`. The `TestData` items keep their
    paths (tests move in step 8).

#### Docs (Modify)

*   The moved READMEs: fix relative links for the new depth; describe the folder, not a project, where the README
    said "project". The rest of their content is kept until step 6 renames the namespaces.
*   `Mayday/README.md` (Create), like `Ellie/README.md`: the folder's responsibility (the Mayday robot application)
    and its projects.
*   `Mayday/CLAUDE.md` (Create), like `Ellie/CLAUDE.md`: `Mayday/Mayday` starts real hardware; verify through the
    `Test` project, simulation or echo joints.
*   `CLAUDE.md` (root): solution table (one `Mayday/Mayday` row replaces five), the "Starts real hardware" note, the
    architecture diagram, the physical-hardware hard rule (`Main` → `Mayday/Mayday`), `Mayday` in the opening list of
    projects with their own `CLAUDE.md`, and the composition roots (`Mayday/Mayday/Program.cs`, the factories in
    `Mayday/Mayday/Robots`).
*   `scripts/README.md`: the invariant "never runs `Main` or `EllieMain`" names `Mayday/Mayday`.
*   `scripts/review-pr.ps1:120`: the hardware list names `Mayday/Mayday` instead of `Main`.
*   The skip text of the test that rebuilds the default map names `Mayday/Mayday/DataAccess`.
*   `docs/architecture/README.md`: the dependency diagram and its prose.
*   `knowledge/INDEX.md`: component directory links.
*   `knowledge/findings/mayday-domain-hardware-reference.md` and `knowledge/findings/README.md`: mark the finding
    resolved, because the unused project reference from `MaydayDomain` to `Dynamixel` no longer exists. Step 5 keeps
    domain code from starting to use `Dynamixel`.

#### `.claude/settings.json` (Modify, with the owner's approval)

*   Add `Bash(*Mayday.exe*)`, `Bash(*Mayday.dll*)`, `PowerShell(*Mayday.exe*)`, `PowerShell(*Mayday.dll*)` to `ask`.
    `.claude/settings.local.json` is the operator's untracked file and is not touched.

### Step 5: `feat: fail Mayday's build on dependency directions its projects forbade`

#### `Mayday/Mayday/config.nsdepcop` (Create)

*   **Type / Scope**: NsDepCop configuration, in the old namespace names (step 6 renames them).
*   **Proposed Changes**: allow everything, deny the dependency directions the
    [denylist](#dependency-rules-as-a-denylist) names:

    ```xml
    <NsDepCopConfig>
      <Allowed From="*" To="*" />
      <!-- Domain: nothing above it, no hardware -->
      <Disallowed From="MaydayDomain.*" To="Main" />
      <Disallowed From="MaydayDomain.*" To="ManualBehavior.*" />
      <Disallowed From="MaydayDomain.*" To="MaydayDataAccess.*" />
      <Disallowed From="MaydayDomain.*" To="Robots.*" />
      <Disallowed From="MaydayDomain.*" To="Dynamixel.*" />
      <!-- Behavior: domain only; infrastructure through ports -->
      <Disallowed From="ManualBehavior.*" To="Main" />
      <Disallowed From="ManualBehavior.*" To="MaydayDataAccess.*" />
      <Disallowed From="ManualBehavior.*" To="Robots.*" />
      <Disallowed From="ManualBehavior.*" To="Dynamixel.*" />
      <!-- Data access: Dynamixel stays allowed, as the old references allowed it; no code uses it -->
      <Disallowed From="MaydayDataAccess.*" To="Main" />
      <Disallowed From="MaydayDataAccess.*" To="ManualBehavior.*" />
      <Disallowed From="MaydayDataAccess.*" To="Robots.*" />
      <!-- Robots: everything except the composition root's namespace -->
      <Disallowed From="Robots.*" To="Main" />
    </NsDepCopConfig>
    ```

    `Main` is matched exactly: it holds `StartupMode` and has no child namespaces.

#### `Mayday/Mayday/Mayday.csproj` (Modify)

*   Add the NsDepCop 3.3.0 package as an analyzer-only reference (`PrivateAssets="all"`), plus the `AdditionalFiles`
    item if step 1's check 5 needed it. The project's `TreatWarningsAsErrors` makes `NSDEPCOP01` a build error;
    nothing is exempted.

#### Docs (Create / Modify)

*   `docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md` (Create): the decision (one project per
    deployment unit; the dependency directions Mayday's old projects forbade are denied by NsDepCop, as build errors),
    the alternatives of this design, step 1's results, and the limits (top-level statements, `using` directives alone
    and `cref`s are not checked). The stricter rules are planned; each is added in the change that fixes the
    violations it reports. It amends ADR 0001's enforcement of dependency direction and supersedes ADR 0001's
    limitation about the `MaydayDomain` → `Dynamixel` reference, which step 4 removed.
*   `docs/adr/README.md`, `knowledge/INDEX.md` (decisions and constraints): list ADR 0016.
*   `CLAUDE.md` (root): the Architecture section says Mayday's namespace dependency directions are checked by
    `Mayday/Mayday/config.nsdepcop`, and that a failing build is fixed at its cause, never by loosening the config.
    The Critical risk criteria add "loosens a `config.nsdepcop`".
*   `Mayday/Mayday/README.md`: a "Namespace rules" section: the denied dependency directions and the planned stricter
    rules.
*   `docs/architecture/README.md`: the namespace dependency directions inside `Mayday/Mayday` are checked by the build.

### Step 6: `refactor: give Mayday's code namespaces under Mayday`

#### Every `.cs` file in `Mayday/Mayday/` (Modify)

*   `namespace` and `using` lines follow the namespace map. `Program.cs` keeps top-level statements; only its `using`
    lines change.
*   Also qualified names and `using static` lines, for example `using static MaydayDomain.MaydayLegId` in
    `MaydayStructureSet.cs`.
*   `Mayday/Mayday/Domain/Internal/MirroredInYLegPostureByPositionMap.cs` and the other types keep their current
    accessibility.

#### `Mayday/Mayday/config.nsdepcop` (Modify)

*   The old names become the new ones (`MaydayDomain` → `Mayday.Domain`, `ManualBehavior` → `Mayday.Behaviors`,
    `MaydayDataAccess` → `Mayday.DataAccess`, `Robots` → `Mayday.Robots`, `Main` → `Mayday`, matched exactly). The build
    checks this commit against the denied dependency directions.

#### Test files using Mayday types (Modify)

*   `using` lines for `MaydayDomain`, `ManualBehavior`, `MaydayDataAccess`, `Robots` and `Main`, with their
    sub-namespaces, → the new namespaces, in every file under `Test/` that has them (the files that step 8 moves to
    `Mayday/MaydayTests`, which include `Integration/Dynamixel/RotationDirectionOnRobotTests.cs`), including
    `using static MaydayDomain.MaydayLegId` in `StanceTests.cs` and `Unit/MaydayDomain/DefaultMaydayStructureTests.cs`.

#### Docs (Modify)

*   The READMEs under `Mayday/Mayday/`: namespace names; `Domain/README.md` keeps the planned-layout section and adds a
    pointer to the [non-goal](#non-goals) of re-laying out the namespaces in Ellie's shape.
*   `Mayday/Mayday/README.md`: the namespace map; its "Namespace rules" section uses the new names.

### Step 7: `chore: delete the DataAccess and Ternimal placeholder projects`

*   Delete `DataAccess/` (`DataAccess.csproj`, `Class1.cs`, `README.md`) and `Ternimal/` (`Ternimal.csproj`,
    `Program.cs`, `README.md`). Neither is in `Mayday.sln`.
*   `CLAUDE.md` (root), `docs/architecture/README.md`, `knowledge/INDEX.md`: drop their rows and mentions.

### Step 8: `refactor: give each production project its own test project`

Moves into the new projects with namespaces unchanged, as in step 4; step 9 renames them. The only content changes are
the ones a moved file needs to keep passing and the README merges and splits, both named in the table.

#### New test projects (Create)

Each imports `TestSupport/TestProject.props`, references its subject and `TestSupport`, and gets a `README.md` (from
the moved folder READMEs and `Test/README.md`'s matching parts) and a `CLAUDE.md` whose first line imports the
conventions with `@../TestSupport/CLAUDE.md` (`@../../TestSupport/CLAUDE.md` under `Mayday/`).

| Project | References |
|---|---|
| `GenericTests/GenericTests.csproj` | `Generic`, `TestSupport` |
| `RobotDomainTests/RobotDomainTests.csproj` | `RobotDomain`, `TestSupport` |
| `DynamixelTests/DynamixelTests.csproj` | `Dynamixel`, `TestSupport` |
| `Mayday/MaydayTests/MaydayTests.csproj` | `Mayday/Mayday`, `TestSupport`; copies `Unit/DataAccess/TestData/*.json` to the output |
| `TestSupportTests/TestSupportTests.csproj` | `TestSupport` |

#### Moves (namespaces unchanged)

| From `Test/` | To |
|---|---|
| `Unit/Generic/UnitsNetExtensionsTests.cs`, `Unit/Generic/README.md` | `GenericTests/Unit/` |
| `Unit/RobotDomain/Geometry/{QTests, TransformTests, XyzTests}.cs`, `README.md` | `RobotDomainTests/Unit/Geometry/` |
| `Unit/RobotDomain/Motion/LinearStepsMotionPlanTests.cs`, `README.md` | `RobotDomainTests/Unit/Motion/` |
| `Unit/RobotDomain/Time/{PeriodicSchedulerTests, PeriodicSchedulerCadenceTests}.cs`, `README.md` | `RobotDomainTests/Unit/Time/` |
| `Utilities/RealClockCollection.cs`, `Utilities/README.md` | `RobotDomainTests/Unit/Time/`; the README's `RealClockCollection` section merges into the moved `Time/README.md` and the README is deleted. An xUnit `[CollectionDefinition]` applies only to tests in its own assembly, and only `PeriodicSchedulerCadenceTests` uses it |
| `Unit/Components/ComponentAttachmentTests.cs` | `RobotDomainTests/Unit/Structures/` (it tests `RobotDomain` links and transforms only) |
| `Unit/RobotDomain/README.md` | `RobotDomainTests/README.md` |
| `Unit/Dynamixel/{DriverTests, DynamixelJointFactoryTests, DynamixelRotationalSpeedTests, PeriodicallyBatchedJointDriverTests, StepAngleTests}.cs`, `README.md` | `DynamixelTests/Unit/` |
| `Integration/Dynamixel/NativeSerialPortCommunicationBusTests.cs`, `README.md` | `DynamixelTests/Integration/`; the README's `RotationDirectionOnRobotTests` section moves to `Mayday/MaydayTests/Integration/README.md` |
| `Unit/Base/TestObjectMother.cs`, `README.md` | `Mayday/MaydayTests/Unit/Base/` |
| `Unit/RobotDomain/Structures/FakeJoint.cs`, `README.md` | `Mayday/MaydayTests/Unit/Base/` (only `MaydayLegTests` uses it); the README, which documents only `FakeJoint`, merges into the moved `Unit/Base/README.md` and is deleted |
| `Unit/MaydayDomain/{DefaultMaydayStructureTests, LegPostureByPositionMapDictImplTests, MaydayLegTests, MirroredInYLegPostureByPositionMapTests}.cs`, `README.md` | `Mayday/MaydayTests/Unit/Domain/` |
| `Unit/MaydayDomain/Components/ThoraxTests.cs`, `README.md` | `Mayday/MaydayTests/Unit/Domain/Components/` |
| `Unit/Components/ThoraxTests.cs` | `Mayday/MaydayTests/Unit/Domain/Components/ThoraxViewedFromLegTests.cs` (file renamed, because two `ThoraxTests.cs` would share a folder; the class is renamed in step 9) |
| `Unit/Components/README.md` | split, then deleted: its `ThoraxTests` part merges into `Mayday/MaydayTests/Unit/Domain/Components/README.md`, its `ComponentAttachmentTests` part into `RobotDomainTests/Unit/Structures/README.md` |
| `Unit/MaydayDomain/MotionPlanning/StanceTests.cs`, `README.md` | `Mayday/MaydayTests/Unit/Domain/MotionPlanning/` |
| `Unit/MaydayDataAccess/LegPostureByPositionMapFileRepoTests.cs`, `TestData/*.json`, `README.md` | `Mayday/MaydayTests/Unit/DataAccess/`; the `TestDataDirInfo` path becomes `Unit/DataAccess/TestData` |
| `Unit/Robots/Mayday/MaydayDayRobotFactoryTests.cs`, `README.md` | `Mayday/MaydayTests/Unit/Robots/`; `Unit/Robots/README.md` merges into the moved README and is deleted |
| `Integration/Main/{MaydayLegTests, MaydayRobotTests}.cs`, `README.md` | `Mayday/MaydayTests/Integration/` |
| `Integration/Dynamixel/RotationDirectionOnRobotTests.cs` | `Mayday/MaydayTests/Integration/` (it checks Mayday's legs on the robot) |
| `Integration/MaydayDomain/{DefaultMaydayStructureTests, MaydayLegInverseKinematicsTests, MaydayStructureManualTests}.cs`, `README.md` | `Mayday/MaydayTests/Integration/Domain/` |
| `Integration/MaydayDomain/Base/TestObjectMother.cs`, `README.md` | `Mayday/MaydayTests/Integration/Domain/Base/` |
| `Integration/Robots/Base/TestObjectMother.cs`, `Integration/Robots/Base/README.md` | `Mayday/MaydayTests/Integration/Robots/Base/`; `Integration/Robots/README.md` merges into the moved README and is deleted |
| `Unit/Utilities/HumanVerifierTests.cs`, `README.md` | `TestSupportTests/Unit/` |
| `CLAUDE.md` | `TestSupport/CLAUDE.md`: the conventions for every test project; the placement section rewritten for per-project layout, the pattern file named by its new path, and user secrets described as living on `TestSupport` |

#### Delete

*   `Test/Test.csproj`, `Test/README.md`, `Test/Unit/README.md`, `Test/Integration/README.md` (their content goes to the
    new project READMEs), and the emptied `Test/` folder; `dotnet sln remove Test/Test.csproj`, `dotnet sln add` the
    five new test projects (`Mayday/MaydayTests` into the `Mayday` solution folder).

#### `scripts/test-projects.ps1` (Create)

*   **Type / Scope**: PowerShell, dot-sourced.
*   **Proposed Changes**: `$GatedTestProjects` (the `.csproj` paths of the five projects) and `$UngatedTestProjects`
    (`Ellie/EllieMainTests/EllieMainTests.csproj`), the single source of the project lists for the gate and the
    quarantine ratchet. Paths are relative to the repository root.
*   `gate.ps1` and `quarantine-ratchet.ps1` take a new `-TestProjects` parameter whose default is `$GatedTestProjects`,
    dot-sourced from `$PSScriptRoot/test-projects.ps1` and resolved against `-RepoRoot`. Tests pass their own list.

#### `scripts/gate.ps1` (Modify)

*   The defaults of `-TestCommand`, `-ListTestsCommand` and `-TestRunCommand` (lines 94, 156 and 161 on 2026-11-29)
    take `$Project` as their first parameter, so the Pester tests can still replace them; the Pester fixtures'
    scriptblocks add `$Project` to their `param()`.
*   The gate body loops over `-TestProjects` at the call sites (lines 221, 303 and 315), with the same arguments; the
    `-Quarantined` block (line 324) loops inline. Each step runs every project, prints which ones failed, and then
    fails, so one run shows every failing project.
*   The physical test methods are listed per project, and each runs in its own process with its project. The check
    that at least one physical test is listed counts across all projects, since `GenericTests`, `RobotDomainTests` and
    `TestSupportTests` have none.
*   Results files are named per project (`<project>-run-<i>.trx`, where `<project>` is the `.csproj` file name without
    extension, for example `MaydayTests`); the skipped-test and passing-quarantine checks read all of them.

#### `scripts/quarantine-ratchet.ps1` (Modify)

*   Read the C# files under `Test/` and under the folder of each `-TestProjects` path, at both revisions it compares.
    Step 8 keeps namespaces, so a moved test keeps its name and is recognized.

#### `scripts/Tests/Gate.Tests.ps1`, `scripts/Tests/QuarantineRatchet.Tests.ps1` (Modify)

*   Fixtures use the new paths. New, red first:
    *   the gate runs every listed project and fails when one fails;
    *   the gate fails when no project lists a physical test, and passes when only one does;
    *   the quarantine ratchet sees a quarantined test in a second test project, and recognizes a test that moved
        from `Test/` to a gated project;
    *   a `*Tests.csproj` in the solution that is in neither list fails a test;
    *   a gated test project folder without a `CLAUDE.md` whose first line imports `TestSupport/CLAUDE.md` fails a
        test, so every gated test project imports the conventions.

#### `.github/workflows/ci.yml` (Modify)

*   The two `dotnet test Test/Test.csproj` steps run each gated project (same filters), writing `<project>-test.trx`
    and `<project>-quarantined.trx`; the counting step reads all of them.

#### `scripts/README.md` (Modify)

*   Test project list and paths; `-TestProjects` in the list of injectable parameters of `gate.ps1` and the ratchet;
    the `$Project` parameter of the injectable commands.
*   `scripts/gate.ps1` help text of `-TestCommand`, `-ListTestsCommand` and `-TestRunCommand` (lines 53, 74 and 78):
    "the gated test projects" instead of "the Test project".

#### Docs (Modify)

*   `CLAUDE.md` (root): solution table (test projects), Commands (`dotnet test` per project), the `Test` special-rules
    note and the opening list of projects with their own `CLAUDE.md` (`Test` → `TestSupport`), Testing section
    pointer.
*   `Mayday/README.md` and `Mayday/CLAUDE.md`: `MaydayTests` is Mayday's test project; verify through it.
*   The `dotnet test Test\Test.csproj` commands in the READMEs under `Mayday/Mayday/` (moved from `Main`, `Robots`,
    `MaydayDataAccess` and `MaydayDomain` in step 4): `MaydayTests`.
*   `Dynamixel/CLAUDE.md`: `Test/Unit/Dynamixel` → `DynamixelTests`.
*   The `dotnet test Test\Test.csproj` commands in the READMEs of `Generic`, `Generic/Terminals`, `RobotDomain` and its
    sub-namespace folders (`Behavior`, `Geometry`, `Geometry/SystemNumerics`, `Motion`, `Physics`, `Structures`,
    `Time`) and `Dynamixel`: the new test project.
*   `Ellie/EllieMainTests/README.md`, `Ellie/README.md`: test dependencies.
*   `knowledge/INDEX.md`: component directory test rows.

### Step 9: `refactor: name test namespaces after their test projects`

#### Every `.cs` file in the test projects, `TestSupport` and `Ellie/EllieMainTests/EndToEnd/EllieTests.cs` (Modify)

*   `namespace` and `using` lines follow the test namespace rule at the top of this plan; the types in `TestSupport`
    (`Test.Utilities`, `Test.Unit`, `Test.Unit.Dynamixel`) become `TestSupport`.
*   Also qualified names, aliases and crefs that name a renamed namespace:
    *   `Mayday/MaydayTests/Integration/Robots/Base/TestObjectMother.cs` (`MaydayDomain.Base.TestObjectMother`, which
        resolves relative to the file's own namespace and fails to compile after the rename);
    *   the six `using MaydayTestObjectMother = …` aliases and the `using TestObjectMother = …` alias in
        `Integration/Main/MaydayLegTests.cs`, all naming `Test.Integration.MaydayDomain.Base.TestObjectMother`;
    *   the cref `Main.MaydayLegTests` in `Mayday/MaydayTests/Integration/Domain/DefaultMaydayStructureTests.cs`, which
        the compiler does not check;
    *   the `[TraitDiscoverer]` type names in the four attribute files, `"Test.Utilities.<X>TraitDiscoverer"` →
        `"TestSupport.<X>TraitDiscoverer"`, which the compiler does not check either.
*   `using TestSupport;` in every file that used a `TestSupport` type through its enclosing `Test.*` namespace (for
    example `DriverTests`, `ThoraxTests`, `HumanVerifierTests`); the build finds the rest.
*   `Mayday/MaydayTests/Unit/Domain/Components/ThoraxViewedFromLegTests.cs`: class `ThoraxTests` →
    `ThoraxViewedFromLegTests`, because both `ThoraxTests` classes now share the namespace
    `MaydayTests.Unit.Domain.Components`. Methods unchanged.
*   Note for the PR: this commit changes every test's full name, so for this branch the quarantine ratchet sees every
    test as new. The before/after test inventory (Verification) covers that: the sets of `Tier=Physical`,
    `Tier=Manual` and `Quarantine=true` tests and the skipped tests must be equal before and after.

#### Docs (Modify)

*   Test READMEs and `TestSupport/CLAUDE.md`: namespace names.
*   The `--filter` names in the `dotnet test` commands that step 8 updated.

### Step 10: `docs: record the MAY-59 restructuring`

*   Through the `record-knowledge` skill, with the owner's approval of each record: a task summary, and any finding,
    pitfall or root cause the implementation turns up. Separate commit, because records outlive the code.
*   `docs/designs/may-59-project-structure.md` status → Implemented (ADR 0016); the design's row in
    `docs/designs/README.md` gets the same status.

### Links in historical records (within the step that moves their target)

ADRs and knowledge records keep their text as history; only relative links whose target moved are repointed, in the
commit that moves the target. Files that hold such links today: `docs/adr/0001`–`0007`, `0009`, `0011`, `0013`,
`docs/designs/may-84-review-loop.md`, `knowledge/findings/*`, `knowledge/lessons-learned/*`, `knowledge/pitfalls/*`,
`knowledge/root-causes/*`, `knowledge/task-summaries/*`, and the READMEs and CLAUDE.md files of `Generic`,
`RobotDomain` (and its sub-namespaces), `Dynamixel` and `Ellie`. Each commit ends with a check that every relative
Markdown link resolves.

### Verification Plan

*   **Compilation/Build**: `dotnet build Mayday.sln` in Debug and Release after every commit.
*   **Gate**: `scripts\gate.ps1` after every commit (the Stop hook runs it); the pre-push gate with `-Physical` on push,
    when `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` is `True`.
*   **Pester**: every script test, including the changed `Gate` and `QuarantineRatchet` tests, red before the script
    change and green after.
*   **Test inventory (Goal 6)**: before step 2, save `dotnet test Test/Test.csproj --list-tests` and one list per trait
    filter (`Tier=Physical`, `Tier=Manual`, `Quarantine=true`), plus the skipped tests. After step 2 and step 8 (names
    unchanged) and after step 9 (old names mapped through the test namespace rule), take the same lists, across the
    gated projects from step 8 on. The sets must be equal, except the one documented class rename. Done outside the
    repository and summarized in the PR's `## Test changes` section: every test moves to a gated project, so none
    counts as weakened.
*   **Test conventions load in Claude Code**: in a new Claude Code session, read a file under `GenericTests/` and
    confirm the imported `TestSupport/CLAUDE.md` content is in context (for example, ask which assertion library the
    conventions name). If nested imports do not load, record it as a finding and propose to the owner that the
    conventions move into the root `CLAUDE.md` Testing section.
*   **NsDepCop end to end ([CUJ 1](#cuj-1-a-forbidden-dependency-fails-the-build))**, on a scratch branch after step 5
    and again after step 6: add a domain → behavior use (the build fails with `NSDEPCOP01` naming both types), and a
    domain → `Dynamixel` use (the same, if step 1's cross-project check passed); revert.
*   **Isolation ([CUJ 2](#cuj-2-testing-one-component-builds-only-what-it-needs))**: `dotnet build GenericTests` builds
    no Mayday or Ellie project, confirmed from the build log.
*   **Ellie**: `dotnet test Ellie/EllieMainTests` only after the owner confirms the robot, port and conditions.
*   **Docs**: every relative Markdown link resolves; `rg` for
    `MaydayDomain|ManualBehavior|MaydayDataAccess|Test[/\\]Test\.csproj|Test[/\\]Utilities|\bMain[/\\]|the Test project`
    outside historical records finds nothing.

--------------------------------------------------------------------------------

*Drafted with EGM*
