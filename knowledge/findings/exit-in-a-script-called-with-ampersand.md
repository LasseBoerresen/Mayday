# `exit` in a script called with `&` ends only that script

## Description

In Windows PowerShell 5.1, `exit` in a script file invoked with `&` ends only that script, not the caller's session. The caller continues, and `$LASTEXITCODE` holds the script's exit code. The script's changes to the session's state stay, though: the current location (`Set-Location`) and environment variables (`$env:…`) it set are still set when it returns. Variables it sets, preference variables included, stay in its own scope and do not leak.

## Why It Matters

It lets a test run a script such as `gate.ps1` or `pre-push.ps1` in the test's own session, with no child `powershell` process, and still read its exit code. A process start costs about 0.45 s, 1.8 s with Pester imported ([lesson](../lessons-learned/setup-cost-more-than-the-behavior-under-test.md)), so this is the main saving in the script tests (MAY-172). Without restoring location and environment afterwards, one test's script leaks into the next test, for example a `GIT_DIR` or a changed working directory.

## Evidence

- `scripts/Tests/ScriptTestSupport.ps1`'s `Invoke-InSession` runs a script with `& $Path @Arguments *>&1`, reads `$global:LASTEXITCODE`, and in `finally` restores the location (`Push-Location` / `Pop-Location`) and every environment variable: it removes the ones added and resets the ones changed.
- Its tests in `scripts/Tests/ScriptTestSupport.Tests.ps1` check that a script's `exit` code is returned, and that its location and environment changes are undone.
- The commit "run the script tests in-session on fixtures built once" moved most tests of `gate.ps1`, `pre-push.ps1`, `review-pr.ps1`, the coverage scripts and the quarantine ratchet to `Invoke-InSession` with unchanged assertions; the gate's Pester step passes with them.

## Recommendation

Run a script under test in-session with `Invoke-InSession`, not `& $Path` directly, so its location and environment are restored. Keep one or two tests per script in a real process, for what only a process shows: standard input, the process exit code a hook sees, and a fresh environment.

## Related Components

[scripts](../../scripts/README.md)

## Related Decisions

[ADR 0007](../../docs/adr/0007-infrastructure-code-is-tested-like-product-code.md)
