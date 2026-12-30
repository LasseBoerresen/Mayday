using System.Globalization;
using System.Text.RegularExpressions;
using Generic.Terminals;
using LanguageExt;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;

namespace Mayday.Behaviors.Internal;

/// <summary>
/// The picture a person drives by: Mayday from above, from behind and from the side, with an arrow for each way it can
/// move, the key for it at the arrow's tip, and beside the arrow how fast or far it moves now and is asked to. An arrow
/// that is not in use has no number; the height and the nose always have one, and so has the stance width, but only the
/// one asked for. The arrows in use are colored, and can be left out to make them blink. Plain ASCII, one string per line, each at most 80 characters.
/// </summary>
public static class KeyboardPanel
{
    /// <summary>The picture without its numbers.</summary>
    public static IReadOnlyList<string> Picture { get; } =
        """
        WALK (from above)                          BODY OVER THE FEET (from above)
                            W                                      Up
                            ^                                      ^
                            |                                      |
                A <--.              .--> D              U <--.             .--> O
                       o          o                           o          o
                        \  ____  /                             \  ____  /
                         \/    \/                               \/    \/
               Q <---- o--|    |--o ----> E        Left <---- o--|    |--o ----> Right
                         /\____/\                               /\____/\
                        /        \                             /        \
                       o          o                           o          o
                            |                                      |
                            v                                      v
                            S                                      Down

        HEIGHT, TILT, STANCE (from behind)         NOSE (from the left side)

           J        __________          L            I   ______________________
           v ______|          |______   v            v  <                      |
             |     |__________|     |                    \_____________________|
             |   ^ R                |                       /        |        \
             |   |                  |                ^     /         |         \
             o   v F                o                K    o          o          o

             Z narrower   X wider                       nose

        SPACE stop   G sit / stand   C reset body   ESC sit, quit   Ctrl+C quit now
        """.ReplaceLineEndings("\n").Split('\n');

    /// <summary>Lines, and the parts of them that stand out.</summary>
    public record Drawing(IReadOnlyList<string> Lines, IReadOnlyList<Highlight> Highlights);

    // Where each key's name is in the picture: a letter on its own, but for Ctrl+C's, or a longer name.
    static readonly IReadOnlyDictionary<ConsoleKey, Highlight> KeyNames = Picture
        .SelectMany((line, row) => Regex.Matches(line, @"(?<![\w+])([A-Z]|SPACE|ESC|Up|Down|Left|Right)(?!\w)")
            .Select(name => (Key: KeyOf(name.Value), Place: new Highlight(
                row, name.Index, name.Length, HighlightStyle.Filled))))
        .ToDictionary(k => k.Key, k => k.Place);

    /// <param name="heading">One line below the picture.</param>
    /// <param name="wanted">The motion asked for.</param>
    /// <param name="twist">How fast Mayday walks and turns now.</param>
    /// <param name="lean">Where the body is now; none before the planner has taken over.</param>
    /// <param name="showsArrowsInUse">
    /// Whether to draw the arrows of the ways Mayday moves, leans or is asked to. The height's arrow is in use while the
    /// body rises or sinks. The keys and numbers are always drawn.
    /// </param>
    /// <param name="filledKeys">The keys whose names are filled with color; one the picture lacks is ignored.</param>
    public static Drawing Draw(
        string heading,
        Motion wanted,
        Twist twist,
        Option<Transform> lean,
        bool showsArrowsInUse,
        IEnumerable<ConsoleKey> filledKeys)
    {
        var canvas = Picture.Select(line => line.PadRight(80).ToCharArray()).ToArray();
        var arrows = ArrowsInUse(wanted, twist, lean).ToList();
        if (!showsArrowsInUse)
            foreach (var (row, column, arrow) in arrows)
                canvas[row].AsSpan(column, arrow.Length).Fill(' ');

        foreach (var (row, column, text) in NumbersOf(wanted, twist, lean))
            text.CopyTo(0, canvas[row], column, text.Length);

        return new Drawing(
            [.. canvas.Select(line => new string(line).TrimEnd()), heading],
            [
                .. arrows.Where(_ => showsArrowsInUse)
                    .Select(a => new Highlight(a.Row, a.Column, a.Text.Length, HighlightStyle.Colored)),
                .. filledKeys.Where(KeyNames.ContainsKey).Select(k => KeyNames[k]),
            ]);
    }

