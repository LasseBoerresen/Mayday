# TestSupport

## Overview

The shared test infrastructure of every test project: the xUnit attributes
that mark physical, manual and quarantined tests, the configuration they read,
the yes/no prompt for manual tests, shared assertions, and test doubles for
`FatalErrorHandler`, `Terminal` and `JointDriver`. It is a class library, not
a test project, and tests no production code itself.

It references only `Generic` and `RobotDomain`, never a robot project, so
every test project, `Ellie\EllieMainTests` included, uses it without Ellie
depending on Mayday (see [EllieMainTests](../Ellie/EllieMainTests/README.md)).
It also holds what the test projects share as files: `TestLibraries.props`
(framework, warnings as errors, the test libraries), `TestProject.props` (that
plus the test runner, imported by each gated test project) and the test
conventions in [CLAUDE.md](CLAUDE.md), which each gated test project's
`CLAUDE.md` imports. The gated test projects are listed in
`scripts/test-projects.ps1`: `GenericTests`, `RobotDomainTests`,
`DynamixelTests`, `Mayday/MaydayTests` and `TestSupportTests`. Every type
is in namespace `TestSupport`.

## Interface

### `PhysicalRobotFactAttribute`

Marks a `[Fact]` that drives the real robot.
File: `PhysicalRobotFactAttribute.cs`.

| Member | What it does |
|---|---|
| Constructor | Sets `Skip` to `TestConfiguration.MaydayRobotIsNotClearToMoveReason` unless `TestConfiguration.IsRobotClearToMove()` is true. |
| Trait | `Tier=Physical`, reported by `PhysicalRobotTraitDiscoverer`. |

Used by `DynamixelTests.Integration.NativeSerialPortCommunicationBusTests` and, in
`MaydayTests.Integration`, `MaydayRobotTests`, `MaydayLegTests` and
`Domain.MotionPlanning.StandStepSitTests`.

### `PhysicalRobotTheoryAttribute`

The `[Theory]` form of `PhysicalRobotFactAttribute`, with the same skip rule
and the same trait.
File: `PhysicalRobotTheoryAttribute.cs`.

| Member | What it does |
|---|---|
| Constructor | Sets `Skip` to `MaydayRobotIsNotClearToMoveReason` unless `IsRobotClearToMove()` is true. |
| Trait | `Tier=Physical`, through `PhysicalRobotTraitDiscoverer`. |

Used by `MaydayTests.Integration.RotationDirectionOnRobotTests`.

### `PhysicalRobotTraitDiscoverer`

Turns both physical attributes into the trait xUnit reports and filters on.
File: `PhysicalRobotFactAttribute.cs`.

| Member | What it does |
|---|---|
| `GetTraits(traitAttribute)` | Yields one trait, `Tier` = `Physical`. |

### `ManualRobotFactAttribute`

Marks a `[Fact]` that drives the real robot and asks the watching person,
through `HumanVerifier`, whether it did what the test expects.
File: `ManualRobotFactAttribute.cs`.

| Member | What it does |
|---|---|
| Constructor | Sets `Skip` to `MaydayRobotIsNotClearToMoveReason` if the robot is not clear to move; otherwise to `MaydayHumanIsNotPresentReason` if `TestConfiguration.IsHumanPresent()` is false. |
| Trait | `Tier=Manual`, reported by `ManualRobotTraitDiscoverer`. |

Used by `MaydayTests.Integration.MaydayLegTests` and
`MaydayTests.Integration.Domain.MaydayStructureManualTests`.

### `ManualRobotTraitDiscoverer`

File: `ManualRobotFactAttribute.cs`.

| Member | What it does |
|---|---|
| `GetTraits(traitAttribute)` | Yields one trait, `Tier` = `Manual`. |

### `QuarantineAttribute`

Marks a test, or every test in a class, as known to fail for a stated reason.
It is not a test attribute itself: it goes beside `[Fact]`, `[Theory]` or one
of the attributes above.
File: `QuarantineAttribute.cs`.

