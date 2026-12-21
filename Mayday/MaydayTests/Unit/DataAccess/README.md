# Mayday.DataAccess unit tests

## Overview

Unit tests for `LegPostureByPositionMapFileRepo` and `LegRegionsFileRepo` of
[Mayday.DataAccess](../../../Mayday/DataAccess/README.md)
(namespace `MaydayTests.Unit.DataAccess`): loading a leg posture-by-position map
from a JSON file, and saving and loading the legs' regions. The first class
also holds a by-hand builder of a new map.

## Interface

### `LegPostureByPositionMapFileRepoTests`

Checks that a map file loads into a working `LegPostureByPositionMap`, and
that an empty file is rejected.
File: `LegPostureByPositionMapFileRepoTests.cs`.

| Test | What it checks |
|---|---|
| `GivenMapFileWithOneMappingAndNeighbor__WhenLoad__ThenMapShouldUseThatMapping` | `Load()` of `SingleLegPostureByPositionMap.json` gives a map whose `GetFor(Xyz(0,0,0), …)` returns `MaydayLegPosture.FromRevolutions(0.1, 0.2, 0.3)`. |
| `GivenEmptyMapFile__WhenLoad__ThenThrowsEmptyMapException` | `Load()` of `EmptyLegPostureByPositionMap.json` throws `LegPostureByPositionMapDictImpl.EmptyMapException`. |
| `RebuildDictLegPostureByPositionMap` | **Manual, not a test.** Trait `Tier=Manual` and `[Fact(Skip = …)]`, so it never runs unless the `Skip` is removed by hand. Builds a new map with `LegPostureByPositionMapDictImpl.BuildNew(BuildAngleStep)`, prints it and stores it with `Store()`. |

### `LegRegionsFileRepoTests`

Each test works in a directory of its own under the system's temporary path,
holding a small stand-in for the posture map file, which the repo only hashes.
The survey gives every leg two cells.
File: `LegRegionsFileRepoTests.cs`.

| Test | What it checks |
|---|---|
| `GivenNoRegionsFile_WhenLoad_ThenNone` | Nothing saved loads nothing. |
| `GivenStoredSurvey_WhenLoadUnderTheSameKey_ThenGivesTheSameCellsBesideTheMap` | `ForDefaultMapIn` saves `DefaultLegRegions.json` in the directory, and a new repo loads every leg's cells back as stored. |
| `GivenStoredSurvey_WhenLoadUnderAnotherBuildKey_ThenNone` | Another build key loads nothing. |
| `GivenStoredSurvey_WhenTheMapFileChangesAndLoad_ThenNone` | A changed map file loads nothing. |
| `GivenStoredSurvey_WhenStoreAnotherUnderANewKey_ThenReplacesItAndLeavesNoOtherFile` | A second store replaces the first, and the temporary file it writes is gone. |
| `GivenRegionsFileWithAnUnknownLegName_WhenLoad_ThenThrowsFormatException` | A leg name that names no leg. |
| `GivenRegionsFileThatIsNoSavedRegions_WhenLoad_ThenThrows` (theory) | JSON `null` throws `InvalidOperationException`; a JSON array, `JsonException`. |

### Test data (`TestData/`)

JSON maps keyed by `"x,y,z"` cell position (meters), each holding a list of
postures (`CoxaAngle`, `FemurAngle`, `TibiaAngle`, revolutions).

| File | What it holds |
|---|---|
| `TestData/SingleLegPostureByPositionMap.json` | Two cells: `0.0,0.0,0.0` with posture 0.1, 0.2, 0.3, and its neighbor `-0.0078125,-0.0078125,-0.0078125` with 0.4, 0.5, 0.6. |
| `TestData/EmptyLegPostureByPositionMap.json` | An empty JSON object. |

## Invariants

- The tests read the data files from the build output,
  `AppContext.BaseDirectory/Unit/DataAccess/TestData`, not from the
  source tree. `MaydayTests.csproj` copies every `TestData/*.json` there
  (`CopyToOutputDirectory` `PreserveNewest`), so a new data file needs no entry of its own.
- The second cell in the single-mapping file is one map cell (1/128 m,
  `CellSize` in `LegPostureByPositionMapDictImpl`) away on each axis, the
  "neighbor" in the test name. The expected posture is the origin cell's.
- `RebuildDictLegPostureByPositionMap` must keep its `Tier=Manual` trait while
  it is skipped: the pre-push gate fails on a skipped test outside
  `Tier=Manual` (XML doc on the method).

## Side Effects

- File reads: the two JSON files in the output directory.
- `LegRegionsFileRepoTests` creates, writes and deletes a directory per test
  under the system's temporary path.
- `RebuildDictLegPostureByPositionMap`, only when run by hand: writes
  `DefaultLegPostureByPositionMap.json` to the output `TestData` directory
  (to be copied into `Mayday/Mayday/DataAccess` by hand) and prints every
  cell to `ITestOutputHelper`.
- No hardware or user secrets.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.DataAccess"`
  (reports `RebuildDictLegPostureByPositionMap` as skipped).
- Without the manual builder: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.DataAccess&Tier!=Manual"`
