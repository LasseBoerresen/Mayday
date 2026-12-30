# GenericTests

## Overview

The test project of [Generic](../Generic/README.md), the shared utilities. It
references only `Generic` and [TestSupport](../TestSupport/README.md), so it
builds no robot project. The conventions are in
[TestSupport/CLAUDE.md](../TestSupport/CLAUDE.md).

## Subdirectories & System Boundaries

| Folder | What it holds |
|---|---|
| [Unit](./Unit/README.md) | `UnitsNetExtensionsTests`: angles almost equal modulo full turns. |
| [Unit/Terminals](./Unit/Terminals/README.md) | `SystemKeyboardTests`: reading a key fails without a console. `AnsiScreenTests`: lines are drawn in one place, and only when they change. |

## Dependencies

`Generic`, `TestSupport`; the packages of `TestSupport/TestProject.props`.

## Invariants

No test here touches hardware, user secrets or the clock; none is
`Tier=Physical`, `Tier=Manual` or quarantined.

## Side Effects

None.

## Verification

- Run: `dotnet test GenericTests\GenericTests.csproj`. The gate runs it
  (listed in `scripts/test-projects.ps1`).

## Related ADRs

[Local gate](../docs/adr/0006-run-quality-gates-locally.md), [test tiers](../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md), [projects are deployment units](../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md).
