using Xunit;

namespace MaydayTests.Unit;

/// <summary>
/// Tests that capture the console's output. They run alone, so no test running beside them writes into what they
/// capture or loses its own output to them.
/// </summary>
[CollectionDefinition(nameof(ConsoleCollection), DisableParallelization = true)]
public class ConsoleCollection;
