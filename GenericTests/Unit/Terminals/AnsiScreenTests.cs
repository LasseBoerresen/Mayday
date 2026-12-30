using Generic.Terminals;
using JetBrains.Annotations;
using Xunit;

namespace GenericTests.Unit.Terminals;

[TestSubject(typeof(AnsiScreen))]
public class AnsiScreenTests
{
    readonly StringWriter _output = new();

    [Fact]
    public void GivenNothingShown_WhenShow_ThenClearsTheTerminalDrawsAtTheTopAndScrollsOnlyBelow()
    {
        new AnsiScreen(_output).Show(["one", "two"]);

        Assert.Equal(
            "<[2J<[3;1H" + "<7<[3r<[?7l" + "<[1;1Hone<[K" + "<[2;1Htwo<[K" + "<[?7h<8",
            _output.ToString().Replace('\u001b', '<'));
    }

    [Fact]
    public void GivenLinesShown_WhenShowOthers_ThenDrawsOverThemWithoutClearing()
    {
        // Given
        var screen = new AnsiScreen(_output);
        screen.Show(["one", "two"]);
        _output.GetStringBuilder().Clear();

        // When
        screen.Show(["one", "three"]);

        // Then
        Assert.DoesNotContain("[2J", _output.ToString());
        Assert.Contains("[2;1Hthree", _output.ToString());
    }

    [Fact]
    public void GivenLinesShown_WhenShowTheSame_ThenWritesNothing()
    {
        // Given
        var screen = new AnsiScreen(_output);
        screen.Show(["one", "two"]);
        _output.GetStringBuilder().Clear();

        // When
        screen.Show(["one", "two"]);

        // Then
        Assert.Empty(_output.ToString());
    }

    [Fact]
    public void GivenHighlights_WhenShow_ThenOnlyThosePartsAreColored()
    {
        new AnsiScreen(_output).Show(
            ["one two", "three"],
            new Highlight(0, 0, 3, HighlightStyle.Colored), new Highlight(0, 6, 1, HighlightStyle.Filled));

        var written = _output.ToString().Replace('\u001b', '<');
        Assert.Contains("<[1;1H<[32mone<[0m tw<[30;42mo<[0m<[K", written);
        Assert.Contains("<[2;1Hthree<[K", written);
    }

    [Fact]
    public void GivenLinesShown_WhenShowTheSameWithAHighlight_ThenDrawsThemAgain()
    {
        // Given
        var screen = new AnsiScreen(_output);
        screen.Show(["one"]);
        _output.GetStringBuilder().Clear();

        // When
        screen.Show(["one"], new Highlight(0, 0, 3, HighlightStyle.Colored));

        // Then
        Assert.NotEmpty(_output.ToString());
    }

    [Fact]
    public void GivenNoConsole_WhenOfConsole_ThenDoesNotFail()
    {
        Assert.NotNull(AnsiScreen.OfConsole());
    }
}
