using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using TestSupport;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(MinimumJerk))]
public class MinimumJerkTests
{
    const double Precision = 1e-9;

    public record RestInput(TestId Id, AxisState Start, double End, double Duration)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<RestInput> DataFor_GivenMotion_WhenSampleAtItsEnds_ThenMatchesStartAndRestsAtEnd() =>
    [
        new(Id: "from rest", Start: AxisState.RestingAt(0.1), End: 0.18, Duration: 0.4),
        new(Id: "backward from rest", Start: AxisState.RestingAt(0.1), End: -0.05, Duration: 0.8),
        new(Id: "from a moving start", Start: new AxisState(0.02, 0.3, -1.5), End: 0.1, Duration: 0.3),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenMotion_WhenSampleAtItsEnds_ThenMatchesStartAndRestsAtEnd))]
    public void GivenMotion_WhenSampleAtItsEnds_ThenMatchesStartAndRestsAtEnd(RestInput input)
    {
        // Given
        var motion = MinimumJerk.From(input.Start, input.End, input.Duration);

        // When
        var atStart = motion.Sample(0);
        var justBeforeEnd = motion.Sample(input.Duration - 1e-9);
        var atEnd = motion.Sample(input.Duration);

        // Then
        Assert.Equal(input.Start.Position, atStart.Position, Precision);
        Assert.Equal(input.Start.Velocity, atStart.Velocity, Precision);
        Assert.Equal(input.Start.Acceleration, atStart.Acceleration, Precision);
        Assert.Equal(input.End, justBeforeEnd.Position, 1e-6);
        Assert.Equal(0, justBeforeEnd.Velocity, 1e-6);
        Assert.Equal(0, justBeforeEnd.Acceleration, 1e-3);
        Assert.Equal(AxisState.RestingAt(input.End), atEnd);
    }

    [Fact]
    public void GivenMotionFromRest_WhenSampleHalfway_ThenSpeedPeaksAt15Over8OfAverage()
    {
        // Given
        var motion = MinimumJerk.From(AxisState.RestingAt(0), 0.08, 0.4);
        var average = 0.08 / 0.4;

        // When
        var halfway = motion.Sample(0.2);
        var fastest = Enumerable.Range(0, 401).Select(i => motion.Sample(i * 0.001).Velocity).Max();

        // Then
        Assert.Equal(15.0 / 8.0 * average, halfway.Velocity, Precision);
        Assert.Equal(halfway.Velocity, fastest, Precision);
        Assert.Equal(0.04, halfway.Position, Precision);
    }

    [Fact]
    public void GivenMotion_WhenRePlannedFromASampledState_ThenStateIsContinuous()
    {
        // Given
        var motion = MinimumJerk.From(AxisState.RestingAt(0), 0.08, 0.5);
        var sampled = motion.Sample(0.2);

        // When
        var rePlanned = MinimumJerk.From(sampled, 0.05, 0.3);

        // Then
        var atRePlan = rePlanned.Sample(0);
        Assert.Equal(sampled.Position, atRePlan.Position, Precision);
        Assert.Equal(sampled.Velocity, atRePlan.Velocity, Precision);
        Assert.Equal(sampled.Acceleration, atRePlan.Acceleration, Precision);
    }

    [Fact]
    public void GivenMotion_WhenSampleBeforeStartOrAfterEnd_ThenIsStartOrEndAtRest()
    {
        // Given
        var start = new AxisState(0.01, 0.2, 0.5);
        var motion = MinimumJerk.From(start, 0.06, 0.3);

        // When
        var before = motion.Sample(-0.1);
        var after = motion.Sample(1.0);

        // Then
        Assert.Equal(start.Position, before.Position, Precision);
        Assert.Equal(start.Velocity, before.Velocity, Precision);
        Assert.Equal(AxisState.RestingAt(0.06), after);
    }

    [Fact]
    public void GivenAtRest_WhenSample_ThenIsThatPositionAtRest()
    {
        // Given
        var motion = MinimumJerk.AtRest(0.07);

        // When
        var sample = motion.Sample(0.5);

        // Then
        Assert.Equal(AxisState.RestingAt(0.07), sample);
        Assert.Equal(0, motion.DurationSeconds);
        Assert.Equal(0.07, motion.End);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.1)]
    public void GivenNonPositiveDuration_WhenFrom_ThenThrows(double duration)
    {
        // Given
        var start = AxisState.RestingAt(0);

        // When
        var exception = Record.Exception(() => MinimumJerk.From(start, 0.1, duration));

        // Then
        Assert.IsType<ArgumentOutOfRangeException>(exception);
    }
}
