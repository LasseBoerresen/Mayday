using System.Collections.Concurrent;
using Generic.Terminals;

namespace RobotDomainTests.Unit.Behavior;

/// <summary>
/// A <see cref="Terminal"/> whose <see cref="ReadLine"/> blocks until a line is input or input ends, unlike
/// <c>TestSupport.TestTerminal</c>, which returns at once. Output is discarded.
/// </summary>
sealed class BlockingTestTerminal : Terminal
{
    readonly BlockingCollection<string> _lines = new();

    /// <summary>Set each time <see cref="ReadLine"/> is called.</summary>
    public ManualResetEventSlim Reading { get; } = new();

    public void InputLine(string line) => _lines.Add(line);

    /// <summary>Releases a blocked <see cref="ReadLine"/>: once the input lines are read, it returns null.</summary>
    public void EndInput() => _lines.CompleteAdding();

    public void Write(string? value)
    {
    }

    public void WriteLine(string? value)
    {
    }

    public string? ReadLine()
    {
        Reading.Set();
        return _lines.TryTake(out var line, Timeout.Infinite) ? line : null;
    }
}
