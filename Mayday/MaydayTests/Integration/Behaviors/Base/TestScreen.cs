using Generic.Terminals;

namespace MaydayTests.Integration.Behaviors.Base;

/// <summary>Keeps the lines last shown.</summary>
internal sealed class TestScreen : Screen
{
    volatile IReadOnlyList<string> _lines = [];

    public IReadOnlyList<string> Lines => _lines;

    public void Show(IReadOnlyList<string> lines, params IReadOnlyList<Highlight> highlights) => _lines = lines;
}