    static ConsoleKey KeyOf(string name) => name switch
    {
        "SPACE" => ConsoleKey.Spacebar,
        "ESC" => ConsoleKey.Escape,
        "Up" => ConsoleKey.UpArrow,
        "Down" => ConsoleKey.DownArrow,
        "Left" => ConsoleKey.LeftArrow,
        "Right" => ConsoleKey.RightArrow,
        _ => Enum.Parse<ConsoleKey>(name),
    };

    // Each part of an arrow as the picture has it.
    static IEnumerable<Label> ArrowsInUse(Motion wanted, Twist twist, Option<Transform> lean)
    {
        var tilt = TiltOf(wanted.Lean);
        var tiltNow = lean.Map(TiltOf);
        var rise = lean.Map(l => (wanted.Lean.Xyz.Z - l.Xyz.Z).Meters).IfNone(0);
        return
        [
            // Walk.
            .. Of(
                [new Label(2, 20, "^"), new Label(3, 20, "|")], [new Label(12, 20, "|"), new Label(13, 20, "v")],
                DirectionOf(twist.Xyz.X.MetersPerSecond, wanted.Twist.Xyz.X.MetersPerSecond)),
            .. Of(
                [new Label(8, 9, "<----")], [new Label(8, 28, "---->")],
                DirectionOf(twist.Xyz.Y.MetersPerSecond, wanted.Twist.Xyz.Y.MetersPerSecond)),
            .. Of(
                [new Label(4, 10, "<--.")], [new Label(4, 28, ".-->")],
                DirectionOf(twist.Rpy.Y.RevolutionsPerSecond, wanted.Twist.Rpy.Y.RevolutionsPerSecond)),

            // The body over the feet.
            .. Of(
                [new Label(2, 59, "^"), new Label(3, 59, "|")], [new Label(12, 59, "|"), new Label(13, 59, "v")],
                DirectionOf(lean.Map(l => l.Xyz.X.Meters), wanted.Lean.Xyz.X.Meters)),
            .. Of(
                [new Label(8, 48, "<----")], [new Label(8, 67, "---->")],
                DirectionOf(lean.Map(l => l.Xyz.Y.Meters), wanted.Lean.Xyz.Y.Meters)),
            .. Of(
                [new Label(4, 50, "<--.")], [new Label(4, 67, ".-->")],
                DirectionOf(tiltNow.Map(t => t.Y.Revolutions), tilt.Y.Revolutions)),

            // Height, tilt.
            .. Of(
                [new Label(21, 9, "^"), new Label(22, 9, "|")], [new Label(22, 9, "|"), new Label(23, 9, "v")],
                Math.Sign(Rounded(rise))),
            .. Of(
                [new Label(19, 32, "v")], [new Label(19, 3, "v")],
                DirectionOf(tiltNow.Map(t => t.R.Revolutions), tilt.R.Revolutions)),

            // Nose.
            .. Of(
                [new Label(19, 45, "v")], [new Label(22, 45, "^")],
                DirectionOf(tiltNow.Map(t => t.P.Revolutions), tilt.P.Revolutions)),
        ];

        static IEnumerable<Label> Of(Label[] positive, Label[] negative, int direction) => direction switch
        {
            0 => [],
            > 0 => positive,
            _ => negative,
        };
    }

