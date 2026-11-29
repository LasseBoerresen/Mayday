# $PSScriptRoot is empty in a script's parameter defaults under Windows PowerShell

## Description

When a script runs under Windows PowerShell 5.1 with `powershell -File`, `$PSScriptRoot` is an empty string while the
default values of its `param()` block are evaluated. It is set in the script body. A default such as
`[string[]] $TestProjects = $(. (Join-Path $PSScriptRoot 'test-projects.ps1'); $GatedTestProjects)` therefore fails
before the script starts.

## Why It Matters

The gate and the quarantine ratchet run as `powershell -File` from the hooks and from their Pester tests. A default
that reads a file next to the script breaks every run that does not pass the parameter, with an error that points at
`Join-Path`, not at the default.

## Evidence

While implementing MAY-59, `scripts/quarantine-ratchet.ps1` got that default. Its Pester tests, which start the
script with `powershell -NoProfile -ExecutionPolicy Bypass -File`, failed 27 of the 82 gate and ratchet tests with:

```text
Join-Path : Cannot bind argument to parameter 'Path' because it is an empty string.
At ...\scripts\quarantine-ratchet.ps1:36 char:47
+     [string[]] $TestProjects = $(. (Join-Path $PSScriptRoot 'test-pro ...
```

Moving the lookup into the body made all 82 pass:

```powershell
if (-not $PSBoundParameters.ContainsKey('TestProjects')) {
    . (Join-Path $PSScriptRoot 'test-projects.ps1')
    $TestProjects = $GatedTestProjects
}
```

Only Windows PowerShell 5.1 was tried; PowerShell 7 was not.

## Recommendation

In scripts the hooks run, compute a default that needs `$PSScriptRoot` in the body, guarded by
`$PSBoundParameters.ContainsKey`, as `scripts/gate.ps1` and `scripts/quarantine-ratchet.ps1` do for `-TestProjects`.
Defaults that only use other parameters, or `$RepoRoot`-style fallbacks resolved in the body, are unaffected.

## Related Components

[scripts](../../scripts/README.md).

## Related Decisions

[ADR 0007](../../docs/adr/0007-infrastructure-code-is-tested-like-product-code.md),
[MAY-59 task summary](../task-summaries/may-59-project-structure.md).
