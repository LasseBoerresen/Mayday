using System.Diagnostics;
using JetBrains.Annotations;
using Mayday.DataAccess;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// Guards the room each leg has to walk in on the robot's default posture map: the soft-region travel from the
/// centre of each leg's largest step disc, as StepRoomTests measures it on the default map, at the standing lean.
/// </summary>
[TestSubject(typeof(LegRegions))]
public class LegRegionsTests(ITestOutputHelper output)
{
    static readonly Length LeastTravel = Length.FromCentimeters(3);
    static readonly Speed WalkingSpeed = Speed.FromCentimetersPerSecond(3);

    // The centres of each leg's largest step disc in its share of the coverage, in the ground frame (StepRoomTests).
    static readonly Dictionary<MaydayLegId, Xyz> DiscCentres = new()
    {
        [MaydayLegId.LeftFront] = new Xyz(0.195, 0.185, 0),
        [MaydayLegId.LeftCenter] = new Xyz(0, 0.265, 0),
        [MaydayLegId.LeftBack] = new Xyz(-0.195, 0.185, 0),
        [MaydayLegId.RightFront] = new Xyz(0.195, -0.185, 0),
        [MaydayLegId.RightCenter] = new Xyz(0, -0.265, 0),
        [MaydayLegId.RightBack] = new Xyz(-0.195, -0.185, 0),
    };

    static readonly Angle[] Headings = Enumerable.Range(0, 8).Select(i => Angle.FromRevolutions(i / 8.0)).ToArray();

    [Fact]
    public void GivenDefaultMap_WhenStandingAtTheDiscCentres_ThenEveryLegHas3CmOfSoftTravelAlongEveryHeading()
    {
        // Given
        var stopwatch = Stopwatch.StartNew();
        var regions = MaydayTestObjectMother.DefaultLegRegions;
        output.WriteLine($"Regions built (or taken from the cache) in {stopwatch.Elapsed.TotalSeconds:F2} s.");

        // When
        var travel = MaydayLegId.AllLegIds.ToDictionary(
            l => l,
            l => Headings
                .SelectMany(h => new[] { Walking(h), GroundMotion.Reversed(Walking(h)) })
                .Select(twist => regions.RemainingTravel(
                    l, DiscCentres[l], twist, Motion.StandingStill.Lean, WalkingParameters.Default))
                .ToList());

        // Then
        output.WriteLine(
            "Soft travel in cm, walking toward and then away from each heading (rev): "
            + string.Join(", ", Headings.Select(h => $"{h.Revolutions:F3}")));
        foreach (var (legId, t) in travel)
            output.WriteLine(
                $"{legId.Side,-5} {legId.SidePosition,-6} " + string.Join(" ", t.Select(x => $"{x.Centimeters,5:F1}")));
        var cramped = travel.Where(t => t.Value.Min() < LeastTravel).ToList();
        Assert.True(
            cramped.Count == 0,
            $"Soft travel below {LeastTravel.Centimeters} cm: "
            + string.Join(", ", cramped.Select(c => $"{c.Key} {c.Value.Min().Centimeters:F1} cm")));
    }

    [Fact]
    public void GivenDefaultMapsRegionsSavedToAFile_WhenLoadedBack_ThenEveryLegsRegionsEqualAFreshBuild()
    {
        // Given
        // The regions the tests share are a fresh build in this process, whose survey the shared repo holds.
        var fresh = MaydayTestObjectMother.DefaultLegRegions;
        var survey = MaydayTestObjectMother.DefaultMapRegionsRepo.Load(LegRegions.BuildKey).First();
        var directory = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "MaydayTests", nameof(LegRegionsTests), Guid.NewGuid().ToString()));
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var repo = new LegRegionsFileRepo(
                new FileInfo(Path.Combine(directory.FullName, LegRegionsFileRepo.DefaultRegionsFileName)),
                new FileInfo(Path.Combine(AppContext.BaseDirectory, LegPostureByPositionMapFileRepo.DefaultMapFileName)));
            repo.Store(LegRegions.BuildKey, survey);
            var file = new FileInfo(Path.Combine(directory.FullName, LegRegionsFileRepo.DefaultRegionsFileName));
            output.WriteLine($"Saved {file.Length / 1e6:F2} MB in {stopwatch.Elapsed.TotalSeconds:F2} s.");

            // When
            stopwatch.Restart();
            var loaded = LegRegions.From(repo.Load(LegRegions.BuildKey).First());
            output.WriteLine($"Loaded and worked out in {stopwatch.Elapsed.TotalSeconds:F2} s.");

            // Then
            Assert.True(loaded.HasSameRegionsAs(fresh));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // Such lookups printed 2,370 "No leg posture for cell position" lines per build on this map. The neighbour
    // lookups that printed the robot's lines are LegPostureByPositionMapDictImplConsoleTests' concern.
    [Fact]
    public void GivenDefaultMap_WhenBuild_ThenAsksForNoPostureTheMapDoesNotCover()
    {
        // Given
        var reach = new LookupCountingReach(
            new PostureMapLegReach(MaydayTestObjectMother.DefaultLegPostureByPositionMap));

        // When
        LegRegions.Build(reach);

        // Then
        Assert.Equal(0, reach.UncoveredLookups);
    }

    // Counts the lookups of tips the reach does not cover.
    sealed class LookupCountingReach(LegReach reach) : LegReach
    {
        int _uncoveredLookups;

        public int UncoveredLookups => _uncoveredLookups;

        public bool Covers(MaydayLegId legId, Xyz legFrameTip) => reach.Covers(legId, legFrameTip);

        public MaydayLegPosture PostureFor(MaydayLegId legId, Xyz legFrameTip, MaydayLegPosture startingPosture)
        {
            if (!reach.Covers(legId, legFrameTip))
                Interlocked.Increment(ref _uncoveredLookups);

            return reach.PostureFor(legId, legFrameTip, startingPosture);
        }
    }

    static Twist Walking(Angle heading) =>
        new(
            new XyzSpeed(WalkingSpeed * Math.Cos(heading.Radians), WalkingSpeed * Math.Sin(heading.Radians), Speed.Zero),
            RpySpeed.Zero);
}
