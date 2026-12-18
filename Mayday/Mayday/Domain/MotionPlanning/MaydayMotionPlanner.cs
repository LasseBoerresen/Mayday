using RobotDomain.Motion;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Plans and executes Mayday's motion toward a goal <see cref="Motion"/>: the contract walking callers get. Direct
/// posture and tip commands are on <see cref="MaydayDirectMotionCommander"/>, and queries on
/// <see cref="MaydayStructureView"/>.
/// </summary>
public interface MaydayMotionPlanner : MotionPlanner<Motion>;
