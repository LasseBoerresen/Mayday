using System.Text.RegularExpressions;
using Generic.Terminals;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.Behaviors.Internal;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using Length = UnitsNet.Length;

namespace MaydayTests.Unit.Behaviors.Internal;

[TestSubject(typeof(KeyboardPanel))]
public class KeyboardPanelTests(ITestOutputHelper output)
{
    static readonly Motion Wanted = Motion.StandingStill with
    {
        Twist = new Twist(
            XyzSpeed.Zero with { X = Speed.FromMetersPerSecond(0.05), Y = Speed.FromMetersPerSecond(-0.02) },
            RpySpeed.Zero with { Y = RotationalSpeed.FromRevolutionsPerSecond(0.03) }),
    };

    static readonly Twist Now = new(
        XyzSpeed.Zero with { X = Speed.FromMetersPerSecond(0.0372), Y = Speed.FromMetersPerSecond(-0.0001) },
        RpySpeed.Zero with { Y = RotationalSpeed.FromRevolutionsPerSecond(0.021) });

    [Fact]
    public void GivenThePicture_WhenRead_ThenEveryKeyThatDoesSomethingIsInItOnceAndNoOther()
    {
        var bound = KeyboardMotion.Bindings.Select(b => b.Key).Append(KeyboardBehaviorController.QuitKey).Select(NameOf);

        // A key is a capital letter on its own, but for Ctrl+C, or one of the keys with a longer name.
        var drawn = Regex.Matches(
                string.Join('\n', KeyboardPanel.Picture),
                @"(?<![\w+])([A-Z]|SPACE|ESC|Up|Down|Left|Right)(?!\w)")
            .Select(m => m.Value);

        Assert.Equal(bound.Order(), drawn.Order());
    }

    static string NameOf(ConsoleKey key) => key switch
    {
        ConsoleKey.UpArrow => "Up",
        ConsoleKey.DownArrow => "Down",
        ConsoleKey.LeftArrow => "Left",
        ConsoleKey.RightArrow => "Right",
        ConsoleKey.Spacebar => "SPACE",
        ConsoleKey.Escape => "ESC",
        _ => key.ToString(),
    };

    [Fact]
    public void GivenWalkingSlowerThanAskedFor_WhenDraw_ThenShowsBothSpeedsBesideTheArrowsInUse()
    {
        // When
        var lines = Draw(Wanted, Now, HeightOf(0.115));

        // Then: walking forward, right and turning left.
        Assert.Equal("                    ^  0.037 / 0.050 m/s" + "^".PadLeft(20), lines[2]);
        Assert.Equal("0.021 / 0.030       |" + "|".PadLeft(39), lines[3]);
        Assert.StartsWith("rev/s   A <--.", lines[4]);
        Assert.Contains("/\\____/\\ 0.000 / 0.020 ", lines[9]);
        Assert.Equal("m/s", lines[10][28..31]);
        Assert.Equal("                    v" + "v".PadLeft(39), lines[13]);
        Assert.Contains(" 0.115 / 0.120 m ", lines[22]);
        Assert.Equal("Heading", lines[^1]);
    }

    [Fact]
    public void GivenStandingStillWhereAskedTo_WhenDraw_ThenShowsOnlyTheHeightTheStanceAndTheNose()
    {
        var lines = Draw(Motion.StandingStill, Twist.Zero, Motion.StandingStill.Lean);

        Assert.Equal(2, lines.Count(l => l.Any(char.IsDigit)));
        Assert.Contains(" 0.120 m ", lines[22]);
        Assert.Contains("<- 0.215 m ->", lines[24]);
        Assert.EndsWith("nose level", lines[25]);
    }

    [Fact]
    public void GivenThePlannerHasNotTakenOver_WhenDraw_ThenShowsNoHeightNow()
    {
        var lines = Draw(Wanted, Twist.Zero, Option<Transform>.None);

        Assert.Contains(" - / 0.120 m ", lines[22]);
    }

