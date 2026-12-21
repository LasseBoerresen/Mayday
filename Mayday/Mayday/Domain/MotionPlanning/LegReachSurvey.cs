using RobotDomain.Geometry;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// Where each leg reaches, as the slow part of working out the legs' regions finds it by asking a posture map: per
/// leg, the cells of the regions' grid that the leg reaches, each with the neighbour cells toward which it reaches the
/// cell's points. The regions are worked out from it in milliseconds, so it is what a <see cref="LegRegionsRepo"/>
/// saves. Immutable.
/// </summary>
/// <param name="Legs">Per leg, the cells it reaches, in no particular order. A cell not listed is not reached.</param>
public sealed record LegReachSurvey(IReadOnlyDictionary<MaydayLegId, IReadOnlyList<ReachedCell>> Legs);

/// <summary>One grid cell a leg reaches.</summary>
/// <param name="Centre">The cell's centre in the leg's own frame.</param>
/// <param name="TowardNeighbours">
/// One bit per neighbour cell: bit n is set when the leg reaches the cell's points toward the n-th of the 26 neighbour
/// offsets, -1, 0 or 1 cells along x, y and z with the cell itself left out, counted with x varying slowest and z
/// fastest. Never zero.
/// </param>
public readonly record struct ReachedCell(Xyz Centre, int TowardNeighbours);
