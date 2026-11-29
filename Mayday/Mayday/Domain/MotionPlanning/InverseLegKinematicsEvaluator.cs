namespace Mayday.Domain.MotionPlanning;

public interface InverseLegKinematicsEvaluator
{
    InverseLegKinematicsError Evaluate(InverseLegKinematicsOutput output);
}
