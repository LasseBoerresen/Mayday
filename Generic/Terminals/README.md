# Terminals

## Overview

Provide terminal IO, whole lines and single key presses, behind replaceable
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

## Side Effects

- `SystemTerminal.Write` / `WriteLine` write to the process's standard output.
- `SystemTerminal.ReadLine` reads standard input and blocks until a line or
  end of input arrives.
- `SystemKeyboard.ReadKey` takes the key press from the console without showing it.
- `Terminal` itself has no side effects; they depend on the implementation.

## Architectural Constraints

Keep system IO at the boundary, not inside reusable robot models.

## Common Pitfalls

Do not assume console IO is available in headless tests.

## Verification

- Build: `dotnet build Generic\Generic.csproj`
- `SystemKeyboard` has a unit test in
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
