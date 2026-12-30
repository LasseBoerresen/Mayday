namespace Generic.Terminals;

/// <summary>A few lines that stay in one place on a terminal while their text changes.</summary>
public interface Screen
{
    /// <summary>
    /// Shows <paramref name="lines"/> in place of those shown before, with <paramref name="highlights"/>, which do not
    /// overlap, standing out. Whatever else is written to the terminal scrolls by below them.
    /// </summary>
    void Show(IReadOnlyList<string> lines, params IReadOnlyList<Highlight> highlights);
}
