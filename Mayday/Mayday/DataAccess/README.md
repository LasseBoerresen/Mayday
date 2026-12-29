# DataAccess

## Overview

Mayday's persistence adapter. It implements `Mayday.Domain`'s
`LegPostureByPositionMapRepo` with a JSON file, and ships the posture map the
robot uses, `DefaultLegPostureByPositionMap.json`. `Program.cs` loads that map at
startup and hands it to the `Mayday.Robots` factory; the integration tests load the
same copy. It also implements `Mayday.Domain.MotionPlanning`'s
`LegRegionsRepo` with a JSON file beside the map, `DefaultLegRegions.json`,
which the robot's planner writes on its first start after the map or the
regions build changed, and loads on every other start.

## Responsibility

Persist and map Mayday leg posture-by-position data and the legs' regions
worked out from it.

## Public APIs

`LegPostureByPositionMapFileRepo` (with `ForDefaultMapIn` for the map the robot uses, `DefaultLegPostureByPositionMap.json`) and `LegRegionsFileRepo` (with `ForDefaultMapIn` for that map's regions, `DefaultLegRegions.json`). The DAOs `MaydayLegPostureDao`, `LegRegionsDao`, `ReachedCellDao` and `Geometry.XyzDao` are `internal`.

## Interface

Namespace `Mayday.DataAccess`.

### `LegPostureByPositionMapFileRepo`

Loads and stores a `LegPostureByPositionMap` as a JSON file.
`LegPostureByPositionMapFileRepo(FileInfo mapFileInfo)`, implements
`Mayday.Domain.LegPostureByPositionMapRepo`. File:
`LegPostureByPositionMapFileRepo.cs`.

| Member | What it does |
|---|---|
| `DefaultMapFileName` | `"DefaultLegPostureByPositionMap.json"`, the file name of the map the robot uses. |
| `ForDefaultMapIn(DirectoryInfo)` | A repo for `DefaultMapFileName` in that directory. `Program.cs` and the tests' `TestObjectMother` pass `AppContext.BaseDirectory`. |
| `Load()` | Reads the whole file and returns it as a `LegPostureByPositionMap` (at runtime a `LegPostureByPositionMapDictImpl` backed by a frozen dictionary). |
| `Store(LegPostureByPositionMapDictImpl)` | Writes the map to the file as indented JSON, sorted by tip position. |

### File format

One JSON object. Each key is a tip position in meters, `"<X>,<Y>,<Z>"` (see
[Geometry](./Geometry/README.md)); each value is a list of the postures that
put the tip there, with angles in revolutions:

```json
{
  "-0.203125,-0.0625,0": [
    { "CoxaAngle": 0.046875, "FemurAngle": -0.4, "TibiaAngle": 0.303125 }
  ]
}
```

### `LegRegionsFileRepo`

Saves the legs' regions of one posture map file as a JSON file.
`LegRegionsFileRepo(FileInfo regionsFileInfo, FileInfo mapFileInfo)`,
implements `Mayday.Domain.MotionPlanning.LegRegionsRepo`. What it saves is
keyed by the build key it is given (`LegRegions.BuildKey`) and the SHA-256 of
the map file's bytes, so a changed map or a changed build loads nothing, and
the planner builds the regions anew and saves them over the old ones. File:
`LegRegionsFileRepo.cs`.

| Member | What it does |
|---|---|
| `DefaultRegionsFileName` | `"DefaultLegRegions.json"`. |
| `ForDefaultMapIn(DirectoryInfo)` | A repo for `DefaultRegionsFileName` beside `DefaultMapFileName`, both in that directory. `Program.cs` passes `AppContext.BaseDirectory`. |
| `Load(buildKey)` | None when the regions file does not exist, or its key is not `buildKey` with the map file's hash; else its survey. Hashes the map file (about 15 MB) on every call. |
| `Store(buildKey, survey)` | Writes the survey with that key to `<regions file>.tmp` and moves it over the regions file, so a process stopped while saving leaves the old file whole. |

The regions file is not in the repository: it is about 1.4 MB, rebuilt in
about 12 s whenever the map or the build changes, and a committed copy would
go stale with every map rebuild that forgot it. It lives beside the map in
the output directory (`bin`, ignored by git), so a clean build or a new
checkout costs one 12 s build on the next start.

### Regions file format

One JSON object, unindented: `Key`, the build key and the map's hash, and
`Legs`, per leg by name (`LeftFront`, `LeftCenter`, `LeftRear`, `RightFront`,
`RightCenter`, `RightRear`) the cells it reaches, each its centre in the
leg's frame in meters and its neighbour bits (`ReachedCell` in
[MotionPlanning](../Domain/MotionPlanning/README.md)):

```json
{
  "Key": "LegRegions v1; cell 0.015625 m; cells x and y -16 to 16, z -12 to 3; beyond mount 0.06 m; lowest femur -0.25 rev; map SHA-256 3F…",
  "Legs": {
    "LeftFront": [ { "X": 0.0625, "Y": -0.109375, "Z": -0.125, "TowardNeighbours": 67108863 } ]
  }
}
```

### Internal types

- `MaydayLegPostureDao(double CoxaAngle, double FemurAngle, double TibiaAngle)`
  (`MaydayLegPostureDao.cs`): one posture in revolutions. `ToDomain()` calls
  `MaydayLegPosture.FromRevolutions`; `FromDomain` takes each angle's
  `Revolutions`.