    static IEnumerable<Label> NumbersOf(Motion wanted, Twist twist, Option<Transform> lean)
    {
        var tilt = TiltOf(wanted.Lean);
        var tiltNow = lean.Map(TiltOf);
        return
        [
            // Walk.
            .. Beside(
                new Spot(2, 23), new Spot(13, 23), "m/s",
                twist.Xyz.X.MetersPerSecond, wanted.Twist.Xyz.X.MetersPerSecond),
            .. Beside(
                new Spot(9, 0, UnitBelowAt: 0), new Spot(9, 26, UnitBelowAt: 28), "m/s",
                twist.Xyz.Y.MetersPerSecond, wanted.Twist.Xyz.Y.MetersPerSecond),
            .. Beside(
                new Spot(3, 0, UnitBelowAt: 0), new Spot(3, 28, UnitBelowAt: 35), "rev/s",
                twist.Rpy.Y.RevolutionsPerSecond, wanted.Twist.Rpy.Y.RevolutionsPerSecond),

            // The body over the feet.
            .. Beside(
                new Spot(2, 62), new Spot(13, 62), "m",
                lean.Map(l => l.Xyz.X.Meters), wanted.Lean.Xyz.X.Meters),
            .. Beside(
                new Spot(9, 41, UnitBelowAt: 41), new Spot(9, 65, UnitBelowAt: 65), "m",
                lean.Map(l => l.Xyz.Y.Meters), wanted.Lean.Xyz.Y.Meters),
            .. Beside(
                new Spot(3, 43, UnitBelowAt: 43), new Spot(3, 62), "rev",
                tiltNow.Map(t => t.Y.Revolutions), tilt.Y.Revolutions),

            // Height, tilt, stance.
            new Label(22, 12, Always(lean.Map(l => l.Xyz.Z.Meters), wanted.Lean.Xyz.Z.Meters, "m")),
            .. Beside(new Spot(17, 22), new Spot(17, 0), "rev", tiltNow.Map(t => t.R.Revolutions), tilt.R.Revolutions),
            new Label(24, 16, $"<- {Text(wanted.StanceRadius.Meters)} m ->"),

            // Nose.
            new Label(25, 53, Nose(tiltNow.Map(t => t.P.Revolutions), tilt.P.Revolutions)),
        ];
    }

    // How far the body is tilted right (R), nose down (P) and twisted left (Y): the parts of its one rotation about the
    // ground's axes, which for tilts as small as Mayday's are what the keys add up to.
    static Rpy TiltOf(Transform lean)
    {
        var parts = lean.Q.Axis * (float)lean.Q.Angle.Revolutions;
        return new Rpy(parts.X, parts.Y, parts.Z);
    }

    // Beside the arrow of the direction in use. A speed or place now on the other side of zero is negative.
    static IEnumerable<Label> Beside(Spot positive, Spot negative, string unit, Option<double> now, double wanted)
    {
        var direction = DirectionOf(now, wanted);
        if (direction == 0)
            return [];

        var spot = direction > 0 ? positive : negative;
        var numbers = Pair(now.Map(n => n * direction), wanted * direction);
        return spot.UnitBelowAt is { } unitColumn
            ? [new Label(spot.Row, spot.Column, numbers), new Label(spot.Row + 1, unitColumn, unit)]
            : [new Label(spot.Row, spot.Column, $"{numbers} {unit}")];
    }

    static string Nose(Option<double> now, double wanted) => DirectionOf(now, wanted) switch
    {
        0 => "level",
        > 0 => $"down {Always(now, wanted, "rev")}",
        _ => $"up {Always(now.Map(n => -n), -wanted, "rev")}",
    };

    // Of the way asked for or, when none is, of the way Mayday still moves: 1, -1, or 0 when it does not.
    static int DirectionOf(Option<double> now, double wanted) =>
        Math.Sign(Rounded(wanted) != 0 ? wanted : now.Map(Rounded).IfNone(0));

    // One number once Mayday is where it is asked to be.
    static string Always(Option<double> now, double wanted, string unit) =>
        now.Exists(n => Rounded(n) == Rounded(wanted)) ? $"{Text(wanted)} {unit}" : $"{Pair(now, wanted)} {unit}";

    static string Pair(Option<double> now, double wanted) => $"{now.Match(Text, () => "-")} / {Text(wanted)}";

    static string Text(double value) => Rounded(value).ToString("F3", CultureInfo.InvariantCulture);

    // Without a minus sign in front of a zero.
    static double Rounded(double value) => Math.Round(value, 3) + 0.0;

    // Rows and columns count from 0 at the top left of the picture.
    readonly record struct Label(int Row, int Column, string Text);

    // Where an arrow's numbers begin. Their unit follows them or, where there is no room, stands on the next
    // line at the column UnitBelowAt.
    readonly record struct Spot(int Row, int Column, int? UnitBelowAt = null);
}
