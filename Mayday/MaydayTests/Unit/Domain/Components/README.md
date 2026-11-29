# Mayday.Domain components unit tests

## Overview

Unit tests for the `Thorax` record of
[Mayday.Domain.Components](../../../../Mayday/Domain/Components/README.md)
and its `ViewedFrom` extension: the thorax's own origin, and how a position in
the thorax frame is viewed from a leg.

## Interface

### `ThoraxTests`

Checks the thorax's own origin.
File: `ThoraxTests.cs`.

| Test | What it checks |
|---|---|
| `GivenThorax_WhenGetOrigin_ThenReturnsZeroTransform` | A new `Thorax` has `Origin` equal to `Transform.Zero`. |

A second test,
`GivenThorax_WhenGetLegOrigins_ThenReturnsTransformsOnCircleInCorrectOrder`,
is commented out and does not run. It refers to a `LegOrigins` member that
`Thorax` does not have.

### `ThoraxViewedFromLegTests`

Checks that `Xyz.ViewedFrom(legId)` turns a position in the thorax frame into
the same position in that leg's frame. The class is still named `ThoraxTests`,
in namespace `Test.Unit.Components`; filters by class name alone match both.
File: `ThoraxViewedFromLegTests.cs`. The repository's pattern for
`TheoryData<TestInput>` theories
([test guidance](../../../../../TestSupport/CLAUDE.md)).

| Test | What it checks |
|---|---|
| `GivenXyzInThoraxFrame_WhenViewedFromLeg_ThenReturnsExpectedXyz` | Theory, 12 rows. Rows `0.x`: the thorax origin lies 0.1 m behind each center leg and about 0.113 m behind, 0.007 m to the side of, each corner leg. Rows `1.x`: each leg's own mount position (`Thorax.LeftFrontTransform` etc.) is `Xyz.Zero` in its frame. |

| Record | What it holds |
|---|---|
| `TestInput(Id, MaydayLegId, XyzInThoraxFrame, XyzInLegFrameExpected)` | One case; `Id` is a `TestId`. |

## Invariants

- Pure value checks: no joints, maps, fixtures or time.
- Expected leg-frame positions are written out as numbers or taken from the
  `Thorax` mount transforms; tolerance is the `TestObjectFactory.AssertXyzEqual`
  default of 0.01 m.

## Side Effects

- None.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~Test.Unit.MaydayDomain.Components|FullyQualifiedName~Test.Unit.Components"`
