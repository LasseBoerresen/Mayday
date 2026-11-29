namespace Mayday.Domain.MotionPlanning;

public interface LegLossEvaluator
{
    PositionLoss Evaluate(InverseLegKinematicsDataPoint dataPoint);
};
