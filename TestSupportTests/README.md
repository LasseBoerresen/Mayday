# TestSupportTests

## Overview

The test project of [TestSupport](../TestSupport/README.md), the shared test
infrastructure. It references only `TestSupport`. The conventions are in
[TestSupport/CLAUDE.md](../TestSupport/CLAUDE.md).

## Subdirectories & System Boundaries

| Folder | What it holds |
|---|---|
| [Unit](./Unit/README.md) | `HumanVerifierTests`: typed answers to yes or no, through a scripted prompt; `ConsoleWindowHumanPromptTests`: one window that stays open, through a scripted window. |

## Dependencies

`TestSupport`; the packages of `TestSupport/TestProject.props`.

## Invariants

No test here opens a window or touches hardware.

## Side Effects

None.

## Verification

- Run: `dotnet test TestSupportTests\TestSupportTests.csproj`. The gate runs
  it (listed in `scripts/test-projects.ps1`).

## Related ADRs

[Local gate](../docs/adr/0006-run-quality-gates-locally.md), [test tiers](../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md), [projects are deployment units](../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md).
