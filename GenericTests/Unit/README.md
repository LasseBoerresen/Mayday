# Unit tests of Generic

## Overview

Unit tests of the shared utility project [Generic](../../Generic/README.md)
(namespace `GenericTests.Unit`). Today they cover
`UnitsNetExtensions.IsAlmostEqualSingleRotation` and
`EnumerableExtensions.Combinations`.

## Interface

### `EnumerableExtensionsTests`

Checks that `Combinations(n)` lists each subset of `n` items once.
File: `EnumerableExtensionsTests.cs`.

| Test | What it checks |
|---|---|
| `GivenThreeItems_WhenCombinationsOfTwo_ThenReturnsEachPairOnceInOrder` | `[1, 2, 3].Combinations(2)` is `[1, 2]`, `[1, 3]`, `[2, 3]`, in that order. |
| `GivenItems_WhenCombinationsOfNone_ThenReturnsOneEmptyCombination` | `Combinations(0)` is a single empty combination. |

### `UnitsNetExtensionsTests`

Checks when two angles count as almost equal modulo full turns.
File: `UnitsNetExtensionsTests.cs`.

| Test | What it checks |
|---|---|
| `GivenAngleAndOther_WhenIsAlmostEqualSingleRotation_ThenReturnsExpected` | Theory with `[InlineData]`: with a precision of 0.1 revolutions, 0 rev is almost equal to 0, 0.01, 1.0, 0.99, -0.99 and 1.99 rev, and not to 0.11 or 1.89 rev. |

The test writes each row's `testId` to xUnit's `ITestOutputHelper`. Two rows
share the `testId` `"6"` (1.99 and 1.89 rev).

## Invariants

- The expectations treat angles a whole number of turns apart as equal, so a
  change to `IsAlmostEqualSingleRotation` that compares raw angle values fails
  the rows for 1.0, 0.99, -0.99 and 1.99 rev.

## Side Effects

- None besides xUnit test output.

## Verification

- Run: `dotnet test GenericTests\GenericTests.csproj --filter "FullyQualifiedName~GenericTests.Unit"`.
  No `Tier=Physical` or `Tier=Manual` tests are included.
