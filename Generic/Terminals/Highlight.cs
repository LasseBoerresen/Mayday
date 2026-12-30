namespace Generic.Terminals;

/// <summary>A part of a line on a <see cref="Screen"/> that stands out from the rest.</summary>
/// <param name="Line">The line it is in, from 0 at the top.</param>
/// <param name="Column">Its first character, from 0 at the left.</param>
/// <param name="Length">How many characters it is long, all within the line.</param>
/// <param name="Style">How it stands out.</param>
public readonly record struct Highlight(int Line, int Column, int Length, HighlightStyle Style);

/// <summary>How a <see cref="Highlight"/> stands out.</summary>
public enum HighlightStyle
{
    /// <summary>In another color than the rest of the text.</summary>
    Colored,

    /// <summary>On a background of that color.</summary>
    Filled,
}
