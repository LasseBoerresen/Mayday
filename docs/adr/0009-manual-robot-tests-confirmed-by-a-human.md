# Manual robot tests confirmed by a human

## Status

Accepted. Amended on 2026-12-29: the person may add a comment after the yes or no, and `HumanVerifier.Confirm` asserts (see the amendment).

## Context

Some robot behavior can only be checked by looking at the robot. Mayday has no sensor that reports where a leg tip is in the world: joint angles come back from the servos, but whether the model behind them matches the physical robot (mounting, rotation direction, posture map) cannot be read back. The echo model predicted that moving all tips forward from sitting sends the right center tip backward, while the owner saw the robot sway as expected. Only the person watching can settle that.

`PhysicalRobotFact` tests drive the robot but need an assertion the code can evaluate. The xUnit test host has no interactive console: `dotnet test` and IDE runners redirect its standard input, so a test cannot read a keyboard answer from its own console.

## Decision

Add a manual tier. `[ManualRobotFact]` marks a test that drives the real robot and asks the watching human a yes/no question through `HumanVerifier`, whose answer is the assertion.

- It carries the trait `Tier=Manual`, so `dotnet test --filter "Tier=Manual"` runs exactly these tests. This is the first use of the `Tier` trait proposed in [ADR 0005](0005-test-tiers-for-physical-and-simulated-runs.md).
- It skips unless both `MAYDAY_ROBOT_IS_CONNECTED` and `MAYDAY_HUMAN_IS_PRESENT` are `True`. The second key keeps an unattended physical run from waiting for an answer. The gate never runs them because its test filter excludes `Tier=Manual`; forcing `MAYDAY_ROBOT_IS_CONNECTED` to `False` is not enough, since the user secrets override the environment.
- `ConsoleWindowHumanPrompt` asks in a new PowerShell window and reads the answer back through a temporary file. `HumanVerifier` accepts `y`/`yes` and `n`/`no` and asks again on anything else; a closed window fails the test.
- A manual test checks its starting state with the human first, so a "no" in the end points at the behavior under test, not at the setup.

## Alternatives Considered

- Read the answer from the test host's console (`Console.ReadLine` or `CONIN$`): the host's input is redirected, and IDE runners have no console at all.
- A manual behavior in `ManualBehavior`, run from `Main`: it can move the robot but records no pass or fail, and is not discoverable or repeatable as a test.
- A sensor or camera that measures tip positions: the right long-term answer, not available today.

## Why

A recorded yes/no from the person at the robot is the only evidence of physical behavior available now. As an xUnit test it is repeatable, named for the behavior it checks, and selectable by trait.

## Consequences

- Benefits: physical behavior gets a test with a pass or fail; the prompt is testable without a human through the `HumanPrompt` seam.
- Costs: a human must be present, and each run takes the robot's real move time.
- Limitations: Windows only, since the prompt opens `powershell.exe`. The answer is subjective: questions must name what to look at and the size of the expected move. The window-opening prompt itself is exercised by use, not by an automated test.

## Related Components

[Test](../../TestSupport/README.md), [Dynamixel](../../Dynamixel/README.md)

## Related ADRs

[0002](0002-hardware-adapter-boundary.md), [0005](0005-test-tiers-for-physical-and-simulated-runs.md), [0006](0006-run-quality-gates-locally.md)

## Related Findings

None recorded.

## Related Root Causes

None recorded.

## Amendment (2026-12-29): a comment after the yes or no

A bare yes or no told the agent or owner reading the result only pass or fail, not what the person saw: which leg lagged, how far the robot tipped ([MAY-165: Need: manual tests have an option to add extra text after either y or n commenting on what was observed, to be taken as feedback by the agent.](https://linear.app/mayday-robot/issue/MAY-165)).

- The answer's first word is the verdict (`y`/`yes` or `n`/`no`, ignoring case); any text after it, less separating punctuation such as `,` or `:`, is an optional comment, as in `y the rear left leg lagged`. A plain `y` or `n` works as before; a word that merely starts with `y` or `n` is not an answer, and the question is asked again. The question says a comment may follow.
- `HumanVerifier.Confirm(question, failureMessage)` replaces `Confirms(question)`, which returned a bool. It asserts itself: it returns on yes, and on no fails the test with `failureMessage` followed by the comment. Asserting inside lets the comment reach the failure message without each test repeating it.
- It writes every question, verdict and comment to the test's `ITestOutputHelper`, the only per-test output xUnit 2 gives, so a pass's comment is kept too. `dotnet test` prints it only at a detailed console verbosity (`--logger "console;verbosity=detailed"`).
- Because the output helper is per test, each manual test class keeps one `ConsoleWindowHumanPrompt` in a static field, so its tests still share one window, and builds a `HumanVerifier` per test from it and the test's output.

The rest of the decision stands. A comment does not make the verdict less subjective, but it records what the person looked at, so a failure can be diagnosed without repeating the run.
