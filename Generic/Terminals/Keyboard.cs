using LanguageExt;

namespace Generic.Terminals;

/// <summary>A keyboard read one key press at a time, without waiting for a whole line.</summary>
public interface Keyboard
{
    /// <summary>
    /// The oldest key press not read yet; none when there is none. Never waits. A key held down gives a press per
    /// repeat.
    /// </summary>
    Option<ConsoleKey> ReadKey();
}
