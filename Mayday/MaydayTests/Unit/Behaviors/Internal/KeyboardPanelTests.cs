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
    public void GivenTheBindings_WhenDrawn_ThenEveryKeyIsOnTheKeyboardOnce()
    {
        var bound = KeyboardMotion.Bindings.Select(b => b.Key).Append(KeyboardBehaviorController.QuitKey);

        Assert.Equal(bound.Order(), KeyboardPanel.Keys.Order());
    }

    [Fact]
    public void GivenWalkingSlowerThanAskedFor_WhenDraw_ThenShowsBothSpeedsInAPictureThatFitsATerminal()
    {
        // When
        var lines = KeyboardPanel.Draw(
            "Heading", Wanted, Now, Transform.FromXyz(new Xyz(Length.Zero, Length.Zero, Length.FromMeters(0.115))));

        // Then
        output.WriteLine(string.Join("\n", lines));
        Assert.Equal("Heading", lines[0]);
        Assert.Contains("  forward            0.050        0.037 m/s", lines);
        Assert.Contains("  left              -0.020        0.000 m/s", lines);
        Assert.Contains("  turn left          0.030        0.021 rev/s", lines);
        Assert.Contains("  height             0.120        0.115 m", lines);
        Assert.InRange(lines.Count, 1, 29);
        Assert.All(lines, l => Assert.True(l.Length <= 80 && l.All(char.IsAscii), l));
    }

    [Fact]
    public void GivenThePlannerHasNotTakenOver_WhenDraw_ThenShowsNoHeightNow()
    {
        var lines = KeyboardPanel.Draw("Heading", Wanted, Twist.Zero, Option<Transform>.None);

        Assert.Contains("  height             0.120              m", lines);
    }
}
