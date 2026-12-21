using Mayday.DataAccess;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Unit.Base;
using RobotDomain.Time;
using TestSupport;

namespace MaydayTests.Integration.Domain.Base;

/// <inheritdoc/>
public class TestObjectMother : Unit.Base.TestObjectMother
{
    /// <summary>
    /// A map with one mapping, because <see cref="LegPostureByPositionMapDictImpl"/> rejects an empty map.
    /// Positions without a mapping fall back to the current posture, so tests that do not look up postures
    /// are unaffected.
    /// </summary>
    internal static LegPostureByPositionMap LegPostureByPositionMap
        => LegPostureByPositionMapDictImpl.CreateNeutral();

    /// <summary>
    /// The map the robot uses. Use it when a test moves tips, since the neutral map cannot find a posture for any
    /// position but the origin.
    /// </summary>
    internal static LegPostureByPositionMap DefaultLegPostureByPositionMap => DefaultMap.Value;

    /// <summary>
    /// Where every test's regions of <see cref="DefaultLegPostureByPositionMap"/> are saved: in memory, so the first
    /// test that needs them builds them, about 12 s, and saves their survey here.
    /// </summary>
    internal static readonly InMemoryLegRegionsRepo DefaultMapRegionsRepo = new();

    /// <summary>
    /// The legs' regions of <see cref="DefaultLegPostureByPositionMap"/>, built once per test process and shared with
    /// every planner on that map.
    /// </summary>
    internal static LegRegions DefaultLegRegions =>
        LegRegions.For(new PostureMapLegReach(DefaultLegPostureByPositionMap), DefaultMapRegionsRepo);

    /// <summary>
    /// A new hardware-free structure of echo joints that looks postures up in <see cref="DefaultLegPostureByPositionMap"/>.
    /// </summary>
    internal static DefaultMaydayStructure CreateEchoStructureWithDefaultMap() =>
        new MaydayStructureFactory(new MaydayLegFactory(new EchoJointFactory(), DefaultLegPostureByPositionMap))
            .CreateDefault();

    /// <summary>
    /// A new hardware-free leg of echo joints that looks postures up in <see cref="DefaultLegPostureByPositionMap"/>.
    /// </summary>
    internal static MaydayLeg CreateEchoLegWithDefaultMap(MaydayLegId legId) =>
        new MaydayLegFactory(new EchoJointFactory(), DefaultLegPostureByPositionMap).CreateLeg(legId);

    /// <summary>
    /// A planner as the robot builds it, looking postures up in <see cref="DefaultLegPostureByPositionMap"/>: the
    /// default walking parameters, joint speed limit and 0.5 s goal timeout, with <paramref name="reachBudget"/> or the
    /// measured one, and <paramref name="fatalErrorHandler"/> or a new <see cref="RecordingFatalErrorHandler"/>.
    /// </summary>
    internal static TrackingMaydayMotionPlanner CreatePlannerWithDefaultMap(
        MaydayStructure structure,
        TimeProvider timeProvider,
        ReachBudget? reachBudget = null,
        FatalErrorHandler? fatalErrorHandler = null) =>
        new(
            structure,
            timeProvider,
            fatalErrorHandler ?? new RecordingFatalErrorHandler(),
            reachBudget ?? ReachBudget.Measured,
            WalkingParameters.Default,
            DefaultLegPostureByPositionMap,
            DefaultMapRegionsRepo,
            JointLimits.Defaults.SpeedMax,
            TimeSpan.FromSeconds(0.5));

    /// <summary>
    /// Stands the structure up at once with every tip on its footprint, the motion's lean applied: first into
    /// <see cref="MaydayLegPosture.StandingWide"/>, so the tip lookups start from a standing leg, then the tips.
    /// </summary>
    internal static void StandAtFootprints(MaydayStructure structure, Motion motion)
    {
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.StandingWide));
        structure.MoveTipsTo(Timed<MaydayStructureSet<RobotDomain.Geometry.Xyz>>.Passed(
            Stance.GetTipPositionsInThoraxFrameFor(motion)));
    }

    // Loaded once from the copy Mayday.csproj places in the output directory.
    static readonly Lazy<LegPostureByPositionMap> DefaultMap = new(() =>
        LegPostureByPositionMapFileRepo.ForDefaultMapIn(new DirectoryInfo(AppContext.BaseDirectory)).Load());
}
