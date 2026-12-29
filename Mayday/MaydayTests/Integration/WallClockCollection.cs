using Xunit;

namespace MaydayTests.Integration;

/// <summary>
/// Tests that need loops to keep pace on a clock that runs by itself. They run alone, after the parallel tests, so the
/// CPU-heavy echo walks running beside them cannot stretch their timing.
/// </summary>
[CollectionDefinition(nameof(WallClockCollection), DisableParallelization = true)]
public class WallClockCollection;
