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

## Side Effects

- Reads a pressed key from the console when run by hand in one.

## Verification

- Run: `dotnet test GenericTests\GenericTests.csproj --filter "FullyQualifiedName~GenericTests.Unit.Terminals"`.
