using System.Collections.Concurrent;
using Generic.Terminals;

namespace MaydayTests.Integration.Behaviors.Base;

/// <summary>Keeps the lines last shown.</summary>
internal sealed class TestScreen : Screen
{
    volatile IReadOnlyList<string> _lines = [];

    public IReadOnlyList<string> Lines => _lines;

    /// <summary>Everything shown so far, oldest first; safe to read while more is shown.</summary>
    public ConcurrentQueue<(IReadOnlyList<string> Lines, IReadOnlyList<Highlight> Highlights)> History { get; } = new();

    public void Show(IReadOnlyList<string> lines, params IReadOnlyList<Highlight> highlights)
    {
        _lines = lines;
        History.Enqueue((lines, highlights));
    }
}
