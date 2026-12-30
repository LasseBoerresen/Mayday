using System.Collections.Concurrent;
using System.Globalization;
using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Unit.Base;
using MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait.Base;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(LegRegions))]
public class LegRegionsTests
{
    static readonly double Cell = LegRegions.CellSize.Meters;
    static readonly WalkingParameters Parameters = WalkingParameters.Default;

    // The left centre leg reaches a box in its own frame, with its femur folded beyond x = 0.22 m. Coverage is then
    // cells 4 to 14 in x (from 6 cm beyond the mount), -6 to 6 in y and -10 to 0 in z (cells the box covers in
    // part); the hard region, cells the box covers whole with their faces in coverage, 5 to 13, -5 to 5 and -9 to -1;
    // the soft region (1 cm margin) one cell less. The box ends inside cell 6 in y (at 6.4 cells).
    static readonly LegRegions BoxRegions = LegRegions.Build(new BoxReach(MaydayLegId.LeftCenter));

    // The left centre leg faces +y: its frame's x is the thorax's y less 0.1 m, its frame's y the thorax's -x.
    static readonly Transform LeanAtCellMinus4 = Transform.FromXyz(new Xyz(0, 0, 4 * Cell));

    static Xyz AtCell(double i, double j, double k) => new(i * Cell, j * Cell, k * Cell);

    static Twist Sideways(double centimetersPerSecond) =>
        new(new XyzSpeed(Speed.Zero, Speed.FromCentimetersPerSecond(centimetersPerSecond), Speed.Zero), RpySpeed.Zero);

