# In the script tests, setup cost more than the behavior under test

## Situation

The gate's Pester step took 189 s (in MAY-172, 2026-12-20) to 395 s (the dev PC under load) and ran its files one after another. Most tests started a child `powershell` to run the script under test and built a scratch git repository of their own; eleven `review-pr.ps1` prompt tests ran the same review eleven times; each complexity ratchet test ran a real `dotnet build`.

## Observation

Measured on the dev PC (Ryzen 5 5600H, 6 cores / 12 threads, Windows PowerShell 5.1, Windows Defender on), with other sessions building at the same time, so noisy:

| Step | Cost |
|---|---:|
| Start a `powershell` process | about 0.45 s |
| Start one that imports Pester | about 1.8 s |
| `git init` | 60–110 ms |
| `git commit` | about 200 ms |
| `git worktree add` and remove | about 215 ms |
| Run `gate.ps1` in the test's session | 0.1–0.3 s |

The behavior under test, a script deciding from a few files, took a fraction of the setup around it. Building fixtures once per file, running scripts in-session ([finding](../findings/exit-in-a-script-called-with-ampersand.md)), sharing one review run and faking the build cut the serial total from 395 s to 117 s. Running the files in 12 worker processes then gave about 40 s wall, not 117 / 12: each file ran 2–4 times slower beside the others, and CPU sampling showed Windows Defender using about half as much CPU as PowerShell, so it roughly doubles the cost of parallel runs.

## Recommendation

Before speeding up a slow test suite, time its setup steps: processes, git repositories, builds. Build a fixture once per file (`BeforeAll`) and copy it per test (`Copy-Fixture`); run scripts in-session with `Invoke-InSession`; keep a real process or a real build only for the few tests whose behavior needs one. Expect parallel workers on this PC to give much less than one speed-up per core while Defender scans each new process and file.

## Related Components

[scripts](../../scripts/README.md), [quality-gates](../../quality-gates/README.md)

## Related Tasks

[MAY-172: Need: the gate's Pester tests run in under 20 s and still test the same behavior](https://linear.app/mayday-robot/issue/MAY-172)
