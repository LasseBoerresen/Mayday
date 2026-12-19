using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;

namespace Mayday.Domain;

/// <summary>
/// Read-only queries on Mayday's body: where its links are and what posture each leg is in. Positions, orientations
/// and transforms are seen from the thorax link. Querying moves nothing.
/// </summary>
/// <remarks>
/// Most queries answer from the measured joint angles, where the body is now. The commanded queries answer from the
/// joints' goals, where the body was last told to go, which the measured body reaches only after servo lag.
/// </remarks>
public interface MaydayStructureView
{
    /// <summary>The measured posture of every leg.</summary>
    MaydayStructureSet<MaydayLegPosture> GetPostures();

    /// <summary>The measured posture of the leg <paramref name="legId"/>.</summary>
    MaydayLegPosture GetPostureOf(MaydayLegId legId);

    /// <summary>
    /// The posture last commanded to every leg: each joint's goal angle, reached or not. Arrives and was issued when
    /// the latest joint goal arrives and was issued.
    /// </summary>
    Timed<MaydayStructureSet<MaydayLegPosture>> GetCommandedPostures();

    /// <summary>
    /// Where every tip will be once the legs reach <see cref="GetCommandedPostures"/>, seen from the thorax link.
    /// Arrives and was issued when the latest joint goal arrives and was issued.
    /// </summary>
    Timed<MaydayStructureSet<Xyz>> GetCommandedTipPositions();

    /// <summary>The measured position of the link <paramref name="linkName"/> on every leg.</summary>
    MaydayStructureSet<Xyz> GetPositionsOf(LinkName linkName);

    /// <summary>The measured position of the link <paramref name="linkName"/> on the leg <paramref name="legId"/>.</summary>
    Xyz GetPositionOf(LinkName linkName, MaydayLegId legId);

    /// <summary>The orientation of the link <paramref name="linkName"/> on every leg.</summary>
    MaydayStructureSet<Q> GetOrientationsOf(LinkName linkName);

    /// <summary>The full transform, position and orientation, of the link <paramref name="linkName"/> on every leg.</summary>
    MaydayStructureSet<Transform> GetTransformsOf(LinkName linkName);
}
