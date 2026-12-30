using System.Runtime.InteropServices;

namespace Generic.Terminals;

/// <summary>
/// A <see cref="Screen"/> at the top of a terminal that follows ANSI escape codes, such as Windows Terminal. The first
/// <see cref="Show"/> clears the terminal. A terminal with fewer lines than are shown cuts them off.
/// </summary>
/// <param name="output">Where the text and the codes are written.</param>
public class AnsiScreen(TextWriter output) : Screen
{
    const string Escape = "\u001b";
    const string ClearAll = Escape + "[2J";
    const string ClearRestOfLine = Escape + "[K";
    const string SaveCursor = Escape + "7";
    const string RestoreCursor = Escape + "8";
    const string WrapOff = Escape + "[?7l";
    const string WrapOn = Escape + "[?7h";
    const string ScrollEverything = Escape + "[r";

    IReadOnlyList<string> _shown = [];

    /// <summary>
    /// The screen of the console the process runs in. Lets the whole console scroll again when the process exits.
    /// </summary>
    public static AnsiScreen OfConsole()
    {
        FollowAnsiCodes();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Console.Write(SaveCursor + ScrollEverything + RestoreCursor);
        return new AnsiScreen(Console.Out);
    }

    /// <inheritdoc />
    /// <remarks>Writes nothing when the lines are those already shown.</remarks>
    public void Show(IReadOnlyList<string> lines)
    {
        if (lines.SequenceEqual(_shown))
            return;

        // One write, so text from another thread does not land inside the lines.
        var start = _shown.Count == 0 ? ClearAll + MoveTo(lines.Count + 1) : "";
        var text = string.Concat(lines.Select((line, i) => MoveTo(i + 1) + line + ClearRestOfLine));
        output.Write(
            start + SaveCursor + ScrollOnlyFrom(lines.Count + 1) + WrapOff + text + WrapOn + RestoreCursor);
        _shown = [.. lines];
    }

    // Lines count from 1 at the top.
    static string MoveTo(int line) => $"{Escape}[{line};1H";

    static string ScrollOnlyFrom(int line) => $"{Escape}[{line}r";

    // A Windows console shows the codes as text until told to follow them. Fails harmlessly when there is no console.
    static void FollowAnsiCodes()
    {
        const int standardOutput = -11;
        const uint followAnsiCodes = 0x4;
        if (OperatingSystem.IsWindows())
            _ = GetConsoleMode(GetStdHandle(standardOutput), out var mode)
                && SetConsoleMode(GetStdHandle(standardOutput), mode | followAnsiCodes);
    }

    [DllImport("kernel32.dll")]
    static extern IntPtr GetStdHandle(int handle);

    [DllImport("kernel32.dll")]
    static extern bool GetConsoleMode(IntPtr console, out uint mode);

    [DllImport("kernel32.dll")]
    static extern bool SetConsoleMode(IntPtr console, uint mode);
}