    // Asked for and still moving the other way, which takes the most room.
    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, -1)]
    [InlineData(-1, 1)]
    [InlineData(-1, -1)]
    public void GivenEveryArrowInUse_WhenDraw_ThenTheNumbersCoverNeitherEachOtherNorThePictureAndItFitsATerminal(
        int walk, int lean)
    {
        // Given
        var wanted = Motion.StandingStill with { Twist = TwistOf(walk), Lean = LeanOf(lean) };

        // When
        var lines = Draw(wanted, TwistOf(-walk), LeanOf(-lean));

        // Then
        Assert.InRange(lines.Count, 1, 29);
        Assert.All(lines, l => Assert.True(l.Length <= 80 && l.All(char.IsAscii), l));
        foreach (var (pictured, line) in KeyboardPanel.Picture.Zip(lines))
            Assert.All(pictured.Select((c, i) => (c, i)).Where(x => x.c != ' '), x => Assert.Equal(x.c, line[x.i]));

        // Walk 3, shift 2, twist, tilt and height; the nose has a word before its numbers.
        Assert.Equal(9, lines.Sum(l => Regex.Count(l, @"(?<!\S)-?0\.\d{3} / 0\.\d{3}(?!\S)")));
        Assert.Contains(lean > 0 ? "nose down -0.0" : "nose up -0.0", lines[25]);

        static Twist TwistOf(int direction) => new(
            XyzSpeed.Zero with
            {
                X = Speed.FromMetersPerSecond(0.05) * direction,
                Y = Speed.FromMetersPerSecond(0.04) * direction,
            },
            RpySpeed.Zero with { Y = RotationalSpeed.FromRevolutionsPerSecond(0.03) * direction });

        static Transform LeanOf(int direction)
        {
            var tilt = Angle.FromRevolutions(0.01) * direction;
            var shift = Length.FromMeters(0.008) * direction;
            return new Transform(
                new Xyz(shift, shift, Length.FromMeters(0.12 + 0.01 * direction)), Q.FromRpy(new Rpy(tilt, tilt, tilt)));
        }
    }

    // What one press of a tilt key asks for, beside the arrow that key is drawn at.
    [Theory]
    [InlineData(ConsoleKey.L, 17, 22, "0.000 / 0.005 rev")]
    [InlineData(ConsoleKey.J, 17, 0, "0.000 / 0.005 rev")]
    [InlineData(ConsoleKey.I, 25, 48, "nose down 0.000 / 0.005 rev")]
    [InlineData(ConsoleKey.K, 25, 48, "nose up 0.000 / 0.005 rev")]
    [InlineData(ConsoleKey.U, 3, 43, "0.000 / 0.005")]
    [InlineData(ConsoleKey.O, 3, 62, "0.000 / 0.005 rev")]
    [InlineData(ConsoleKey.UpArrow, 2, 62, "0.000 / 0.004 m")]
    [InlineData(ConsoleKey.DownArrow, 13, 62, "0.000 / 0.004 m")]
    [InlineData(ConsoleKey.LeftArrow, 9, 41, "0.000 / 0.004")]
    [InlineData(ConsoleKey.RightArrow, 9, 65, "0.000 / 0.004")]
    [InlineData(ConsoleKey.W, 2, 23, "0.000 / 0.010 m/s")]
    [InlineData(ConsoleKey.S, 13, 23, "0.000 / 0.010 m/s")]
    [InlineData(ConsoleKey.Q, 9, 0, "0.000 / 0.010")]
    [InlineData(ConsoleKey.E, 9, 26, "0.000 / 0.010")]
    [InlineData(ConsoleKey.A, 3, 0, "0.000 / 0.010")]
    [InlineData(ConsoleKey.D, 3, 28, "0.000 / 0.010")]
    public void GivenOneKeyPressed_WhenDraw_ThenItsArrowShowsTheChange(ConsoleKey key, int row, int column, string expected)
    {
        var wanted = KeyboardMotion.Press(key, Motion.StandingStill).IfNone(Motion.StandingStill);

        var lines = Draw(wanted, Twist.Zero, Motion.StandingStill.Lean);

        Assert.Equal(expected, lines[row].PadRight(80).Substring(column, expected.Length));
    }

    // Which characters of the picture are blank while the arrows in use are left out, in reading order.
    [Theory]
    [InlineData(ConsoleKey.W, "^|")]
    [InlineData(ConsoleKey.S, "|v")]
    [InlineData(ConsoleKey.Q, "<----")]
    [InlineData(ConsoleKey.E, "---->")]
    [InlineData(ConsoleKey.A, "<--.")]
    [InlineData(ConsoleKey.D, ".-->")]
    [InlineData(ConsoleKey.UpArrow, "^|")]
    [InlineData(ConsoleKey.DownArrow, "|v")]
    [InlineData(ConsoleKey.LeftArrow, "<----")]
    [InlineData(ConsoleKey.RightArrow, "---->")]
    [InlineData(ConsoleKey.U, "<--.")]
    [InlineData(ConsoleKey.O, ".-->")]
    [InlineData(ConsoleKey.R, "^|")]
    [InlineData(ConsoleKey.F, "|v")]
    [InlineData(ConsoleKey.J, "v")]
    [InlineData(ConsoleKey.L, "v")]
    [InlineData(ConsoleKey.I, "v")]
    [InlineData(ConsoleKey.K, "^")]
    public void GivenOneKeyPressed_WhenDrawWithoutTheArrowsInUse_ThenOnlyTheArrowAtThatKeyIsLeftOut(
        ConsoleKey key, string arrow)
    {
        // Given
        var wanted = KeyboardMotion.Press(key, Motion.StandingStill).IfNone(Motion.StandingStill);
        var shown = Draw(wanted, Twist.Zero, Motion.StandingStill.Lean);

        // When
        var blinkedOff = Draw(wanted, Twist.Zero, Motion.StandingStill.Lean, showsArrowsInUse: false);

        // Then
        var leftOut = shown
            .SelectMany((line, row) => line.Select((c, column) => (c, row, column)))
            .Where(x => blinkedOff[x.row].PadRight(80)[x.column] != x.c)
            .ToList();
        Assert.Equal(arrow, string.Concat(leftOut.Select(x => x.c)));
        var (keyRow, keyColumn) = PlaceOf(key);
        Assert.Contains(
            leftOut, x => Math.Abs(x.row - keyRow) <= 1 && Math.Abs(x.column - keyColumn) <= 5);
    }

    [Fact]
    public void GivenStandingStillWhereAskedTo_WhenDrawWithoutTheArrowsInUse_ThenNothingIsLeftOut()
    {
        var shown = Draw(Motion.StandingStill, Twist.Zero, Motion.StandingStill.Lean);

        var blinkedOff = Draw(Motion.StandingStill, Twist.Zero, Motion.StandingStill.Lean, showsArrowsInUse: false);

        Assert.Equal(shown, blinkedOff);
    }

    [Fact]
    public void GivenWalkingForward_WhenDraw_ThenTheForwardArrowIsColoredOnlyWhileItIsShown()
    {
        var wanted = KeyboardMotion.Press(ConsoleKey.W, Motion.StandingStill).IfNone(Motion.StandingStill);

        Assert.Equal(
            [new Highlight(2, 20, 1, HighlightStyle.Colored), new Highlight(3, 20, 1, HighlightStyle.Colored)],
            HighlightsOf(showsArrowsInUse: true));
        Assert.Empty(HighlightsOf(showsArrowsInUse: false));

        IReadOnlyList<Highlight> HighlightsOf(bool showsArrowsInUse) => KeyboardPanel
            .Draw("Heading", wanted, Twist.Zero, Motion.StandingStill.Lean, showsArrowsInUse, []).Highlights;
    }

    [Fact]
    public void GivenEveryBoundKeyFilled_WhenDraw_ThenEachKeysOwnNameIsFilledAndAnUnboundKeyIsIgnored()
    {
        // Given
        var keys = KeyboardMotion.Bindings.Select(b => b.Key).Append(KeyboardBehaviorController.QuitKey).ToList();

        // When
        var drawing = KeyboardPanel.Draw(
            "Heading", Motion.StandingStill, Twist.Zero, Motion.StandingStill.Lean, true, [.. keys, ConsoleKey.F12]);

        // Then
        Assert.All(drawing.Highlights, h => Assert.Equal(HighlightStyle.Filled, h.Style));
        Assert.Equal(
            keys.Select(NameOf),
            drawing.Highlights.Select(h => drawing.Lines[h.Line].Substring(h.Column, h.Length)));
    }

    // The middle of the key's name in the picture.
    static (int Row, int Column) PlaceOf(ConsoleKey key)
    {
        var name = NameOf(key);
        return KeyboardPanel.Picture
            .Select((line, row) => (row, match: Regex.Match(line, $@"(?<![\w+]){name}(?!\w)")))
            .Where(x => x.match.Success)
            .Select(x => (x.row, x.match.Index + x.match.Length / 2))
            .Single();
    }

    static Transform HeightOf(double meters) =>
        Transform.FromXyz(new Xyz(Length.Zero, Length.Zero, Length.FromMeters(meters)));

    IReadOnlyList<string> Draw(Motion wanted, Twist now, Option<Transform> lean, bool showsArrowsInUse = true)
    {
        var lines = KeyboardPanel.Draw("Heading", wanted, now, lean, showsArrowsInUse, filledKeys: []).Lines;
        output.WriteLine(string.Join("\n", lines));
        return lines;
    }
}
