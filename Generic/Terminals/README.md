# Terminals

## Overview

Provide terminal IO, whole lines, single key presses and lines that stay in
place, behind replaceable
interfaces, so consumers can substitute test doubles for the console.

## Responsibility

Provide terminal IO behind replaceable interfaces.

## Interface

- `Generic.Terminals.Terminal` (`Terminal.cs`): interface with
  `Write(string? value)`, `WriteLine(string? value)` and `string? ReadLine()`.
- `Generic.Terminals.SystemTerminal` (`SystemTerminal.cs`): `Terminal` backed by
  `System.Console` (`Console.Write`, `Console.WriteLine`, `Console.ReadLine`).
- Known other implementation: `TestSupport.TestTerminal`
  ([TestSupport/TestTerminal.cs](../../TestSupport/TestTerminal.cs)), a
  test double fed from a `Queue<string>` of input lines.

- `Generic.Terminals.Keyboard` (`Keyboard.cs`): interface with
  `Option<ConsoleKey> ReadKey()`, the oldest key press not read yet, or none
  without waiting. A held key gives a press per repeat; its release is not
  reported, as a console does not say.
- `Generic.Terminals.SystemKeyboard` (`SystemKeyboard.cs`): `Keyboard` backed by
  `Console.KeyAvailable` and `Console.ReadKey`.
- `Generic.Terminals.Screen` (`Screen.cs`): interface with
  `Show(lines, params highlights)`, which shows the lines in place of those
  shown before, with the highlighted parts standing out.
- `Generic.Terminals.Highlight` (`Highlight.cs`): a part of a line, by line, column
  and length, and its `HighlightStyle`: `Colored` or `Filled`.
- `Generic.Terminals.AnsiScreen` (`AnsiScreen.cs`): `Screen` at the top of a
  terminal, drawn with ANSI escape codes to a `TextWriter`.
  `AnsiScreen.OfConsole()` draws on the console.

## Key Concepts

Consumers can substitute a test terminal for console input/output.

## Dependencies

Part of `Generic`; no robot-specific project dependency.

## Dependency Rules

Do not expose device-specific robotics operations here.

## Invariants

- `Terminal.ReadLine` may return null; callers handle missing input
  (`string? ReadLine()` in `Terminal.cs`).
- `Write` and `WriteLine` accept null values (`string? value`).
- `SystemTerminal` holds no state; every call goes straight to `Console`.

- `SystemKeyboard.ReadKey` throws `InvalidOperationException` when the process
  has no console input or it is redirected. Ctrl+C is never read: it stays the
  console's cancel signal.
- `AnsiScreen` writes only when the lines or highlights change, each time in one write, and
  lets only the part of the terminal below them scroll, so other console output
  does not push them away.

## Side Effects

- `SystemTerminal.Write` / `WriteLine` write to the process's standard output.
- `SystemTerminal.ReadLine` reads standard input and blocks until a line or
  end of input arrives.
- `SystemKeyboard.ReadKey` takes the key press from the console without showing it.
- `AnsiScreen.Show` clears the terminal the first time. `OfConsole` makes a
  Windows console follow escape codes, and lets the whole console scroll again
  when the process exits.
- `Terminal` itself has no side effects; they depend on the implementation.

## Architectural Constraints

Keep system IO at the boundary, not inside reusable robot models.

## Common Pitfalls

Do not assume console IO is available in headless tests.

## Verification

- Build: `dotnet build Generic\Generic.csproj`
- `SystemKeyboard` and `AnsiScreen` have unit tests in
  [GenericTests](../../GenericTests/Unit/Terminals/README.md). `TestTerminal` (in `TestSupport`)
  exercises the `Terminal` contract in the Mayday and Ellie tests, run by
  `scripts\gate.ps1`.

## Related ADRs

[Stable abstractions](../../docs/adr/0001-stable-robot-abstractions.md).

## Related Findings

None recorded.

## Related Root Causes

None recorded.

## Related Lessons Learned

None recorded.

## Related Failed Attempts

None recorded.
