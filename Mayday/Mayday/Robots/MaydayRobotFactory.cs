using Dynamixel;
using RobotDomain.Time;
using Generic.Terminals;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.DataAccess;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using Mayday.Robots.Base;

namespace Mayday.Robots;

public class MaydayRobotFactory(LegPostureByPositionMap LegPostureByPositionMap, FatalErrorHandler fatalErrorHandler)
{
    public Eff<MaydayRobot> CreateWithTerminalPostureBehaviorController(Terminal terminal, TimeProvider timeProvider) 
    {
        CancellationTokenSource cts = new();
        var jointFactoryEff = DynamixelJointFactory.Create(JointLimits.Defaults.SpeedMax, cts, timeProvider, fatalErrorHandler);
        
        return jointFactoryEff
            .Map(jointFactory => new MaydayLegFactory(jointFactory, LegPostureByPositionMap))
            .Map(legFactory => new MaydayStructureFactory(legFactory).CreateDefault())
            .Map(structure => new TerminalPostureBehaviorController(
                new DefaultMaydayDirectMotionCommander(structure), structure, terminal, cts.Token, timeProvider))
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
                new TrackingMaydayMotionPlanner(structure, timeProvider, fatalErrorHandler, ReachBudget.Measured),
                new DefaultMaydayDirectMotionCommander(structure),
                cts.Token,
                timeProvider,
                fatalErrorHandler))
            .Map(behaviorController => new MaydayRobot(behaviorController, cts));
    }
}