    public record PointInput(
        TestId Id, MaydayLegId LegId, Xyz LegFramePoint, bool InCoverageExpected, bool InHardExpected)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<PointInput> DataFor_GivenBoxReach_WhenAskedAboutAPoint_ThenAppliesTheFiltersAndErosion() =>
    [
        new("deep inside", MaydayLegId.LeftCenter, AtCell(9, 0, -4), InCoverageExpected: true, InHardExpected: true),
        new("nearest the mount, in coverage", MaydayLegId.LeftCenter, AtCell(4, 0, -4), true, false),
        new("too near the mount", MaydayLegId.LeftCenter, AtCell(3, 0, -4), false, false),
        new("folded femur", MaydayLegId.LeftCenter, AtCell(15, 0, -4), false, false),
        new("outermost covered layer", MaydayLegId.LeftCenter, AtCell(14, 0, -4), true, false),
        new("first hard layer", MaydayLegId.LeftCenter, AtCell(13, 6 - 1, -1), true, true),
        new("outside the map", MaydayLegId.LeftCenter, AtCell(9, 8, -4), false, false),
        new("rounds to the nearest cell", MaydayLegId.LeftCenter, AtCell(4.6, 0.4, -3.6), true, true),
        new("near the mount within its cell", MaydayLegId.LeftCenter, AtCell(3.7, 0, -4), false, false),
        new("edge cell, the half beyond the box", MaydayLegId.LeftCenter, AtCell(9, 6.45, -4), false, false),
        new("edge cell, the half inside the box", MaydayLegId.LeftCenter, AtCell(9, 5.7, -4), true, false),
        new("cell the box covers only toward the cell above", MaydayLegId.LeftCenter, AtCell(9, 0, -9.7), true, false),
        new("outside the box", MaydayLegId.LeftCenter, AtCell(9, 0, 20), false, false),
        new("another leg", MaydayLegId.LeftFront, AtCell(9, 0, -4), false, false),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenBoxReach_WhenAskedAboutAPoint_ThenAppliesTheFiltersAndErosion))]
    public void GivenBoxReach_WhenAskedAboutAPoint_ThenAppliesTheFiltersAndErosion(PointInput input)
    {
        // Given
        var regions = BoxRegions;

        // When
        var (inCoverage, inHard) = (
            regions.InCoverage(input.LegId, input.LegFramePoint),
            regions.InHard(input.LegId, input.LegFramePoint));

        // Then
        Assert.Equal((input.InCoverageExpected, input.InHardExpected), (inCoverage, inHard));
    }

    public record ClearanceInput(TestId Id, Xyz LegFramePoint, double ClearanceExpectedCells)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<ClearanceInput> DataFor_GivenBoxReach_WhenClearance_ThenIsTheDistanceToTheNearestCellOutside() =>
    [
        new("deep inside: 4 cells below the top", AtCell(9, 0, -4), ClearanceExpectedCells: 3.5),
        new("top layer", AtCell(9, 0, -1), ClearanceExpectedCells: 0.5),
        new("first hard layer", AtCell(5, 0, -4), ClearanceExpectedCells: 0.5),
        new("diagonal to a corner", AtCell(5, 5, -1), ClearanceExpectedCells: 0.5),
        new("not hard", AtCell(4, 0, -4), ClearanceExpectedCells: 0),
        new("outside the box", AtCell(30, 0, -4), ClearanceExpectedCells: 0),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenBoxReach_WhenClearance_ThenIsTheDistanceToTheNearestCellOutside))]
    public void GivenBoxReach_WhenClearance_ThenIsTheDistanceToTheNearestCellOutside(ClearanceInput input)
    {
        // Given
        var regions = BoxRegions;

        // When
        var clearance = regions.Clearance(MaydayLegId.LeftCenter, input.LegFramePoint);

        // Then
        Assert.Equal(input.ClearanceExpectedCells * Cell, clearance.Meters, 1e-12);
    }

    [Fact]
    public void GivenReachOverlappingForEveryLeg_WhenBuild_ThenBothLegsCoverThePoint()
    {
        // Given
        var regions = LegRegions.Build(new BoxReach(Leg: null));
        var thoraxPoint = new Xyz(0.09, 0.17, -0.08);

        // When
        var front = regions.InCoverage(MaydayLegId.LeftFront, thoraxPoint.ViewedFrom(MaydayLegId.LeftFront));
        var centre = regions.InCoverage(MaydayLegId.LeftCenter, thoraxPoint.ViewedFrom(MaydayLegId.LeftCenter));

        // Then
        Assert.True(front, "The left front leg should cover the point.");
        Assert.True(centre, "The left centre leg should cover it too.");
    }

    [Fact]
    public void GivenAHoleAtADiagonalNeighbour_WhenInHard_ThenTheCellIsCoveredButNotHard()
    {
        // Given
        var regions = LegRegions.Build(new BoxReach(MaydayLegId.LeftCenter, Hole: (10, 1, -3)));

        // When
        var (inCoverage, inHard) = (
            regions.InCoverage(MaydayLegId.LeftCenter, AtCell(9, 0, -4)),
            regions.InHard(MaydayLegId.LeftCenter, AtCell(9, 0, -4)));

        // Then
        Assert.True(inCoverage, "The cell's centre should still be covered.");
        Assert.False(inHard, "The cell's points toward the hole are not covered, so it should not be hard.");
        Assert.True(regions.InHard(MaydayLegId.LeftCenter, AtCell(7, -2, -6)), "A cell away from the hole stays hard.");
    }

    public record TravelInput(TestId Id, double GroundY, Twist Twist, double SoftTravelExpectedCm, double HardTravelExpectedCm)
    {
        public override string ToString() => Id;
    }

    // The foot at leg-frame x = groundY - 0.1 m drifts toward the mount when walking left. The soft region spans x
    // cells 6 to 12, the hard region 5 to 13; a point leaves them past their cells' outer halves.
    public static TheoryData<TravelInput> DataFor_GivenFootInTheBox_WhenTravel_ThenIsHowFarItDriftsInsideTheRegion() =>
    [
        new("toward the mount", GroundY: 0.24, Twist: Sideways(3), SoftTravelExpectedCm: 5.0, HardTravelExpectedCm: 6.5),
        new("away from the mount", GroundY: 0.24, Twist: Sideways(-3), SoftTravelExpectedCm: 5.5, HardTravelExpectedCm: 7.0),
        new("no drift", GroundY: 0.24, Twist: Twist.Zero, SoftTravelExpectedCm: 50, HardTravelExpectedCm: 50),
        new("outside the soft region", GroundY: 0.18, Twist: Sideways(3), SoftTravelExpectedCm: 0, HardTravelExpectedCm: 0.5),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenFootInTheBox_WhenTravel_ThenIsHowFarItDriftsInsideTheRegion))]
    public void GivenFootInTheBox_WhenTravel_ThenIsHowFarItDriftsInsideTheRegion(TravelInput input)
    {
        // Given
        var foot = new Xyz(0, input.GroundY, 0);

        // When
        var soft = BoxRegions.RemainingTravel(MaydayLegId.LeftCenter, foot, input.Twist, LeanAtCellMinus4, Parameters);
        var hard = BoxRegions.HardTravel(MaydayLegId.LeftCenter, foot, input.Twist, LeanAtCellMinus4);

        // Then
        Assert.Equal(input.SoftTravelExpectedCm, soft.Centimeters, 1e-9);
        Assert.Equal(input.HardTravelExpectedCm, hard.Centimeters, 1e-9);
    }

    [Theory]
    [InlineData(0.02, 3.0)]
    [InlineData(-0.02, 7.0)]
    public void GivenThoraxShiftedTowardOrAwayFromTheLeg_WhenRemainingTravelTowardTheMount_ThenIsShorterOrLonger(
        double shiftTowardTheLegMeters, double travelExpectedCm)
    {
        // Given
        var foot = new Xyz(0, 0.24, 0);
        var lean = LeanAtCellMinus4 with { Xyz = LeanAtCellMinus4.Xyz + new Xyz(0, shiftTowardTheLegMeters, 0) };

        // When
        var travel = BoxRegions.RemainingTravel(MaydayLegId.LeftCenter, foot, Sideways(3), lean, Parameters);

        // Then
        Assert.Equal(travelExpectedCm, travel.Centimeters, 1e-9);
    }

    public record MaxStepInput(TestId Id, double GroundY, Twist Twist, double LongestCm, double MaxStepExpectedCm)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<MaxStepInput> DataFor_GivenFootprint_WhenMaxStep_ThenIsTheTravelBothWaysCapped() =>
    [
        new("near the mount: 3 cm toward it and 7.5 cm away", GroundY: 0.22, Twist: Sideways(3), LongestCm: 20, MaxStepExpectedCm: 10.5),
        new("same both ways", GroundY: 0.22, Twist: Sideways(-3), LongestCm: 20, MaxStepExpectedCm: 10.5),
        new("room for more: capped", GroundY: 0.22, Twist: Sideways(3), LongestCm: 8, MaxStepExpectedCm: 8),
        new("no drift: capped", GroundY: 0.22, Twist: Twist.Zero, LongestCm: 8, MaxStepExpectedCm: 8),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenFootprint_WhenMaxStep_ThenIsTheTravelBothWaysCapped))]
    public void GivenFootprint_WhenMaxStep_ThenIsTheTravelBothWaysCapped(MaxStepInput input)
    {
        // Given
        var footprint = new Xyz(0, input.GroundY, 0);
        var parameters = GaitReach.WithMaxStepLength(Length.FromCentimeters(input.LongestCm));

        // When
        var maxStep = BoxRegions.MaxStep(
            MaydayLegId.LeftCenter, footprint, input.Twist, LeanAtCellMinus4, parameters);

        // Then
        Assert.Equal(input.MaxStepExpectedCm, maxStep.Centimeters, 1e-9);
    }

    [Fact]
    public void GivenPostureMapReach_WhenForTwice_ThenBuildsOnceForThatMap()
    {
        // Given
        var map = new EmptyMap();

        // When
        var first = LegRegions.For(new PostureMapLegReach(map), new InMemoryLegRegionsRepo());
        var second = LegRegions.For(new PostureMapLegReach(map), new InMemoryLegRegionsRepo());

        // Then
        Assert.Same(first, second);
        Assert.NotSame(first, LegRegions.For(new PostureMapLegReach(new EmptyMap()), new InMemoryLegRegionsRepo()));
        Assert.False(first.InCoverage(MaydayLegId.LeftCenter, AtCell(9, 0, -4)));
    }

    [Fact]
    public void GivenPostureMapReach_WhenForFromSeveralThreadsAtOnce_ThenBuildsOnceForThatMap()
    {
        // Given
        // A build asks an empty map the same questions every time, so one build's count of them tells how many
        // builds ran. Planners started together, such as tests running in parallel, ask for the regions at once.
        var single = new CountingMap();
        LegRegions.Build(new PostureMapLegReach(single));
        var map = new CountingMap();
        using var go = new Barrier(8);
        var regions = new LegRegions?[8];
        var threads = Enumerable.Range(0, 8)
            .Select(i => new Thread(() =>
            {
                go.SignalAndWait();
                regions[i] = LegRegions.For(new PostureMapLegReach(map), new InMemoryLegRegionsRepo());
            }))
            .ToList();

        // When
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        // Then
        Assert.All(regions, r => Assert.Same(regions[0], r));
        Assert.NotNull(regions[0]);
        Assert.Equal(single.Calls, map.Calls);
    }

    [Fact]
    public void GivenSurveySavedUnderTheBuildKey_WhenFor_ThenWorksTheRegionsOutOfItWithoutAskingTheMap()
    {
        // Given
        var map = new CountingMap();
        var repo = new InMemoryLegRegionsRepo(LegRegions.BuildKey, LegRegions.Survey(new BoxReach(MaydayLegId.LeftCenter)));

        // When
        var regions = LegRegions.For(new PostureMapLegReach(map), repo);

        // Then
        Assert.True(regions.HasSameRegionsAs(BoxRegions));
        Assert.Equal(0, map.Calls);
        Assert.Equal(0, repo.Stores);
    }

    [Fact]
    public void GivenSurveySavedUnderAnotherKey_WhenFor_ThenBuildsAndSavesTheSurveyUnderTheBuildKey()
    {
        // Given
        // Saved for an older build, from a map that reached a box; the map now reaches nothing.
        var map = new EmptyMap();
        var repo = new InMemoryLegRegionsRepo(
            "LegRegions v0", LegRegions.Survey(new BoxReach(MaydayLegId.LeftCenter)));

        // When
        var regions = LegRegions.For(new PostureMapLegReach(map), repo);

        // Then
        var fresh = LegRegions.Build(new PostureMapLegReach(new EmptyMap()));
        Assert.True(regions.HasSameRegionsAs(fresh));
        Assert.False(regions.HasSameRegionsAs(BoxRegions));
        Assert.Equal(1, repo.Stores);
        var saved = repo.Load(LegRegions.BuildKey);
        Assert.True(saved.IsSome);
        Assert.True(LegRegions.From(saved.First()).HasSameRegionsAs(fresh));
    }

    [Fact]
    public void GivenReachesThatDifferByAHole_WhenHasSameRegionsAs_ThenFalse()
    {
        // Given
        var withHole = LegRegions.Build(new BoxReach(MaydayLegId.LeftCenter, Hole: (10, 1, -3)));

        // When
        var same = withHole.HasSameRegionsAs(BoxRegions);

        // Then
        Assert.False(same);
    }

    [Fact]
    public void GivenCultureWithAnotherMinusSign_WhenBuildKey_ThenIsTheInvariantCulturesKey()
    {
        // Given
        // Swedish, for one, writes negative numbers with U+2212. Runs under different cultures must share a key, or
        // each would replace the other's saved survey.
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var expected = LegRegions.BuildKey;
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NegativeSign = "\u2212";
            CultureInfo.CurrentCulture = culture;

            // When
            var key = LegRegions.BuildKey;

            // Then
            Assert.Equal(expected, key);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(10.5, 0, -3)]
    [InlineData(17, 0, -3)]
    [InlineData(10, 0, 4)]
    public void GivenSurveyWithACellCentreOffTheGrid_WhenFrom_ThenThrowsArgumentException(double i, double j, double k)
    {
        // Given
        var survey = new LegReachSurvey(MaydayLegId.AllLegIds.ToDictionary(
            l => l,
            IReadOnlyList<ReachedCell> (_) => [new ReachedCell(AtCell(i, j, k), 1)]));

        // When
        var from = () => LegRegions.From(survey);

        // Then
        Assert.Throws<ArgumentException>(from);
    }

    [Fact]
    public void GivenBoxReachWithCellsCoveredOnlyInPart_WhenBuild_ThenAsksForPosturesOnlyWhereTheReachCovers()
    {
        // Given
        // The box ends 0.4 cells into the bottom layer of cells (z cell -10), which it covers toward the layer above
        // but not at their centres.
        var reach = new LookupRecordingReach(new BoxReach(MaydayLegId.LeftCenter));

        // When
        LegRegions.Build(reach);

        // Then
        Assert.Empty(reach.UncoveredLookups);
    }

    // Records the tips a reach is asked for a posture at that it does not cover.
    sealed class LookupRecordingReach(LegReach reach) : LegReach
    {
        public ConcurrentBag<Xyz> UncoveredLookups { get; } = [];

        public bool Covers(MaydayLegId legId, Xyz legFrameTip) => reach.Covers(legId, legFrameTip);

        public MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture)
        {
            if (!reach.Covers(legId, legFrameTip))
                UncoveredLookups.Add(legFrameTip);

            return reach.PostureFor(legId, legFrameTip, startingPosture);
        }
    }

    // Reaches a box in the leg frame, for one leg or for every leg, with its femur folded beyond x = 0.22 m. A hole,
    // given in cells, leaves out the points within 0.6 cells of it, as a missing map cell leaves out every point
    // whose own or nearest neighbour cell it is.
    sealed record BoxReach(MaydayLegId? Leg, (double I, double J, double K)? Hole = null) : LegReach
    {
        public bool Covers(MaydayLegId legId, Xyz legFrameTip) =>
            (Leg is null || legId == Leg)
            && legFrameTip.X.Meters is >= 0.0 and <= 0.25
            && Math.Abs(legFrameTip.Y.Meters) <= 0.1
            && legFrameTip.Z.Meters is >= -0.15 and <= 0.0
            && !NearHole(legFrameTip);

        bool NearHole(Xyz tip) =>
            Hole is var (i, j, k)
            && Math.Max(Math.Abs(tip.X.Meters / Cell - i), Math.Max(Math.Abs(tip.Y.Meters / Cell - j), Math.Abs(tip.Z.Meters / Cell - k)))
            < 0.6;

        public MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture) =>
            legFrameTip.X.Meters > 0.22 ? MaydayLegPosture.Sitting : MaydayLegPosture.Standing;
    }

    sealed class EmptyMap : LegPostureByPositionMap
    {
        public MaydayLegPosture GetFor(Xyz tipPosition, MaydayLegPosture currentPosture) => currentPosture;

        public bool Covers(Xyz tipPosition) => false;
    }

    // An empty map that counts the questions it is asked.
    sealed class CountingMap : LegPostureByPositionMap
    {
        int _calls;

        public int Calls => _calls;

        public MaydayLegPosture GetFor(Xyz tipPosition, MaydayLegPosture currentPosture)
        {
            Interlocked.Increment(ref _calls);
            return currentPosture;
        }

        public bool Covers(Xyz tipPosition)
        {
            Interlocked.Increment(ref _calls);
            return false;
        }
    }
}
