# Unit tests of Generic.Terminals

## Overview

Unit tests of [Generic/Terminals](../../../Generic/Terminals/README.md)
(namespace `GenericTests.Unit.Terminals`).

## Interface

### `SystemKeyboardTests`

File: `SystemKeyboardTests.cs`.

| Test | What it checks |
|---|---|
| `GivenNoKeyPressed_WhenReadKey_ThenFailsWithoutAConsoleAndReturnsWithOne` | `ReadKey` throws `InvalidOperationException` when the test host's input is redirected, as in the gate. Run by hand in a console, it returns within 10 s with no key pressed instead. |

### `AnsiScreenTests`

File: `AnsiScreenTests.cs`. Draws to a `StringWriter`.

| Test | What it checks |
|---|---|
| `GivenNothingShown_WhenShow_ThenClearsTheTerminalDrawsAtTheTopAndScrollsOnlyBelow` | The exact text and escape codes of the first `Show`. |
| `GivenLinesShown_WhenShowOthers_ThenDrawsOverThemWithoutClearing` | A changed line is drawn where it was. |
| `GivenLinesShown_WhenShowTheSame_ThenWritesNothing` | Nothing is written. |
| `GivenHighlights_WhenShow_ThenOnlyThosePartsAreColored` | The color codes stand around the highlighted parts only, with two in one line. |
| `GivenLinesShown_WhenShowTheSameWithAHighlight_ThenDrawsThemAgain` | A changed highlight alone is drawn. |
| `GivenNoConsole_WhenOfConsole_ThenDoesNotFail` | Works with the output redirected, as in the gate. |

## Side Effects

- Reads a pressed key from the console when run by hand in one.

## Verification

- Run: `dotnet test GenericTests\GenericTests.csproj --filter "FullyQualifiedName~GenericTests.Unit.Terminals"`.
