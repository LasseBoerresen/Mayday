# Pitfall

## Description

A test that checks for leftovers, such as a worktree or scratch folder its script should have removed, by listing the global temp folder (`$env:TEMP`, `[IO.Path]::GetTempPath()`). It holds while tests run one at a time. Once test files run in parallel, other tests create the same kind of folder there at the same time, and the test sees theirs.

## Why It Is Dangerous

The test fails at random, and only when the suite runs in parallel, so it looks like flakiness in the script under test. Worse, if the check is made lenient to stop that, it no longer catches a real leftover. Occurrence:

- 2026-12 (MAY-172): `CoverageBaseline` `GivenAMergeBaseTestFailsTwiceInEnforceMode_…_AndRemovesTheWorktree` looked for leftover `mayday-coverage-baseline-*` worktrees in the shared temp folder. It failed once in the gate after `scripts/pester-parallel.ps1` started running the Pester files in parallel, while another file's coverage tests had a worktree there. Fixed in the commit that made the files run in parallel.

## Warning Signs

A test that lists or counts entries of the temp folder, or asserts it holds no folder matching a pattern; a test that passes alone and fails only in the full, parallel run.

## Preferred Approach

Give each test a temp folder of its own: a new folder under `$TestDrive`, set as `$env:TMP` (and `$env:TEMP` if the script reads it) for the call and restored in `finally`. Then assert the script made its folder there and that the folder holds none afterwards, which also catches an empty leftover. See `scripts/Tests/CoverageBaseline.Tests.ps1`.

## Related Components

[scripts](../../scripts/README.md)
