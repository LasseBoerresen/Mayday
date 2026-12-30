using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(SwingPath))]
public class SwingPathTests
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(50);
    static readonly Length Nanometre = Length.FromNanometers(1);

    // An 8 cm swing forward over 0.5 s.
    static readonly Xyz Lift = new(0.13, 0.16, 0);
    static readonly Xyz Landing = new(0.21, 0.16, 0);
    static readonly SwingPath Swing = SwingPath.Between(Lift, Landing, TimeSpan.FromSeconds(0.5), Parameters);

    [Fact]
    public void GivenSwing_WhenPositionAtItsEnds_ThenIsTheLiftAndLandingPointsOnTheGround()
    {
        // Given
        var swing = Swing;

        // When
        var atLift = swing.PositionAt(TimeSpan.Zero);
        var atLanding = swing.PositionAt(swing.Duration);

        // Then
        Assert.True(atLift.IsAlmostEqual(Lift, Nanometre), $"Lifts at {atLift}.");
        Assert.True(atLanding.IsAlmostEqual(Landing, Nanometre), $"Lands at {atLanding}.");
        Assert.Equal(0, swing.ProgressAt(TimeSpan.Zero));
        Assert.Equal(1, swing.ProgressAt(swing.Duration));
    }

    [Theory]
    [InlineData(0.01, 0.045)]
    [InlineData(0.05, 0.05)]
    public void GivenALiftAboveTheGround_WhenPositionAt_ThenItStartsThereRisesToTheHigherOfItAndTheLiftHeightAndLands(
        double liftHeight, double peakExpected)
    {
        // Given
        var lift = Lift with { Z = Length.FromMeters(liftHeight) };

        // When
        var swing = SwingPath.Between(lift, Landing, TimeSpan.FromSeconds(0.5), Parameters);
        var heights = Enumerable.Range(0, 51).Select(i => swing.PositionAt(TimeSpan.FromMilliseconds(10 * i)).Z.Meters).ToList();

        // Then
        Assert.True(swing.PositionAt(TimeSpan.Zero).IsAlmostEqual(lift, Nanometre));
        Assert.Equal(peakExpected, heights.Max(), 1e-9);
        Assert.Equal(0, heights.Last(), 1e-9);
        Assert.All(heights.Zip(heights.Skip(1)), p => Assert.True(Math.Abs(p.Second - p.First) < 0.005, "It jumps."));
    }

    [Fact]
    public void GivenSwingInFlight_WhenPositionsFrom_ThenAreItsPositionsEveryIntervalThenItsLanding()
    {
        // Given: 0.1 s into the 0.5 s swing.
        var sinceLift = TimeSpan.FromSeconds(0.1);

        // When
        var positions = Swing.PositionsFrom(sinceLift, Tick).ToList();

        // Then: at 0.1, 0.15, ..., 0.45 s, then the landing point.
        var expected = Enumerable.Range(0, 8)
            .Select(i => Swing.PositionAt(sinceLift + Tick * i))
            .Append(Landing)
            .ToList();
        Assert.Equal(expected, positions);
    }

    [Fact]
    public void GivenSwing_WhenPositionHalfway_ThenIsAtTheChordsMiddleAtTheLiftHeight()
    {
        // Given
        var swing = Swing;

        // When
        var halfway = swing.PositionAt(TimeSpan.FromSeconds(0.25));
        var heights = Enumerable.Range(0, 51).Select(i => swing.PositionAt(TimeSpan.FromMilliseconds(10 * i)).Z).ToList();

        // Then
        Assert.True(halfway.IsAlmostEqual(new Xyz(0.17, 0.16, 0.045), Nanometre), $"Halfway at {halfway}.");
        Assert.Equal(Parameters.LiftHeight.Meters, heights.Max().Meters, 1e-12);
        Assert.All(heights, h => Assert.InRange(h.Meters, 0, Parameters.LiftHeight.Meters + 1e-12));
        Assert.Equal(0.5, swing.ProgressAt(TimeSpan.FromSeconds(0.25)), 1e-12);
    }

    public record DurationInput(TestId Id, double DistanceCm, double DriftSpeedCmPerS, double DurationExpectedSeconds)
    {
        public override string ToString() => Id;
    }

    // Default parameters: ratio 5, settle speed 20 cm/s, 0.3 s to 0.8 s.
    public static TheoryData<DurationInput> DataFor_GivenDistanceAndDrift_WhenNominalDuration_ThenIsDistanceOverSwingSpeedClamped() =>
    [
        new(Id: "no drift: the settle speed", DistanceCm: 12, DriftSpeedCmPerS: 0, DurationExpectedSeconds: 0.6),
        new(Id: "slow drift: the settle speed", DistanceCm: 12, DriftSpeedCmPerS: 2, DurationExpectedSeconds: 0.6),
        new(Id: "fast drift: 5 times the drift", DistanceCm: 16, DriftSpeedCmPerS: 8, DurationExpectedSeconds: 0.4),
        new(Id: "short: clamped to 0.3 s", DistanceCm: 1, DriftSpeedCmPerS: 0, DurationExpectedSeconds: 0.3),
        new(Id: "long: clamped to 0.8 s", DistanceCm: 20, DriftSpeedCmPerS: 0, DurationExpectedSeconds: 0.8),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenDistanceAndDrift_WhenNominalDuration_ThenIsDistanceOverSwingSpeedClamped))]
    public void GivenDistanceAndDrift_WhenNominalDuration_ThenIsDistanceOverSwingSpeedClamped(DurationInput input)
    {
        // Given
        var distance = Length.FromCentimeters(input.DistanceCm);

        // When
        var duration = SwingPath.NominalDuration(distance, Speed.FromCentimetersPerSecond(input.DriftSpeedCmPerS), Parameters);

        // Then
        Assert.Equal(input.DurationExpectedSeconds, duration.TotalSeconds, 1e-6);
    }

    [Fact]
    public void GivenSwing_WhenLengthened_ThenKeepsItsPointsOverTheLongerDuration()
    {
        // Given
        var swing = Swing;

        // When
        var lengthened = swing.Lengthened(TimeSpan.FromSeconds(0.7));

        // Then
        Assert.Equal(TimeSpan.FromSeconds(0.7), lengthened.Duration);
        Assert.Equal((Lift, Landing), (lengthened.Lift, lengthened.Landing));
        Assert.True(lengthened.PositionAt(TimeSpan.FromSeconds(0.35)).IsAlmostEqual(new Xyz(0.17, 0.16, 0.045), Nanometre));
    }

    [Fact]
    public void GivenSwingInFlight_WhenReAimedAhead_ThenLandsThereAtTheSameDurationWithoutAJump()
    {
        // Given
        var sinceLift = TimeSpan.FromSeconds(0.2);
        var newLanding = new Xyz(0.22, 0.17, 0);

        // When
        var reAimed = Swing.ReAimed(newLanding, sinceLift, Tick);

        // Then
        var swing = reAimed.IfNone(() => throw new Xunit.Sdk.XunitException("Re-aim refused."));
        Assert.Equal(Swing.Duration, swing.Duration);
        Assert.Equal(newLanding, swing.Landing);
        Assert.True(swing.PositionAt(Swing.Duration).IsAlmostEqual(newLanding, Nanometre));
        Assert.True(swing.PositionAt(sinceLift).IsAlmostEqual(Swing.PositionAt(sinceLift), Nanometre));
        Assert.Equal(Swing.PositionAt(TimeSpan.FromSeconds(0.3)).Z, swing.PositionAt(TimeSpan.FromSeconds(0.3)).Z);
    }

    public record RefusedInput(TestId Id, Xyz NewLanding, double SinceLiftSeconds)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<RefusedInput> DataFor_GivenSwingInFlight_WhenReAimedBadly_ThenIsRefused() =>
    [
        new(Id: "behind the foot", NewLanding: new Xyz(0.15, 0.16, 0), SinceLiftSeconds: 0.25),
        new(Id: "would reverse: just ahead of a fast foot", NewLanding: new Xyz(0.175, 0.16, 0), SinceLiftSeconds: 0.25),
        new(Id: "no time left", NewLanding: new Xyz(0.25, 0.16, 0), SinceLiftSeconds: 0.5),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenSwingInFlight_WhenReAimedBadly_ThenIsRefused))]
    public void GivenSwingInFlight_WhenReAimedBadly_ThenIsRefused(RefusedInput input)
    {
        // Given
        var sinceLift = TimeSpan.FromSeconds(input.SinceLiftSeconds);

        // When
        var reAimed = Swing.ReAimed(input.NewLanding, sinceLift, Tick);

        // Then
        Assert.True(reAimed.IsNone);
    }

    [Fact]
    public void GivenSwingInPlace_WhenReAimed_ThenIsRefused()
    {
        // Given
        var inPlace = SwingPath.Between(Lift, Lift, TimeSpan.FromSeconds(0.3), Parameters);

        // When
        var reAimed = inPlace.ReAimed(Landing, TimeSpan.FromSeconds(0.1), Tick);

        // Then
        Assert.True(reAimed.IsNone);
    }
}
