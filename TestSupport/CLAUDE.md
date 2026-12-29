# Test conventions

The conventions of every test project. Each gated test project's `CLAUDE.md` imports this file on its first line, and `scripts/Tests/TestProjects.Tests.ps1` fails when one does not. xUnit with AwesomeAssertions and Moq. Read [README.md](README.md) for the shared test infrastructure and each test project's `README.md` for what lives where.

## Placement

- **Project:** a test goes in the test project of the production project that declares the type it tests: `GenericTests`, `RobotDomainTests`, `DynamixelTests`, `Mayday/MaydayTests`, `TestSupportTests` (tests of this project), or `Ellie/EllieMainTests`. A test of a Mayday leg on the robot belongs in `MaydayTests` even when it drives `Dynamixel` types.
- **Folder:** `Unit/<namespace path>/` for one collaborator in isolation, `Integration/<namespace path>/` for several real components together, mirroring the production namespace below the project's root.
- **Namespace:** the test project's name followed by the file's folder path inside it: `Mayday/MaydayTests/Unit/Domain/Components/ThoraxTests.cs` is in `MaydayTests.Unit.Domain.Components`. Types in `TestSupport` are in `TestSupport`. A test's full name is its identity for the quarantine ratchet, so renaming a namespace makes its tests count as new.
- **New test project:** import `TestSupport/TestProject.props`, reference the subject and `TestSupport`, start its `CLAUDE.md` with an `@` import of this file, and list it in `scripts/test-projects.ps1`, or the gate never runs it.
- **Helpers:** this project holds what more than one test project uses: the tier attributes, `TestConfiguration`, `TestTerminal`, `TestObjectFactory`, `TestId`, and `EchoJointDriver` for hardware-free joints. A helper used by one test project stays in it; object mothers live in each area's `Base/TestObjectMother.cs`. Reuse them and the `TestSupport` helpers before writing new helpers. An xUnit `[CollectionDefinition]` must sit in the assembly of the tests that use it.

## Naming and shape

- Test names: `Given<State>_When<Action>_Then<Outcome>`, with `// Given`, `// When`, `// Then` sections in the body.
- **Several inputs, one behavior:** a `[Theory]` with `[MemberData]` backed by `TheoryData<TestInput>`, one row per case. `TestInput` is a record nested in the test class with descriptive members for inputs and expected results; build cases with named arguments and a `TestId`. Pattern: `Mayday/MaydayTests/Unit/Domain/Components/ThoraxViewedFromLegTests.cs`.
- Single simple values may use `[InlineData]`. Use a loop only when iteration itself is the behavior under test.

## Time and determinism

Use `TimeProvider` and `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`) to control time. Advance the fake clock instead of sleeping on the wall clock. For code that blocks on its delays, such as a stand-up, use `SimulatedClock` (`MaydayTests`): waiting on it runs the simulation on instead of taking real time.

## Physical tests

`[PhysicalRobotFact]` / `[PhysicalRobotTheory]` tests drive the real robot. They skip unless `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE` is `True` in the user secrets of `TestSupport` or the environment. The value is `False` on the development machine; keep it that way unless the user sets it themselves. Mark any new test that needs hardware with one of these attributes: they carry the trait `Tier=Physical`, which keeps them out of the Stop hook's gate. The pre-push gate runs them on the robot, so a code push moves it. Never use `Skip`: the pre-push gate fails on a skipped test outside `Tier=Manual`. It also refuses to quarantine a test that exists on `master`: fix it. Only a new test may arrive `[Quarantine]`d, with the `MAY-` issue that will fix it in the reason.

`[ManualRobotFact]` tests also need a person at the robot: they ask yes/no questions through `HumanVerifier` and skip unless `MAYDAY_HUMAN_IS_PRESENT` is `True` as well. Use them for physical behavior no sensor can report. Confirm the starting state with the human before the move under test, and phrase each question with what to look at and the expected size of the move. Never set `MAYDAY_HUMAN_IS_PRESENT` yourself. The person may add a comment after the `y` or `n`: a failure carries it in its message, and a pass writes it to the test's output, so run manual tests with `--logger "console;verbosity=detailed"` and take the comments as feedback.
