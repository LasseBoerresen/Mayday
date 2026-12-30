using System.Globalization;
using LanguageExt;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;

namespace Mayday.Behaviors.Internal;

/// <summary>
/// The picture a person drives by: the keyboard with what each key does, and the motion asked for beside the one Mayday
/// makes. Plain ASCII, one string per line, each at most 80 characters.
/// </summary>
public static class KeyboardPanel
{
    // The keys where they sit on a keyboard, a blank where one does nothing. The walking keys on the left, the body's on
    // the right.
    static readonly ConsoleKey?[][] Rows =
    [
        [
            ConsoleKey.Q, ConsoleKey.W, ConsoleKey.E, ConsoleKey.R, null,
            ConsoleKey.U, ConsoleKey.I, ConsoleKey.O,
        ],
        [
            ConsoleKey.A, ConsoleKey.S, ConsoleKey.D, ConsoleKey.F, ConsoleKey.G,
            ConsoleKey.J, ConsoleKey.K, ConsoleKey.L,
        ],
        [
            ConsoleKey.Z, ConsoleKey.X, ConsoleKey.C, null, null,
            null, ConsoleKey.UpArrow, null,
        ],
        [
            KeyboardBehaviorController.QuitKey, ConsoleKey.Spacebar, null, null, null,
            ConsoleKey.LeftArrow, ConsoleKey.DownArrow, ConsoleKey.RightArrow,
        ],
    ];

    const int KeysOnTheLeft = 5;
    const int GapToTheRight = 4;

    // From one key's edge to the next one's, which the two share.
    const int KeyWidth = 8;
    const int KeyHeight = 3;

    /// <summary>The keys drawn.</summary>
    public static IEnumerable<ConsoleKey> Keys => Rows.SelectMany(r => r).Where(k => k is not null).Select(k => k!.Value);

    /// <param name="heading">One line above the keyboard.</param>
    /// <param name="wanted">The motion asked for.</param>
    /// <param name="twist">How fast Mayday walks and turns now.</param>
    /// <param name="lean">Where the body is now; none before the planner has taken over.</param>
    public static IReadOnlyList<string> Draw(string heading, Motion wanted, Twist twist, Option<Transform> lean) =>
    [
        heading,
        .. DrawKeys(),
        "  Ctrl+C stops and quits, without sitting down",
        "                    asked for        now",
        Line("forward", wanted.Twist.Xyz.X.MetersPerSecond, twist.Xyz.X.MetersPerSecond, "m/s"),
        Line("left", wanted.Twist.Xyz.Y.MetersPerSecond, twist.Xyz.Y.MetersPerSecond, "m/s"),
        Line("turn left", wanted.Twist.Rpy.Y.RevolutionsPerSecond, twist.Rpy.Y.RevolutionsPerSecond, "rev/s"),
        Line("height", wanted.Lean.Xyz.Z.Meters, lean.Map(l => l.Xyz.Z.Meters), "m"),
        Line("shift forward", wanted.Lean.Xyz.X.Meters, lean.Map(l => l.Xyz.X.Meters), "m"),
        Line("shift left", wanted.Lean.Xyz.Y.Meters, lean.Map(l => l.Xyz.Y.Meters), "m"),
        Line("tilt", wanted.Lean.Q.Angle.Revolutions, lean.Map(l => l.Q.Angle.Revolutions), "rev"),
        Line("stance width", wanted.StanceRadius.Meters, Option<double>.None, "m"),
        new string('-', 79),
    ];

    // Keys side by side share an edge, so the picture stays small enough for a terminal of 30 lines.
    static IEnumerable<string> DrawKeys()
    {
        var canvas = Enumerable.Range(0, Rows.Length * KeyHeight + 1)
            .Select(_ => new string(' ', 2 + Rows[0].Length * KeyWidth + GapToTheRight + 1).ToCharArray())
            .ToArray();
        foreach (var (row, y) in Rows.Select((row, y) => (row, y * KeyHeight)))
        foreach (var (key, x) in row.Select((key, i) => (key, 2 + i * KeyWidth + (i < KeysOnTheLeft ? 0 : GapToTheRight))))
            if (key is { } k)
                DrawKey(canvas, k, x, y);

        return canvas.Select(line => new string(line).TrimEnd());
    }

    static void DrawKey(char[][] canvas, ConsoleKey key, int x, int y)
    {
        var edge = "+" + new string('-', KeyWidth - 1) + "+";
        string[] lines = [edge, Inside(NameOf(key)), Inside(LabelOf(key)), edge];
        foreach (var (line, i) in lines.Select((line, i) => (line, i)))
            line.CopyTo(0, canvas[y + i], x, line.Length);
    }

    static string Inside(string text) => $"|{text.PadRight(KeyWidth - 1)}|";

    static string NameOf(ConsoleKey key) => key switch
    {
        ConsoleKey.UpArrow => "   ^",
        ConsoleKey.DownArrow => "   v",
        ConsoleKey.LeftArrow => "   <",
        ConsoleKey.RightArrow => "   >",
        ConsoleKey.Spacebar => " Space",
        ConsoleKey.Escape => " Esc",
        _ => $" {key}",
    };

    static string LabelOf(ConsoleKey key) =>
        KeyboardMotion.Bindings.Where(b => b.Key == key).Select(b => b.Effect).FirstOrDefault("sit+end");

    static string Line(string name, double wanted, Option<double> now, string unit) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"  {name,-15}{Rounded(wanted),9:F3}{now.Match(n => Rounded(n).ToString("F3", CultureInfo.InvariantCulture), () => ""),13} {unit}");

    // Without a minus sign in front of a zero.
    static double Rounded(double value) => Math.Round(value, 3) + 0.0;
}
