namespace Mayday.Domain.MotionPlanning;

public record InverseLegKinematicsDataPoint(
    InverseLegKinematicsInput Input, 
    InverseLegKinematicsOutput Output,
    InverseLegKinematicsError Error);