| Member | What it does |
|---|---|
| Constructor `(reason)` | Stores `reason`. Allowed on classes and methods. |
| `Reason` | The reason given. |

Used by `MaydayTests.Integration.MaydayLegTests` and
`RobotDomainTests.Unit.Time.PeriodicSchedulerTests`.

### `QuarantineTraitDiscoverer`

File: `QuarantineAttribute.cs`.

| Member | What it does |
|---|---|
| `GetTraits(traitAttribute)` | Yields `Quarantine` = `true` and `QuarantineReason` = the first constructor argument. |

### `TestConfiguration`

Reads the switches that let a test touch the robot.
File: `TestConfiguration.cs`.

| Member | What it does |
|---|---|
| `Create()` | Builds a new `IConfiguration` from environment variables, then this project's user secrets (optional). |
| `IsRobotClearToMove()` | True only when `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` is exactly `True`. |
| `IsHumanPresent()` | True only when `MAYDAY_HUMAN_IS_PRESENT` is exactly `True`. |
| `MaydayRobotIsNotClearToMoveReason` | Skip message: ``Robot is not clear to move, set config key 'MAYDAY_ROBOT_IS_CLEAR_TO_MOVE' to 'true' to run this test.`` |
| `MaydayHumanIsNotPresentReason` | Skip message: ``No human is present to answer, set config key 'MAYDAY_HUMAN_IS_PRESENT' to 'True' to run this manual test.`` |

Only the attributes in this directory call it.

### `HumanVerifier`

Asks the person watching the robot a yes/no question, for manual tests whose
outcome only a person can see. The person may follow the `y` or `n` with a
comment on what they saw, such as `y the rear left leg lagged` or
`n it tipped over`, which reaches whoever reads the test's result: the agent
or the owner.
File: `HumanVerifier.cs`.

| Member | What it does |
|---|---|
| Constructor `(prompt, output)` | Takes the `HumanPrompt` to ask through and the test's `ITestOutputHelper`. |
| `Tell(message)` | Shows `message` through the prompt without asking anything, for example what the robot is doing. |
| `Confirm(question, failureMessage)` | Asks `"{question} (y/n, optionally followed by a comment on what you saw)"` until the answer, ignoring case and surrounding spaces, starts with the word `y`/`yes` or `n`/`no`. Any text after that word, less separating punctuation (`,.:;!-`), is the comment. Writes `{question} -> yes.` or `-> no.` to the output, followed by ` The person watching commented: {comment}` when there is one. Returns on yes; on no, fails the test (`Assert.Fail`) with `failureMessage`, followed by the same comment sentence. Each repeat of the question is prefixed with `Please answer y or n, optionally followed by a comment. `. |
| `NoAnswerException` | Thrown by `Confirm` when the prompt returns null. Message: `No answer was given to: {question}`. |

Each manual test class keeps one `ConsoleWindowHumanPrompt(timeout: 10 minutes)`
in a static field, so its tests share a window, and builds a `HumanVerifier`
per test from it and the test's `ITestOutputHelper`:
`MaydayTests.Integration.MaydayLegTests`,
`MaydayTests.Integration.Domain.MaydayStructureManualTests`,
`MaydayTests.Integration.Domain.MotionPlanning.LeanManualTests`,
`MaydayTests.Integration.Domain.MotionPlanning.WalkingManualTests` and
`MaydayTests.Integration.Behaviors.SwayBehaviorManualTests`.

A failure shows the comment in its message. The comments of passed questions
are in the test's output, which `dotnet test` prints only at a detailed
console verbosity: run manual tests with
`--logger "console;verbosity=detailed"` to read them.

### `HumanPrompt`

Shows questions and messages to a person and returns the lines they type.
File: `HumanPrompt.cs`.

| Member | What it does |
|---|---|
| `Ask(question)` | Returns the answer, or null when none was given. |
| `Tell(message)` | Shows the message without waiting for an answer. |

### `ConsoleWindowHumanPrompt`

