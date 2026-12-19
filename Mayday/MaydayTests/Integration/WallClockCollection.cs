using Xunit;

namespace MaydayTests.Integration;

/// <summary>
/// Tests that bound how long something takes on the real clock. They run alone, after the parallel tests, so the
/// CPU-heavy echo walks running beside them cannot stretch their timing.
/// </summary>
[CollectionDefinition(nameof(WallClockCollection), DisableParallelization = true)]
public class WallClockCollection;
