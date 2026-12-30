using LanguageExt;

namespace Generic.Terminals;

/// <summary>
/// The keyboard of the console the process runs in. Keys read are not shown. Ctrl+C is not read: it stays the console's
/// cancel signal.
/// </summary>
public class SystemKeyboard : Keyboard
{
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The process has no console input, or it is redirected.</exception>
    public Option<ConsoleKey> ReadKey() =>
        Console.KeyAvailable ? Console.ReadKey(intercept: true).Key : Option<ConsoleKey>.None;
}