The `HumanPrompt` for real runs. It opens a separate PowerShell window, because
`dotnet test` and IDE runners redirect the test host's standard input. One
window, titled `Mayday manual test`, opens at the first question or message and
stays open, showing every message, question and answer in order, so the person
watching sees what the robot is doing between questions. `IDisposable`.
File: `HumanPrompt.cs`.

| Member | What it does |
|---|---|
| Constructor `(timeout)` | How long `Ask` waits for an answer. |
| `Ask(question)` | Shows `question` in the window, opening it if none is open, and reads an `Answer`. Returns the typed text, or null when the window is closed without answering; the next call then opens a new window. |
| `Tell(message)` | Shows `message` in the window, opening it if none is open, and returns at once. |
| `Dispose()` | Asks the window to close, kills it after 2 s if it has not, and deletes its files. Also runs when the test process exits, so a prompt kept in a static field closes too. |

`Ask` and `Tell` throw `PlatformNotSupportedException` when not on Windows,
`InvalidOperationException` when the window cannot be started, and
`ObjectDisposedException` after `Dispose`. `Ask` throws `TimeoutException`
(`No answer within {timeout} to: {question}`) after killing the window when the
timeout passes.

The test process and the window exchange numbered files in a temporary
directory: `NNNNNN.message.txt`, `NNNNNN.question.txt` and `NNNNNN.close.txt`
from the test process, `NNNNNN.answer.txt` from the window. Each is written
under a `.tmp` name and then renamed, so neither side reads half a file. The
window reads them in order, and also exits when the test process is gone. An
internal constructor takes the window opener, so the tests replace the window
with a scripted one (`InternalsVisibleTo` `TestSupportTests`).

### `RecordingFatalErrorHandler`

A `FatalErrorHandler` (from `RobotDomain.Time`) that records the exception
where production ends the process, so a failing periodic loop shows up as a
failed assertion instead of taking down the test host.
File: `RecordingFatalErrorHandler.cs`.

| Member | What it does |
|---|---|
| `Handle(exception)` | Adds `exception` to `Exceptions`. Never throws or exits. |
| `Exceptions` | The recorded exceptions, oldest first; safe to read from any thread. |

Used by `DynamixelTests.Unit.PeriodicallyBatchedJointDriverTests`,
`RobotDomainTests.Unit.Time.PeriodicSchedulerTests`,
`RobotDomainTests.Unit.Time.PeriodicSchedulerCadenceTests` and Ellie's
`EndToEnd/EllieTests.cs`.

### `TestTerminal`

A scripted `Terminal` (from `Generic.Terminals`): it reads from a queue
instead of the keyboard and writes to the console.
File: `TestTerminal.cs`.

| Member | What it does |
|---|---|
| Constructor `(inputLines)` | Uses the given `Queue<string>` itself, not a copy. |
| `Write(value)` / `WriteLine(value)` | Writes to `Console`. |
| `ReadLine()` | Returns null when the queue is empty, without waiting. Otherwise dequeues the next line, echoes it with `Console.WriteLine` and returns it. |
| `InputLine(line)` | Adds `line` to the end of the queue. |

Used by the terminal behaviors' tests of `RobotDomainTests`, `MaydayTests` and
`EllieMainTests`, and by Ellie's `EndToEnd/EllieTests.cs`.

### `TestObjectFactory`

Shared tolerances, assertions and a mock joint for unit and integration tests.
Static class, namespace `TestSupport`. File: `TestObjectFactory.cs`.

| Member | What it does |
|---|---|
| `CreateMockJoint()` | A `Mock<Joint>` attached `LinkFirst` between new `Base` and `Thorax` links, with `Transform.Zero` and `RotationDirection.Forward`. |
| `AssertTransformEqual(testId, expected, actual)` | Asserts `Transform.IsAlmostEqual` within 0.01 m and 0.01 rev. |
| `AssertXyzEqual(testId, expected, actual[, precision])` | Asserts `Xyz.IsAlmostEqual` within `precision`, default 0.01 m. |
| `AssertLengthEqual(testId, expected, actual[, precision])` | Asserts the absolute difference is at most `precision`, default 0.01 m. |
| `TestMessage(testId, expected, actual)` | The failure message the assertions use: test id, expected and actual. |
| `DataFor_GivenLegWithJointsAtZero_WhenGetLinkTransform_ThenReturnsExpected()` | Expected link transforms (`CoxaMotor` to `Tip`) of a leg with all joints at zero, in the leg's own frame (`CoxaMotor` at the origin), as positional `TheoryData<string, LinkName, Transform>`. |
| `TimeProvider` | A fresh `Mock.Of<TimeProvider>()`. No test uses it. |

