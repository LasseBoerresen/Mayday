using Dynamixel;
using RobotDomain.Time;
using Generic.Terminals;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.DataAccess;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using RobotDomain.Structures;
using Mayday.Robots.Base;

namespace Mayday.Robots;

public class MaydayRobotFactory(
    LegPostureByPositionMap LegPostureByPositionMap,
    LegRegionsRepo legRegionsRepo,
    FatalErrorHandler fatalErrorHandler)
{
    public Eff<MaydayRobot> CreateWithTerminalPostureBehaviorController(Terminal terminal, TimeProvider timeProvider) 
    {
        CancellationTokenSource cts = new();
        var jointFactoryEff = DynamixelJointFactory.Create(JointLimits.Defaults.SpeedMax, cts, timeProvider, fatalErrorHandler);
        
        return jointFactoryEff
            .Map(jointFactory => new MaydayLegFactory(jointFactory, LegPostureByPositionMap))
            .Map(legFactory => new MaydayStructureFactory(legFactory).CreateDefault())
            .Map(structure => new TerminalPostureBehaviorController(
                new DefaultMaydayDirectMotionCommander(structure, CreatePlanner(structure, timeProvider)),
                structure,
                terminal,
                cts.Token,
                timeProvider))
            .Map(behaviorController => new MaydayRobot(behaviorController, cts));
    }

    public Eff<MaydayRobot> CreateWithBabyLegsBehaviorController(TimeProvider timeProvider)
    {
        CancellationTokenSource cts = new();
        var jointFactoryEff = DynamixelJointFactory.Create(JointLimits.Defaults.SpeedMax, cts, timeProvider, fatalErrorHandler);
        
        return jointFactoryEff
            .Map(jointFactory => new MaydayLegFactory(jointFactory, LegPostureByPositionMap))
            .Map(legFactory => new MaydayStructureFactory(legFactory).CreateDefault())
            .Map(structure => new StepByStepLearningMaydayDirectMotionCommander(
                structure,
                CreatePlanner(structure, timeProvider),
                new InverseLegKinematicsNeuralNetwortTensorflowNetImpl()))
            .Map(directMotionCommander => new BabyLegsBehaviorController(directMotionCommander, cts, timeProvider))
            .Map(behaviorController => new MaydayRobot(behaviorController, cts));
    }

    public Eff<MaydayRobot> CreateWithSwayBehavior(TimeProvider timeProvider)
    {
        CancellationTokenSource cts = new();
        var jointFactoryEff = DynamixelJointFactory.Create(JointLimits.Defaults.SpeedMax, cts, timeProvider, fatalErrorHandler);
        
        return jointFactoryEff
            .Map(jointFactory => new MaydayLegFactory(jointFactory, LegPostureByPositionMap))
            .Map(legFactory => new MaydayStructureFactory(legFactory).CreateDefault())
            .Map(structure => new SwayBehaviorController(
                CreatePlanner(structure, timeProvider), cts.Token, timeProvider, fatalErrorHandler))
            .Map(behaviorController => new MaydayRobot(behaviorController, cts));
    }

    /// <summary>
    /// A Mayday driven live by a person with <paramref name="keyboard"/>, shown the keys and the motion on
    /// <paramref name="screen"/>.
    /// </summary>
    public Eff<MaydayRobot> CreateWithKeyboardBehavior(Keyboard keyboard, Screen screen, TimeProvider timeProvider)
    {
        CancellationTokenSource cts = new();
        var jointFactoryEff = DynamixelJointFactory.Create(JointLimits.Defaults.SpeedMax, cts, timeProvider, fatalErrorHandler);

        return CreateWithKeyboardBehavior(jointFactoryEff, cts, keyboard, screen, timeProvider);
    }

    /// <summary>
    /// The same robot on the joints of <paramref name="jointFactoryEff"/>, such as echo joints.
    /// </summary>
    /// <param name="cts">The robot's token source, which the joints share; the robot cancels it when it stops.</param>
    public Eff<MaydayRobot> CreateWithKeyboardBehavior<TJointFactory>(
        Eff<TJointFactory> jointFactoryEff,
        CancellationTokenSource cts,
        Keyboard keyboard,
        Screen screen,
        TimeProvider timeProvider)
        where TJointFactory : JointFactory =>
        jointFactoryEff
            .Map(jointFactory => new MaydayLegFactory(jointFactory, LegPostureByPositionMap))
            .Map(legFactory => new MaydayStructureFactory(legFactory).CreateDefault())
            .Map(structure => new KeyboardBehaviorController(
                CreatePlanner(structure, timeProvider), keyboard, screen, cts.Token, timeProvider, fatalErrorHandler))
            .Map(behaviorController => new MaydayRobot(behaviorController, cts));

    // Every robot has a planner, which its direct motion commander checks is idle, and every planner walks with the
    // same parameters and limits. A planner that is never started builds no leg regions.
    TrackingMaydayMotionPlanner CreatePlanner(MaydayStructure structure, TimeProvider timeProvider) =>
        new(
            structure,
            timeProvider,
            fatalErrorHandler,
            ReachBudget.Measured,
            WalkingParameters.Default,
            LegPostureByPositionMap,
            legRegionsRepo,
            JointLimits.Defaults.SpeedMax,
            GoalTimeout);

    // A caller that walks renews its goal faster than this; one that stops renewing it stops walking.
    static readonly TimeSpan GoalTimeout = TimeSpan.FromSeconds(0.5);
}