- `XyzDao`: the position key, documented in [Geometry](./Geometry/README.md).
- `LegRegionsDao(string Key, Dictionary<string, List<ReachedCellDao>> Legs)`
  (`LegRegionsDao.cs`): the regions file. `FromDomain(key, survey)` names each
  leg `<Side><SidePosition>`; `ToDomain()` throws `FormatException` for a name
  that names no leg.
- `ReachedCellDao(double X, double Y, double Z, int TowardNeighbours)`
  (`LegRegionsDao.cs`): one reached cell, its centre in meters.

### Non-code assets

`DefaultLegPostureByPositionMap.json` (about 15 MB: 61,159 cells of 1/128 m,
87,469 postures), built by `LegPostureByPositionMapDictImpl.BuildNew(BuildAngleStep)`. `Mayday.csproj` copies it to the
root of the output directory (`PreserveNewest`, linked as
`DefaultLegPostureByPositionMap.json`), so it also lands beside the binaries of
every project that references `Mayday/Mayday`.

## Key Concepts

JSON string keys converted to units-aware position keys and frozen lookup maps.

## Dependencies

`Mayday.Domain`, `RobotDomain`, and the `LanguageExt.Sys` package (referenced
by `Mayday.csproj`, but not used directly by this namespace's code).
The `Map` extension on sequences comes from `Generic`, reached through
`RobotDomain`.

## Dependency Rules

File formats and DAO conversion stay in persistence, not robot structure abstractions.

## Invariants

Loading requires a readable, valid map; storing orders coordinates for stable output.

`LegRegionsFileRepo.Load` throws `JsonException` for a regions file that is
not a regions object, `InvalidOperationException` for JSON `null`, and
`FormatException` for an unknown leg name; it never treats a file it cannot
read as missing. Regions it loads are worked out with `LegRegions.From`,
which throws `ArgumentException` for a cell centre off the grid.

`Load` throws, and returns no map, for these inputs:

| Input | Throws |
|---|---|
| The file is missing or unreadable | From `File.ReadAllText`: an `IOException` (such as `FileNotFoundException`), or `UnauthorizedAccessException` when access is denied. |
| The content is not valid JSON, or not an object of posture lists | `JsonException`. |
| The content is JSON `null` | `InvalidOperationException`. |
| A key's value is `null` | `ArgumentNullException`. |
| A key is not three invariant-culture numbers | `FormatException`, from `XyzDao.FromKey`. |
| A key has a `NaN` coordinate, such as `"NaN,0,0"` | `ArgumentException`, from the `Xyz` constructor. |
| Two keys parse to the same position, such as `"0,0,0"` and `"0.0,0,0"` | `ArgumentException`, from `ToDictionary`. |
| The object is empty (`{}`) | `LegPostureByPositionMapDictImpl.EmptyMapException`. |

`Load` does not check the content further, and loads these without error:

| Input | What loads |
|---|---|
| A posture missing an angle, or naming it in another case (`coxaAngle`) | That angle as 0 revolutions: property names are case-sensitive. |
| The same key text twice | The last entry only. |
| An empty posture list (`[]`) | The cell; `LegPostureByPositionMapDictImpl.GetFor` throws `NotSupportedException` when it looks that cell up. |
| A key off the 1/128 m cell grid, including an infinite coordinate (`"Infinity,0,0"`) | The entry, but `GetFor` looks up cell centers only, so it is never found and the lookup keeps the current posture. |

`Store` sorts entries by X, then Y, then Z, in meters, so the same map always
gives the same file. A map written by `Store` loads back to the same positions
and angles.

## Side Effects

- `Load` reads the file; `Store` creates or overwrites it with
  `File.WriteAllText`. Neither locks the file or creates the directory.
- No other state: the repo holds only its `FileInfo`.
- `LegRegionsFileRepo.Load` reads the map file and, when it exists, the
  regions file; `Store` reads the map file, writes `<regions file>.tmp` and
  moves it over the regions file. Neither creates the directory.

## Architectural Constraints

The application supplies the file path and owns file availability.

## Common Pitfalls

JSON object keys are strings; do not deserialize directly into complex coordinate keys. See [posture lookups that silently keep the current posture](../../../knowledge/pitfalls/posture-map-silent-fallback.md). A saved regions file does not notice a change to the code that built it: see [stale saved leg regions](../../../knowledge/pitfalls/stale-saved-leg-regions.md).

`Program.cs` calls `Load` without handling its exceptions (a `TODO` in
`CreateMaydayRobotFactory`), so a missing or invalid map stops startup.

The map is rebuilt by hand: the skipped, `Tier=Manual` test
`LegPostureByPositionMapFileRepoTests.RebuildDictLegPostureByPositionMap`
stores a new map in
`<MaydayTests output>\Unit\DataAccess\TestData\DefaultLegPostureByPositionMap.json`,
and that file must then be copied over `DefaultLegPostureByPositionMap.json` in
this folder.

## Verification

- Run: `dotnet test Mayday\MaydayTests\MaydayTests.csproj --filter "FullyQualifiedName~MaydayTests.Unit.DataAccess"`
  (hardware-free; loads the small maps in `Mayday\MaydayTests\Unit\DataAccess\TestData`).
- `MaydayTests.Integration.Domain` tests load `DefaultLegPostureByPositionMap.json`
  from the test output directory through `ForDefaultMapIn`.

## Related ADRs

[Stable abstractions](../../../docs/adr/0001-stable-robot-abstractions.md).

## Related Findings

[Posture map accuracy](../../../knowledge/findings/posture-map-accuracy.md), [Leg regions build time](../../../knowledge/findings/leg-regions-build-time.md).

## Related Root Causes

None recorded.

## Related Lessons Learned

None recorded.

## Related Failed Attempts

None recorded.