Used by `MaydayTests.Unit.Domain` (with its `Components`),
`RobotDomainTests.Unit.Geometry`, `RobotDomainTests.Unit.Structures`,
`MaydayTests.Integration` and `MaydayTests.Integration.Domain`. Its default tolerances are 1 cm and 0.01 rev
(3.6°); a test that needs finer checks passes its own `precision`.

### `TestId`

Names one case of a theory, so a failure says which row failed. Record with
implicit conversions from and to `string`, namespace `TestSupport`. File:
`TestId.cs`. Used by the `TestInput` records of `ThoraxViewedFromLegTests` and
`DriverTests`, and by integration tests.

### `EchoJointDriver`

A hardware-free `JointDriver` whose joints report the target of their last
goal as their angle. Namespace `DynamixelTests.Unit`. File:
`EchoJointDriver.cs`.

| Member | What it does |
|---|---|
| Constructor `(state)` | Sets the `JointState` every joint starts with. |
| `SetGoalAngleFor(id, goal)` | Stores `goal` as the joint's `AngleGoal` and its `Target` as `Angle`. |
| `GetState(id)` | Returns the stored state, or the initial state for a joint not yet seen. |
| `Initialize(id, rotationDirection)`, `Dispose()` | Do nothing. |

[CLAUDE.md](CLAUDE.md) and the Dynamixel `CLAUDE.md` point to it
for hardware-free checks; no test in the repository uses it today. It keeps
its state in memory.

## Key Concepts

Tests are hardware-independent by default. Physical tests are marked
`PhysicalRobotFact`/`PhysicalRobotTheory`, which carry the trait
`Tier=Physical`. The Claude Code Stop hook's gate excludes `Tier=Physical` and
`Tier=Manual`. The pre-push gate runs `Tier=Physical` on the robot, each test
method in its own process, and fails on any skipped test outside `Tier=Manual`
([ADR 0011](../docs/adr/0011-pre-push-gate-drives-the-robot.md)).

Manual tests (`[ManualRobotFact]`, trait `Tier=Manual`) drive the real robot
and ask the person watching a yes/no question through `HumanVerifier`; the
person may add a comment after the yes or no. See
[ADR 0009](../docs/adr/0009-manual-robot-tests-confirmed-by-a-human.md).

A test known to fail is marked `[Quarantine("reason")]`, on the method or the
class. It gets the trait `Quarantine=true`, so `--filter "Quarantine!=true"` is
the blocking run and `--filter "Quarantine=true"` lists what is still broken.
Quarantine records a failure with its cause; it never changes what a test
expects. Fix the test or the code, then remove the attribute: the pre-push
gate fails while a quarantined test passes.

## Invariants

- A physical or manual test runs only when `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` is
  the exact, case-sensitive string `True`. A missing key, `False`, or `true`
  skips it. (The clear-to-move skip message says `'true'`, but only `True`
  passes the check.)
- A manual test also needs `MAYDAY_HUMAN_IS_PRESENT` to be exactly `True`, so
  an unattended physical run never waits for an answer. When both keys are
  missing, the skip reason is the clear-to-move one.
- User secrets override environment variables: `Create()` adds environment
  variables first and user secrets second, and the later source wins. An
  environment variable cannot switch a physical test on or off while the
  secrets hold the key
  ([root cause](../knowledge/root-causes/user-secrets-override-environment.md)).
  So the gates keep physical and manual tests out by filtering on the traits,
  not only by configuration.
