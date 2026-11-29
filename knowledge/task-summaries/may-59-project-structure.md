# Mayday has Ellie's project structure, with namespace rules checked (MAY-59)

## Problem

Mayday's code was split across five projects (`MaydayDomain`, `ManualBehavior`, `MaydayDataAccess`, `Robots`,
`Main`) plus two empty placeholders (`DataAccess`, `Ternimal`), while Ellie is one project with one namespace per
folder. Every test lived in one `Test` project that referenced every production project, so testing `Generic` built
Mayday, and the boundaries between Mayday's projects were checked only by project references
([MAY-59: Mayday and Ellie have a cleaner project structure before continuing features.](https://linear.app/mayday-robot/issue/MAY-59/mayday-and-ellie-have-a-cleaner-project-structure-before-continuing),
[design](../../docs/designs/may-59-project-structure.md)).

## Solution

In the order of the design's implementation plan, each step building and passing the gate:

1. `refactor: move shared test helpers into TestSupport`: a class library holding the tier attributes,
   `TestConfiguration` (and the `UserSecretsId`), `HumanVerifier`, `TestObjectFactory`, `TestId`, `EchoJointDriver`,
   and the shared props files `TestLibraries.props` and `TestProject.props`. Ellie's tests reference it instead of
   `Test`.
2. `refactor: remove the unused PrintErrorToConsole` and `refactor: treat warnings as errors in the rest of Mayday`.
3. `refactor: move Mayday's projects into Mayday/Mayday`: one executable project, one folder per former project.
   `.claude/settings.json` gained ask rules for `Mayday.exe`/`Mayday.dll`, with the owner's approval.
4. `feat: fail Mayday's build on dependency directions its projects forbade`: NsDepCop 3.3.0 with
   `Mayday/Mayday/config.nsdepcop`, an allow-all config with `Disallowed` entries, so a forbidden namespace
   dependency fails the build with `NSDEPCOP01` ([ADR 0016](../../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md)).
5. `refactor: give Mayday's code namespaces under Mayday`: `Mayday.Domain`, `Mayday.Behaviors`, `Mayday.DataAccess`,
   `Mayday.Robots`, `Mayday`.
6. `chore: delete the DataAccess and Ternimal placeholder projects`.
7. `refactor: give each production project its own test project`: `GenericTests`, `RobotDomainTests`,
   `DynamixelTests`, `Mayday/MaydayTests`, `TestSupportTests`. `scripts/test-projects.ps1` lists the gated ones and
   the deliberately ungated `Ellie/EllieMainTests`; `gate.ps1` runs every listed project (listing and running physical
   tests per project) and the quarantine ratchet reads their folders as well as `Test/`. The test conventions moved to
   `TestSupport/CLAUDE.md`, which each test project's `CLAUDE.md` imports on its first line.
8. `refactor: name test namespaces after their test projects`: `<project>.<folder path>`, `TestSupport` for the shared
   types; the trait discoverer names, which xUnit looks up by string, changed with them.

Verification, at each step: the solution built in Debug; the gate passed in Debug (254 hardware-free tests and every
Pester test, unchanged in count from before the change); the test inventory per method (104 methods; 5
`Tier=Physical`, 3 `Tier=Manual`, none quarantined) was equal after the TestSupport move, after the split and, mapped
through the namespace rule, after the rename. A probe file added a forbidden `Mayday.Domain` → behavior use and a
`Mayday.Domain` → `Dynamixel` use; both failed the build with `NSDEPCOP01`, and the probe was removed. Building
`GenericTests` builds only `Generic`, `RobotDomain` and `TestSupport`. The ratchet holds against `origin/master` after
the rename.

Not run: the physical gate (it runs on push, under the operator's flag), `Ellie/EllieMainTests` (only after the owner
confirms the robot, port and conditions), and the check in a fresh Claude Code session that a test project's
`CLAUDE.md` import loads `TestSupport/CLAUDE.md`.

## Decisions Made

- Projects are deployment units; namespaces inside one are checked by an analyzer
  ([ADR 0016](../../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md)).
- An explicit list of gated test projects, with a Pester test that every `*Tests.csproj` in the solution is gated or
  explicitly ungated, over discovery by name, which would pick up `Ellie/EllieMainTests`.
- `-TestProjects` is resolved in the script body, not as the parameter default (see the
  [finding](../findings/psscriptroot-empty-in-param-defaults.md)).

## Tradeoffs

- NsDepCop checks namespaces only within one project, and an allow-all config with denials lets a new namespace in
  unchecked until a rule names it (ADR 0016).
- The namespace rename makes every test new to the quarantine ratchet for this branch; the inventory check stands in
  for it.
- Moving tests between projects and renaming them in separate commits keeps the ratchet able to recognize the moves.

## Follow-up Work

- Confirm in a fresh Claude Code session that the nested `@` import loads the test conventions; if not, move them
  into the root `CLAUDE.md` (design, Verification Plan).

## Related ADRs

[ADR 0001](../../docs/adr/0001-stable-robot-abstractions.md),
[ADR 0011](../../docs/adr/0011-pre-push-gate-drives-the-robot.md),
[ADR 0016](../../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md).

## Related Findings

[MaydayDomain referenced Dynamixel (resolved)](../findings/mayday-domain-hardware-reference.md),
[$PSScriptRoot is empty in param defaults](../findings/psscriptroot-empty-in-param-defaults.md).

## Related Root Causes

None recorded.

## Related Lessons Learned

[A ratchet that reads C# by pattern has a long tail of bypasses](../lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md).
