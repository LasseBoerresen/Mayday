# Unit tests of the test utilities

## Overview

Unit tests of the shared test infrastructure in
[TestSupport](../../TestSupport/README.md) (namespace `TestSupportTests.Unit`).
Today they cover `HumanVerifier`, through a scripted prompt, and the test
process's side of `ConsoleWindowHumanPrompt`, through a scripted window
instead of a real one.

## Interface

### `HumanVerifierTests`

Checks how `HumanVerifier.Confirm` turns typed answers into a pass or a
failure with the person's comment. File: `HumanVerifierTests.cs`.

| Test | What it checks |
|---|---|
| `GivenAnswers_WhenConfirm_ThenPassesOnYesAndWritesTheFirstClearAnswerWithItsComment` | Theory over `AnswerCases`: `y`, ` YES ` and `y legs moved but the rear left lagged` pass, `n`, `No` and `No, it tipped over ` fail, each after one question; `maybe`, an empty answer, then `yellow`, then `y` passes after four questions. Each writes one output line with the verdict and, when given, the comment. |
| `GivenNoWithAComment_WhenConfirm_ThenFailsWithTheFailureMessageAndTheComment` | `n it tipped over` fails with the caller's failure message followed by ` The person watching commented: it tipped over`. |
| `GivenPlainNo_WhenConfirm_ThenFailsWithTheFailureMessageAlone` | `n` fails with the caller's failure message only. |
| `GivenQuestion_WhenConfirm_ThenAsksItWithTheAllowedAnswersAndInvitesAComment` | The single question asked contains the caller's question, `y/n` and `comment`. |
| `GivenUnclearAnswer_WhenConfirm_ThenAsksAgainSayingACommentMayFollow` | The repeated question starts with `Please answer y or n, optionally followed by a comment. `. |
| `GivenHumanGivesNoAnswer_WhenConfirm_ThenThrows` | A null answer throws `HumanVerifier.NoAnswerException`. |
| `GivenMessage_WhenTell_ThenShowsItWithoutAsking` | `Tell` passes the message to the prompt and asks nothing. |

`ScriptedHumanPrompt`, nested in the test class, is the `HumanPrompt` double:
it records each question in `Questions` and each message in `Messages`, and
returns the next scripted answer. `RecordingTestOutput`, also nested, is the
`ITestOutputHelper` double: it records each written line in `Lines`.

### `ConsoleWindowHumanPromptTests`

Checks how `ConsoleWindowHumanPrompt` shows questions and messages in one
window that stays open. File: `ConsoleWindowHumanPromptTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMessagesBetweenQuestions_WhenTellAndAsk_ThenOneWindowShowsThemInOrderAndAnswers` | Messages and two questions go to one window, in order, each question gets its answer, and the window is still open afterwards. |
| `GivenWindowClosedWithoutAnswer_WhenAsk_ThenReturnsNullAndTheNextAskOpensANewWindow` | A window closed without an answer gives null; the next question opens a second window, which starts at that question. |
| `GivenNoAnswerWithinTheTimeout_WhenAsk_ThenKillsTheWindowAndThrows` | With a 300 ms timeout and no answer, `Ask` kills the window and throws `TimeoutException` naming the question. |
| `GivenOpenWindow_WhenDispose_ThenClosesTheWindowAndDeletesItsDirectory` | `Dispose` asks the window to close (it is not killed) and deletes the exchange directory. |

`ScriptedWindow`, nested in the test class, plays the PowerShell window's part
of the file protocol: it records what it shows, answers each question with the
next scripted answer, closes on a null answer, never answers on
`NeverAnswers`, and exits on a close file.

## Invariants

- No test here opens a real window or touches the robot. The tests use
  `ConsoleWindowHumanPrompt`'s internal constructor, through
  `InternalsVisibleTo`.
- `AnswerCases` follows the `TheoryData<TestInput>` pattern with a test id
  per row, which the assertions pass as their reason. The id is a `string`
  member named `TestId`, not the `TestSupport.TestId` record.

## Side Effects

- `ConsoleWindowHumanPromptTests` create and delete temporary directories
  (`mayday-human-prompt-*`).

## Verification

- Run: `dotnet test TestSupportTests\TestSupportTests.csproj --filter "FullyQualifiedName~TestSupportTests.Unit"`.
  No `Tier=Physical` or `Tier=Manual` tests are included.