- The trait names and values (`Tier=Physical`, `Tier=Manual`,
  `Quarantine=true`) are what `scripts\gate.ps1` and
  `.github\workflows\ci.yml` filter on. Renaming them changes which tests the
  gates run.
- The discoverers are found by name (`"TestSupport.…TraitDiscoverer"`,
  assembly `"TestSupport"`): moving or renaming them silently drops the traits.
- `TestSupport.csproj` carries the `UserSecretsId`, because
  `AddUserSecrets<TestConfiguration>()` reads it from the assembly that declares
  `TestConfiguration`. Every test project therefore reads the same secrets file.
- References only `Generic` and `RobotDomain`: no robot project, so a helper
  that needs Mayday or Ellie types belongs in that robot's test project.
- `HumanVerifier.Confirm` settles only on a clear yes or no as the answer's
  first word; it asks again for anything else, so it can ask several times. A
  word that merely starts with `y` or `n`, such as `yellow`, is not an answer.
  An answer that begins with the word `no`, such as `no idea`, is a no with a
  comment; `not sure` is asked again.
- Physical tests keep `FailFastFatalErrorHandler`; `RecordingFatalErrorHandler`
  is for hardware-free tests only.
- `TestTerminal` uses an unsynchronized `Queue<string>`.

## Side Effects

- The attribute constructors read configuration, through `TestConfiguration`:
  environment variables and the user-secrets file of `UserSecretsId`
  `de615b0d-591a-44e6-8040-6f9239d5d5dc`. Each call to `IsRobotClearToMove()`
  or `IsHumanPresent()` builds a new configuration.
- `ConsoleWindowHumanPrompt` creates a temporary directory
  (`mayday-human-prompt-*`) at the first `Ask` or `Tell`, writes `prompt.ps1`
  and the exchange files there, and starts `powershell.exe -NoProfile
  -ExecutionPolicy Bypass` with `UseShellExecute = true`, in a new window.
  `Ask` blocks the calling thread until the answer arrives, the window closes
  or the timeout passes; `Tell` does not block. `Dispose`, or the end of the
  test process, closes the window and deletes the directory.
- `TestTerminal` writes to the console.
- `TestObjectFactory`, `TestId` and `EchoJointDriver`: none.
- `HumanVerifier`: none beyond its prompt and writing each question, verdict
  and comment to the test's output.
- `RecordingFatalErrorHandler`: none beyond its own list.

## Verification

- `HumanVerifier` and `ConsoleWindowHumanPrompt` have unit tests in
  [TestSupportTests](../TestSupportTests/Unit/README.md):
  `dotnet test TestSupportTests\TestSupportTests.csproj`.
  They use a scripted prompt or a scripted window and open no window. The
  PowerShell window script itself is exercised only by the manual tests.
- No test checks the attributes, their traits, `TestConfiguration`,
  `RecordingFatalErrorHandler`, `TestTerminal`,
  `TestObjectFactory`, `TestId` or `EchoJointDriver` directly. The tests listed above under each type use them.

## Related ADRs

[Quarantine](../docs/adr/0004-quarantine-failing-tests-with-a-trait.md),
[test tiers](../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md),
[manual robot tests](../docs/adr/0009-manual-robot-tests-confirmed-by-a-human.md),
[pre-push gate drives the robot](../docs/adr/0011-pre-push-gate-drives-the-robot.md).

## Common Pitfalls

[Physical runs](../knowledge/pitfalls/physical-runs.md), [periodic loops in tests](../knowledge/pitfalls/periodic-loops-in-tests.md), [posture map silent fallback](../knowledge/pitfalls/posture-map-silent-fallback.md).

## Related Lessons Learned

[Goal versus measured state](../knowledge/lessons-learned/goal-versus-measured-state.md), [Tests must discriminate](../knowledge/lessons-learned/tests-must-discriminate.md), [Predict on echo before hardware](../knowledge/lessons-learned/predict-on-echo-before-hardware.md), [Ratchet by pattern reading](../knowledge/lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md).
