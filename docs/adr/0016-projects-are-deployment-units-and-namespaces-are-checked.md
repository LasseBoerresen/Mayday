# Projects are deployment units, and Mayday's namespace directions are checked by the build

## Status

Accepted. Amends [ADR 0001](0001-stable-robot-abstractions.md): inside `Mayday/Mayday`, its dependency direction is enforced by NsDepCop rather than by project references. Supersedes ADR 0001's limitation about the `MaydayDomain` to `Dynamixel` project reference, which no longer exists.

## Context

Mayday's application was split over five projects (`MaydayDomain`, `ManualBehavior`, `MaydayDataAccess`, `Robots`, `Main`), while Ellie keeps its whole application in `Ellie/EllieMain` and separates its parts with namespaces. The project split encoded boundaries that in Ellie are namespaces, and a project reference can say only that one project may use every public type of another. It cannot say that a namespace must not use its parent, that siblings must not depend on each other, or that domain code must not use infrastructure. Those rules lived only as prose. `MaydayDomain` also referenced `Dynamixel` without using it ([finding](../../knowledge/findings/mayday-domain-hardware-reference.md)). The problem, the options and the reviews are in [the MAY-59 design](../designs/may-59-project-structure.md) ([MAY-59: Mayday and Ellie have a cleaner project structure before continuing features.](https://linear.app/mayday-robot/issue/MAY-59/mayday-and-ellie-have-a-cleaner-project-structure-before-continuing)).

## Decision

- **A project is a deployment or sharing unit.** Mayday's application is one project, `Mayday/Mayday`, as Ellie's is `Ellie/EllieMain`; each former Mayday project is one namespace in it. `Generic`, `RobotDomain` and `Dynamixel` stay separate projects, because both robots use them, and keep their project references as their boundaries.
- **NsDepCop checks Mayday's namespace directions on every build.** `Mayday/Mayday` has the NsDepCop 3.3.0 analyzer and a `config.nsdepcop` next to its `.csproj`. The config allows everything (`<Allowed From="*" To="*"/>`) and denies, with `Disallowed` entries, each direction Mayday's former project references forbade, plus three that the references allowed but no code used: behavior using data access, and domain or behavior using `Dynamixel`. The project treats warnings as errors, so a violation is error `NSDEPCOP01`, naming both namespaces and both types, in the IDE, in `dotnet build` and with them in the gate, the Stop hook and the pre-push gate. Today's code breaks none of the denied directions, so no baseline of violations exists.
- **A failing build is fixed at its cause.** Loosening `config.nsdepcop` is a Critical change under `CLAUDE.md`'s risk criteria.
- **Stricter rules land one at a time, with their fixes.** These rules are planned, not enforced: no upward dependency inside a project; no reaching past a sibling's or child's own types into its sub-namespaces; no cycles between siblings; `Base` depends on nothing else in its project; `Internal` stays inside its project; domain does not depend on infrastructure beyond the directions above. Today's code breaks each of them in many places. Each becomes `Disallowed` lines in the change that removes the last code breaking it, so a rule is never switched on with violations.

### What NsDepCop 3.3.0 was checked to do

On a scratch solution, before anything depended on it (2026-11-29):

1. A `Disallowed` entry overrides `<Allowed From="*" To="*"/>`: a use it names reports `NSDEPCOP01`.
2. `X.*` also matches `X` itself, as `From` and as `To`; a sibling namespace that the entry does not name is not reported.
3. With `TreatWarningsAsErrors`, `NSDEPCOP01` fails the build; without it, it is a warning and the build passes.
4. A use of a type compiled in another project (for example `Dynamixel.StepAngle` from a domain type) is reported.
5. The package finds `config.nsdepcop` next to the `.csproj` by itself; no `AdditionalFiles` item is needed.

After the change, a temporary use of a `ManualBehavior` type and of a `Dynamixel` type from a `MaydayDomain` type failed the build of `Mayday/Mayday` with both errors.

### Limits

NsDepCop analyzes references written inside type declarations, including `const` fields, `nameof`, `typeof`, attribute arguments and types from other projects. It does not check `using` directives on their own, XML doc `cref`s, or code outside a type declaration, such as the top-level statements of `Program.cs`, which is the composition root and may use anything its project references. It runs on `Mayday/Mayday` only; other projects, test projects and `Ellie/EllieMain` have no config.

```mermaid
flowchart LR
  Robots["Robots"] --> Behaviors["ManualBehavior"]
  Robots --> DataAccess["MaydayDataAccess"]
  Robots --> Domain["MaydayDomain"]
  Robots --> Dynamixel
  Behaviors --> Domain
  DataAccess --> Domain
  DataAccess -.->|allowed, unused| Dynamixel
```

The arrows are the directions the config allows between Mayday's namespaces, besides `Main` (which holds `StartupMode`), which may use all of them. Every other direction between them, and from `MaydayDomain` or `ManualBehavior` to `Dynamixel`, is denied; in particular nothing uses `Main`. Names are the namespaces at the time of this decision.

## Alternatives Considered

- **All rules now, with a baseline.** Every planned rule in allowlists for all production projects, violations reported as warnings, collected from SARIF files and compared with a checked-in baseline, plus a checker for the allowlists and a ratchet for the baseline. The baseline would start large and mostly could not shrink without the deferred re-layout; the machinery re-implements NsDepCop's matching; permanent warnings hide new ones.
- **Debt in the allowlist.** Allow each pair that has violations today and make `NSDEPCOP01` an error. New uses inside an allowed pair pass unseen.
- **`MaxIssueCount` as a ratchet.** It counts, so fixing one violation and adding another passes.
- **Architecture tests with ArchUnitNET.** They read compiled IL, miss uses the compiler removes (`const`, `nameof`) and see compiler-generated types, and give no IDE or build feedback.
- **Source-level architecture tests with Roslyn.** The most custom code to write and test, and the slowest test in the gate, for what NsDepCop already does.
- **Ellie-shaped namespaces for Mayday.** Both robots would share one layout, but every `MaydayDomain` root type needs a placement decision, the move stops being mechanical, and the former project references no longer map one to one to namespace directions.
- **Keep the five projects.** Project references keep enforcing their directions, but cannot express the stricter rules, and Mayday keeps a different structure from Ellie.

## Consequences

- A new use in a denied direction fails the build where it is written, with both types named.
- Mayday's namespace directions are enforced; the stricter rules are not yet. A reader must not take the planned rules as checked.
- Adding a rule is a few lines in `config.nsdepcop`, in the commit that fixes its last violation.
- The project references of `Mayday/Mayday` (`Generic`, `RobotDomain`, `Dynamixel`) no longer say which namespace may use `Dynamixel`; only the config does.
